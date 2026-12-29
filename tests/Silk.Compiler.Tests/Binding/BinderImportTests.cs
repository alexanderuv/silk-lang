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
    /// A type that is not imported is a name like any other that does not exist.
    /// </summary>
    [Theory]
    [InlineData("func F(n: StringBuilder) { }", "SILK2014 1:11: The type 'StringBuilder' could not be found")]
    [InlineData("class A : ArrayList()", "SILK2014 1:11: The type 'ArrayList' could not be found")]
    [InlineData("func F() { StringBuilder(\"a\") }", "SILK2002 1:12: The function 'StringBuilder' does not exist")]
    [InlineData("func F() { Stopwatch.StartNew() }", "SILK2001 1:12: The name 'Stopwatch' does not exist in the current context")]
    public void TypeThatIsNotImported_IsAnUnknownName(string declaration, string error) => AssertErrors($"{declaration}\nfunc Main() {{ }}", error);

    /// <summary>
    /// A class inherits no types from its interfaces, and an interface none from itself, so what is wrong with one says nothing about the
    /// import.
    /// </summary>
    [Theory]
    [InlineData("open class T : I\ninterface I : Nope", "SILK2014 3:15: The type 'Nope' could not be found")]
    [InlineData(
        "interface T : J\ninterface J : T",
        "SILK2189 2:15: The base types of 'T' lead back to 'T'",
        "SILK2189 3:15: The base types of 'J' lead back to 'J'")]
    public void ImportThatNoUnknownTypeExplains_IsReported(string types, params string[] errors)
        => AssertErrors(
            $"import T.X\n{types}\nfunc Main() {{ }}",
            ["SILK2079 1:10: Cannot import 'T.X': 'T.X' does not exist", .. errors]);

    /// <summary>
    /// The import of a type from one interface finds out what that one lists, which says nothing about a class that has it.
    /// </summary>
    [Theory]
    [InlineData("import I.Q\nimport T.X", "2:10")]
    [InlineData("import T.X\nimport I.Q", "1:10")]
    public void ImportBesideThatOfABrokenInterface_IsReported(string imports, string position)
        => AssertErrors(
            $"{imports}\nopen class T : I\ninterface I : Nope\nfunc Main() {{ }}",
            $"SILK2079 {position}: Cannot import 'T.X': 'T.X' does not exist",
            "SILK2014 4:15: The type 'Nope' could not be found");

    /// <summary>
    /// What a class on a cycle of base classes inherits is known when its import is resolved, and not any more afterwards.
    /// </summary>
    [Fact]
    public void ImportOfAMemberInheritedOnACycle_SaysThatItIsAMember()
        => AssertErrors(
            "import A.Foo\nopen class A : B()\nopen class B : A() { func Foo() { } }\nfunc Main() { }",
            "SILK2080 1:10: Cannot import 'A.Foo': it is a member of the type 'A', and only types and namespaces can be imported",
            "SILK2189 2:16: The base types of 'A' lead back to 'A'",
            "SILK2189 3:16: The base types of 'B' lead back to 'B'");

    [Theory]
    [InlineData("open class T : Nope", "SILK2014 2:16: The type 'Nope' could not be found")]
    [InlineData("interface T : Nope", "SILK2014 2:15: The type 'Nope' could not be found")]
    public void ImportOfATypeThatMayBeInherited_IsNotReported(string type, string error)
        => AssertErrors($"import T.X\n{type}\nfunc Main() {{ }}", error);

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
