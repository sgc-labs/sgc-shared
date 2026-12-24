// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Immutable;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;

namespace Sgc.Shell.Tests;

/// <summary>
/// The release gate is a check (<see cref="BuildOutputCheck"/>): no built .dll, .exe or .pdb, and no SourceLink map, names the user
/// folder it was built in, and each project's own PDB, .dll and SourceLink map write /_/ for the build folder (Directory.Build.props), so a
/// build made outside any user folder, as on GitHub, is checked too. These tests are of the check itself, on made-up files; the shared
/// library's own build and each app's are checked by <see cref="OwnBuildOutput"/> in its own tests.
/// </summary>
public sealed class BuildOutputCheckTests
{
    // placeholder user folders, as a build under a profile would write them
    private const string Folder = @"C:\Users\<you>\Sample";
    private const string Escaped = @"C:\\Users\\<you>\\Sample";

    [Theory]
    [InlineData(Folder + @"\src\Sample.App\App.xaml.cs")]
    [InlineData("c:/users/<you>/Sample/src/Sample.App/App.xaml.cs")]
    [InlineData(Escaped + @"\\*")]
    [InlineData(@"D:\Users\<you>\Sample\x.pdb")]
    public void UserFolderIsFoundInEveryForm(string path) => Assert.True(BuildOutputCheck.NamesUserFolder(path));

    [Theory]
    [InlineData("/_/src/Sample.App/App.xaml.cs")]
    [InlineData("/_/src/Sample.App/obj/Release/net10.0-windows/Sample.App.pdb")]
    [InlineData(@"C:\Program Files\dotnet\shared\x.dll")]
    [InlineData("https://raw.githubusercontent.com/owner/Users/commit/*")]
    public void MappedAndOtherPathsAreNotUserFolders(string path) => Assert.False(BuildOutputCheck.NamesUserFolder(path));

    [Fact]
    public void ProfileOutsideUsersIsFoundInEveryForm()
    {
        var re = BuildOutputCheck.ProfilePattern(@"D:\Profiles\<you>")!;
        Assert.Matches(re, @"D:\Profiles\<you>\Sample\x.cs");
        Assert.Matches(re, "D:/Profiles/<you>/Sample/x.cs");
        Assert.Matches(re, @"D:\\Profiles\\<you>\\Sample\\*");
        Assert.DoesNotMatch(re, @"D:\Profiles\other\x.cs");
    }

    [Fact]
    public void PdbDocumentUnderUserFolderFails()
    {
        // a portable PDB stores each part of the path apart, so only reading the document table finds it
        byte[] pdb = Pdb(Folder + @"\src\Sample.App\App.xaml.cs", sourceLink: null);
        Assert.Contains(BuildOutputCheck.Check("Planted.pdb", pdb), f => f.Contains("PDB document", StringComparison.Ordinal));
    }

    [Fact]
    public void JsonEscapedSourceLinkMapFails()
    {
        string map = "{\"documents\":{\"" + Escaped + "\\\\*\":\"https://raw.githubusercontent.com/owner/repo/commit/*\"}}";
        IReadOnlyList<string> found = BuildOutputCheck.Check("Planted.pdb", Pdb("/_/src/App.cs", map));
        Assert.Contains(found, f => f.Contains("SourceLink map", StringComparison.Ordinal));
        // and the map obj\ keeps beside the build, which is plain JSON
        Assert.NotEmpty(BuildOutputCheck.Check("Planted.sourcelink.json", Encoding.UTF8.GetBytes(map)));
    }

    [Fact]
    public void DllNamingItsPdbByFullPathFails()
    {
        byte[] dll = Dll(Folder + @"\src\Sample.App\obj\Release\net10.0-windows\Planted.pdb", embeddedPdb: null);
        Assert.Contains(BuildOutputCheck.Check("Planted.dll", dll), f => f.Contains("debug directory PDB path", StringComparison.Ordinal));
    }

    [Fact]
    public void PdbEmbeddedInTheDllIsRead()
    {
        // compressed inside the .dll: its bytes do not show the path
        byte[] dll = Dll("/_/obj/Planted.pdb", Pdb(Folder + @"\src\App.cs", sourceLink: null));
        IReadOnlyList<string> found = BuildOutputCheck.Check("Planted.dll", dll);
        Assert.Single(found);
        Assert.Contains("(embedded PDB): PDB document", found[0], StringComparison.Ordinal);
    }

    [Fact]
    public void MappedBuildPasses()
    {
        byte[] pdb = Pdb("/_/src/Sample.App/App.xaml.cs",
            "{\"documents\":{\"/_/*\":\"https://raw.githubusercontent.com/owner/repo/commit/*\"}}");
        Assert.Empty(BuildOutputCheck.Check("Clean.pdb", pdb));
        Assert.Empty(BuildOutputCheck.Check("Clean.dll", Dll("/_/src/Sample.App/obj/Release/net10.0-windows/Clean.pdb", pdb)));
    }

    // where GitHub's runner builds: not a user folder, so only the /_/ check sees that it is not mapped
    private const string Runner = @"D:\a\Sample\Sample";

