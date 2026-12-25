using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The parameter modifiers <c>ref</c> and <c>vararg</c>, which are not yet supported: each
/// is reported once, at the modifier, and causes no other error. A <c>ref</c> parameter
/// already takes an argument marked with <c>&amp;</c>, and no other (rule 4.19.3).
/// </summary>
public sealed class BinderParameterModifierTests
{
    private const string RefMessage = "A 'ref' parameter is not yet supported by the compiler";
    private const string VarargMessage = "A 'vararg' parameter is not yet supported by the compiler";
    private const string Undefined = "The name 'nope' does not exist in the current context";

    /// <summary>
    /// Asserts that <paramref name="source"/> reports exactly <paramref name="expected"/>:
    /// each diagnostic's id, the source text it covers, its 1-based column on the first
    /// line, and its message.
    /// </summary>
    private static void AssertReports(string source, params (string Id, string SpanText, int Column, string Message)[] expected)
    {
        var (_, diagnostics, text) = Analyze(source);

        Assert.All(diagnostics, d => Assert.Equal(1, text.GetLineAndColumn(d.Span.Start).Line));
        Assert.Equal(expected, diagnostics.Select(d =>
            (d.Descriptor.Id, text.GetText(d.Span).ToString(), text.GetLineAndColumn(d.Span.Start).Column, d.Message)));
    }

    /// <summary>
    /// Asserts that <paramref name="source"/> reports only unsupported modifiers, with
    /// these messages.
    /// </summary>
    private static void AssertReportsOnlyModifiers(string source, params string[] expectedMessages)
    {
        var (_, diagnostics, _) = Analyze(source);

        Assert.Equal(expectedMessages, diagnostics.Select(d => d.Message));
    }

    // ---- The report ----

    [Fact]
    public void RefParameter_IsReportedAtTheModifier()
        => AssertReports("func F(a: ref Int) { }\nfunc Main() { }", ("SILK2015", "ref", 11, RefMessage));

    [Fact]
    public void VarargParameter_IsReportedAtTheModifier()
        => AssertReports("func F(vararg a: Int) { }\nfunc Main() { }", ("SILK2015", "vararg", 8, VarargMessage));

    [Fact]
    public void ParameterWithBothModifiers_ReportsEach()
        => AssertReports("func F(vararg a: ref Int) { }\nfunc Main() { }",
            ("SILK2015", "vararg", 8, VarargMessage),
            ("SILK2015", "ref", 18, RefMessage));

    // ---- The function around it ----

    [Theory]
    [InlineData("func F(vararg a: Int): Int = a + 1", "1", VarargMessage)]
    [InlineData("func F(a: ref Int): Int = a + 1", "&n", RefMessage)]
    public void Parameter_IsDeclaredWithItsWrittenType(string function, string argument, string message)
    {
        var (program, diagnostics, _) = Analyze($"{function}\nfunc Main() {{ var n = 1; Print(F({argument})) }}");

        Assert.Equal([message], diagnostics.Select(d => d.Message));
        var symbol = Assert.Single(program.Functions, f => f.Symbol.Name == "F").Symbol;
        Assert.Same(TypeSymbol.Int, Assert.Single(symbol.Parameters).Type);
    }

    [Theory]
    [InlineData("func F(vararg a: Int): String { return a }", VarargMessage)]
    [InlineData("func F(a: ref Int): String { return a }", RefMessage)]
    public void TypeErrorInTheBody_IsStillReported(string function, string message)
    {
        AssertReportsOnlyModifiers($"{function}\nfunc Main() {{ }}", message, "Cannot convert type 'Int' to 'String'");
    }

    // The function may assign its 'ref' parameter (rule 6.9.2), unlike any other.
    [Theory]
    [InlineData("a = 1")]
    [InlineData("a = 3000000000")]
    [InlineData("a += 1")]
    [InlineData("a++")]
    [InlineData("Print(--a)")]
    public void AssignmentOfARefParameter_ReportsNothingMore(string statement)
        => AssertReportsOnlyModifiers($"func F(a: ref Long) {{ {statement} }}\nstruct S {{ func G(a: ref Long) {{ {statement} }} }}\nfunc Main() {{ }}", RefMessage, RefMessage);

    // ---- Calls ----

