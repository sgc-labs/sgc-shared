// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Immutable;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sgc.TestSupport;

/// <summary>
/// Finds a user folder named in build output: in a PDB's documents and SourceLink map, in a .dll's or
/// .exe's debug directory (PDB path and embedded PDB), and in any file's bytes. A byte search alone misses
/// portable PDB paths, which are stored in parts, and embedded PDBs, which are compressed.
/// Also finds a project's own PDB, .dll or SourceLink map that does not write /_/ for the build folder.
/// </summary>
public static class BuildOutputCheck
{
    /// <summary>The kind of custom debug information that holds the SourceLink map.</summary>
    private static readonly Guid SourceLinkKind = new("CC110556-A091-4D38-9FEC-25AB9A351A6A");

    // a separator as a path is written: \, /, or \\ as JSON writes a backslash
    private const string Sep = @"(?:\\\\|\\|/)";

    /// <summary>A Users folder on any drive, with \, / or JSON's \\ either side of "Users".</summary>
    public static readonly Regex UserFolder = new("(?i)(?<![a-z])[a-z]:" + Sep + "users" + Sep, RegexOptions.CultureInvariant);

    // this PC's own profile folder too, in case it is not under a Users folder
    private static readonly Regex? Profile = ProfilePattern(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    public static Regex? ProfilePattern(string profile)
    {
        string[] parts = profile.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) { return null; }
        return new Regex("(?i)" + string.Join(Sep, parts.Select(Regex.Escape)) + Sep, RegexOptions.CultureInvariant);
    }

    /// <summary>True when the text names a user folder.</summary>
    public static bool NamesUserFolder(string text) =>
        UserFolder.IsMatch(text) || (Profile?.IsMatch(text) ?? false);

    /// <summary>Every place in the file that names a user folder; none when it is clean.</summary>
    public static IReadOnlyList<string> CheckFile(string path) => Check(Path.GetFileName(path), File.ReadAllBytes(path));

    /// <summary>Every place in the bytes of a file of this name that names a user folder.</summary>
    public static IReadOnlyList<string> Check(string name, byte[] bytes)
    {
        List<string> found = [];
        string ext = Path.GetExtension(name).ToLowerInvariant();
        if (ext == ".pdb" && IsPortablePdb(bytes))
        {
            using MetadataReaderProvider pdb = MetadataReaderProvider.FromPortablePdbImage(bytes.ToImmutableArray());
            CheckPdb(pdb.GetMetadataReader(), name, found);
        }
        else if (ext is ".dll" or ".exe")
        {
            CheckPe(bytes, name, found);
        }
        CheckBytes(bytes, name, found);
        return found.Distinct(StringComparer.Ordinal).ToList();
    }

    private static bool IsPortablePdb(byte[] bytes) =>
        bytes.Length >= 4 && bytes[0] == (byte)'B' && bytes[1] == (byte)'S' && bytes[2] == (byte)'J' && bytes[3] == (byte)'B';

    private static void CheckPdb(MetadataReader md, string where, List<string> found)
    {
        foreach (DocumentHandle h in md.Documents)
        {
            string doc = md.GetString(md.GetDocument(h).Name);
            if (NamesUserFolder(doc)) { found.Add($"{where}: PDB document {doc}"); }
        }
        foreach (CustomDebugInformationHandle h in md.CustomDebugInformation)
        {
            CustomDebugInformation info = md.GetCustomDebugInformation(h);
            if (md.GetGuid(info.Kind) != SourceLinkKind) { continue; }
            string map = Encoding.UTF8.GetString(md.GetBlobBytes(info.Value));
            if (NamesUserFolder(map)) { found.Add($"{where}: SourceLink map {map}"); }
        }
    }

    /// <summary>What a mapped build writes in place of the folder it was built in.</summary>
    public const string Mapped = "/_/";

