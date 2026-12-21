using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Creating .NET objects and structs, full names of types, and why a type cannot be created
/// or found.
/// </summary>
public sealed class ConstructorTests
{
    /// <summary>
    /// Runs a <c>Main</c> of <paramref name="body"/> that can use the library.
    /// </summary>
    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    /// <summary>
    /// Asserts that <paramref name="statement"/>, on line 2, is exactly one error.
    /// </summary>
    private static void AssertError(string statement, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{\n{statement}\n}}", expected);

    [Fact]
    public Task Constructor_IsChosenByTheArguments() => AssertBodyRunsAsync("""
        Print(Box().Describe())
        Print(Box(1).Describe())
        Print(Box("a").Describe())
        Print(Box(second: 2, first: "a").Describe())
        Print(System.Text.StringBuilder("ab", 16).ToString())
        Print(System.DateTime(2024, 1, 15).AddDays(17).CompareTo(DateTime(2024, 2, 1)))
        Print(String('a', 3))
        """, "nothing\nnumber 1\ntext a\na and 2\nab\n0\naaa\n");

    [Fact]
    public Task FullName_WorksInTypesAndExpressions() => AssertRunsAsync("""
        func Same(value: System.Guid): System.Guid = value
        func Fill(target: System.Text.StringBuilder, text: String): System.Text.StringBuilder {
            return target.Append(text)
        }
        func Count(value: System.Int32): System.Int32 = value + 1
        func Nothing(): System.Void { }
        func Main() {
            let g: System.Guid = System.Guid.NewGuid()
            Print(Same(g).ToString() == g.ToString())
            let b: System.Text.StringBuilder
            b = System.Text.StringBuilder()
            Print(Fill(b, "x").ToString())
            Print(Count(1))
            Nothing()
            let label: System.Box.Label = System.Box.Label("nested")
            Print(label.Text())
            let short: Guid = g
            Print(short.CompareTo(g))
            System.Console.WriteLine("full")
        }
        """, "true\nx\n2\nnested\n0\nfull\n", WithLibrary);

    [Fact]
    public Task StructWithoutConstructor_IsItsZeroValue() => AssertRunsAsync("""
        func Show(g: System.Guid = System.Guid(), n: Int = 1) = g.ToString() + n
        func Main() {
            Print(Guid().ToString())
            Print(Guid().CompareTo(System.Guid()))
            Print(Initialized().Value())
            Print(Show(n: 2))
            for i in 0..<2 {
                var counter = System.Counter()
                Print(counter.Next())
            }
        }
        """,
        """
        00000000-0000-0000-0000-000000000000
        0
        42
        00000000-0000-0000-0000-0000000000002
        1
        1

        """, WithLibrary);

    [Fact]
    public Task OmittedArgument_OfADotNetType_IsComputedByTheFunction() => AssertRunsAsync("""
        func Show(text: System.Text.StringBuilder = System.Text.StringBuilder("default"), day: System.DateTime = System.DateTime(2024, 1, 15)) {
            Print(text.ToString())
            Print(day.CompareTo(System.DateTime(2024, 1, 15)))
        }
        func Main() {
            Show()
            Show(System.Text.StringBuilder("given"))
        }
        """, "default\n0\ngiven\n0\n");

    [Fact]
    public Task Function_ComesBeforeAConstructorOfItsName_WhenItFits() => AssertRunsAsync("""
        func Box(value: Bool) = "function"
        func Main() {
            Print(Box(true))
            Print(Box(1).Describe())
            let Box = 2
            Print(Box("a").Describe())
        }
        """, "function\nnumber 1\ntext a\n", WithLibrary);

    [Fact]
    public Task RequiredMembers_AreSetByAConstructorMarkedSo() => AssertBodyRunsAsync("""
        Print(RequiringBox("a").Describe())
        """, "a\n");

    [Fact]
    public Task Name_BeforeADot_IsAVariableThenATypeThenANamespace() => AssertRunsAsync("""
        func Main() {
            let System = "a"
            Print(System.ToUpper())
            Print(System.Text.StringBuilder("b").ToString())
            let Math = "abc"
            Print(Math.Max(1, 2))
            Print(Math.ToUpper())
        }
        """, "A\nb\n2\nABC\n");

    [Fact]
    public Task MemberThatIsNotPublic_DoesNotHideOneThatIs() => AssertRunsAsync("""
        func Main() {
            let byType: HidingByType.Label = HidingByType.Label("a")
            let byField: System.HidingByField.Label = System.HidingByField.Label("b")
            Print(byType.Text() + byField.Text())
            let entry: Hidden.Entry = Hidden.Entry()
            Print(entry.Number())
        }
        """, "ab\n8\n", WithLibrary);