    [Theory]
    [InlineData("func Sum(vararg n: Int): Int = n", "Sum()")]
    [InlineData("func Sum(vararg n: Int): Int = n", "Sum(1)")]
    [InlineData("func Sum(vararg n: Int): Int = n", "Sum(1, 2, 3)")]
    [InlineData("func Sum(vararg n: Int): Int = n", "Sum(n: 1)")]
    [InlineData("func Sum(vararg n: Int): Int = n", "Sum(n: 1, 2, 3)")]
    [InlineData("func Sum(vararg n: Int): Int = n", "Sum(1, 2, n: 3)")]
    [InlineData("func Sum(vararg n: Int): Int = n", "Sum(Sum(1, 2), Sum(), 3)")]
    [InlineData("func Sum(vararg n: Int): Int = n", "Sum(true ? 1 : 2, 3)")]
    [InlineData("func Sum(first: String, vararg n: Int): Int = n", "Sum(\"a\")")]
    [InlineData("func Sum(first: String, vararg n: Int): Int = n", "Sum(\"a\", 1, 2)")]
    [InlineData("func Sum(vararg n: Int, last: String): Int = n", "Sum(1, 2, last: \"a\")")]
    [InlineData("func Sum(vararg n: Int, last: String): Int = n", "Sum(last: \"a\")")]
    public void CallToAVarargFunction_ReportsNothingMore(string function, string call)
    {
        AssertReportsOnlyModifiers($$"""
            {{function}}
            func Main() {
                Print({{call}})
                let result: Int = {{call}}
            }
            """, VarargMessage);
    }

    [Fact]
    public void ArgumentOfTheWrongTypeForAVarargParameter_IsStillReported()
    {
        AssertReportsOnlyModifiers("""
            func Sum(vararg n: Int): Int = n
            func Main() { Print(Sum(1, "a", 3)) }
            """, VarargMessage, "Argument for parameter 'n' of 'Sum': cannot convert type 'String' to 'Int'");
    }

    [Theory]
    [InlineData("Sum(1, u, 3, first: 4, second: 5)")]
    [InlineData("Sum(u, 3, second: 5, first: 4)")]
    [InlineData("Sum(3, u, second: 5, first: 4)")]
    public void UnassignedArgumentForAVarargParameter_IsStillReported(string call)
    {
        AssertReportsOnlyModifiers($$"""
            func Sum(vararg n: Int, first: Int, second: Int): Int = n
            func Main() {
                let u: Int
                Print({{call}})
            }
            """, VarargMessage, "Variable 'u' must be assigned before it is used");
    }

    // ---- Overloads ----

    [Theory]
    [InlineData("Sum(1, 2, 3)")]
    [InlineData("Sum(\"a\")")]
    public void VarargOverload_FitsAnyNumberOfArguments(string call)
    {
        AssertReportsOnlyModifiers($$"""
            func Sum(vararg n: Int) { }
            func Sum(text: String) { }
            func Main() { {{call}} }
            """, VarargMessage);
    }

    [Theory]
    [InlineData("func F(vararg a: Int) { }", VarargMessage)]
    [InlineData("func F(a: ref Int) { }", RefMessage)]
    public void OverloadsDifferingOnlyInAModifier_AreNeitherDuplicatesNorAmbiguous(string overload, string message)
    {
        AssertReportsOnlyModifiers($$"""
            func F(a: Int) { }
            {{overload}}
            func Main() { F(1) }
            """, message);
    }

    [Theory]
    // An argument without '&' fits only parameters that are not 'ref', at any level.
    [InlineData("func F(x: Long): Long = x\nfunc F(x: ref Int): String = \"\"", "let r: Long = F(1)")]
    [InlineData("func F(x: ref Int): String = \"\"\nfunc F(x: Int): Int = x", "let r: Int = F(1)")]
    public void ByValueOverload_IsPreferredToARefOne(string functions, string statement)
    {
        AssertReportsOnlyModifiers($$"""
            {{functions}}
            func Main() { {{statement}} }
            """, RefMessage);
    }

