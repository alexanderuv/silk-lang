using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The <c>Nothing</c> type: the type of an expression that never completes.
/// </summary>
public sealed class BinderNothingTests
{
    [Fact]
    public void Nothing_ConvertsImplicitlyToEveryType()
    {
        Assert.Equal("Nothing", TypeSymbol.Nothing.Name);
        foreach (var type in TypeSymbol.BuiltInTypes)
            Assert.True(Conversions.IsImplicit(TypeSymbol.Nothing, type), type.Name);
        Assert.False(Conversions.IsImplicit(TypeSymbol.Int, TypeSymbol.Nothing));
    }

    [Fact]
    public void Return_HasTypeNothing()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(BindMainBody("return")));
        var ret = Assert.IsType<BoundReturnExpression>(statement.Expression);
        Assert.Equal(TypeSymbol.Nothing, ret.Type);
        Assert.Null(ret.Value);
    }

    [Fact]
    public void NothingUsedAsAValue_IsNamedInTheDiagnostic()
    {
        var d = AssertSingleError("""
            func Main() {
                Print(return)
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 11);
        Assert.Equal("An expression of type 'Nothing' does not produce a value", d.Message);
    }

    /// <summary>
    /// Every path of the body ends in something of type <c>Nothing</c> or in a loop that never exits (rule 3.4.2).
    /// </summary>
    [Theory]
    [InlineData("func F(): Nothing { throw FormatException() }")]
    [InlineData("func F(): (Nothing) { while true { } }")]
    [InlineData("func F(c: Bool): Nothing { if c { Fail() }; return Fail() }")]
    [InlineData("func F(c: Bool): Nothing = c ? Fail() : throw FormatException()")]
    [InlineData("func F(): Nothing { try { Fail() } catch { Environment.Exit(1) } }")]
    [InlineData("func F(): Nothing { try { Print(1) } finally { Fail() } }")]
    [InlineData("func F(n: Int): Nothing = F(n + 1)")]
    [InlineData("abstract class A { abstract func F(): Nothing }\nclass B : A() { override func F() = Fail() }")]
    [InlineData("interface I { func F(): Nothing; func G(): Nothing { F() } }\nstruct S : I { override func I.F() = Fail() }")]
    [InlineData("func F(): Nothing { Print(1) }", "SILK2373 1:6: Function 'F' returns 'Nothing', so it must never complete")]
    [InlineData("func F(): Nothing = Print(1)", "SILK2373 1:6: Function 'F' returns 'Nothing', so it must never complete")]
    [InlineData("class A { func F(c: Bool): Nothing { if c { Fail() } } }", "SILK2373 1:16: Function 'A.F' returns 'Nothing', so it must never complete")]
    [InlineData("func F(): Nothing { while true { break } }", "SILK2373 1:6: Function 'F' returns 'Nothing', so it must never complete")]
    [InlineData("func F(c: Bool): Nothing { if c { return }; Fail() }", "SILK2373 1:35: Function 'F' returns 'Nothing', so it must never complete")]
    [InlineData("func F(): Nothing { Failing(1) }", "SILK2002 1:21: The function 'Failing' does not exist")]
    [InlineData("func F(): Nothing { return 5 }", "SILK2009 1:28: Cannot convert type 'Int' to 'Nothing'")]
    [InlineData("func F(): Nothing = 5", "SILK2009 1:21: Cannot convert type 'Int' to 'Nothing'")]
    public void FunctionThatReturnsNothing_NeverCompletes(string declaration, params string[] expected)
        => AssertErrors($"{declaration}\nfunc Fail(): Nothing {{ throw FormatException() }}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("throw FormatException()")]
    [InlineData("n == 0 ? throw FormatException() : throw TimeoutException()")]
    [InlineData("Environment.Exit(n)")]
    [InlineData("G()")]
    public void FunctionWithABodyOfTypeNothing_IsInferredToReturnIt(string body)
    {
        var (program, diagnostics, _) = Analyze($"func F(n: Int) = {body}\nfunc G() = throw FormatException()\nfunc Main() {{ F(1) }}");
        Assert.Empty(diagnostics);
        Assert.Equal(TypeSymbol.Nothing, program.Functions[0].Symbol.ReturnType);
    }

    [Theory]
    [InlineData("func F(x: Nothing) { }", 11)]
    [InlineData("func F() { let x: Nothing }", 19)]
    [InlineData("func F() { var x: (Nothing) = throw FormatException() }", 20)]
    [InlineData("class A(let P: Nothing)", 16)]
    [InlineData("class A { var P: Nothing get() = throw FormatException() }", 18)]
    [InlineData("let P: Nothing = throw FormatException()", 8)]
    [InlineData("func F() { try { } catch e: Nothing { } }", 29)]
    public void NothingAsAnyOtherType_IsReportedOnce(string declaration, int column)
        => AssertErrors($"{declaration}\nfunc Main() {{ }}", $"SILK2374 1:{column}: 'Nothing' can be used only as the return type of a function");

    /// <summary>
    /// <c>Nothing</c> counts only as itself (rule 4.9.1).
    /// </summary>
    [Theory]
    [InlineData("func F(): Nothing", "func F(): Unit { }", "'F' returns 'Unit', but 'A.F' returns 'Nothing'")]
    [InlineData("func F()", "func F(): Nothing { while true { } }", "'F' returns 'Nothing', but 'A.F' returns 'Unit'")]
    [InlineData("func F(): Any", "func F(): Nothing { while true { } }", "'F' returns 'Nothing', but 'A.F' returns 'Any'")]
    public void OverrideOfOrByAFunctionThatReturnsNothing_ReturnsItToo(string member, string implementation, string error)
        => AssertErrors(
            $"interface A {{ {member} }}\nclass B : A {{ override {implementation} }}\nfunc Main() {{ }}",
            $"SILK2126 2:34: {error}; an override returns the same type or a reference type that is a subtype of it\n1:20: 'A.F' is declared here");

    /// <summary>
    /// An inherited member has to fit as an override does.
    /// </summary>
    [Theory]
    [InlineData("func F()", "func F(): Nothing { while true { } }")]
    [InlineData("func F(): Nothing", "func F() { }")]
    public void InheritedMember_ImplementsNothingOnlyIfItReturnsIt(string member, string inherited)
        => Assert.Contains(
            "'B' cannot inherit both 'A.F' and 'I.F' because no return type fits both",
            Assert.Single(Analyze($"interface I {{ {member} }}\nopen class A {{ {inherited} }}\nclass B : A(), I\nfunc Main() {{ }}").Diagnostics).Message);

    /// <summary>
    /// A safe call may call nothing (rule 7.4).
    /// </summary>
    [Fact]
    public void SafeCall_HasTypeUnit()
        => AssertErrors(
            "class L { func Fail(): Nothing { while true { } } }\nfunc F(l: L?) { let x = l?.Fail() }\nfunc G(l: L?): Int { l?.Fail() }\nfunc Main() { }",
            "SILK2016 2:25: An expression of type 'Unit' does not produce a value",
            "SILK2010 3:6: Function 'G' must return a value of type 'Int'");

    /// <summary>
    /// The same holds where nothing is tested, as after <c>if true { l.Fail() }</c>: the code after it counts as reachable, and no path gets
    /// there that did not assign <c>x</c> (rule 6.7.1).
    /// </summary>
    [Theory]
    [InlineData("l?.Fail(); Print(1)", "SILK2010 2:6: Function 'F' must return a value of type 'Int'")]
    [InlineData("let x: Int; l?.Fail(); return x")]
    public void SafeCallOnAValueThatIsNotNull_HasTypeUnit(string statements, params string[] expected)
    {
        foreach (var (type, start) in new[] { ("L", ""), ("L?", "l!!; ") })
        {
            var source = $"class L {{ func Fail(): Nothing {{ while true {{ }} }} }}\nfunc F(l: {type}): Int {{ {start}{statements} }}\nfunc Main() {{ }}";
            Assert.Equal(DiagnosticDescriptors.Binder.UnneededNullOperator, Analyze(source).Diagnostics.First(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning).Descriptor);
            AssertErrorsBesideWarnings(source, expected);
        }
    }

    /// <summary>
    /// A type of the program hides the built-in one.
    /// </summary>
    [Fact]
    public void ClassNamedNothing_IsAnOrdinaryType()
        => AssertErrors("class Nothing { }\nfunc F(n: Nothing): Nothing? = n\nfunc Main() { }");

    [Fact]
    public void ReturnInsideInferredExpressionBody_CannotBeInferred()
    {
        AssertSingleError("""
            func F() = return 1
            func Main() { }
            """, DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred, 1, 12);
    }
}