    /// <summary>
    /// Every path in a project's own .pdb, .dll or .sourcelink.json that does not start with /_/: each
    /// PDB document, each SourceLink map key, and the PDB path in the .dll's debug directory (and the
    /// documents of a PDB embedded there). A build made outside any user folder, as GitHub's runners
    /// build in D:\a\, passes <see cref="Check"/> with its real paths; this fails it. With
    /// <paramref name="needsSourceLink"/>, a PDB with no SourceLink map fails too.
    /// </summary>
    public static IReadOnlyList<string> CheckMapped(string name, byte[] bytes, bool needsSourceLink = false)
    {
        List<string> found = [];
        if (name.EndsWith(".sourcelink.json", StringComparison.OrdinalIgnoreCase))
        {
            CheckMapKeys(Encoding.UTF8.GetString(bytes), name, found);
        }
        else if (Path.GetExtension(name).Equals(".pdb", StringComparison.OrdinalIgnoreCase))
        {
            if (!IsPortablePdb(bytes))
            {
                found.Add($"{name}: not a portable PDB");
                return found;
            }
            using MetadataReaderProvider pdb = MetadataReaderProvider.FromPortablePdbImage(bytes.ToImmutableArray());
            if (CheckPdbMapped(pdb.GetMetadataReader(), name, found) == 0 && needsSourceLink)
            {
                found.Add($"{name}: no SourceLink map");
            }
        }
        else
        {
            using PEReader pe = new(new MemoryStream(bytes));
            bool codeView = false;
            foreach (DebugDirectoryEntry entry in pe.ReadDebugDirectory())
            {
                if (entry.Type == DebugDirectoryEntryType.CodeView)
                {
                    codeView = true;
                    string pdbPath = pe.ReadCodeViewDebugDirectoryData(entry).Path;
                    if (!pdbPath.StartsWith(Mapped, StringComparison.Ordinal))
                    {
                        found.Add($"{name}: debug directory PDB path {pdbPath} does not start {Mapped}");
                    }
                }
                else if (entry.Type == DebugDirectoryEntryType.EmbeddedPortablePdb)
                {
                    using MetadataReaderProvider pdb = pe.ReadEmbeddedPortablePdbDebugDirectoryData(entry);
                    CheckPdbMapped(pdb.GetMetadataReader(), name + " (embedded PDB)", found);
                }
            }
            if (!codeView) { found.Add($"{name}: no PDB path in its debug directory"); }
        }
        return found;
    }

    // each document and SourceLink map key must start /_/; returns how many SourceLink maps there are
    private static int CheckPdbMapped(MetadataReader md, string where, List<string> found)
    {
        foreach (DocumentHandle h in md.Documents)
        {
            string doc = md.GetString(md.GetDocument(h).Name);
            if (!doc.StartsWith(Mapped, StringComparison.Ordinal)) { found.Add($"{where}: PDB document {doc} does not start {Mapped}"); }
        }
        int maps = 0;
        foreach (CustomDebugInformationHandle h in md.CustomDebugInformation)
        {
            CustomDebugInformation info = md.GetCustomDebugInformation(h);
            if (md.GetGuid(info.Kind) != SourceLinkKind) { continue; }
            maps++;
            CheckMapKeys(Encoding.UTF8.GetString(md.GetBlobBytes(info.Value)), where + " SourceLink map", found);
        }
        return maps;
    }

    private static void CheckMapKeys(string map, string where, List<string> found)
    {
        try
        {
            using JsonDocument json = JsonDocument.Parse(map);
            if (!json.RootElement.TryGetProperty("documents", out JsonElement docs) || docs.ValueKind != JsonValueKind.Object)
            {
                found.Add($"{where}: no documents in {map}");
                return;
            }
            foreach (JsonProperty p in docs.EnumerateObject())
            {
                if (!p.Name.StartsWith(Mapped, StringComparison.Ordinal)) { found.Add($"{where}: key {p.Name} does not start {Mapped}"); }
            }
        }
        catch (JsonException) { found.Add($"{where}: not JSON: {map}"); }
    }

    private static void CheckPe(byte[] bytes, string name, List<string> found)
    {
        using PEReader pe = new(new MemoryStream(bytes));
        PEHeaders headers;
        try { headers = pe.PEHeaders; }
        catch (BadImageFormatException) { return; } // not a PE file: the byte search still covers it
        if (headers.PEHeader is null) { return; }
        foreach (DebugDirectoryEntry entry in pe.ReadDebugDirectory())
        {
            if (entry.Type == DebugDirectoryEntryType.CodeView)
            {
                string pdbPath = pe.ReadCodeViewDebugDirectoryData(entry).Path;
                if (NamesUserFolder(pdbPath)) { found.Add($"{name}: debug directory PDB path {pdbPath}"); }
            }
            else if (entry.Type == DebugDirectoryEntryType.EmbeddedPortablePdb)
            {
                using MetadataReaderProvider pdb = pe.ReadEmbeddedPortablePdbDebugDirectoryData(entry);
                CheckPdb(pdb.GetMetadataReader(), name + " (embedded PDB)", found);
            }
        }
    }

    // the bytes read as 8-bit text (UTF-8 paths and JSON) and as UTF-16 at both alignments
    private static void CheckBytes(byte[] bytes, string name, List<string> found)
    {
        foreach (string text in new[]
        {
            Encoding.Latin1.GetString(bytes),
            Encoding.Unicode.GetString(bytes),
            bytes.Length > 1 ? Encoding.Unicode.GetString(bytes, 1, bytes.Length - 1) : "",
        })
        {
            foreach (Regex re in Profile is null ? [UserFolder] : new[] { UserFolder, Profile })
            {
                foreach (Match m in re.Matches(text))
                {
                    found.Add($"{name}: bytes at {m.Index}: {Printable(text, m.Index)}");
                }
            }
        }
    }

    // the text from where the match starts, up to the first character that is not printable
    private static string Printable(string text, int start)
    {
        int end = start;
        while (end < text.Length && end - start < 200 && text[end] >= ' ' && text[end] < '\x7f') { end++; }
        return text[start..end];
    }
}