    [Fact]
    public void BuiltInFunction_IsPreferredToARefOverloadOfItsName()
    {
        var (program, diagnostics, _) = Analyze("""
            func Print(value: ref String): Int = 1
            func Main() { Print("a") }
            """);

        Assert.Equal([RefMessage], diagnostics.Select(d => d.Message));
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Statements));
        Assert.Same(BuiltInFunctions.Print, Assert.IsType<BoundCallExpression>(statement.Expression).Function);
    }

    [Theory]
    [InlineData("func F(x: ref Int): Int = x\nfunc F(x: Int): String = \"\"")]
    [InlineData("func F(x: String): String = x\nfunc F(x: ref Int): Int = x")]
    [InlineData("func F(x: ref Long): String = \"\"\nfunc F(x: ref Int): Int = x")]
    public void MarkedArgument_ChoosesTheRefOverloadOfItsType(string functions)
    {
        var (_, diagnostics, _) = Analyze($$"""
            {{functions}}
            func Main() {
                var n = 1
                let r: Int = F(&n)
            }
            """);

        Assert.All(diagnostics, d => Assert.Equal(RefMessage, d.Message));
    }

    [Theory]
    [InlineData("func F(a: ref Int) { }", "F(1)", RefMessage, "Parameter 'a' of 'F' is passed by reference; write '&' before the argument")]
    [InlineData("func F(a: ref Int) { F(&a) }", "F(&n)", RefMessage)]
    [InlineData("func F(a: ref Int) { }\nfunc F(a: String) { }", "F(1)", RefMessage, "No overload of 'F' accepts these arguments")]
    [InlineData("func F(a: Int) { }", "F(&n)", "Parameter 'a' of 'F' is not passed by reference; remove '&'")]
    [InlineData("func F(vararg a: Int) { }", "F(1, &n)", VarargMessage, "Parameter 'a' of 'F' is not passed by reference; remove '&'")]
    [InlineData("func F(a: Nope) { }", "F(&n)", "The type 'Nope' could not be found", "Parameter 'a' of 'F' is not passed by reference; remove '&'")]
    [InlineData("func F(a: Nope) { }", "F(&nope)", "The type 'Nope' could not be found", Undefined)]
    public void Marker_IsNeededForARefParameterOnly(string functions, string call, params string[] expected)
        => AssertReportsOnlyModifiers($"{functions}\nfunc Main() {{ var n = 1; {call} }}", expected);

    /// <summary>
    /// The chosen overload is not the one that the call is in, whose return type is inferred and must not depend on itself.
    /// </summary>
    [Theory]
    [InlineData("a: ref Int", "a: Int", "&nope", "nope")]
    [InlineData("a: ref Int, b: Long", "a: Int, b: Int", "&nope, 1", "nope, 1")]
    [InlineData("a: Int, b: ref Int", "b: Int, a: Int", "b: &nope, a: 1", "b: nope, a: 1")]
    public void MarkerOfAnErroneousArgument_ChoosesTheOverload(string byReference, string byValue, string marked, string unmarked)
    {
        AssertReportsOnlyModifiers($$"""
            func F({{byReference}}): String = "s"
            func F({{byValue}}) = F({{marked}})
            func Main() { }
            """, RefMessage, Undefined);
        AssertReportsOnlyModifiers($$"""
            func F({{byReference}}) = F({{unmarked}})
            func F({{byValue}}): Int = 1
            func Main() { }
            """, RefMessage, Undefined);
    }

    [Fact]
    public void MarkerOfAnErroneousArgument_ChoosesAnInheritedOverload()
    {
        AssertReportsOnlyModifiers("""
            open class Base { func F(a: Int): Int = 1 }
            class Derived : Base() { func F(a: ref Int) = F(nope) }
            func Main() { }
            """, RefMessage, Undefined);
    }

    [Theory]
    [InlineData("func F(a: ref Int, b: Int) { }\nfunc F(a: Int, b: ref Int) { }", "F(nope, nope)", RefMessage, RefMessage, Undefined, Undefined)]
    [InlineData("func F(a: ref Int, b: String, c: Int) { }\nfunc F(a: Int, b: Int, c: Long) { }\nfunc F(a: Int, b: Long, c: Int) { }",
        "F(&nope, 1, 1)", RefMessage, Undefined)]
    public void ErroneousArgumentsWhoseMarkersFitNoOverload_AreTheOnlyErrors(string functions, string call, params string[] expected)
        => AssertReportsOnlyModifiers($"{functions}\nfunc Main() {{ {call} }}", expected);

    [Fact]
    public void VarargParameterWithoutArguments_IsNotFilledFromADefault()
    {
        AssertReportsOnlyModifiers("""
            func F(vararg n: Int): Int = 1
            func F(vararg n: Int, d: Int = 1): String = "s"
            func Main() { let r: Int = F() }
            """, VarargMessage, VarargMessage);
    }

    [Theory]
    [InlineData("c: ref Int", "&n", RefMessage)]
    [InlineData("vararg c: Int", "1", VarargMessage)]
    public void AmbiguityTheModifiersDoNotAffect_IsStillReported(string parameter, string argument, string message)
    {
        AssertReportsOnlyModifiers($$"""
            func F(a: Int, b: Long, {{parameter}}) { }
            func F(a: Long, b: Int, {{parameter}}) { }
            func Main() { var n = 1; F(1, 1, {{argument}}) }
            """, message, message, "The call to 'F' is ambiguous between 2 overloads");
    }

    [Theory]
    [InlineData("vararg a: Int", "vararg Int", VarargMessage)]
    [InlineData("a: ref Int", "ref Int", RefMessage)]
    [InlineData("vararg a: ref Int", "vararg ref Int", null)]
    public void OverloadsWithTheSameModifierAndTypes_AreDuplicatesNamedWithIt(string parameter, string type, string? message)
    {
        var (_, diagnostics, _) = Analyze($"func F({parameter}) {{ }}\nfunc F({parameter}) {{ }}\nfunc Main() {{ }}");

        var modifiers = diagnostics.Where(d => d.Descriptor == DiagnosticDescriptors.Binder.UnsupportedConstruct).Select(d => d.Message);
        Assert.Equal(message is null ? [VarargMessage, RefMessage, VarargMessage, RefMessage] : [message, message], modifiers);
        var duplicate = Assert.Single(diagnostics, d => d.Descriptor != DiagnosticDescriptors.Binder.UnsupportedConstruct);
        Assert.Same(DiagnosticDescriptors.Binder.DuplicateOverload, duplicate.Descriptor);
        Assert.Contains($"F({type})", duplicate.Message);
        Assert.Equal($"Previous declaration of 'F({parameter})'", Assert.Single(duplicate.Notes).Message);
    }
}
