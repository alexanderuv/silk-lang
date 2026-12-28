using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Which type a simple name is bound to because of the imports and the namespace of the file,
/// and at which lookup level the constructors of a type are.
/// </summary>
public sealed class BinderImportTests
{
    /// <summary>
    /// Binds a function with a parameter of type <paramref name="type"/> after
    /// <paramref name="directives"/>, and returns the type.
    /// </summary>
    private static TypeSymbol BindType(string directives, string type)
        => AssertNoDiagnostics($"{directives}\nfunc F(value: {type}) {{ }}\nfunc Main() {{ }}").Functions[0].Symbol.Parameters[0].Type;

    private static string FullNameOf(TypeSymbol type) => Assert.IsType<MetadataTypeSymbol>(type).FullName;

    [Theory]
    [InlineData("", "Version", "System.Version")]
    [InlineData("import System.Text", "Rune", "System.Text.Rune")]
    [InlineData("import System.Text.Rune", "Rune", "System.Text.Rune")]
    [InlineData("import System.Text.Rune as R", "R", "System.Text.Rune")]
    [InlineData("namespace System.Text", "Rune", "System.Text.Rune")]
    [InlineData("import System.Environment.SpecialFolder", "SpecialFolder", "System.Environment.SpecialFolder")]
    // A type in the namespace comes before an imported one, and that before one of an imported namespace.
    [InlineData("namespace System.Threading\nimport System.Timers.Timer", "Timer", "System.Threading.Timer")]
    [InlineData("import System.Threading; import System.Timers.Timer", "Timer", "System.Timers.Timer")]
    // Comparer<T> does not count for a name without type arguments, nor does its namespace make it ambiguous.
    [InlineData("import System.Collections.Generic; import System.Collections", "Comparer", "System.Collections.Comparer")]
    [InlineData("namespace System.Collections.Generic; import System.Collections", "Comparer", "System.Collections.Comparer")]
    public void SimpleName_IsTheTypeOfTheInnermostLevel(string directives, string name, string expected)
        => Assert.Equal(expected, FullNameOf(BindType(directives, name)));

    [Theory]
    [InlineData("import System.Int32 as Number", "Number")]
    [InlineData("import System.Int32", "Int32")]
    [InlineData("import System", "Int32")]
    [InlineData("namespace System", "Int32")]
    [InlineData("", "System.Int32")]
    public void NameOfThePrimitiveType_IsThatTypeHoweverItIsFound(string directives, string name)
        => Assert.Same(TypeSymbol.Int, BindType(directives, name));

    [Fact]
    public void ConstructorsOfATypeInTheFilesNamespace_AreAtTheLevelOfTheFunctions()
    {
        // Rune(Char) of .NET fits better than the function, which another level would hide.
        var program = AssertNoDiagnostics("""
            namespace System.Text
            func Rune(value: Int, other: Int = 0): Int = value
            func Main() {
                let rune = Rune('a')
                let number = Rune(1, 2)
            }
            """);

        var calls = MainOf(program).Statements
            .Select(statement => Assert.IsType<BoundCallExpression>(Assert.IsType<BoundVariableDeclaration>(statement).Initializer));
        Assert.Equal(["System.Text.Rune", "Int"], calls.Select(call => call.Type is MetadataTypeSymbol type ? type.FullName : call.Type.Name));
    }

    [Fact]
    public void AmbiguousName_IsReportedAtTheName()
    {
        var error = AssertSingleError(
            "import System.Threading; import System.Timers\nfunc F(timer: Timer) { }\nfunc Main() { }",
            DiagnosticDescriptors.Binder.AmbiguousTypeName, line: 2, column: 15);

        Assert.Equal("The type name 'Timer' is ambiguous between 'System.Threading.Timer' and 'System.Timers.Timer'; write the full name", error.Message);
    }

    /// <summary>
    /// A name for a type in C# is only that where nothing has the name, and the type can be used there.
    /// </summary>
    [Theory]
    [InlineData("class int\nfunc F(a: int) { }")]
    [InlineData("func F() { let string = \"\"; string.Length }")]
    [InlineData("class Int\nfunc F(a: int) { }", "SILK2014 2:11: The type 'int' could not be found\n2:11: Silk calls it 'Int32'")]
    [InlineData("class A : string", "SILK2014 1:11: The type 'string' could not be found")]
    [InlineData("func F() { int(\"3\") }", "SILK2002 1:12: The function 'int' does not exist")]
    [InlineData("func F() { double.Unheard }", "SILK2001 1:12: The name 'double' does not exist in the current context")]
    [InlineData("func F(a: void) { }", "SILK2014 1:11: The type 'void' could not be found")]
    [InlineData("func F(): void? = null", "SILK2014 1:11: The type 'void' could not be found")]
    public void TypeOfCSharp_IsNamedOnlyWhereItIsMeant(string declarations, params string[] errors)
        => AssertErrors($"{declarations}\nfunc Main() {{ }}", errors);

    /// <summary>
    /// A type is named in the error about an unknown name only if it can be used there: created, called through, extended or tested for.
    /// </summary>
    [Theory]
    [InlineData("func F(n: Unheard) { }", "SILK2014 1:11: The type 'Unheard' could not be found")]
    [InlineData("func F(n: Path) { }", "SILK2014 1:11: The type 'Path' could not be found")]
    [InlineData("func F() { Path() }", "SILK2002 1:12: The function 'Path' does not exist")]
    [InlineData("func F() { Print(StringBuilder) }", "SILK2001 1:18: The name 'StringBuilder' does not exist in the current context")]
    [InlineData("class A : StringBuilder()", "SILK2014 1:11: The type 'StringBuilder' could not be found")]
    [InlineData("interface A : ArrayList", "SILK2014 1:15: The type 'ArrayList' could not be found")]
    [InlineData("class A { class Regex }\nfunc F(r: Regex) { }", "SILK2014 2:11: The type 'Regex' could not be found")]
    // Five namespaces have one.
    [InlineData("func F(e: Enumerator) { }", "SILK2014 1:11: The type 'Enumerator' could not be found")]
    public void UnknownName_HasNoNoteIfNoTypeFitsTheUse(string declaration, string error) => AssertErrors($"{declaration}\nfunc Main() {{ }}", error);

    [Theory]
    [InlineData("", "")]
    [InlineData("namespace A.b", "A.b")]
    [InlineData("namespace `in`.Out", "in.Out")]
    public void Program_HasTheNamespaceAsWritten(string directive, string expected)
        => Assert.Equal(expected, AssertNoDiagnostics($"{directive}\nfunc Main() {{ }}").Namespace);

    [Fact]
    public void ImportsOfAFileWithSyntaxErrors_AreBound() => AssertOnlySyntaxErrors("""
        func Make(): StringBuilder = StringBuilder()
        import System.Text
        func Main() { Make().Append(1) }
        """);
}
