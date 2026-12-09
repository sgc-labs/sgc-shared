// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Versioning;

namespace Sgc.Setup.Tests;

/// <summary>
/// The setup window ships built for .NET Framework 4.8 (issue #60), which Windows 10 2004 and later and Windows 11 have built in, so a setup program carries no .NET.
/// These tests run on .NET 11 and read the 4.8 build the same build made: it must be a 4.8 assembly that needs nothing Windows does not have, besides WiX's API
/// that ships beside it. A new reference (a NuGet package such as System.Memory, or Sgc.Core, which is .NET 11 only) fails here before it fails on a person's PC.
/// </summary>
public sealed class Net48BuildTests
{
#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif

    /// <summary>What .NET Framework 4.8 has in the GAC for a WPF program, and the setup window's own libraries.</summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        "mscorlib", "System", "System.Core", "System.Xaml", "System.Xml", "WindowsBase", "PresentationCore", "PresentationFramework",
        "UIAutomationProvider", "UIAutomationTypes", "Microsoft.Win32.Primitives", "netstandard",
        "WixToolset.BootstrapperApplicationApi", "Sgc.Shell",
    };

    /// <summary>The 4.8 build of a library: beside its project (this repository) or in an app's artifacts folder (the library as a submodule).</summary>
    private static string Built(string project)
    {
        string[] places =
        [
            Path.Combine(Repo.Src(project), "bin", Configuration, "net48", project + ".dll"),
            Path.Combine(Repo.Root, "artifacts", "bin", project, Configuration.ToLowerInvariant() + "_net48", project + ".dll"),
        ];
        string? found = places.FirstOrDefault(File.Exists);
        Assert.True(found is not null, $"no .NET Framework 4.8 build of {project}; the build makes one (TargetFrameworks). Looked in: " + string.Join("; ", places));
        // what this reads is the 4.8 build as the last build of the solution left it: a test run of this project alone rebuilds only its .NET 11 build,
        // so after a change, build the solution first (tests\check.ps1 does). An age check is no help: an incremental build that changes a file only
        // the .NET 11 build compiles rightly leaves the 4.8 build older.
        return found!;
    }

    public static TheoryData<string> Libraries => new() { "Sgc.Setup", "Sgc.Shell" };

    [Theory]
    [MemberData(nameof(Libraries))]
    public void ItIsBuiltForDotNetFramework48AndNeedsNothingWindowsLacks(string project)
    {
        using FileStream file = File.OpenRead(Built(project));
        using PEReader pe = new(file);
        MetadataReader md = pe.GetMetadataReader();
        string[] references = [.. md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name)).Order(StringComparer.Ordinal)];
        string[] unexpected = [.. references.Where(r => !Allowed.Contains(r))];
        Assert.True(unexpected.Length == 0, $"{project} (4.8) references {string.Join(", ", unexpected)}; it references {string.Join(", ", references)}");
        Assert.DoesNotContain("System.Runtime", references);   // a .NET (Core) reference assembly: the build would not run on 4.8

        string? framework = md.GetAssemblyDefinition().GetCustomAttributes()
            .Select(h => md.GetCustomAttribute(h))
            .Where(a => AttributeName(md, a) == typeof(TargetFrameworkAttribute).FullName)
            .Select(a => a.DecodeValue(new StringOnly()).FixedArguments[0].Value as string)
            .FirstOrDefault();
        Assert.Equal(".NETFramework,Version=v4.8", framework);
    }

    private static string AttributeName(MetadataReader md, CustomAttribute a) => a.Constructor.Kind switch
    {
        HandleKind.MemberReference when md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent.Kind == HandleKind.TypeReference
            => Full(md, md.GetTypeReference((TypeReferenceHandle)md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent)),
        _ => string.Empty,
    };

    private static string Full(MetadataReader md, TypeReference t) => md.GetString(t.Namespace) + "." + md.GetString(t.Name);

    /// <summary>Decodes an attribute whose only argument is a string.</summary>
    private sealed class StringOnly : ICustomAttributeTypeProvider<string>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

        public string GetSystemType() => "System.Type";

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => string.Empty;

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => string.Empty;

        public string GetTypeFromSerializedName(string name) => name;

        public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;

        public bool IsSystemType(string type) => type == "System.Type";
    }
}
