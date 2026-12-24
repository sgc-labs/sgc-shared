// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sgc.Core;

/// <summary>
/// An app's settings, kept as a flat JSON object (settings.json). Each app declares its own keys and defaults; keys ignore case. Undeclared
/// keys in the file are not loaded and are dropped at the next save.
/// </summary>
public sealed class SettingsStore
{
    /// <summary>
    /// What <see cref="Unreadable"/> says when the file could not be read at the start: the defaults are in use, and a save changes
    /// nothing.
    /// </summary>
    public const string StandardInUse =
        "Your saved settings could not be read, so the standard ones are in use. Changes are not being saved.";

    /// <summary>
    /// What <see cref="Unreadable"/> says when the file stopped being readable after the settings in use were read from it or saved to it.
    /// </summary>
    public const string NotBeingSaved = "Your settings file cannot be read, so changes are not being saved.";

    /// <summary>The words on the button beside <see cref="Unreadable"/>, which does <see cref="Fix"/>.</summary>
    public const string FixLabel = "Fix my settings";

    /// <summary>
    /// How many files that could not be read are kept beside the settings file. The next one takes the place of the oldest, and
    /// <see cref="Fix"/> says so.
    /// </summary>
    public const int MostKept = 3;   // PutAside says "three"

    private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object?> _defaults = new(StringComparer.OrdinalIgnoreCase);
    // the settings as last read from the file or saved to it; the defaults until then
    private readonly Dictionary<string, object?> _inFile = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _order = [];
    private readonly string[] _fileOnlyKeys;
    private readonly Action<string, Exception>? _logError;
    // what Unreadable says while a file is there: the last Load failed or found none, so the settings held now are not the ones in the file
    private string? _loadProblem;
    // the settings held now were read from the file, or saved to it: they are the person's, not the defaults
    private bool _known;

    /// <param name="path">Full path of the settings file.</param>
    /// <param name="defaults">Each setting's name and default. The default's type (bool, double, int or string) is the setting's
    /// type.</param>
    /// <param name="fileOnlyKeys">Settings with no control in the app, changed only by editing the file, so what is on disk wins at each
    /// save.</param>
    /// <param name="logError">Told where and why when a read or a save fails. Windows' own words go here, never on show.</param>
    public SettingsStore(string path, IEnumerable<KeyValuePair<string, object>> defaults, IEnumerable<string>? fileOnlyKeys = null,
        Action<string, Exception>? logError = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(defaults);
        Path = path;
        foreach (KeyValuePair<string, object> kv in defaults)
        {
            this[kv.Key] = kv.Value;
            _defaults[kv.Key] = kv.Value;
            _inFile[kv.Key] = kv.Value;
        }
        // only declared settings are read from the file, file-only ones included
        _fileOnlyKeys = fileOnlyKeys?.Where(_defaults.ContainsKey).ToArray() ?? [];
        _logError = logError;
    }

    /// <summary>Full path of the settings file.</summary>
    public string Path { get; }

    /// <summary>
    /// '' normally; when the file exists but cannot be read, the sentence to show (<see cref="StandardInUse"/> or
    /// <see cref="NotBeingSaved"/>), with <see cref="FixLabel"/> beside it. While it is set, <see cref="Save"/> never overwrites the file.
    /// </summary>
    public string Unreadable { get; private set; } = "";

    /// <summary>The settings' names, in the order declared.</summary>
    public IReadOnlyList<string> Keys => _order;

    /// <summary>A setting's value; null when there is no such setting.</summary>
    public object? this[string key]
    {
        get => _values.TryGetValue(key, out object? v) ? v : null;
        set
        {
            if (!_values.ContainsKey(key)) { _order.Add(key); }
            _values[key] = value;
        }
    }

    /// <summary>
    /// A setting as the type asked for, or the fallback when it holds something else (a port that would not parse is kept as its text).
    /// </summary>
    public T Get<T>(string key, T fallback) => this[key] is T v ? v : fallback;

    /// <summary>
    /// A value from the file as the type of the setting it is for. A bool or a double that will not parse keeps the present value; an int
    /// that will not parse, or is out of range, is kept as its text so validation can report it. Anything else becomes text.
    /// </summary>
    public static object? ConvertValue(object? present, JsonElement value) => ConvertValue(present, present, value);

