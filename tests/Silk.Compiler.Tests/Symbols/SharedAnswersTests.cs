using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Tests.Binding;
using Silk.Testing;

namespace Silk.Compiler.Tests.Symbols;

/// <summary>
/// Every kind of symbol answers a question that all of them share as its declaration says: in the program, in an assembly
/// that Silk emitted from the same declaration, and in C#.
/// </summary>
public sealed class SharedAnswersTests : IDisposable
{
    private const string Source = """
        public open class Base(public open var Size: Int) {
            public init() : self(1) { }
            public func Plain(): Int = 1
            public open func Open(): Int = 1
            protected open var Kept: Int = 1
        }
        public open class Derived : Base() {
            public final override func Open(): Int = 2
            public override var Size: Int = 2
        }
        public interface Shape { func Area(): Int; let Sides: Int }
        public interface Flat : Shape { override var Sides: Int get() = 4 }
        public class Square : Shape { override func Shape.Area(): Int = 1; override let Shape.Sides: Int = 4 }
        public struct Point(public let X: Int) { public func Sum(): Int = X }
        func Main() { }
        """;

    private readonly SilkLibrary _library = new("Lib", Source);

    public void Dispose() => _library.Dispose();

    [Theory]
    [InlineData("Base", "Plain", "")]
    [InlineData("Base", "Open", "overridable")]
    [InlineData("Base", "get_Size", "special overridable of Size")]
    [InlineData("Base", "set_Size", "special overridable of Size")]
    [InlineData("Base", "get_Kept", "special overridable of Kept")]
    [InlineData("Base", "set_Kept", "special overridable of Kept")]
    [InlineData("Derived", "Open", "")]
    [InlineData("Derived", "get_Size", "special overridable of Size")]
    [InlineData("Shape", "Area", "overridable")]
    [InlineData("Shape", "get_Sides", "special overridable of Sides")]
    [InlineData("Flat", "get_Sides", "special overridable of Sides")]
    [InlineData("Point", "Sum", "")]
    [InlineData("Point", "get_X", "special of X")]
    public void Function_IsTheSameInTheProgramAndInALibrary(string type, string name, string expected)
    {
        var inProgram = FunctionOf(type, name);
        var inLibrary = MethodOf(TypeOf(_library.Options, "", type), name);

        Assert.Equal(expected, Describe(inProgram));
        Assert.Equal(expected, Describe(inLibrary));
    }

    [Fact]
    public void AccessorOfAnExplicitImplementation_BelongsToItsProperty()
    {
        ValueMemberSymbol[] properties = [.. DeclaredType("Square").ExplicitMembers.OfType<PropertySymbol>(), .. TypeOf(_library.Options, "", "Square").ExplicitMembers.OfType<MetadataProperty>()];

        Assert.Equal(2, properties.Length);
        Assert.All(properties, static property => Assert.Same(property, property.GetMethod!.Property));
    }

    [Fact]
    public void Constructor_IsTheSameInTheProgramAndInALibrary()
    {
        FunctionSymbol[] constructors = [.. DeclaredType("Base").Constructors, .. TypeOf(_library.Options, "", "Base").Methods.Where(static method => method.Name == MetadataMethod.ConstructorName)];

        Assert.Equal(4, constructors.Length);
        Assert.All(constructors, static constructor => Assert.Equal("constructor special", Describe(constructor)));
    }

    [Theory]
    [InlineData("Signatures", "Same", "overridable")]
    [InlineData("Signatures", "get_Item", "special overridable of Item")]
    [InlineData("OtherSignatures", "Static", "static")]
    [InlineData("OtherSignatures", "Generic", "overridable <T>")]
    [InlineData("Sum", "op_Addition", "static special")]
    [InlineData("Environment", "get_CommandLine", "static special of CommandLine")]
    [InlineData("Workshop", "get_Benches", "special of Benches")]
    [InlineData("Workshop", "set_Level", "special overridable of Level")]
    [InlineData("Workshop", "get_Item", "special overridable of Item")]
    [InlineData("Workshop", "set_Rank", "special overridable of Rank")]
    public void FunctionOfAnotherLanguage(string type, string name, string expected)
        => Assert.Equal(expected, Describe(MethodOf(TypeOf(TestReferences.WithLibrary, "System", type), name)));

    /// <summary>
    /// An indexer as a function is no accessor, but stands for its property and can be overridden as that can.
    /// </summary>
    [Theory]
    [InlineData("System.Collections", "ArrayList", "overridable of Item")]
    [InlineData("System.Collections", "IList", "overridable of Item")]
    [InlineData("System", "String", "of Chars")]
    public void IndexerOfAnotherLanguage(string @namespace, string type, string expected)
        => Assert.Equal(expected, Describe(Assert.Single(TypeOf(TestReferences.WithLibrary, @namespace, type).Indexers)));

    [Fact]
    public void FunctionWithoutADeclaration()
    {
        Assert.Equal("static", Describe(new FunctionSymbol("Main", [], TypeSymbol.Unit)));
        Assert.Equal("", Describe(new ArraySubscript(new ArrayTypeSymbol(TypeSymbol.Int))));
        Assert.Equal("", Describe(NumericConversion.Find(TypeSymbol.Int, "ToLong")!));
        Assert.Equal("constructor special", Describe(new ZeroValueConstructor(TypeOf(CompilationOptions.Default, "System", "DateTime"))));
    }