    [Theory]
    [InlineData("AbstractBox()", 1, "AbstractBox", "it is an abstract class")]
    [InlineData("System.IO.Stream()", 11, "Stream", "it is an abstract class")]
    [InlineData("IDescribed()", 1, "IDescribed", "it is an interface")]
    [InlineData("Math()", 1, "Math", "it is a static class")]
    [InlineData("DayOfWeek()", 1, "DayOfWeek", "it is an enum")]
    [InlineData("HiddenBox(nope)", 1, "HiddenBox", "it has no public constructor")]
    [InlineData("Int()", 1, "Int", "it has no public constructor")]
    [InlineData("System.Int32(1)", 8, "Int", "it has no public constructor")]
    [InlineData("Unit()", 1, "Unit", "it has no public constructor")]
    [InlineData("RequiringBox()", 1, "RequiringBox", "it has 'required' members")]
    [InlineData("RequiringPoint()", 1, "RequiringPoint", "it has 'required' members")]
    [InlineData("RequiringPoint(1)", 1, "RequiringPoint", "it has 'required' members")]
    [InlineData("RequiringSize()", 1, "RequiringSize", "it has 'required' members")]
    public void TypeThatCannotBeCreated_IsAnErrorNamingTheReason(string statement, int column, string type, string reason)
        => AssertError(statement, $"SILK2075 2:{column}: Cannot create '{type}' because {reason}");

    [Theory]
    [InlineData("Lazy(1)", "SILK2015 2:1: A generic type is not yet supported by the compiler")]
    [InlineData("System.Collections.Generic.List()", "SILK2015 2:28: A generic type is not yet supported by the compiler")]
    [InlineData("Action(Main)", "SILK2015 2:1: A delegate type is not yet supported by the compiler")]
    [InlineData("Window(1)", "SILK2015 2:1: A 'ref struct' type is not yet supported by the compiler")]
    [InlineData("Guid.init()", "SILK2015 2:1: 'Type.init' is not yet supported by the compiler")]
    [InlineData("Box(1.5)", "SILK2055 2:1: No overload of 'Box' accepts these arguments")]
    [InlineData("Box({ \"a\" })", "SILK2005 2:5: A lambda expression is not yet supported by the compiler")]
    [InlineData("System.Text.Rune(1.5)", "SILK2055 2:13: No overload of 'Rune' accepts these arguments")]
    [InlineData("HiddenBox.Create().Nope()", "SILK2065 2:20: The type 'HiddenBox' has no member named 'Nope'")]
    public void ConstructorThatCannotBeCalled_IsAnError(string statement, string expected) => AssertError(statement, expected);

    [Theory]
    [InlineData("System.Nope.F()", 8, "System", "Nope")]
    [InlineData("System.Nope()", 8, "System", "Nope")]
    [InlineData("System.Text.Nope()", 13, "System.Text", "Nope")]
    [InlineData("Print(System.Text.Nope)", 19, "System.Text", "Nope")]
    [InlineData("System.Nope.Other.F(missing)", 8, "System", "Nope")]
    [InlineData("System.Nope = 1", 8, "System", "Nope")]
    public void NameThatANamespaceDoesNotHave_IsOneError(string statement, int column, string @namespace, string name)
        => AssertError(statement, $"SILK2073 2:{column}: The namespace '{@namespace}' has no type named '{name}'");

    [Theory]
    [InlineData("let x = System", 9, "System")]
    [InlineData("let x = System.Text", 9, "System.Text")]
    [InlineData("System.Text()", 1, "System.Text")]
    [InlineData("System()", 1, "System")]
    [InlineData("System = 1", 1, "System")]
    [InlineData("System.Text = 1", 1, "System.Text")]
    public void NamespaceAsAValue_IsAnError(string statement, int column, string name)
        => AssertError(statement, $"SILK2074 2:{column}: '{name}' is a namespace and cannot be used as a value");

    [Theory]
    [InlineData("let x = System.Math", 9, "System.Math")]
    [InlineData("Print(System.Guid)", 7, "System.Guid")]
    [InlineData("Print(Box.Label)", 7, "Box.Label")]
    [InlineData("System.Math = 1", 1, "System.Math")]
    [InlineData("(System.Math).Max(1, 2)", 2, "System.Math")]
    public void FullNameOfATypeAsAValue_IsAnError(string statement, int column, string name)
        => AssertError(statement, $"SILK2064 2:{column}: '{name}' is a type and cannot be used as a value");

    [Theory]
    [InlineData("Text.StringBuilder", "SILK2014 2:11: The type 'Text.StringBuilder' could not be found")]
    [InlineData("System.Nope", "SILK2014 2:11: The type 'System.Nope' could not be found")]
    [InlineData("System.Text", "SILK2014 2:11: The type 'System.Text' could not be found")]
    [InlineData("System.Box.Nope", "SILK2014 2:11: The type 'System.Box.Nope' could not be found")]
    [InlineData("Shape.Hidden", "SILK2066 2:17: 'Hidden' is protected and cannot be used here")]
    [InlineData("System.Lazy<Int>", "SILK2015 2:11: A generic type is not yet supported by the compiler")]
    [InlineData("System.Lazy", "SILK2015 2:11: A generic type is not yet supported by the compiler")]
    [InlineData("System.Action", "SILK2015 2:11: A delegate type is not yet supported by the compiler")]
    [InlineData("System.Window", "SILK2015 2:11: A 'ref struct' type is not yet supported by the compiler")]
    [InlineData("System.IntPtr", "SILK2015 2:11: A native-sized integer type is not yet supported by the compiler")]
    public void TypeThatCannotBeNamed_IsAnError(string type, string expected)
        => AssertDiagnostics(WithLibrary, $"func Main() {{ }}\nfunc F(x: {type}) {{ }}", expected);

    [Fact]
    public void PartialName_IsAnErrorInAnExpression()
        => AssertError("Text.StringBuilder()", "SILK2001 2:1: The name 'Text' does not exist in the current context");
}
