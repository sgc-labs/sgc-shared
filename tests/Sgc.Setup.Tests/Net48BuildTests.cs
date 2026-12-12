// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.Versioning;

namespace Sgc.Setup.Tests;

/// <summary>
/// The setup window ships built for .NET Framework 4.8 (issue #60), which Windows 10 1903 and later and Windows 11 have built in, so a setup program carries no .NET.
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

    /// <summary>
    /// The check for .NET Framework 4.8 (sgc-labs/PuddleJumper#130) itself names nothing outside mscorlib: everything its code calls, reads or makes is in
    /// mscorlib or in the check, never WPF, WiX or another library. Read from the IL of every method of the 4.8 build. This is all it proves. Whether the whole
    /// path to the check (the app's Main, the setup's facts, the setup's own start, WiX's start of it) and the removal without the window run on 4.6.2 and 4.7.2
    /// is proven only on the Windows 10 LTSC 1809 test machine (sgc-labs/PuddleJumper#117).
    /// </summary>
    [Fact]
    public void TheFrameworkCheckCallsOnlyMscorlib()
    {
        using FileStream file = File.OpenRead(Built("Sgc.Setup"));
        using PEReader pe = new(file);
        MetadataReader md = pe.GetMetadataReader();
        TypeDefinitionHandle check = md.TypeDefinitions.Single(h => md.GetString(md.GetTypeDefinition(h).Name) == nameof(FrameworkCheck));
        HashSet<string> used = new(StringComparer.Ordinal);
        int methods = 0;
        foreach (MethodDefinitionHandle h in md.GetTypeDefinition(check).GetMethods())
        {
            MethodDefinition method = md.GetMethodDefinition(h);
            if (method.RelativeVirtualAddress == 0) { continue; }
            methods++;
            foreach (EntityHandle token in Il.Tokens(pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!))
            {
                used.UnionWith(Il.Scopes(md, token, check));
            }
        }
        Assert.True(methods >= 2, "the check's methods were not found");
        Assert.Contains("mscorlib", used);   // the registry is read
        Assert.True(used.IsSubsetOf(["mscorlib", "self"]), "the check uses " + string.Join(", ", used.Order(StringComparer.Ordinal)));
    }

    /// <summary>
    /// The setup's library names no tuple type. The setup's config takes any 4.x runtime, so on a PC with only .NET Framework 4.6.2 (Windows 10 1607 LTSB) its
    /// code up to the framework check, and the removal without the window, run there. System.ValueTuple and TupleElementNamesAttribute are in mscorlib only
    /// from 4.7, so a method that names one throws a TypeLoadException when it is compiled, and the run ends in a crash instead of the check's quiet answer.
    /// Read from the 4.8 build's type references, so it holds for every method, not only those a test reaches.
    /// </summary>
    [Fact]
    public void TheSetupLibraryNamesNoTupleTypeThatOlderFrameworksLack()
    {
        using FileStream file = File.OpenRead(Built("Sgc.Setup"));
        using PEReader pe = new(file);
        MetadataReader md = pe.GetMetadataReader();
        string[] named = [.. md.TypeReferences.Select(h => Full(md, md.GetTypeReference(h)))];
        Assert.Contains("System.Object", named);   // the references were read
        string[] tuples = [.. named.Where(n => n.StartsWith("System.ValueTuple", StringComparison.Ordinal) || n.EndsWith(".TupleElementNamesAttribute", StringComparison.Ordinal))];
        Assert.True(tuples.Length == 0, "Sgc.Setup (4.8) names " + string.Join(", ", tuples) + ", which .NET Framework 4.6.2 lacks");
    }

    private static string AttributeName(MetadataReader md, CustomAttribute a) => a.Constructor.Kind switch
    {
        HandleKind.MemberReference when md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent.Kind == HandleKind.TypeReference
            => Full(md, md.GetTypeReference((TypeReferenceHandle)md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent)),
        _ => string.Empty,
    };

    private static string Full(MetadataReader md, TypeReference t) => md.GetString(t.Namespace) + "." + md.GetString(t.Name);

    /// <summary>Reads what a method's IL names, and which assembly each named thing is in ("self" for the type being read).</summary>
    private static class Il
    {
        private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => o.Value);

        /// <summary>Every type, method and field token in the IL, read instruction by instruction (ECMA-335, Partition III).</summary>
        public static IEnumerable<EntityHandle> Tokens(byte[] il)
        {
            for (int i = 0; i < il.Length;)
            {
                bool two = il[i] == 0xFE;
                short value = two ? unchecked((short)(0xFE00 | il[i + 1])) : il[i];
                i += two ? 2 : 1;
                OpCode op = Codes[value];
                if (op.OperandType is OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType)
                {
                    yield return MetadataTokens.EntityHandle(BitConverter.ToInt32(il, i));
                }
                i += op.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, i)),
                    _ => 4,
                };
            }
        }

        /// <summary>The assemblies a token's type, method or field, and its generic arguments, are in.</summary>
        public static string[] Scopes(MetadataReader md, EntityHandle h, TypeDefinitionHandle self)
        {
            Assemblies of = new(self);
            string found = h.Kind switch
            {
                HandleKind.TypeDefinition or HandleKind.TypeReference or HandleKind.TypeSpecification => of.Of(md, h),
                HandleKind.MethodDefinition => of.Of(md, md.GetMethodDefinition((MethodDefinitionHandle)h).GetDeclaringType()),
                HandleKind.FieldDefinition => of.Of(md, md.GetFieldDefinition((FieldDefinitionHandle)h).GetDeclaringType()),
                HandleKind.MemberReference => string.Join("|", Scopes(md, md.GetMemberReference((MemberReferenceHandle)h).Parent, self)),
                HandleKind.MethodSpecification => string.Join("|", Scopes(md, md.GetMethodSpecification((MethodSpecificationHandle)h).Method, self)
                    .Concat(md.GetMethodSpecification((MethodSpecificationHandle)h).DecodeSignature(of, null))),
                _ => "unknown " + h.Kind,
            };
            return found.Split('|', StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>Decodes a signature into the assemblies its types are in, joined by "|".</summary>
        private sealed class Assemblies(TypeDefinitionHandle self) : ISignatureTypeProvider<string, object?>
        {
            public string Of(MetadataReader md, EntityHandle h) => h.Kind switch
            {
                HandleKind.TypeDefinition => GetTypeFromDefinition(md, (TypeDefinitionHandle)h, 0),
                HandleKind.TypeReference => GetTypeFromReference(md, (TypeReferenceHandle)h, 0),
                HandleKind.TypeSpecification => GetTypeFromSpecification(md, null, (TypeSpecificationHandle)h, 0),
                _ => "unknown " + h.Kind,
            };

            private static string Join(IEnumerable<string> parts) => string.Join("|", parts.Where(p => p.Length > 0));

            public string GetArrayType(string elementType, ArrayShape shape) => elementType;

            public string GetByReferenceType(string elementType) => elementType;

            public string GetFunctionPointerType(MethodSignature<string> signature) => Join([signature.ReturnType, .. signature.ParameterTypes]);

            public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => Join([genericType, .. typeArguments]);

            public string GetGenericMethodParameter(object? genericContext, int index) => string.Empty;

            public string GetGenericTypeParameter(object? genericContext, int index) => string.Empty;

            public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => Join([modifier, unmodifiedType]);

            public string GetPinnedType(string elementType) => elementType;

            public string GetPointerType(string elementType) => elementType;

            public string GetPrimitiveType(PrimitiveTypeCode typeCode) => "mscorlib";

            public string GetSZArrayType(string elementType) => elementType;

            public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
                handle == self ? "self" : "Sgc.Setup:" + reader.GetString(reader.GetTypeDefinition(handle).Name);

            public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
            {
                TypeReference t = reader.GetTypeReference(handle);
                return t.ResolutionScope.Kind switch
                {
                    HandleKind.AssemblyReference => reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)t.ResolutionScope).Name),
                    HandleKind.TypeReference => GetTypeFromReference(reader, (TypeReferenceHandle)t.ResolutionScope, rawTypeKind),
                    _ => "Sgc.Setup:" + reader.GetString(t.Name),
                };
            }

            public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
                reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        }
    }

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
