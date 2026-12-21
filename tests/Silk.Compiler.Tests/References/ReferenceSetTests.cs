using System.Reflection;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.References;

/// <summary>
/// Finding types and their members in the assemblies a program references.
/// </summary>
public sealed class ReferenceSetTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    private static ReferenceSet Load(params string[] referencePaths)
    {
        var diagnostics = new DiagnosticBag();
        var references = ReferenceSet.Load(CompilationOptions.Default with { ReferencePaths = [.. referencePaths] }, diagnostics);
        Assert.Empty(diagnostics);
        Assert.NotNull(references);
        return references;
    }

    private static MetadataTypeSymbol FindType(ReferenceSet references, string @namespace, string name)
    {
        var type = references.FindType(@namespace, name);
        Assert.NotNull(type);
        return type;
    }

    [Theory]
    [InlineData("System", "Guid", "Guid", 0, true)]
    [InlineData("System", "DayOfWeek", "DayOfWeek", 0, true)]
    [InlineData("System", "Enum", "Enum", 0, false)]
    [InlineData("System", "Object", "Object", 0, false)]
    [InlineData("System", "IFormatProvider", "IFormatProvider", 0, false)]
    [InlineData("System.Text", "StringBuilder", "StringBuilder", 0, false)]
    [InlineData("System.Collections.Generic", "Dictionary`2", "Dictionary", 2, false)]
    public void FindType_ReadsWhatTheTypeIs(string @namespace, string metadataName, string name, int arity, bool isValueType)
    {
        var type = FindType(Load(), @namespace, metadataName);

        Assert.Equal(@namespace, type.Namespace);
        Assert.Equal(metadataName, type.MetadataName);
        Assert.Equal(name, type.Name);
        Assert.Equal(arity, type.Arity);
        Assert.Equal(isValueType, type.IsValueType);
    }

    [Theory]
    [InlineData("System", "Nope")]
    [InlineData("System", "guid")]
    [InlineData("", "Guid")]
    [InlineData("System", "Environment.SpecialFolder")]
    // Declared by assemblies of the pack, but not public
    [InlineData("Microsoft.CodeAnalysis", "EmbeddedAttribute")]
    public void FindType_WithoutAPublicTypeOfThatName_FindsNothing(string @namespace, string name)
    {
        Assert.Null(Load().FindType(@namespace, name));
    }

    [Fact]
    public void TypeForwardedByAnotherAssembly_IsTheSameType()
    {
        var references = Load();
        var type = FindType(references, "System", "Version");

        Assert.Equal("System.Runtime", type.Assembly.Name);
        Assert.Same(type, references.FindType("System.Runtime", "System", "Version"));
        Assert.Same(type, references.FindType("netstandard", "System", "Version"));
        Assert.Same(type, references.FindType("mscorlib", "System", "Version"));
        Assert.Null(references.FindType("System.Console", "System", "Version"));
        Assert.Null(references.FindType("Not.Referenced", "System", "Version"));
    }

    [Fact]
    public void Forwarders_InACycle_FindNothing()
    {
        var first = Write("First.dll", new TestAssembly("First") { Forwarders = [("Lib", "Thing", "Second")] });
        var second = Write("Second.dll", new TestAssembly("Second") { Forwarders = [("Lib", "Thing", "First")] });

        Assert.Null(Load(first, second).FindType("First", "Lib", "Thing"));
    }

    [Fact]
    public void TypeInAnotherModuleOfAnAssembly_IsNotFound()
    {
        var path = Write("Lib.dll", new TestAssembly("Lib") { Types = [("Lib", "Thing")], ModuleTypes = [("Lib", "Other")] });
        var references = Load(path);

        Assert.NotNull(references.FindType("Lib", "Lib", "Thing"));
        Assert.Null(references.FindType("Lib", "Lib", "Other"));
        Assert.Null(references.FindType("Lib", "Other"));
    }

    [Fact]
    public void ExtraReference_AddsItsPublicTypes()
    {
        var path = Write("Lib.dll", new TestAssembly("Lib") { Types = [("Lib", "Thing")] });

        Assert.Null(Load().FindType("Lib", "Thing"));
        Assert.Equal(path, FindType(Load(path), "Lib", "Thing").Assembly.Path);
    }

    [Fact]
    public void AssembliesWithOneName_TheHighestVersionIsUsed()
    {
        var older = Write("older.dll", LibOfVersion(1));
        var newer = Write("newer.dll", LibOfVersion(2));
        var sameAsNewer = Write("same.dll", LibOfVersion(2));

        Assert.Equal(newer, FindType(Load(older, newer, sameAsNewer), "Lib", "Thing").Assembly.Path);
        Assert.Equal(newer, FindType(Load(newer, older), "Lib", "Thing").Assembly.Path);

        static TestAssembly LibOfVersion(int major) => new("Lib") { Version = new Version(major, 0, 0, 0), Types = [("Lib", "Thing")] };
    }

    [Fact]
    public void TypeOfTheTarget_ComesBeforeOneOfTheSameNameInAnExtraReference()
    {
        var path = Write("Lib.dll", new TestAssembly("Lib") { Types = [("System", "String")] });

        Assert.Equal("System.Runtime", FindType(Load(path), "System", "String").Assembly.Name);
    }

    [Fact]
    public void Methods_AreReadWhenFirstUsed()
    {
        var type = FindType(Load(), "System.Text", "StringBuilder");
        Assert.False(type.HasReadMembers);

        Assert.Contains(type.Methods, method => method.Name == "Append");
        Assert.True(type.HasReadMembers);
    }

    [Fact]
    public void Methods_HaveSilkTypes()
    {
        var references = Load();
        var convert = FindType(references, "System", "Convert");

        // string? ToString(object? value, IFormatProvider? provider)
        var toString = Assert.Single(convert.Methods, method =>
            method is { Name: "ToString", ParameterTypes: [MetadataTypeSymbol { MetadataName: "Object" }, _] });
        Assert.True(toString.IsStatic);
        Assert.Same(convert, toString.DeclaringType);
        Assert.Same(references.FindType("System", "Object"), toString.ParameterTypes[0]);
        Assert.Same(references.FindType("System", "IFormatProvider"), toString.ParameterTypes[1]);
        Assert.Equal(TypeSymbol.String, toString.ReturnType);

        var fromBase64 = Assert.Single(convert.Methods, method => method.Name == "FromBase64String");
        Assert.Equal(new ArrayTypeSymbol(TypeSymbol.UInt8), fromBase64.ReturnType);
    }

    [Fact]
    public void Methods_TakeTypesOfOtherAssembliesFromTheirReferences()
    {
        // Console.SetOut(TextWriter), whose parameter type System.Console.dll only refers to
        var references = Load();
        var setOut = Assert.Single(FindType(references, "System", "Console").Methods, method => method.Name == "SetOut");

        Assert.Equal(TypeSymbol.Unit, setOut.ReturnType);
        Assert.Same(references.FindType("System.IO", "TextWriter"), Assert.Single(setOut.ParameterTypes));
    }

    [Fact]
    public void Methods_LeaveOutOverloadsWithTypesSilkCannotRepresent()
    {
        var concat = FindType(Load(), "System", "String").Methods.Where(method => method.Name == "Concat").ToList();

        // Those that take an IEnumerable<string> or a span are left out.
        Assert.NotEmpty(concat);
        Assert.All(concat, method => Assert.All(method.ParameterTypes, type =>
            Assert.True(type is PrimitiveTypeSymbol or ArrayTypeSymbol or MetadataTypeSymbol { MetadataName: "Object" }, type.Name)));
    }

    [Theory]
    [InlineData("System", "Environment", "GetFolderPath", "Exit")] // A nested type of the same assembly
    [InlineData("System.Net", "WebHeaderCollection", "get_Keys", "get_AllKeys")] // A nested type of another assembly
    [InlineData("System", "Object", "MemberwiseClone", "ToString")] // Protected
    [InlineData("System.Runtime.CompilerServices", "RuntimeHelpers", "IsReferenceOrContainsReferences", "GetHashCode")] // Generic
    [InlineData("System", "Int32", "TryParse", "Parse")] // An out parameter
    public void Methods_LeaveOutThoseSilkCannotUse(string @namespace, string typeName, string leftOut, string kept)
    {
        var methods = FindType(Load(), @namespace, typeName).Methods;

        Assert.DoesNotContain(methods, method => method.Name == leftOut);
        Assert.Contains(methods, method => method.Name == kept);
    }

    [Fact]
    public void Methods_LeaveOutThoseWithARequiredModifierOrVarargs()
    {
        // void M(int), where 0x08 is int; a modifier is followed by its type, here the TypeDef in row 2.
        var path = Write("Lib.dll", new TestAssembly("Lib")
        {
            Types = [("Lib", "Thing")],
            Methods =
            [
                ("Plain", [0x00, 0x01, 0x01, 0x08]),
                ("OptionalModifier", [0x00, 0x01, 0x01, 0x20, 0x08, 0x08]),
                ("RequiredModifier", [0x00, 0x01, 0x01, 0x1f, 0x08, 0x08]),
                ("Varargs", [0x05, 0x01, 0x01, 0x08]),
            ],
        });

        var methods = FindType(Load(path), "Lib", "Thing").Methods;

        Assert.Equal(["Plain", "OptionalModifier"], methods.Select(method => method.Name));
        Assert.All(methods, method => Assert.Equal(TypeSymbol.Int, Assert.Single(method.ParameterTypes)));
    }

    [Fact]
    public void AssemblyNames_AreComparedIgnoringCase()
    {
        var older = Write("older.dll", new TestAssembly("Lib") { Types = [("Lib", "Thing")] });
        var newer = Write("newer.dll", new TestAssembly("LIB") { Version = new Version(2, 0, 0, 0), Types = [("Lib", "Thing")] });

        var references = Load(older, newer);

        Assert.Equal(newer, FindType(references, "Lib", "Thing").Assembly.Path);
        Assert.Same(references.FindType("Lib", "Thing"), references.FindType("lib", "Lib", "Thing"));
    }

    [Fact]
    public void Identity_IsThatOfTheAssembly()
    {
        // The pack is signed with several keys, and AssemblyName computes tokens independently.
        var paths = ReferencePack.FindAssemblies(TargetFramework.Net10, ReferencePack.GetInstalledRoots(configuredRoot: null));
        HashSet<string> tokens = [];
        foreach (var path in paths)
        {
            var expected = AssemblyName.GetAssemblyName(path);
            var identity = ReferenceAssembly.Load(path).Identity;

            Assert.Equal(expected.Name, identity.Name);
            Assert.Equal(expected.Version, identity.Version);
            Assert.Equal("", identity.Culture);
            Assert.Equal(expected.GetPublicKeyToken(), identity.PublicKeyToken.ToArray());
            tokens.Add(Convert.ToHexString(identity.PublicKeyToken.AsSpan()));
        }

        Assert.True(tokens.Count > 1);
    }

    private string Write(string file, TestAssembly assembly)
    {
        var path = _directory.Combine(file);
        File.WriteAllBytes(path, assembly.Build());
        return path;
    }
}