    /// <summary>
    /// The same, with the setting's type taken from <paramref name="typeOf"/> (its default), so a number setting that once held text reads
    /// a corrected number as a number again. NaN and infinities are refused: they are not JSON, so a file holding one could never be read
    /// back.
    /// </summary>
    internal static object? ConvertValue(object? typeOf, object? keep, JsonElement value)
    {
        string text = PsJson.ToPsString(value);
        if (typeOf is bool)
        {
            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) { return value.GetBoolean(); }
            return bool.TryParse(text, out bool b) ? b : keep;
        }
        if (typeOf is double or int)
        {
            if (FrameworkNumber.TryParseDouble(text, NumberStyles.Float, out double d) && double.IsFinite(d))
            {
                if (typeOf is int)
                {
                    if (d < int.MinValue || d > int.MaxValue) { return text; }
                    return Convert.ToInt32(d);   // rounds halves to even, as PowerShell's [int]
                }
                return d;
            }
            return typeOf is int ? text : keep;
        }
        return text;
    }

    /// <summary>
    /// Reads every declared setting that the file has (and is not null there). With no file, or one that will not parse, the values stay as
    /// they are; for the second <see cref="Unreadable"/> says why.
    /// </summary>
    public void Load()
    {
        try
        {
            ReadInto(_order.ToArray(), out bool there);
            if (there) { NowInFile(); }   // a file that is away or empty for a moment has not been read
            else if (!_known) { _loadProblem ??= StandardInUse; }   // so one that comes back is not overwritten with the defaults
        }
        catch (Exception ex)
        {
            Unreadable = _loadProblem = _known ? NotBeingSaved : StandardInUse;
            _logError?.Invoke("reading settings", ex);
        }
    }

    /// <summary>
    /// Picks up edits made to the file-only settings while the app runs, so a save does not put the old values back. After a
    /// <see cref="Load"/> that failed, a file that is there waits for the next <see cref="Load"/>, even when repaired since: its other
    /// settings are not known here, and a save would replace them. So does one that was missing or empty at the first <see cref="Load"/>
    /// and holds something now.
    /// </summary>
    public void SyncFileOnlyKeys()
    {
        if (_loadProblem is not null && File.Exists(Path) && !IsEmpty())
        {
            Unreadable = _loadProblem;
            return;
        }
        try
        {
            ReadInto(_fileOnlyKeys, out _);
        }
        catch (Exception ex)
        {
            if (Unreadable.Length == 0) { _logError?.Invoke("reading settings", ex); }   // once, not at every save
            Unreadable = NotBeingSaved;
        }
    }

    /// <summary>
    /// Writes all settings to a .tmp file and swaps it in, so a crash cannot leave half a file. Never overwrites a file that will not
    /// parse, since the user may be mid-edit, nor one that the last <see cref="Load"/> could not read. Returns true when written.
    /// </summary>
    public bool Save()
    {
        try
        {
            string? dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) { Directory.CreateDirectory(dir); }
            SyncFileOnlyKeys();
            if (Unreadable.Length > 0) { return false; }
            string tmp = WriteBeside();
            if (File.Exists(Path) && _loadProblem is null) { File.Replace(tmp, Path, null); }
            else if (File.Exists(Path) && IsEmpty()) { TakeThePlace(tmp); }
            else { File.Move(tmp, Path); }   // fails when a file has come back since the look above
            NowInFile();
            return true;
        }
        catch (Exception ex)
        {
            _logError?.Invoke("saving settings", ex);
            return false;
        }
    }

    /// <summary>
    /// What <see cref="FixLabel"/> does while <see cref="Unreadable"/> is set, and the sentence to show after it. When the file can be read
    /// again, its settings are used, but for those changed in the app since, which are saved to it. When it cannot, it is kept under
    /// another name (the last <see cref="MostKept"/> are) and the settings in use are saved as a new file. When that fails, nothing changes
    /// and <see cref="Unreadable"/>, still set, is given back. Empty when there is nothing to fix.
    /// </summary>
    public string Fix()
    {
        if (Unreadable.Length == 0) { return ""; }
        // what the person changed while the file could not be read is newer than what it holds; a file-only setting is only changed in the
        // file
        KeyValuePair<string, object?>[] changed = [.. _values.Where(v => !Equals(v.Value, _inFile.GetValueOrDefault(v.Key))
            && !_fileOnlyKeys.Contains(v.Key, StringComparer.OrdinalIgnoreCase))];
        KeyValuePair<string, object?>[] before = [.. _values];
        bool read = false;
        try
        {
            read = ReadInto(_order.ToArray(), out _) > 0;
        }
        catch (Exception ex)
        {
            _logError?.Invoke("reading settings", ex);
        }
        if (read)
        {
            foreach (KeyValuePair<string, object?> c in changed) { this[c.Key] = c.Value; }
            try
            {
                if (changed.Length > 0) { TakeThePlace(WriteBeside()); }
            }
            catch (Exception ex)
            {
                _logError?.Invoke("saving settings", ex);
                // or the next Fix would take what was read now for the person's changes
                foreach (KeyValuePair<string, object?> b in before) { this[b.Key] = b.Value; }
                return Unreadable = _loadProblem ?? NotBeingSaved;
            }
            NowInFile();
            return "Your settings are back.";
        }

        // The file cannot be read, or holds none of the settings; or it is gone or empty, so there is nothing to keep
        string saved = _known || _order.Any(k => !Equals(this[k], _defaults.GetValueOrDefault(k)))
            ? "Your settings are saved."
            : "Standard settings saved.";
        string kept = "";
        try
        {
            string tmp = WriteBeside();   // first, so that a full disk leaves the old file where it is
            FileInfo old = new(Path);   // what it says is read once: a file that comes back after this look is not overwritten
            if (old is { Exists: true, Length: > 0 })
            {
                kept = (_known ? " The" : " Your") + " old file is kept as " + PutAside(tmp) + ".";
            }
            else if (old.Exists) { TakeThePlace(tmp); }
            else { File.Move(tmp, Path); }
        }
        catch (Exception ex)
        {
            _logError?.Invoke("saving settings", ex);
            if (Unreadable.Length == 0) { Unreadable = _loadProblem ?? NotBeingSaved; }   // an empty file reads as nothing wrong
            return Unreadable;
        }
        Unreadable = "";
        NowInFile();
        return saved + kept;
    }

    /// <summary>The file holds the settings in use.</summary>
    private void NowInFile()
    {
        _loadProblem = null;
        _known = true;
        foreach (string k in _order) { _inFile[k] = _values[k]; }
    }

    /// <summary>
    /// Puts the unreadable file aside and the new one in its place. Gives back the name it is kept under, and whether it replaced an older
    /// one.
    /// </summary>
    private string PutAside(string tmp)
    {
        string[] names = [.. Enumerable.Range(1, MostKept)
            .Select(i => System.IO.Path.GetFileNameWithoutExtension(Path) + "-unreadable"
                + (i == 1 ? "" : "-" + i.ToString(CultureInfo.InvariantCulture)) + System.IO.Path.GetExtension(Path))];
        string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!;
        string? free = names.FirstOrDefault(n => !System.IO.Path.Exists(System.IO.Path.Combine(dir, n)));
        // a kept file's time is when it was put aside; a folder with one of the names is not ours to replace, so when all three are folders
        // the move fails
        string name = free
            ?? names.Where(n => File.Exists(System.IO.Path.Combine(dir, n)))
                .MinBy(n => File.GetLastWriteTimeUtc(System.IO.Path.Combine(dir, n)))
            ?? names[0];
        string aside = System.IO.Path.Combine(dir, name);
        string oldest = aside + ".tmp";   // the oldest waits here until the new file is in
        // left by a stop in the middle, and maybe read-only
        if (File.Exists(oldest)) { File.SetAttributes(oldest, FileAttributes.Normal); }
        if (free is null) { File.Move(aside, oldest, overwrite: true); }
        try { TakeThePlace(tmp, aside); }
        catch (Exception) when (free is null && !File.Exists(aside))
        {
            File.Move(oldest, aside);
            throw;
        }
        try
        {
            File.SetLastWriteTimeUtc(aside, DateTime.UtcNow);
            if (free is null)
            {
                File.SetAttributes(oldest, FileAttributes.Normal);   // Windows does not delete a read-only file
                File.Delete(oldest);
            }
        }
        catch (Exception ex) { _logError?.Invoke("saving settings", ex); }   // the settings are saved all the same
        return free is null ? name + ", in place of the oldest of three" : name;
    }

    /// <summary>
    /// Puts a new file in place of the settings file, kept as <paramref name="keptAs"/> when that is given. When it cannot, the old file
    /// stays.
    /// </summary>
    private void TakeThePlace(string tmp, string? keptAs = null)
    {
        // always under a name: without one, Windows may lose the old file when it fails half-way. A new name each time, so no file of the
        // person's has it
        string aside = keptAs ?? Path + "." + Guid.NewGuid().ToString("N") + ".old";
        FileAttributes marks = File.GetAttributes(Path);
        File.SetAttributes(Path, marks & ~FileAttributes.ReadOnly);   // Windows does not replace a read-only file
        try { File.Replace(tmp, Path, aside); }   // in one step, so a stop in the middle does not leave the app without its file
        catch (Exception)
        {
            if (!File.Exists(Path) && File.Exists(aside)) { File.Move(aside, Path); }
            if (File.Exists(Path)) { File.SetAttributes(Path, marks); }
            throw;
        }
        if (keptAs is not null) { return; }
        try { File.Delete(aside); }
        catch (Exception ex) { _logError?.Invoke("saving settings", ex); }   // the settings are saved all the same
    }

    /// <summary>Writes the settings in use to a file beside the settings file, ready to take its place, and gives back its path.</summary>
    private string WriteBeside()
    {
        string tmp = Path + ".tmp";
        File.WriteAllText(tmp, ToJson() + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return tmp;
    }

    /// <summary>
    /// The settings as the file's text: one flat object, laid out as Windows PowerShell 5.1's
    /// ConvertTo-Json lays it out.
    /// </summary>
    public string ToJson()
    {
        var sb = new StringBuilder("{\r\n");
        for (int i = 0; i < _order.Count; i++)
        {
            sb.Append("    \"");
            AppendEscaped(sb, _order[i]);
            sb.Append("\":  ");
            AppendValue(sb, _values[_order[i]]);
            sb.Append(i < _order.Count - 1 ? ",\r\n" : "\r\n");
        }
        if (_order.Count == 0) { sb.Append("\r\n"); }
        return sb.Append('}').ToString();
    }

    /// <summary>Ports Read-CfgFile: null when there is no file (or nothing in it); throws when it will not parse.</summary>
    private JsonDocument? ReadFile(out bool there)
    {
        there = false;
        if (!File.Exists(Path)) { return null; }
        string text = File.ReadAllText(Path, Encoding.UTF8);
        there = !string.IsNullOrWhiteSpace(text);
        return PsJson.Parse(text);
    }

    /// <summary>Whether the file that is there holds nothing; one that cannot be read may hold something.</summary>
    private bool IsEmpty()
    {
        try { return string.IsNullOrWhiteSpace(File.ReadAllText(Path, Encoding.UTF8)); }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// Reads the settings named, and gives back how many of them the file had, and whether there was a file with anything in it.
    /// </summary>
    private int ReadInto(string[] keys, out bool there)
    {
        using JsonDocument? raw = ReadFile(out there);
        // so that a save does not replace it
        if (raw is not null && raw.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The settings file holds no settings.");
        }
        Unreadable = "";
        if (raw is null) { return 0; }
        int had = 0;
        Dictionary<string, JsonElement> props = PsJson.Properties(raw.RootElement);
        foreach (string k in keys)
        {
            if (props.TryGetValue(k, out JsonElement v) && v.ValueKind != JsonValueKind.Null)
            {
                // the type comes from the default: the value held now may be the text of a port that would not parse
                this[k] = ConvertValue(_defaults.TryGetValue(k, out object? d) ? d : this[k], this[k], v);
                had++;
            }
        }
        return had;
    }

    private static void AppendValue(StringBuilder sb, object? value)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        switch (value)
        {
            case null:
                sb.Append("null");
                break;
            case bool b:
                sb.Append(b ? "true" : "false");
                break;
            // NaN and infinities are not JSON: null reads back as the default
            case double d:
                sb.Append(double.IsFinite(d) ? d.ToString("R", inv) : "null");
                break;
            case float f:
                sb.Append(float.IsFinite(f) ? f.ToString("R", inv) : "null");
                break;
            case sbyte or byte or short or ushort or int or uint or long or ulong or decimal:
                sb.Append(((IFormattable)value).ToString(null, inv));
                break;
            default:
                sb.Append('"');
                AppendEscaped(sb, value as string ?? Convert.ToString(value, inv) ?? "");
                sb.Append('"');
                break;
        }
    }

    // the escapes Windows PowerShell 5.1 writes: the usual ones, and < > & ' as \u00xx
    private static void AppendEscaped(StringBuilder sb, string s)
    {
        foreach (char c in s)
        {
            switch (c)
            {
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\b':
                    sb.Append("\\b");
                    break;
                case '\f':
                    sb.Append("\\f");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    if (c < ' ' || c is '<' or '>' or '&' or '\'' or '\u0085' || c == (char)0x2028 || c == (char)0x2029)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else { sb.Append(c); }
                    break;
            }
        }
    }
}
