using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// A hard keyword where a name is due is reported and taken for the name, unless something else is more likely.
/// </summary>
public sealed class ParserKeywordNameTests
{
    /// <summary>
    /// Parses <paramref name="source"/>, asserts that it reports each of <paramref name="keywords"/> as a name, in their
    /// order, and nothing else, and that every token has exactly one owner.
    /// </summary>
    private static CompilationUnit Parse(string source, params string[] keywords)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();

        Assert.Equal(
            keywords.Select(static keyword => $"{keyword}: '{keyword}' is a keyword; write '`{keyword}`' to use it as a name"),
            parser.Diagnostics.OrderBy(static diagnostic => diagnostic.Span.Start).Select(diagnostic => $"{text.GetText(diagnostic.Span)}: {diagnostic.Message}"));
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return unit;
    }

    [Theory]
    [MemberData(nameof(ParserExpressionTests.HardKeywords), MemberType = typeof(ParserExpressionTests))]
    public void AnyKeyword_IsTheNameOfWhatItIsWrittenIn(string keyword)
    {
        Assert.Equal(keyword, Assert.IsType<PropertyDeclaration>(Assert.Single(Parse($"let {keyword} = 1", keyword).Declarations)).Name.Value);
        Assert.Equal(keyword, Assert.IsType<PropertyDeclaration>(Assert.Single(Parse($"var {keyword}: Int = 1", keyword).Declarations)).Name.Value);
        Assert.Equal(keyword, Assert.IsType<FunctionDeclaration>(Assert.Single(Parse($"func {keyword}(a: Int) {{ }}", keyword).Declarations)).Name.Value);

        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(Parse($"func F({keyword}: Int) {{ let {keyword} = 1 }}", keyword, keyword).Declarations));
        Assert.Equal(keyword, Assert.Single(function.Parameters).Name.Value);
        var local = Assert.Single(Assert.IsType<BlockFunctionBody>(function.Body).Block.Statements);
        Assert.Equal(keyword, Assert.IsType<LocalDeclarationStatement>(local).Name.Value);
    }

    [Theory]
    [InlineData("class out { }", "out")]
    [InlineData("class out\nfunc F() { }", "out")]
    [InlineData("class struct(let X: Int) { func F() { } }", "struct")]
    [InlineData("struct enum { class ref }", "enum", "ref")]
    [InlineData("interface in<T> { }", "in")]
    [InlineData("object private : A { }", "private")]
    [InlineData("enum open { in, ref = 2, out }", "open", "in", "ref", "out")]
    [InlineData("class C { let init: Int = 1; var get: Int = 2; func set(a: Int) { } }", "init", "get", "set")]
    [InlineData("class C : I { let I.in: Int = 1; func I.out() { } }", "in", "out")]
    [InlineData("class C { var A: Int set(in) { } }", "in")]
    [InlineData("class C { init(out: Int) { }; subscript(in: Int): Int { get() = 1 } }", "out", "in")]
    [InlineData("class C(open: Int, let public: Int, let: Int, private var var: Int)", "open", "public", "let", "var")]
    [InlineData("func F(\nclass: Int,\nvar: Int\n) { }", "class", "var")]
    [InlineData("func F<class, in is>() where class: A { }", "class", "is", "class")]
    [InlineData("func init() { }", "init")]
    [InlineData("import A as in", "in")]
    [InlineData("import A as in; import B.is.C", "in", "is")]
    [InlineData("namespace in.out\nfunc F() { }", "in", "out")]
    [InlineData("func F() { for in in a { } }", "in")]
    [InlineData("func F() { for as: Int in a { }; for (is, out) in a { } }", "as", "is", "out")]
    [InlineData("func A(break: Int, continue: Int, return: Int) { }\nfunc F() { while a { when a { 1 -> break; 2 -> continue; else -> return }; a ?? break } }", "break", "continue", "return")]
    [InlineData("func F() { out@ while a { break@out; continue@out } }", "out")]
    [InlineData("func F() { `out`@ while a { break@out; continue@out } }", "out", "out")]
    [InlineData("func F() { try { } catch in: E { } }", "in")]
    [InlineData("func F() { let f = { in -> in }; let g = { a, out -> a }; let h = { is: Int -> is }; let i = { get, set -> get } }", "in", "out", "is", "get", "set")]
    [InlineData("func F() { G(in: 1, out: &a, object: 2); G(object: a) }", "in", "out", "object", "object")]
    [InlineData("func F() { G(object: a, 2); G(object: a, b: 2); G(object: a + 1); G(object: a.B(2), b: 2) }", "object", "object", "object", "object")]
    [InlineData("interface I { let A: Int\nfunc get() }", "get")]
    [InlineData("class C : I { var A: Int\nfunc get(): Int = A\nfunc I.get() { }; func I.init() { }; func I.subscript() { } }", "get", "get", "init", "subscript")]
    [InlineData("class C { var A: Int\ninit() { func get() { } } }", "get")]
    [InlineData("import A as in\nfunc F(a: in) { }", "in")]
    [InlineData("import A as `in`\nfunc F(a: in) { }", "in")]
    [InlineData("class A { class out { } }\nfunc F(a: A.out) { }", "out")]
    [InlineData("interface in { }\nclass A : in { func in.F() { } }", "in")]
    public void KeywordAsAName_IsItsOnlyError(string source, params string[] keywords) => Parse(source, keywords);

    [Theory]
    [InlineData("out", "out", "out.A", "out?.A", "out(1)", "out[1]", "out + 1", "-out", "out is Int", "a ? out : out", "\"${out}\"", "a == out", "out!!")]
    [InlineData("object", "object", "object.A", "object(1)", "object + 1", "a ? object : 1", "a ? object : a", "object\n", "object != 1", "object!!", "object[0]", "object?.A")]
    [InlineData("if", "if", "if.A", "if(1)", "if(1) + 1", "if + 1", "if > 1", "if * 1", "if ? 1 : 2", "if\n", "if != 1", "if!!", "if[0]")]
    [InlineData("func", "func", "func.A", "func(1)", "func + 1", "func\n")]
    [InlineData("in", "when { in > 1 -> 3; in -> 4; else -> 5 }")]
    [InlineData("is", "when { is -> 4; else -> 5 }")]
    public void UseOfAReportedKeyword_IsPartOfTheSameError(string keyword, params string[] uses)
    {
        foreach (var use in uses)
        {
            Parse($"func F() {{\nlet {keyword} = 1\nlet a = {use}\nG({use})\n}}", keyword);
            Parse($"func F({keyword}: Int): Int = {use}", keyword);
        }
    }

    [Theory]
    [InlineData("out = 1")]
    [InlineData("out += 1")]
    [InlineData("out.A = 1")]
    [InlineData("out()")]
    [InlineData("if out { }")]
    [InlineData("while out > 1 { }")]
    [InlineData("while out { }")]
    [InlineData("when out { 1 -> a }")]
    [InlineData("out++")]
    [InlineData("let a = 1\nout.A(a)")]
    [InlineData("let a = 1\nout(a)")]
    [InlineData("var a = 1\nout = a")]
    public void StatementWithAReportedKeyword_IsPartOfTheSameError(string statement)
    {
        foreach (var keyword in new[] { "out", "open", "class", "object", "set", "get", "if" })
            Parse($"func F() {{\nvar {keyword} = 1\n{statement.Replace("out", keyword, StringComparison.Ordinal)}\n}}", keyword);
    }

    [Fact]
    public void UseOfANameInBackticksWithoutThem_IsReportedEachTime()
    {
        Parse("func F(`in`: Int): Int = in + in", "in", "in");
        Parse("class `out` { }\nclass A : out { let A: out? = out() }", "out", "out", "out");
        Parse("func F() { Print(out) }\nlet `out` = 1", "out");
        Parse("func F(`open`: Int) { open(1); while open { } }", "open", "open");
        Parse("func F(`set`: Int) { var a: Int\nset.Clear() }", "set");
        Parse("func F(`get`: Int) { var a: Int\nget = 1 }", "get");
    }

    [Theory]
    [InlineData("let `object` = 1\nfunc F() { let a = object : A { }; G(object: A { }); G(object: A, B { }) }")]
    [InlineData("let `if` = 1\nfunc F(): Int = if\n(a) { 1 } else { 2 }")]
    [InlineData("let `if` = 1\nfunc F() { if .A == b { }; if (a) { }; if -a > b { }; if - a > b { }; if !a { } }")]
    [InlineData("let `throw` = 1\nfunc F() { throw (a); throw\nb }")]
    [InlineData("let `var` = 1\nlet `func` = 1\nfunc F() { var\na = 1\nfunc\nG() { } }")]
    [InlineData("let `private` = 1\nfunc F() { private\nlet a = 1 }")]
    [InlineData("let `in` = 1\nfunc F() { when a { in 1...2 -> b; is Int -> c; else -> d } }")]
    public void KeywordThatIsAlsoANameInBackticks_KeepsItsMeaning(string source) => Parse(source);

    /// <summary>
    /// What a keyword can start, also where that is not parsed yet, does not depend on the names in the rest of the file.
    /// </summary>
    [Theory]
    [InlineData("let", "let (x, y) = P(1, 2)", "Expected property name")]
    [InlineData("var", "var (x, y) = P(1, 2)", "Expected property name")]
    [InlineData("private", "private let (x, y) = P(1, 2)", "Expected property name")]
    [InlineData("for", "for (x, y) in a { }")]
    [InlineData("while", "while (a) { }; while (a) || b { }; do { } while (a)")]
    [InlineData("while", "while [1] == a { }", "Unexpected '['")]
    [InlineData("if", "if (a) { }; if(a) || b { }; let c = if (a) { 1 } else { 2 }")]
    [InlineData("if", "if [1] == a { }", "Unexpected '['")]
    [InlineData("when", "when (a) { 1 -> b }; when(a) { 1 -> b }")]
    [InlineData("when", "when [1] { a -> b }", "Unexpected '['")]
    [InlineData("throw", "throw (a); a ?? throw(b)")]
    [InlineData("throw", "throw [1]", "Unexpected '['")]
    [InlineData("return", "return (a); a ?? return(b)")]
    [InlineData("return", "return [1]", "Unexpected '['")]
    [InlineData("stackalloc", "let a = stackalloc[3] Int", "Expected type, got '['")]
    [InlineData("stackalloc", "let a = stackalloc (Int)[3]", "Expected type, got '('")]
    [InlineData("in", "let c = a in (b); when a { in (b) -> 1; !in (b) -> 2 }")]
    [InlineData("is", "let c = a is (Int); when a { is (Int) -> Int -> 1 }")]
    [InlineData("as", "let c = a as (Int)")]
    [InlineData("get", "let c: Int\nget() = 1")]
    [InlineData("get", "let c: Int\nget")]
    [InlineData("get", "let c: Int\nget; G()")]
    [InlineData("set", "var c: Int\nset(v) { }")]
    [InlineData("set", "var c: Int\nset\nG()")]
    [InlineData("get", "let c: Int\nget { 1 }", "A local variable with accessors is not yet supported by the compiler")]
    [InlineData("init", "class C { init(a: Int) { } }")]
    [InlineData("self", "G(self); self[0]; self(1); class C { init(a: Int) : self(a) { } }")]
    [InlineData("super", "super.A(); super[0]; class C { init(a: Int) : super(a) { } }")]
    [InlineData("true", "G(true)")]
    [InlineData("false", "G(false)")]
    [InlineData("null", "G(null)")]
    [InlineData("subscript", "class C { subscript(a: Int): Int { get() = 1 } }")]
    public void KeywordThatIsAlsoANameInBackticks_LeavesTheErrorAsItIs(string keyword, string statements, params string[] messages)
    {
        var source = $"func F() {{\n{statements}\n}}\n";
        var errors = ErrorsIn(source + "func G(name: Int) { }");

        Assert.Equal(messages, errors.Select(static error => error.Message));
        Assert.Equal(errors, ErrorsIn($"{source}func G(`{keyword}`: Int) {{ }}"));

        static (TextSpan Span, string Message)[] ErrorsIn(string source)
        {
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
            parser.Parse();
            return [.. parser.Diagnostics.Select(static diagnostic => (diagnostic.Span, diagnostic.Message))];
        }
    }

    [Theory]
    [InlineData("else")]
    [InlineData("catch")]
    [InlineData("finally")]
    public void ReportedKeywordAfterReturn_IsItsValue(string keyword)
    {
        foreach (var value in new[] { keyword, $"{keyword} + 1", $"{keyword}.A", $"{keyword}(1)" })
            Parse($"func F({keyword}: Int): Int {{ return {value} }}", keyword);
    }

    [Theory]
    [InlineData("let = 3", "Expected property name")]
    [InlineData("let out", "Expected property name")]
    [InlineData("let out\nlet a = 1", "Expected property name")]
    [InlineData("let out =", "Expected property name")]
    [InlineData("let out =\nlet a = 1", "Expected property name")]
    [InlineData("let init = init(a: Int) { }", "Expected property name")]
    [InlineData("let private (P, Q) = 5", "Expected property name")]
    [InlineData("func (", "Expected function name")]
    [InlineData("func\nclass A { }", "Expected function name")]
    [InlineData("func if (a) { }", "Expected function name")]
    [InlineData("func private (a: A) F() { }", "Expected function name")]
    [InlineData("class C { func operator<(a: C): Bool = true }", "Expected function name")]
    [InlineData("class C { func operator<=(a: C): Bool = true }", "Expected function name")]
    [InlineData("class C { func subscript(a: Int): Int = a }", "Expected function name")]
    [InlineData("class C { func C.init(a: Int) { } }", "Expected identifier after '.'")]
    [InlineData("class C { func init(a: Int) { } }", "Expected function name")]
    [InlineData("class C { var A: Int\nfunc get() = 1 }", "Expected function name")]
    [InlineData("class C { var A: Int = 1\nfunc set(v) { } }", "Expected function name")]
    [InlineData("func F(ref a: Int) { }", "Expected parameter name")]
    [InlineData("func F(out Int) { }", "Expected parameter name")]
    [InlineData("func F(out) { }", "Expected parameter name")]
    [InlineData("import A as\nfunc F() { }", "Expected alias name")]
    [InlineData("import A.\nfunc F() { }", "Expected identifier after '.'")]
    [InlineData("func F() { for in a { } }", "Expected variable name")]
    [InlineData("func F() { Print(out) }", "Unexpected 'out'")]
    [InlineData("func F(a: out) { }", "Expected type, got 'out'")]
    [InlineData("func F(): Int = a.\nout", "Expected member name")]
    [InlineData("func F() { G(object: I<Int> { func G() { } }) }", "Expected '{' after 'object' header")]
    [InlineData("func F() { G(object: A, B<Int> { }) }", "Expected '{' after 'object' header")]
    [InlineData("func F() { G(object: Base(3) { func G() { } }) }", "Expected '{' after 'object' header")]
    public void SomethingElseThanAName_KeepsItsMessage(string source, string message)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        Assert.Equal(message, Assert.Single(parser.Diagnostics).Message);
    }

    /// <summary>
    /// In a function with a parameter of the name, a keyword that is a value means the parameter, and after it itself.
    /// </summary>
    [Theory]
    [InlineData("self")]
    [InlineData("super")]
    [InlineData("true")]
    [InlineData("null")]
    public void KeywordOfAValue_IsTheNameUpToTheEndOfItsFunction(string keyword)
    {
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(
            Parse($"class C {{ func F({keyword}: Int): Any = {keyword}\nfunc G(): Any = {keyword} }}", keyword).Declarations));

        Assert.IsType<IdentifierExpression>(ValueOf(type.Members[0]));
        Assert.IsNotType<IdentifierExpression>(ValueOf(type.Members[1]));

        static Expression ValueOf(SyntaxNode function)
            => Assert.IsType<ExpressionFunctionBody>(Assert.IsType<FunctionDeclaration>(function).Body).Expression;
    }

    /// <summary>
    /// After a keyword that is an accessor's, a property may have it, so its accessors are unknown.
    /// </summary>
    [Fact]
    public void FunctionNamedGetAfterAProperty_LeavesItsAccessorsUnknown()
    {
        var type = Assert.IsType<ClassDeclaration>(Assert.Single(Parse("class C { let A: Int = 1\nfunc get(): Int = A }", "get").Declarations));

        Assert.True(Assert.IsType<PropertyDeclaration>(type.Members[0]).HasUnknownAccessors);
        Assert.Equal("get", Assert.IsType<FunctionDeclaration>(type.Members[1]).Name.Value);
    }
}
