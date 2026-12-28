using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A name in backticks is the same name as the one without them.
/// </summary>
public sealed class BinderEscapedIdentifierTests
{
    [Theory]
    [InlineData("count", "`count`")]
    [InlineData("`count`", "count")]
    public void Name_IsTheSameVariableWithOrWithoutBackticks(string declared, string used)
    {
        var statements = BindMainBody($"""
            let {declared} = 1
            let copy = {used}
            """);

        var declaration = Assert.IsType<BoundVariableDeclaration>(statements[0]);
        var copy = Assert.IsType<BoundVariableDeclaration>(statements[1]);
        Assert.Equal("count", declaration.Variable.Name);
        Assert.Same(declaration.Variable, Assert.IsType<BoundVariableExpression>(copy.Initializer).Variable);
    }

    [Fact]
    public void DeclaringANameWithAndWithoutBackticks_IsADuplicate()
    {
        var diagnostic = AssertSingleError("""
            func Main() {
                let count = 1
                let `count` = 2
            }
            """, DiagnosticDescriptors.Binder.DuplicateSymbol, line: 3, column: 9);

        Assert.Equal("A symbol named 'count' is already defined in this scope", diagnostic.Message);
    }

    [Fact]
    public void NamedArgument_InBackticks_BindsToItsParameter()
    {
        var program = AssertNoDiagnostics("""
            func Describe(`object`: Int, scale: Int): Int = `object` * scale

            func Main() {
                Describe(scale: 2, `object`: 1)
            }
            """);

        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Statements));
        var call = Assert.IsType<BoundCallExpression>(statement.Expression);
        Assert.Equal([1, 0], call.ParameterForArgument);
    }

    [Theory]
    [InlineData("Print(`class`)", "The name 'class' does not exist in the current context")]
    [InlineData("`class`()", "The function 'class' does not exist")]
    [InlineData("let x: `class` = 1", "The type 'class' could not be found")]
    [InlineData("Print(`object`: 1)", "'Print' has no parameter named 'object'")]
    [InlineData("while true { break@`for` }", "There is no enclosing loop labeled 'for'")]
    public void UndefinedName_IsQuotedWithoutItsBackticks(string statement, string message)
    {
        var (_, diagnostics, _) = Analyze($"func Main() {{\n{statement}\n}}");

        Assert.Equal(message, Assert.Single(diagnostics).Message);
    }

    /// <summary>
    /// A message that shows code to write has the backticks that the code needs, and names the same things without them.
    /// </summary>
    [Theory]
    [InlineData(
        "interface A { func `class`(): Int }; open class B { protected func `class`(): Int = 2 }\nclass C : B(), A",
        "SILK2340 2:16: 'B.class' cannot implement 'A.class' because it is protected; implement it explicitly, as 'override func A.`class`'\n1:68: 'B.class' is declared here")]
    [InlineData(
        "interface `in` { let F: Int }; open class B { protected let F: Int = 2 }\nclass C : B(), `in`",
        "SILK2340 2:16: 'B.F' cannot implement 'in.F' because it is protected; implement it explicitly, as 'override let `in`.F'\n1:61: 'B.F' is declared here")]
    [InlineData(
        "interface `in` { func F() }; open class B { protected func F() { } }; abstract class L : B(), `in`\nclass C : L()",
        "SILK2340 2:7: 'B.F' cannot implement 'in.F' because it is protected; list '`in`' and implement it explicitly, as 'override func `in`.F'\n1:60: 'B.F' is declared here")]
    [InlineData(
        "class Outer { interface `in` { let `class`: Int } }\nclass C : Outer.`in` { func get_class(): Int = 2 }",
        "SILK2330 2:29: The method 'C.get_class' cannot implement the getter of 'Outer.in.class'; implement the property explicitly, as 'override let Outer.`in`.`class`'\n1:36: 'Outer.in.class' is declared here")]
    [InlineData(
        "interface `in` { func F() }; class C : `in` { override func `in`.F() { } }; func G(c: C) {\nc.F() }",
        "SILK2315 2:3: 'C' implements 'in.F' only for 'in'; use it on '(c as `in`)'\n1:66: 'C.in.F' is declared here")]
    [InlineData(
        "interface `in` { func F(); func G() { F() } }; struct S : `in` { var n = 0; override mutating func F() { n = 1 } }; func H() { var s = S()\ns.G() }",
        "SILK2285 2:3: Calling the default 'in.G' would change a copy of 'S', because its 'F' is 'mutating'; convert it to '`in`' first and use that value, as in 'let i: `in` = s'\n1:100: 'S.F' is declared here")]
    [InlineData(
        "class `in` { let `init`: Int = 1 }; func F(value: Any) {\nlet n = value as `in`.`init` }",
        "SILK2279 2:23: 'in' has no nested type 'init'; use '(... as `in`).`init`' to read the member")]
    [InlineData(
        "class `in` { let `init`: Int = 1 }; func F(value: Any) {\nlet n = value is `in`.`init` }",
        "SILK2279 2:23: 'in' has no nested type 'init'; test for 'in' and use '(... as `in`).`init`' to read the member")]
    [InlineData(
        "open class `object`\nclass C : `object`",
        "SILK2190 2:11: Base class 'object' must be called with parentheses: '`object`(...)'")]
    [InlineData(
        "open class `object`\nclass C : `object`() { init() : super() { } }",
        "SILK2240 2:11: 'C' calls its base constructor with ': super(...)'; list '`object`' without parentheses")]
    [InlineData(
        "open class A(let `class`: Int)\nclass C(let `class`: Int) : A(1)",
        "SILK2200 2:13: Property 'class' would hide 'A.class'; write '`class`: Int' without 'let' for a plain constructor parameter\n1:18: 'A.class' is declared here")]
    [InlineData(
        "interface `in`; struct S : `in`; open class A { open func F(): `in` = S() }\nclass C : A() { override func F() = S() }",
        "SILK2197 2:31: 'F' returns the inferred type 'S', but 'A.F' returns 'in'; add the return type ': `in`'\n1:59: 'A.F' is declared here")]
    public void CodeInAMessage_HasTheBackticksOfItsKeywords(string source, string error)
        => AssertErrors($"{source}\nfunc Main() {{ }}", error);

    /// <summary>
    /// The code that <see cref="CodeInAMessage_HasTheBackticksOfItsKeywords"/> asks for is correct.
    /// </summary>
    [Theory]
    [InlineData("interface A { func `class`(): Int }; open class B { protected func `class`(): Int = 2 }; class C : B(), A { override func A.`class`(): Int = 3 }")]
    [InlineData("interface `in` { let F: Int }; open class B { protected let F: Int = 2 }; class C : B(), `in` { override let `in`.F: Int = 1 }")]
    [InlineData("interface `in` { func F() }; open class B { protected func F() { } }; abstract class L : B(), `in`; class C : L(), `in` { override func `in`.F() { } }")]
    [InlineData("class Outer { interface `in` { let `class`: Int } }; class C : Outer.`in` { func get_class(): Int = 2; override let Outer.`in`.`class`: Int = 3 }")]
    [InlineData("interface `in` { func F() }; class C : `in` { override func `in`.F() { } }; func G(c: C) { (c as `in`).F() }")]
    [InlineData("interface `in` { func F(); func G() { F() } }; struct S : `in` { var n = 0; override mutating func F() { n = 1 } }; func H() { var s = S(); (s as `in`).G() }")]
    [InlineData("class `in` { let `init`: Int = 1 }; func F(value: Any) { let n = (value as `in`).`init` }")]
    [InlineData("open class `object`; class C : `object`()")]
    [InlineData("open class `object`; class C : `object` { init() : super() { } }")]
    [InlineData("open class A(let `class`: Int); class C(`class`: Int) : A(1)")]
    [InlineData("interface `in`; struct S : `in`; open class A { open func F(): `in` = S() }; class C : A() { override func F(): `in` = S() }")]
    public void CodeThatAMessageAsksFor_HasNoErrors(string source)
        => AssertNoDiagnostics($"{source}\nfunc Main() {{ }}");

    [Fact]
    public void UsesOfAMalformedName_FindItsDeclaration()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                let `class = 1
                let `my var` = 2
                let `` = 3
                Print(`class` + `my var` + ``)
            }
            """);
    }
}
