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
        }
        public open class Derived : Base() {
            public final override func Open(): Int = 2
            public override var Size: Int = 2
        }
        public interface Shape { func Area(): Int; let Sides: Int }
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
    [InlineData("Derived", "Open", "")]
    [InlineData("Derived", "get_Size", "special overridable of Size")]
    [InlineData("Shape", "Area", "overridable")]
    [InlineData("Shape", "get_Sides", "special overridable of Sides")]
    [InlineData("Point", "Sum", "")]
    [InlineData("Point", "get_X", "special of X")]
    public void Function_IsTheSameInTheProgramAndInALibrary(string type, string name, string expected)
    {
        var declared = DeclaredType(type);
        var inProgram = Assert.Single(declared.Methods.Concat(declared.Properties.SelectMany(AccessorsOf)), function => function.Name == name);
        var inLibrary = Assert.Single(TypeOf(_library.Options, "", type).Methods, method => method.Name == name);

        Assert.Equal(expected, Describe(inProgram));
        Assert.Equal(expected, Describe(inLibrary));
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
    public void FunctionOfAnotherLanguage(string type, string name, string expected)
        => Assert.Equal(expected, Describe(Assert.Single(TypeOf(TestReferences.WithLibrary, "System", type).Methods, method => method.Name == name)));

    [Fact]
    public void FunctionWithoutADeclaration()
    {
        Assert.Equal("static", Describe(new FunctionSymbol("Main", [], TypeSymbol.Unit)));
        Assert.Equal("", Describe(NumericConversion.Find(TypeSymbol.Int, "ToLong")!));
        Assert.Equal("constructor special", Describe(new ZeroValueConstructor(TypeOf(CompilationOptions.Default, "System", "DateTime"))));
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

    private static IEnumerable<FunctionSymbol> AccessorsOf(ValueMemberSymbol property)
        => new[] { property.GetMethod, property.SetMethod }.OfType<FunctionSymbol>();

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
