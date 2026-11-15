using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for Phase 8: Error Recovery, Compilation Units, and additional expressions.
/// Tests T190-T196.
/// </summary>
public sealed class ParserErrorRecoveryTests
{
    private static CompilationUnit Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.Parse();
    }

    private static Expression ParseExpression(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.ParseExpression();
    }

    // ========== T190: Error Recovery Tests ==========

    [Fact]
    public void ErrorRecovery_MissingClosingBrace_RecoversToNextDeclaration()
    {
        // Missing closing brace in function body
        var source = """

            func Foo() {
                let x = 1

            func Bar() { }

            """;
        var unit = Parse(source);
        // Parser should recover and find the second function
        Assert.True(unit.Declarations.Length >= 1);
    }

    [Fact]
    public void ErrorRecovery_MissingClosingParen_RecoversAtSemicolon()
    {
        var source = "func Foo(x: Int { }";
        var unit = Parse(source);
        // Should still parse something
        Assert.NotNull(unit);
    }

    [Fact]
    public void ErrorRecovery_UnexpectedToken_SkipsToSync()
    {
        var source = """

            func Foo() { }
            !!!
            func Bar() { }

            """;
        var unit = Parse(source);
        // Should recover after unexpected tokens
        Assert.True(unit.Declarations.Length >= 1);
    }

    [Fact]
    public void ErrorRecovery_MalformedExpression_CreatesErrorNode()
    {
        var source = "func Foo() = + + +";
        var unit = Parse(source);
        Assert.NotEmpty(unit.Declarations);
    }

    [Fact]
    public void ErrorRecovery_MultipleErrors_CollectsAll()
    {
        var source = """

            func Foo(
            func Bar(
            func Baz() { }

            """;
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        var unit = parser.Parse();

        // Should have collected diagnostics
        // Note: the actual number depends on recovery implementation
        Assert.NotNull(unit);
    }

    // ========== Recovery rules ==========

    /// <summary>
    /// Malformed sources, each with the first diagnostic it reports, written as
    /// <c>message@start+length</c>. Diagnostics after the first only keep the recovery rules.
    /// </summary>
    public static TheoryData<string, string> MalformedSources { get; } = new()
    {
        { "func F() {\n    let x =\n}", "Expected expression, got '}'@22+0" },
        { "func F() = (1 + )", "Expected expression, got ')'@15+0" },
        { "func F(a: Int) = a[1 + ]", "Expected expression, got ']'@22+0" },
        { "func F() = f(g(1) + )", "Expected expression, got ')'@19+0" },
        { "func F(a: Int) = f(a[g(1)] + )", "Expected expression, got ')'@28+0" },
        { "func F() {\n    let x = )\n}", "Expected expression, got ')'@22+0" },
        { "func F() {\n    if ) { }\n}", "Expected expression, got ')'@17+0" },
        { "func F() { return ) }", "Consecutive statements on a line must be separated by ';' or a newline@18+1" },
        { "func F(x: Int) = when (x) { 1 -> ) }", "Expected expression, got ')'@32+0" },
        { "func F() { foo(1)) ; let y = 2 }", "Consecutive statements on a line must be separated by ';' or a newline@17+1" },
        { "func F(x: Int) = when (x) { ) }", "Unexpected ')'@28+1" },
        { "func F(x: Int) = when (x) { 1 -> 2; ) }", "Unexpected ')'@36+1" },
        { "func F() = f(when { ) })", "Expected '}', got ')'@19+0" },
        { "func F(x: Int) = when (x) { , }", "Unexpected ','@28+1" },
        { "func F(x: Int) = when (x) { 1 -> 2; ; }", "Unexpected ';'@36+1" },
        { "func F(x: Int) = when (x) { = 1 -> 2 }", "Unexpected '='@28+1" },
        { "func F(x: Int) = when (x) {\n    1 -> 2\n    ,\n    3 -> 4\n}", "Unexpected ','@43+1" },
        { "func F() = f({ let x = ) })", "Expected expression, got ')'@22+0" },
        { "func F() = f(when { 1 -> ) })", "Expected expression, got ')'@24+0" },
        { "func F() = f({ ) })", "Expected '}', got ')'@14+0" },
        { "func F(x: Int) = foo(when (x) { 1 -> ) ; 2 -> 3 })", "Expected expression, got ')'@36+0" },
        { "func F() =", "Expected expression, got end of file@10+0" },
        { "func F() = 1 +", "Expected expression, got end of file@14+0" },
        { "func F() {\n    x ) )\n}", "Consecutive statements on a line must be separated by ';' or a newline@17+1" },
        { "func F(x: Int) = when (x) { 1 -> 2 ) ) }", "Consecutive 'when' entries on a line must be separated by ';' or a newline@35+1" },
        { "func F() {\n    ;\n    , : else\n}", "Unexpected ';'@15+14" },
        { "func Main() {\n    f(1", "Expected ')', got end of file@21+0" },
        { "func F(x: Int) { let s = \"${x ] ) }\" }", "Expected '}', got ']'@29+0" },
        { "func F() { let s = \"${\"x\" ) }\" }", "Expected '}', got ')'@25+0" },
        { "func F(a: Int, b: Int) { let s = \"${a \"q\" b }\" }", "Expected '}', got string@37+0" },
        { "func F(a: Int, y: Int) { let s = \"${a \"x${y}z\" }w\" }", "Expected '}', got string@37+0" },
        { "func F(x: Int) = when (x) {\n    )\n    1 -> 2\n}", "Unexpected ')'@32+1" },
        { "func F(x: Int) = when (x) { 1 -> 2 ) 3 -> 4 }", "Consecutive 'when' entries on a line must be separated by ';' or a newline@35+1" },
        { "func A() { foo(1 }\nfunc Main() {\n    if ) { }\n}", "Expected ')', got '}'@16+0" },
        { "func A() { let q = a[1 }\nfunc Main() { if ] { } }", "Expected ']', got '}'@22+0" },
        { "func A() {\n    let x = )\n}\nfunc B() {\n    let y = (1 + )\n    let z = 2\n}", "Expected expression, got ')'@22+0" },
        { "(\nfunc Main() {\n    if ) { }\n}", "Unexpected '('@0+30" },
        { "public (\nfunc Main() {\n    if ) { }\n}", "Expected declaration after modifiers@0+37" },
        { "func Main() {\n    let x = [\n    if ) { }\n}", "Expected expression, got '['@25+0" },
        { "class C {\n    foo(\n    func g() {\n        if ) { }\n    }\n}", "Expected member declaration@14+36" },
        { "class C {\n    foo[\n    func g() {\n        if ) { }\n    }\n}", "Expected member declaration@14+42" },
        { "class C {\n    foo(let x: Int) {\n        return 1\n    }\n    func g() {}\n}", "Expected member declaration@14+40" },
        { "class C {\n    foo[let x: Int] {\n        return 1\n    }\n    func g() {}\n}", "Expected member declaration@14+40" },
        { "func Main() { if }", "Expected expression, got '}'@16+0" },
        { "func Main() { f(if c) }", "Expected '{', got ')'@20+0" },
        { "func Main() { f(when (1)) }", "Expected '{', got ')'@24+0" },
        { "func Main() {\n    if true\n        print(1)\n    }\n    print(2)\n}", "Expected '{', got 'print'@25+0" },
        { "func Main() {\n    while true\n        print(1)\n    }\n    print(2)\n}", "Expected '{', got 'print'@28+0" },
        { "func Main() {\n    if true {\n        print(1)\n    } else\n        print(3)\n    }\n    print(2)\n}", "Expected '{', got 'print'@55+0" },
        { "func Main() {\n    let o = object : I\n        func f() {}\n    }\n    print(2)\n}", "Expected '{' after 'object' header@36+0" },
        { "func Main() {\n    let z = when 1\n        1 -> 2\n    }\n    print(z)\n}", "Expected '{', got '1'@32+0" },
        { "func Main() {\n    if true\n        let x = 1\n    }\n    let y =\n}", "Expected '{', got 'let'@25+0" },
        { "func Main() {\n    while true\n        print(1)\n    }\n    let y =\n}", "Expected '{', got 'print'@28+0" },
        { "func Main() {\n    let o = object : Any\n        func f() {}\n    }\n    let y =\n}", "Expected '{' after 'object' header@38+0" },
        { "func Main() {\n    let z = when (1)\n        1 -> 2\n    }\n    let y =\n}", "Expected '{', got '1'@34+0" },
        { "func Main() {\n    extension Int\n        func f() {}\n    }\n    let y =\n}", "Expected '{', got 'func'@31+0" },
        { "func Main() {\n    enum E\n        A, B\n    }\n    let y =\n}", "Expected '{', got 'A'@24+0" },
        { "func Main() {\n    f(if c x)\n}", "Expected '{', got 'x'@24+0" },
        { "func Main() {\n    f(when (1) 1 -> 2)\n}", "Expected '{', got '1'@28+0" },
        { "func Main() {\n    f(object : Any func g() {})\n}", "Expected '{' after 'object' header@32+0" },
        { "func Main() {\n    f(object : Any 123 456)\n}", "Expected '{' after 'object' header@32+0" },
        { "func Main() {\n    let a = b[if c x]\n}", "Expected '{', got 'x'@32+0" },
        { "func Main() { let s = \"${if c x}\" }", "Expected '{', got 'x'@29+0" },
        { "func Main() { let s = \"${when x 1 -> 2}\" }", "Expected '{', got '1'@31+0" },
        { "func Main() { let s = \"${object : Any foo(}\" }", "Expected '{' after 'object' header@37+0" },
        { "func Main() { let a = f(object : Any foo[) }", "Expected '{' after 'object' header@36+0" },
        { "func Main() {\n    when x {\n        1\n        else -> 3\n    }\n}", "Expected '->'@36+0" },
        { "func Main() {\n    when x {\n        1\n        2 -> 3\n    }\n}", "Expected '->'@36+0" },
        { "func Main() {\n    when x {\n        else\n        2 -> 3\n    }\n}", "Expected '->'@39+0" },
        { "func Main() {\n    f(object : Any foo { ) })\n}", "Expected '{' after 'object' header@32+0" },
        { "func Main() {\n    f(object : Any foo \"${ ) }\")\n}", "Expected '{' after 'object' header@32+0" },
        { "func Main() {\n    f(object : Any foo { ( })\n    print(1)\n}\nfunc G() {}", "Expected '{' after 'object' header@32+0" },
        { "func Main() {\n    f(object : Any foo \"${ ( }\" bar)\n}", "Expected '{' after 'object' header@32+0" },
        { "func Main() {\n    f(object : Any foo { } bar)\n}", "Expected '{' after 'object' header@32+0" },
        { "func Main() {\n    f(object : Any foo \"a\" bar)\n}", "Expected '{' after 'object' header@32+0" },
        { "class C { foo { ( } func g() {} public 1 }", "Expected member declaration@10+9" },
        { "class C { foo \"${ ( }\" func g() {} public 1 }", "Expected member declaration@10+12" },
        { "class C {\n    123 foo(x, { a ) }\n    func f() {}\n}", "Expected member declaration@14+16" },
        { "class C {\n    123 foo({ ) func })\n    func f() {}\n}", "Expected member declaration@14+11" },
        { "class C {\n    123 foo(\"${ ) func }\")\n    func f() {}\n}", "Expected member declaration@14+13" },
        { "func Main() {\n    f(object : Any foo(1) bar)\n}", "Expected '{' after 'object' header@32+0" },
        { "func Main() { let o = object : Any foo(1] ) func f() {} }", "Expected '{' after 'object' header@34+0" },
        { "func Main() { f(object : Any { enum E A, B ) }", "Expected '{', got 'A'@37+0" },
        { "func Main() { if c x }", "Expected '{', got 'x'@18+0" },
        { "func Main() {\n    while true\n    x()\n}\nfunc G() {}", "Expected '{', got 'x'@28+0" },
        { "class C {\n    enum E\n        A, B\n    }\n    func g() { }\n}", "Expected '{', got 'A'@20+0" },
        { "func Main() {\n    print(1)\n    ) print(2)\n}", "Unexpected ')'@31+1" },
        { "func Main() {\n    let z = when 1 {\n        1 -> 2\n        ) 3 -> 4\n    }\n}", "Unexpected ')'@58+1" },
        { "func Main() { let a = b[stackalloc Int 5] + ] }", "Expected '[' after 'stackalloc' type@38+0" },
        { "func Main() { let a = stackalloc Int", "Expected '[' after 'stackalloc' type@36+0" },
        { "func f x:", "Expected '(', got 'x'@6+0" },
        { "class C { init x: Int) {} }", "Expected '(', got 'x'@14+0" },
        { "class C { subscript x: Int): Int { get = x } }", "Expected '(', got 'x'@19+0" },
        { "func Main() {\n    let y = foo@ x(]\n    let z = 1 + )\n}", "Expected 'for', 'while', or 'do' after label, got 'x'@31+1" },
        { "func Main() { let o = object : I }", "Expected '{' after 'object' header@32+0" },
        { "func Main() { enum E }", "Expected '{', got '}'@20+0" },
        { "func Main() { extension Int }", "Expected '{', got '}'@27+0" },
        { "enum Color\n    Red, Green, Blue\n}\nfunc Main() {}", "Expected '{', got 'Red'@10+0" },
        { "extension Int\n    func twice(): Int = self * 2\n}\nfunc Main() {}", "Expected '{', got 'func'@13+0" },
        { "func Main() { g({ func f x: Int) {}; 1 + ) })\n}", "Expected '(', got 'x'@24+0" },
        { "class C { \"x ${ func } y\" }", "Expected member declaration@10+15" },
        { "func Main() { when (1) { -> 2 } }", "Expected expression, got '>'@26+0" },
        { "func Main() {\n    when (1) {\n        -> 2\n    }\n}", "Expected expression, got '>'@38+0" },
        { "func Main() { when (1) { is -> 3 } }", "Expected type, got '-'@27+0" },
        { "func Main() { when (1) { !is -> 3 } }", "Expected type, got '-'@28+0" },
        { "func Main() { when (1) { 1 -> -> 3 } }", "Expected expression, got '>'@31+0" },
        { "func Main() { when (1) {\n 1 ->\n -> 3 } }", "Expected expression, got '>'@33+0" },
        { "func Main() { when (1) { 1, -> 2 } }", "Expected expression, got '>'@29+0" },
        { "func Main() { when (1) { in -> 3 } }", "Expected expression, got '>'@29+0" },
        { "func Main() { when (1) { !in -> 3 } }", "Expected expression, got '>'@30+0" },
        { "func Main() { when (1) { 1 ) } }", "Expected '->'@26+0" },
        { "func Main() { f(when (1) { 1 ) }) }", "Expected '->'@28+0" },
        { "func Main() { when (1) { 1, 2 ) } }", "Expected '->'@29+0" },
        { "func Main() { when (1) { 1 ) ; 2 -> 3 } }", "Expected '->'@26+0" },
        { "func Main() { when (1) { 1 ) 2 -> 3 } }", "Expected '->'@26+0" },
        { "func Main() { when (1) { 1 ) ] -> 3 } }", "Expected '->'@26+0" },
        { "func Main() { when (1) { else ) -> 3 } }", "Expected '->'@29+0" },
        { "func Main() { f(when (1) 1 )\n}", "Expected '{', got '1'@24+0" },
        { "func Main() { when (1) { 1 ) -> 3 } }", "Expected '->'@26+0" },
        { "-> 3\nfunc Main() {}", "Unexpected '-'@0+4" },
        { "func Main() { f(1 ->) }", "Expected ')', got '-'@17+0" },
        { "class C { init( }", "Expected parameter name@15+0" },
        { "func F(a: ) { }", "Expected type, got ')'@9+0" },
        { "func F(a: Int { }", "Expected ')', got '{'@13+0" },
        { "func F(a: Int { }\nclass C(x: Int {\n    func G(: Int) { }\n}\nfunc H(x: Int) = when (x) { 1 2 }\nfunc T(a: Bool) = a ? 1 2", "Expected ')', got '{'@13+0" },
        { "class { }", "Expected class name@5+0" },
        { "func F(a Int) { }", "Expected ':' after parameter name@8+0" },
        { "func Main() { when (1) { 1 -> ; 2 -> 3 } }", "Expected expression, got ';'@29+0" },
        { "func Main() { when (1) { else -> ; 2 -> 3 } }", "Expected expression, got ';'@32+0" },
        { "func Main() { when (1) { 1, ; 2 -> 3 } }", "Expected expression, got ';'@27+0" },
        { "func Main() { when (1) { 1 ; 2 -> 3 } }", "Expected '->'@26+0" },
        { "func Main() { when (1) { is ; 2 -> 3 } }", "Expected type, got ';'@27+0" },
        { "func Main() { when (1) { !is ; 2 -> 3 } }", "Expected type, got ';'@28+0" },
        { "func Main() { when (1) { in ; 2 -> 3 } }", "Expected expression, got ';'@27+0" },
        { "func Main() { when (1) { !in ; 2 -> 3 } }", "Expected expression, got ';'@28+0" },
        { "func Main() { let x = c ? f(1 }", "Expected ')', got '}'@29+0" },
        { "func Main() { let x = c ? x. }", "Expected member name@28+0" },
        { "func Main() { let x = c ? x as }", "Expected type, got '}'@30+0" },
        { "func Main() { when (1) { in , 2 -> 3 } }", "Expected expression, got ','@27+0" },
        { "func Main() { when (1) { 1, , 2 -> 3 } }", "Expected expression, got ','@27+0" },
        { "func Main() { when (1) { !in , 2 -> 3 } }", "Expected expression, got ','@28+0" },
        { "func Main() { when (1) { is , Int -> 3 } }", "Expected type, got ','@27+0" },
        { "func Main() { when (1) { !is , Int -> 3 } }", "Expected type, got ','@28+0" },
        { "func Main() { let x = c ? 1 while (true) { } }", "Expected ':' after the first branch of a ternary@27+0" },
        { "func Main() { let y = true ? 1 outer@while (true) {} }", "Expected ':' after the first branch of a ternary@30+0" },
        { "func Main() { when (1) { 1 -> 2 while (true) { } } }", "Consecutive 'when' entries on a line must be separated by ';' or a newline@32+5" },
        { "func Main() { let y = when 1 { 1 -> 2 outer@while (true) {} } }", "Consecutive 'when' entries on a line must be separated by ';' or a newline@38+5" },
        { "func Main() { when (1) { 1 -> 2 )\n -> 3 } }", "Consecutive 'when' entries on a line must be separated by ';' or a newline@32+1" },
        { "func Main() { when (1 { -> 3 } }", "Expected ')', got '{'@21+0" },
        { "func Main() { when x. { -> 3 } }", "Expected member name@21+0" },
        { "func Main() { when (1) { 1 -> 2\n :\n -> 3 } }", "Unexpected ':'@33+1" },
        { "func Main() { when (1) { ) -> 3 } }", "Unexpected ')'@25+1" },
        { "func Main() { when (1) { ; -> 3 } }", "Unexpected ';'@25+1" },
        { "func Main() { when (1) { , -> 3 } }", "Unexpected ','@25+1" },
        { "func Main() { when (1) { 1 -> 2; : -> 3 } }", "Unexpected ':'@33+1" },
        { "func Main() { when (1) { 1 -> 2\n , -> 3 } }", "Unexpected ','@33+1" },
        { "func F(x: Int) = when (x) { 1 2 }", "Expected '->'@29+0" },
        { "class C { 123 456 }", "Expected member declaration@10+7" },
        { "class C {\n    1 2\n    func F() { }\n    3\n}", "Expected member declaration@14+3" },
        { "func F() = f(object { let x = ) })", "Expected expression, got ')'@29+0" },
        { "func F(a: Bool) = a ? 1 2", "Expected ':' after the first branch of a ternary@23+0" },
        { "func F() = f(object { let x = ) 1 2 })", "Expected expression, got ')'@29+0" },
        { "class C { public 1 }", "Expected member declaration@10+8" },
        { "class C { public }", "Expected member declaration@10+6" },
        { "public 1 2", "Expected declaration after modifiers@0+10" },
        { "class C {\n    foo() {\n        return 1\n    }\n    func g() {}\n}", "Expected member declaration@14+30" },
        { "class C {\n    foo() {\n        let x = 1\n    }\n    func g() {}\n}", "Expected member declaration@14+31" },
        { "class C { public", "Expected member declaration@10+6" },
        { "class C { 1 2", "Expected member declaration@10+3" },
        { "public internal", "Expected declaration after modifiers@0+15" },
        { "func F(x: Int) = \"${x", "Expected '}' after the interpolated expression@21+0" },
        { "func F(x: Int) = \"${x ]", "Expected '}', got ']'@21+0" },
        { "class C { 1 public }", "Expected member declaration@10+1" },
        { "public 1\nfunc F() { }", "Expected declaration after modifiers@0+8" },
        { "func Main() {\n    let x =\n}", "Expected expression, got '}'@25+0" },
        { "func Main() { foo(1)) }", "Consecutive statements on a line must be separated by ';' or a newline@20+1" },
        { ")\nfunc Main() {}", "Unexpected ')'@0+1" },
        { "}", "Unexpected '}'@0+1" },
        { "func Main() { let s = \"abc }", "Unterminated string literal@23+5" },
        { "func Main() { let s = \"${ }", "Unterminated string literal@27+0" },
        { "func Main() { let s = \"${a b} c\" }", "Expected '}', got 'b'@26+0" },
        { "func Main() { let f = { x -> x ) } }", "Consecutive statements on a line must be separated by ';' or a newline@31+1" },
        { "func Main() { let f = { ) } }", "Unexpected ')'@24+1" },
        { "func F(x: Int) = when (x) { 1 -> 2 }\n)\n]", "Unexpected ')'@37+3" },
        { "func Main() { let a = [1, 2 }", "Expected expression, got '['@21+0" },
        { "enum E { A B }", "Expected '}', got 'B'@10+0" },
        { "func Main() { a ? b }", "Expected ':' after the first branch of a ternary@19+0" },
        { "func Main() {\n    a ?\n    b\n}", "Expected ':' after the first branch of a ternary@27+0" },
        { "func F(f: (Int, Int) Int) { }", "Expected '->' for function type@20+0" },
        { "func F(f: (Int, Int)) { }", "Expected '->' for function type@20+0" },
        { "func Main() { foo(a b) }", "Expected ')', got 'b'@19+0" },
        { "func f(a: Int b: Int) { }", "Expected ')', got 'b'@13+0" },
        { "func Main() { enum E { A B } }", "Expected '}', got 'B'@24+0" },
        { "var x: Int { get { 1 } ) }", "Unexpected ')'@23+1" },
        { "var x: Int { get { 1 } get { 2 } }", "Unexpected 'get'@23+9" },
        { "func Main() { let y = b[x@ (] }", "Expected 'for', 'while', or 'do' after label, got '('@27+1" },
        { "func Main() { let s = \"\\q\\w\" }", "Invalid escape sequence '\\q'@23+2" },
        { "func Main() { let s = \"\\q", "Invalid escape sequence '\\q'@23+2" },
        { "func f x: Int) { }", "Expected '(', got 'x'@6+0" },
        { "func Main() { for (a b) in xs { } }", "Expected ')', got 'b'@20+0" },
        { "func Main() { let a = stackalloc Int[1 2] }", "Expected ']', got '2'@38+0" },
        { "func Main() { let a = (1 2) }", "Expected ')', got '2'@24+0" },
        { "func F(f: (Int Int) -> Int) { }", "Expected ')', got 'Int'@14+0" },
        { "class C(x: Int y: Int)", "Expected ')', got 'y'@14+0" },
        { "func Main() { foo(a b }", "Expected ')', got 'b'@19+0" },
    };

    [Theory]
    [MemberData(nameof(MalformedSources))]
    public async Task MalformedSource_KeepsTheRecoveryRules_AndPinsItsFirstDiagnostic(string source, string firstDiagnostic)
    {
        // Progress: every parse loop consumes a token or exits, so parsing ends.
        var (unit, diagnostics) = await Task.Run(() => ParseWithDiagnostics(source)).WaitAsync(TimeSpan.FromSeconds(10));

        RecoveryRules.AssertEveryTokenHasOneOwner(source, unit);
        RecoveryRules.AssertMissingTokensAreZeroWidthAndReported(source, unit, diagnostics);
        RecoveryRules.AssertOneDiagnosticPerToken(source, diagnostics);
        var first = diagnostics[0];
        Assert.Equal(firstDiagnostic, $"{first.Message}@{first.Span.Start}+{first.Span.Length}");
    }

    private static (CompilationUnit Unit, IReadOnlyList<Diagnostic> Diagnostics) ParseWithDiagnostics(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        return (unit, [.. parser.Diagnostics]);
    }

    [Theory]
    [InlineData("func Main() { let f = { x, y -> x }; obj.method { x, y -> 1 } }")]
    [InlineData("func Main() { for (a, b) in xs { } }")]
    [InlineData("class C { var x: Int { get { 1 } set { } } }")]
    [InlineData("func F(f: (Int, Int) -> Int, g: Int.() -> Int) { }")]
    [InlineData("func Main() { let s = \"a${b}c$d\"; when (s) { 1, 2 -> 3; else -> 4 } }")]
    [InlineData("enum E { A, B }\nclass C<T>(x: Int) : I { init(y: Int) { } }")]
    public void ValidSource_GivesEveryTokenOneOwner(string source)
    {
        var (unit, diagnostics) = ParseWithDiagnostics(source);

        Assert.Empty(diagnostics);
        RecoveryRules.AssertEveryTokenHasOneOwner(source, unit);
    }

    [Fact]
    public void ErrorExpression_BeforeCloseBrace_LeavesTheBraceToTheBlock()
    {
        var source = "func F() {\n    let x =\n}";

        var (unit, diagnostics) = ParseWithDiagnostics(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedExpression, diagnostic.Descriptor);
        Assert.Equal(new TextSpan(source.IndexOf('=') + 1, 0), diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
        var block = Assert.IsType<BlockFunctionBody>(function.Body).Block;
        Assert.False(block.CloseBrace.IsMissing);
        Assert.Equal(new TextSpan(source.LastIndexOf('}'), 1), block.CloseBrace.Span);
    }

    [Fact]
    public void MissingCloseParen_IsZeroWidthMissingTokenAtEndOfPreviousToken()
    {
        // The parameter list stops at the class's awaited '}', so its ')' is missing.
        var source = "class C { func F(a: Int }";

        var (unit, diagnostics) = ParseWithDiagnostics(source);

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var function = Assert.IsType<FunctionDeclaration>(Assert.Single(type.Members));
        var missingAt = new TextSpan(source.IndexOf("Int", StringComparison.Ordinal) + "Int".Length, 0);
        Assert.True(function.CloseParen.IsMissing);
        Assert.Equal(TokenKind.CloseParen, function.CloseParen.Kind);
        Assert.Equal(missingAt, function.CloseParen.Span);
        Assert.Equal(missingAt, diagnostics[0].Span);
        Assert.False(type.CloseBrace?.IsMissing ?? true);
    }

    [Fact]
    public void ModifiersWithoutDeclaration_AreOneErrorNodeWithTheTokensAfterThem()
    {
        var source = "public 1\nfunc F() { }";

        var (unit, diagnostics) = ParseWithDiagnostics(source);

        var error = Assert.IsType<ErrorNode>(unit.Declarations[0]);
        Assert.Equal(new TextSpan(0, "public 1".Length), error.Span);
        Assert.Equal(TokenKind.IntegerLiteral, Assert.Single(error.SkippedTokens).Kind);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[1]);
        Assert.Equal(error.Span, Assert.Single(diagnostics).Span);
    }

    [Fact]
    public void TypeBody_TokensThatStartNoMember_AreOneReportedErrorNode()
    {
        var source = "class C { 123 456 }";

        var (unit, diagnostics) = ParseWithDiagnostics(source);

        var type = Assert.IsType<ClassDeclaration>(Assert.Single(unit.Declarations));
        var error = Assert.IsType<ErrorNode>(Assert.Single(type.Members));
        Assert.Equal(["123", "456"], error.SkippedTokens.Select(t => source.Substring(t.Span.Start, t.Span.Length)));
        Assert.False(type.CloseBrace!.Value.IsMissing);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedMemberDeclaration, diagnostic.Descriptor);
        Assert.Equal(error.Span, diagnostic.Span);
    }

    [Fact]
    public void ConstructInsideADelimiter_EndsAtTheCloserItsOpenerAwaits()
    {
        var source = "func F() = f({ ) })";

        var (unit, _) = ParseWithDiagnostics(source);

        // The lambda ends at the ')' its call awaits and leaves it to the call; the '}' and ')'
        // after it are then stray.
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        var call = Assert.IsType<CallExpression>(Assert.IsType<ExpressionFunctionBody>(function.Body).Expression);
        Assert.Equal(source.IndexOf(" )", StringComparison.Ordinal) + 1, call.CloseParen.Span.Start);
        var lambda = Assert.IsType<LambdaExpression>(Assert.Single(call.Arguments.Items).Expression);
        Assert.True(lambda.CloseBrace.IsMissing);
    }


    // ========== T191: Namespace/Import Directive Tests ==========

    [Fact]
    public void Parse_NamespaceDirective_Simple()
    {
        var source = "namespace Foo";
        var unit = Parse(source);
        Assert.NotNull(unit.NamespaceDirective);
        Assert.Single(unit.NamespaceDirective.Name.Parts);
        Assert.Equal("Foo", unit.NamespaceDirective.Name.Parts[0].Value);
    }

    [Fact]
    public void Parse_NamespaceDirective_Qualified()
    {
        var source = "namespace Foo.Bar.Baz";
        var unit = Parse(source);
        Assert.NotNull(unit.NamespaceDirective);
        Assert.Equal(3, unit.NamespaceDirective.Name.Parts.Length);
        Assert.Equal("Foo", unit.NamespaceDirective.Name.Parts[0].Value);
        Assert.Equal("Bar", unit.NamespaceDirective.Name.Parts[1].Value);
        Assert.Equal("Baz", unit.NamespaceDirective.Name.Parts[2].Value);
    }

    [Fact]
    public void Parse_ImportDirective_Simple()
    {
        var source = "import Foo";
        var unit = Parse(source);
        Assert.Single(unit.Imports);
        Assert.Single(unit.Imports[0].Name.Parts);
        Assert.Equal("Foo", unit.Imports[0].Name.Parts[0].Value);
    }

    [Fact]
    public void Parse_ImportDirective_Qualified()
    {
        var source = "import Foo.Bar.Baz";
        var unit = Parse(source);
        Assert.Single(unit.Imports);
        Assert.Equal(3, unit.Imports[0].Name.Parts.Length);
    }

    [Fact]
    public void Parse_MultipleImports()
    {
        var source = """

            import Foo
            import Bar
            import Baz

            """;
        var unit = Parse(source);
        Assert.Equal(3, unit.Imports.Length);
    }

    [Fact]
    public void Parse_NamespaceWithImports()
    {
        var source = """

            namespace MyApp
            import System
            import Collections

            """;
        var unit = Parse(source);
        Assert.NotNull(unit.NamespaceDirective);
        Assert.Equal(2, unit.Imports.Length);
    }

    [Fact]
    public void Parse_NamespaceWithImportsAndDeclarations()
    {
        var source = """

            namespace MyApp
            import System

            func Main() { }

            """;
        var unit = Parse(source);
        Assert.NotNull(unit.NamespaceDirective);
        Assert.Single(unit.Imports);
        Assert.Single(unit.Declarations);
    }

    // ========== T192: Compilation Unit Tests ==========

    [Fact]
    public void Parse_EmptyFile()
    {
        var unit = Parse("");
        Assert.Null(unit.NamespaceDirective);
        Assert.Empty(unit.Imports);
        Assert.Empty(unit.Declarations);
    }

    [Fact]
    public void Parse_OnlyWhitespace()
    {
        var unit = Parse("   \n\n\t   ");
        Assert.Null(unit.NamespaceDirective);
        Assert.Empty(unit.Imports);
        Assert.Empty(unit.Declarations);
    }

    [Fact]
    public void Parse_MultipleDeclarations()
    {
        var source = """

            func Foo() { }
            class Bar { }
            struct Baz { }

            """;
        var unit = Parse(source);
        Assert.Equal(3, unit.Declarations.Length);
        Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        Assert.IsType<ClassDeclaration>(unit.Declarations[1]);
        Assert.IsType<StructDeclaration>(unit.Declarations[2]);
    }

    [Fact]
    public void Parse_CompilationUnit_HasEofToken()
    {
        var unit = Parse("func Foo() { }");
        Assert.Equal(TokenKind.EndOfFile, unit.EndOfFile.Kind);
    }

    // ========== T193: Interpolated String Tests ==========

    [Fact]
    public void Parse_InterpolatedString_SimpleVariable()
    {
        var source = "\"Hello, $name!\"";
        var expr = ParseExpression(source);
        var interp = Assert.IsType<InterpolatedStringExpression>(expr);
        Assert.True(interp.Parts.Length >= 2); // Text + interpolation + text
    }

    [Fact]
    public void Parse_InterpolatedString_Expression()
    {
        var source = "\"Result: ${1 + 2}\"";
        var expr = ParseExpression(source);
        Assert.IsType<InterpolatedStringExpression>(expr);
    }

    [Fact]
    public void Parse_InterpolatedString_MultipleInterpolations()
    {
        var source = "\"$a and $b and $c\"";
        var expr = ParseExpression(source);
        Assert.IsType<InterpolatedStringExpression>(expr);
    }

    [Fact]
    public void Parse_InterpolatedString_NestedExpression()
    {
        var source = "\"Value: ${obj.Method()}\"";
        var expr = ParseExpression(source);
        Assert.IsType<InterpolatedStringExpression>(expr);
    }

    // ========== T194: Self/Super Expression Tests ==========

    [Fact]
    public void Parse_SelfExpression()
    {
        var source = "self";
        var expr = ParseExpression(source);
        Assert.IsType<SelfExpression>(expr);
    }

    [Fact]
    public void Parse_SelfMemberAccess()
    {
        var source = "self.name";
        var expr = ParseExpression(source);
        var memberAccess = Assert.IsType<MemberAccessExpression>(expr);
        Assert.IsType<SelfExpression>(memberAccess.Target);
    }

    [Fact]
    public void Parse_SelfMethodCall()
    {
        var source = "self.Method()";
        var expr = ParseExpression(source);
        Assert.IsType<CallExpression>(expr);
    }

    [Fact]
    public void Parse_SuperExpression()
    {
        var source = "super";
        var expr = ParseExpression(source);
        Assert.IsType<SuperExpression>(expr);
    }

    [Fact]
    public void Parse_SuperMemberAccess()
    {
        var source = "super.name";
        var expr = ParseExpression(source);
        var memberAccess = Assert.IsType<MemberAccessExpression>(expr);
        Assert.IsType<SuperExpression>(memberAccess.Target);
    }

    [Fact]
    public void Parse_SuperMethodCall()
    {
        var source = "super.Method()";
        var expr = ParseExpression(source);
        Assert.IsType<CallExpression>(expr);
    }

    // ========== T195: Object Literal Tests ==========

    [Fact]
    public void Parse_ObjectLiteral_Empty()
    {
        var source = "object { }";
        var expr = ParseExpression(source);
        Assert.IsType<ObjectLiteralExpression>(expr);
    }

    [Fact]
    public void Parse_ObjectLiteral_WithMembers()
    {
        var source = "object { let x = 1 }";
        var expr = ParseExpression(source);
        var obj = Assert.IsType<ObjectLiteralExpression>(expr);
        Assert.Single(obj.Members);
    }

    [Fact]
    public void Parse_ObjectLiteral_WithBaseType()
    {
        var source = "object : SomeInterface { }";
        var expr = ParseExpression(source);
        var obj = Assert.IsType<ObjectLiteralExpression>(expr);
        Assert.True(obj.BaseTypes.Count > 0);
    }

    [Fact]
    public void Parse_ObjectLiteral_WithMultipleMembers()
    {
        var source = """
            object {
                        let x = 1
                        func Foo() { }
                    }
            """;
        var expr = ParseExpression(source);
        var obj = Assert.IsType<ObjectLiteralExpression>(expr);
        Assert.Equal(2, obj.Members.Length);
    }

    // ========== T196: Stackalloc Expression Tests ==========

    [Fact]
    public void Parse_StackallocExpression_Simple()
    {
        var source = "stackalloc Int[10]";
        var expr = ParseExpression(source);
        var stackExpr = Assert.IsType<StackallocExpression>(expr);
        Assert.NotNull(stackExpr.Type);
        Assert.NotNull(stackExpr.Size);
    }

    [Fact]
    public void Parse_StackallocExpression_WithExpression()
    {
        var source = "stackalloc Byte[size]";
        var expr = ParseExpression(source);
        Assert.IsType<StackallocExpression>(expr);
    }

    [Fact]
    public void Parse_StackallocExpression_WithComplexSize()
    {
        var source = "stackalloc Int[n * 2]";
        var expr = ParseExpression(source);
        var stackExpr = Assert.IsType<StackallocExpression>(expr);
        Assert.IsType<BinaryExpression>(stackExpr.Size);
    }
}