    [Fact]
    public void ExplicitMember_HasTheNameOfItsInterface()
    {
        foreach (var members in new[] { DeclaredType("Square").ExplicitMembers, TypeOf(_library.Options, "", "Square").ExplicitMembers })
            Assert.Equal(["Area of Shape", "Sides of Shape"], members.Select(static member => $"{member.ExplicitName?.Member} of {member.ExplicitName?.Interface}"));

        Assert.Null(FunctionOf("Base", "Open").ExplicitName);
    }

    [Fact]
    public void Property_KnowsTheOneThatItOverrides()
    {
        ValueMemberSymbol[] properties = [Assert.Single(DeclaredType("Derived").Properties), Assert.Single(TypeOf(_library.Options, "", "Derived").Properties)];

        Assert.All(properties, static property =>
        {
            Assert.Equal("Base", property.Overridden?.ContainingType?.Name);
            Assert.Null(property.Overridden?.Overridden);
        });
    }

    [Fact]
    public void MemberName_IsTheKeywordOfAMemberWithoutAName()
    {
        var indexer = Assert.Single(TypeOf(TestReferences.WithLibrary, "System", "Signatures").Indexers);

        Assert.Equal(("init", "Base"), NamesOf(DeclaredType("Base").Constructors[0]));
        Assert.Equal(("Open", "Base.Open"), NamesOf(FunctionOf("Base", "Open")));
        Assert.Equal(("subscript", "Base.subscript"), NamesOf(indexer));
        Assert.Equal("subscript", indexer.Property.MemberName);
        Assert.Equal("Size", DeclaredType("Base").Properties[0].MemberName);

        static (string, string) NamesOf(FunctionSymbol function) => (function.MemberName, function.NameWith("Base"));
    }

    /// <summary>
    /// Only a member of another language can have something that Silk does not have.
    /// </summary>
    [Fact]
    public void Obstacles()
    {
        var signatures = TypeOf(TestReferences.WithLibrary, "System", "Signatures");
        var generic = signatures.Methods.Single(static method => method.Name == "Generic");

        Assert.Equal(MemberObstacle.GenericMethods, generic.Obstacle);
        Assert.NotNull(generic.DeclarationObstacle);
        Assert.Null(Assert.Single(signatures.Indexers).Obstacle);
        Assert.NotNull(Assert.Single(signatures.Indexers).DeclarationObstacle);
        foreach (var function in new[] { FunctionOf("Base", "Open"), TypeOf(_library.Options, "", "Base").Methods.Single(static method => method.Name == "Open") })
        {
            Assert.Null(function.Obstacle);
            Assert.Null(function.DeclarationObstacle);
        }
    }

    [Fact]
    public void SilkType_IsThePrimitiveTypeOfDotNet()
    {
        Assert.Same(TypeSymbol.Int, TypeOf(CompilationOptions.Default, "System", "Int32").SilkType);
        foreach (NamedTypeSymbol type in new NamedTypeSymbol[] { DeclaredType("Base"), TypeOf(_library.Options, "", "Base") })
            Assert.Same(type, type.SilkType);
    }

    /// <summary>
    /// Writes what is true of <paramref name="function"/>.
    /// </summary>
    private static string Describe(FunctionSymbol function)
    {
        Assert.Equal(function.Arity, function.TypeParameterNames.Length);
        Assert.Same(function.Property ?? (ValueSymbol)function, function.AccessedMember);
        string?[] answers =
        [
            function.IsStatic ? "static" : null,
            function.IsConstructor ? "constructor" : null,
            function.IsSpecialName ? "special" : null,
            function.CanBeOverridden ? "overridable" : null,
            function.Property is { } property ? $"of {property.Name}" : null,
            function.Arity > 0 ? $"<{string.Join(", ", function.TypeParameterNames)}>" : null,
        ];
        return string.Join(' ', answers.OfType<string>());
    }

    private static MetadataMethod MethodOf(MetadataTypeSymbol type, string name)
        => Assert.Single(type.Methods.Concat(type.ProtectedMethods).Concat(type.Properties.SelectMany(AccessorsOf).Cast<MetadataMethod>()).Distinct(), method => method.Name == name);

    private static IEnumerable<FunctionSymbol> AccessorsOf(ValueMemberSymbol property)
        => new[] { property.GetMethod, property.SetMethod }.OfType<FunctionSymbol>();

    private static FunctionSymbol FunctionOf(string type, string name)
    {
        var declared = DeclaredType(type);
        return Assert.Single(declared.Methods.Concat(declared.Properties.SelectMany(AccessorsOf)), function => function.Name == name);
    }

    private static DeclaredTypeSymbol DeclaredType(string name)
        => Assert.Single(BinderTestHelper.AssertNoDiagnostics(Source).Types, type => type.Symbol.Name == name).Symbol;

    private static MetadataTypeSymbol TypeOf(CompilationOptions options, string @namespace, string name)
    {
        var diagnostics = new DiagnosticBag();
        var references = ReferenceSet.Load(options, diagnostics);
        Assert.Empty(diagnostics);
        var type = references?.FindType(@namespace, name);
        Assert.NotNull(type);
        return type;
    }
}
