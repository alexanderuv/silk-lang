using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Type arguments in expressions (rule 5.5.12), which are an error until there are generic
/// types and methods, and the comparisons next to them.
/// </summary>
public sealed class TypeArgumentTests
{
    private const string GenericType = "A generic type is not yet supported by the compiler";

    /// <summary>
    /// Asserts that <paramref name="statement"/>, on line 3, is exactly one error.
    /// </summary>
    private static void AssertError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"import System.Collections.Generic.List\nfunc Main() {{\n{statement}\n}}", expected);

    [Theory]
    [InlineData("let a = List<Int>()", 9)]
    [InlineData("let a = List<Int>(1)", 9)]
    [InlineData("let a = List<Nope>(nope)", 9)]
    [InlineData("List<Int> { 1 }", 1)]
    [InlineData("let a = List<Int>.Foo()", 9)]
    [InlineData("let a = List<Int>.Foo", 9)]
    [InlineData("let a = List<Int>.Foo.Bar()", 9)]
    [InlineData("List<Int>.Foo = 1", 1)]
    [InlineData("let a = List<Int>.self", 9)]
    [InlineData("let a = System.Collections.Generic.List<Int>()", 36)]
    [InlineData("let a = System.Collections.Generic.List<Int>.Foo()", 36)]
    [InlineData("let a = System.Collections.Generic.List<Int>.Foo", 36)]
    [InlineData("let a = Lazy<Int>(1)", 9)]
    [InlineData("Print(List<List<Int?>>().Count)", 7)]
    [InlineData("Print(\"${List<Int>().Count}\")", 10)]
    public void GenericType_IsOneErrorAtTheType(string statement, int column)
        => AssertError(statement, $"SILK2015 3:{column}: {GenericType}");

    [Theory]
    [InlineData("Math<Int>.Abs(1)", 1)]
    [InlineData("Box<Int>(1)", 1)]
    [InlineData("System.Math<Int>.Abs(1)", 8)]
    [InlineData("Box.Label<Int>(\"a\")", 5)]
    [InlineData("Box.Label<Int>.Nope()", 5)]
    public void TypeWithoutTypeParameters_IsReportedAsInAType(string statement, int column)
        => AssertError(statement, $"SILK2015 3:{column}: {GenericType}");

    [Theory]
    [InlineData("let d = GC.AllocateArray<Int>(3)", 12, "GC.AllocateArray", "generic methods")]
    [InlineData("let d = System.GC.AllocateArray<Int>(3)", 19, "GC.AllocateArray", "generic methods")]
    [InlineData("Library.IsGeneric<Int>(nope)", 9, "Library.IsGeneric", "generic methods")]
    [InlineData("Library.IsGeneric<Int> { it }", 9, "Library.IsGeneric", "generic methods")]
    [InlineData("Library.Mixed<String>(\"x\")", 9, "Library.Mixed", "generic methods")]
    [InlineData("Shape.Part<Int>()", 7, "Shape.Part", "generic types")]
    [InlineData("Shape.Part<Int>.Of()", 7, "Shape.Part", "generic types")]
    public void GenericMember_IsOneErrorThatNamesTheFeature(string statement, int column, string member, string feature)
        => AssertError(statement, $"SILK2068 3:{column}: '{member}' needs {feature}, which is not yet supported by the compiler");

    [Theory]
    [InlineData("Math.Abs<Int>(1)", "SILK2015 3:6: A generic method is not yet supported by the compiler")]
    [InlineData("\"a\".Trim<Int>()", "SILK2015 3:5: A generic method is not yet supported by the compiler")]
    [InlineData("1.ToLong<Int>()", "SILK2015 3:3: A generic method is not yet supported by the compiler")]
    [InlineData("Plain<Int> { it }", "SILK2015 3:1: A generic function is not yet supported by the compiler")]
    [InlineData("Plain<Int>(1)", "SILK2015 3:1: A generic function is not yet supported by the compiler")]
    [InlineData("Print<Int>(1)", "SILK2015 3:1: A generic function is not yet supported by the compiler")]
    [InlineData("Print(\"abc\".Length<Int>.ToString())", "SILK2096 3:13: 'Length' is a property and cannot have type arguments")]
    [InlineData("Print(Math.PI<Int>.ToString())", "SILK2096 3:12: 'PI' is a constant and cannot have type arguments")]
    [InlineData("Print(String.Empty<Int>.Length)", "SILK2096 3:14: 'Empty' is a field and cannot have type arguments")]
    [InlineData("Print(total<Int>.ToString())", "SILK2096 3:7: 'total' is a parameter and cannot have type arguments")]
    [InlineData("let n = 1\nPrint(n<Int>.ToString())", "SILK2096 4:7: 'n' is a variable and cannot have type arguments")]
    public void TypeArgumentsOfAnythingElse_AreNotIgnored(string statement, string expected)
        => AssertDiagnostics(
            $"func Main() {{ }}\nfunc Test(total: Int) {{\n{statement}\n}}\nfunc Plain(n: Int) {{ }}", expected);

    [Theory]
    [InlineData("Nope<Int>(1)", "SILK2002 3:1: The function 'Nope' does not exist")]
    [InlineData("Nope<Int>.Foo()", "SILK2001 3:1: The name 'Nope' does not exist in the current context")]
    [InlineData("System.Nope<Int>()", "SILK2073 3:8: The namespace 'System' has no type named 'Nope'")]
    [InlineData("System.Text<Int>.StringBuilder()", "SILK2073 3:8: The namespace 'System' has no type named 'Text'")]
    [InlineData("Lib.Concealed<Int>.Secret()", "SILK2073 3:5: The namespace 'Lib' has no type named 'Concealed'")]
    [InlineData("System<Int>.Guid()", "SILK2074 3:1: 'System' is a namespace and cannot be used as a value")]
    [InlineData("Math.Nope<Int>()", "SILK2065 3:6: The type 'Math' has no member named 'Nope'")]
    [InlineData("String.Trim<Int>()", "SILK2067 3:8: 'String.Trim' is not static; use it through a value of type 'String'")]
    [InlineData("\"a\".Length<Int>()", "SILK2058 3:5: 'Length' is a property of type 'Int' and cannot be called")]
    [InlineData("Print<Int>.Foo()", "SILK2084 3:1: 'Print' is a function and must be called")]
    [InlineData("GC.AllocateArray<Int>.Length", "SILK2084 3:4: 'GC.AllocateArray' is a method and must be called")]
    public void NameThatCannotTakeThem_HasItsOwnError(string statement, string expected) => AssertError(statement, expected);

    [Fact]
    public void Type_IsMeantBeforeAFunctionOrVariableOfItsName() => AssertDiagnostics("""
        import System.Collections.Generic.List
        func List(n: Int) { }
        func Main() {
            let Lazy = 1
            List<Int>()
            Lazy<Int>(1)
            Print(Lazy<Int>.Nope)
        }
        """,
        $"SILK2015 5:5: {GenericType}",
        $"SILK2015 6:5: {GenericType}",
        $"SILK2015 7:11: {GenericType}");

    [Theory]
    [InlineData("F<Int>(1)")]
    [InlineData("F<Int> { it }")]
    [InlineData("F(\"\")")]
    public void CallOfAGenericFunction_ReportsNothingBesideItsDeclaration(string call) => AssertDiagnostics(
        $"func F<T>(n: T) {{ }}\nfunc Main() {{ {call} }}",
        "SILK2015 1:7: A generic function is not yet supported by the compiler");

    [Fact]
    public void GenericFunction_IsMeantBeforeATypeOfItsName_InACall() => AssertDiagnostics("""
        import System.Collections.Generic.List
        func List<T>(n: Int) { }
        func Main() {
            List<Int>(1)
            List<Int>.Foo()
        }
        """,
        "SILK2015 2:10: A generic function is not yet supported by the compiler",
        $"SILK2015 5:5: {GenericType}");

    [Fact]
    public void Type_IsMeantBeforeANamespaceOfItsFullName() => AssertDiagnostics("""
        namespace System.Math.Extra
        func Main() {
            System.Math<Int>.Extra.Foo()
        }
        """,
        $"SILK2015 3:12: {GenericType}");

    [Fact]
    public void ImportThatFailed_IsReportedOnlyThere() => AssertDiagnostics("""
        import System.Nope
        func Main() {
            let a = Nope<Int>()
            let b = Nope<Int>.Foo
        }
        """,
        "SILK2079 1:15: Cannot import 'System.Nope': 'System.Nope' does not exist");

    [Fact]
    public Task Comparison_KeepsItsMeaning() => AssertRunsAsync("""
        func Both(first: Bool, second: Bool) = first && second
        func Main() {
            let a = 1
            let b = 2
            let c = 3
            Print(a < b)
            Print(a<b)
            Print(a<b && c>(b))
            Print(Both(a < b, c > (b)))
            Print(Both(a<b, c > (b)))
            Print("abc".Length<b)
            if a<b { Print("less") }
            for i in 0..<b { Print(i) }
        }
        """, "true\ntrue\ntrue\ntrue\ntrue\nfalse\nless\n0\n1\n");

    [Fact]
    public void ComparisonsWithoutSpaces_AreOneCall() => AssertDiagnostics("""
        func Main() {
            let a = 1
            Print(a<b, c>(3))
        }
        """,
        "SILK2058 3:11: 'a' is a variable of type 'Int' and cannot be called");
}