    [Fact]
    public void UnmappedBuildOutsideUserFoldersFailsTheMappedCheck()
    {
        string map = "{\"documents\":{\"" + Runner.Replace(@"\", @"\\", StringComparison.Ordinal)
            + "\\\\*\":\"https://raw.githubusercontent.com/owner/repo/commit/*\"}}";
        byte[] pdb = Pdb(Runner + @"\src\Sample.App\App.xaml.cs", map);
        byte[] dll = Dll(Runner + @"\src\Sample.App\obj\Release\net10.0-windows\Planted.pdb", embeddedPdb: null);
        Assert.Empty(BuildOutputCheck.Check("Planted.pdb", pdb));
        Assert.Empty(BuildOutputCheck.Check("Planted.dll", dll));
        IReadOnlyList<string> found = BuildOutputCheck.CheckMapped("Planted.pdb", pdb);
        Assert.Contains(found, f => f.Contains("PDB document", StringComparison.Ordinal));
        Assert.Contains(found, f => f.Contains("SourceLink map: key", StringComparison.Ordinal));
        Assert.Contains(BuildOutputCheck.CheckMapped("Planted.dll", dll),
            f => f.Contains("debug directory PDB path", StringComparison.Ordinal));
        byte[] embedded = Dll("/_/obj/Planted.pdb", Pdb(Runner + @"\src\App.cs", sourceLink: null));
        Assert.Contains(BuildOutputCheck.CheckMapped("Planted.dll", embedded),
            f => f.Contains("(embedded PDB): PDB document", StringComparison.Ordinal));
        Assert.NotEmpty(BuildOutputCheck.CheckMapped("Planted.sourcelink.json", Encoding.UTF8.GetBytes(map)));
    }

    [Fact]
    public void MappedBuildPassesTheMappedCheck()
    {
        string map = "{\"documents\":{\"/_/*\":\"https://raw.githubusercontent.com/owner/repo/commit/*\"}}";
        byte[] pdb = Pdb("/_/src/Sample.App/App.xaml.cs", map);
        Assert.Empty(BuildOutputCheck.CheckMapped("Clean.pdb", pdb, needsSourceLink: true));
        Assert.Empty(BuildOutputCheck.CheckMapped("Clean.dll", Dll("/_/src/Sample.App/obj/Release/net10.0-windows/Clean.pdb", pdb)));
        Assert.Empty(BuildOutputCheck.CheckMapped("Clean.sourcelink.json", Encoding.UTF8.GetBytes(map)));
        // when obj\ has a map, the PDB must carry it
        byte[] noMap = Pdb("/_/src/App.cs", sourceLink: null);
        Assert.Contains(BuildOutputCheck.CheckMapped("Clean.pdb", noMap, needsSourceLink: true),
            f => f.Contains("no SourceLink map", StringComparison.Ordinal));
    }

    [Fact]
    public void BuildRecordsWhetherItWasMapped() => OwnBuildOutput.AssertTheBuildRecordsWhetherItWasMapped();

    private static byte[] Pdb(string document, string? sourceLink)
    {
        MetadataBuilder md = new();
        md.AddDocument(md.GetOrAddDocumentName(document), default, default,
            md.GetOrAddGuid(new Guid("3F5162F8-07C6-11D3-9053-00C04FA302A1")));
        if (sourceLink is not null)
        {
            md.AddCustomDebugInformation(EntityHandle.ModuleDefinition, md.GetOrAddGuid(new Guid("CC110556-A091-4D38-9FEC-25AB9A351A6A")),
                md.GetOrAddBlob(Encoding.UTF8.GetBytes(sourceLink)));
        }
        int[] rows = new int[MetadataTokens.TableCount];
        rows[(int)TableIndex.Module] = 1;
        BlobBuilder blob = new();
        new PortablePdbBuilder(md, ImmutableArray.Create(rows), default).Serialize(blob);
        return blob.ToArray();
    }

    private static byte[] Dll(string pdbPath, byte[]? embeddedPdb)
    {
        MetadataBuilder md = new();
        md.AddModule(0, md.GetOrAddString("Planted.dll"), md.GetOrAddGuid(Guid.NewGuid()), default, default);
        md.AddAssembly(md.GetOrAddString("Planted"), new Version(1, 0, 0, 0), default, default, 0,
            System.Reflection.AssemblyHashAlgorithm.None);
        md.AddTypeDefinition(default, default, md.GetOrAddString("<Module>"), default, MetadataTokens.FieldDefinitionHandle(1),
            MetadataTokens.MethodDefinitionHandle(1));
        DebugDirectoryBuilder debug = new();
        debug.AddCodeViewEntry(pdbPath, new BlobContentId(Guid.NewGuid(), 1), 0x0100);
        if (embeddedPdb is not null)
        {
            BlobBuilder pdb = new();
            pdb.WriteBytes(embeddedPdb);
            debug.AddEmbeddedPortablePdbEntry(pdb, 0x0100);
        }
        BlobBuilder blob = new();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(md), new BlobBuilder(),
            debugDirectoryBuilder: debug).Serialize(blob);
        return blob.ToArray();
    }
}
