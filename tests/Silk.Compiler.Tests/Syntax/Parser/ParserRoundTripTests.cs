using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Round-trip tests: parse source -> pretty print -> parse again -> verify equivalent AST.
/// Tests T179-T181 for User Story 5.
/// </summary>
public sealed class ParserRoundTripTests
{
    private static Expression ParseExpression(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.ParseExpression();
    }

    private static CompilationUnit Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.Parse();
    }

    private static FunctionDeclaration ParseFunction(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
    }

    private static ClassDeclaration ParseClass(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<ClassDeclaration>(unit.Declarations[0]);
    }

    private static StructDeclaration ParseStruct(string source)
    {
        var unit = Parse(source);
        Assert.Single(unit.Declarations);
        return Assert.IsType<StructDeclaration>(unit.Declarations[0]);
    }

    private static void AssertRoundTrip(string source)
    {
        var original = ParseExpression(source);
        var printed = Silk.Compiler.Tests.Helpers.PrettyPrinter.Print(original);
        var reparsed = ParseExpression(printed);

        // Both ASTs should have the same structure
        AssertNodesEquivalent(original, reparsed);
    }

    private static void AssertFunctionRoundTrip(string source)
    {
        var original = ParseFunction(source);
        var printed = Silk.Compiler.Tests.Helpers.PrettyPrinter.Print(original);
        var reparsed = ParseFunction(printed);

        AssertNodesEquivalent(original, reparsed);
    }

    private static void AssertNodesEquivalent(SyntaxNode left, SyntaxNode right)
    {
        Assert.Equal(left.GetType(), right.GetType());

        var leftChildren = left.Children.ToList();
        var rightChildren = right.Children.ToList();
        Assert.Equal(leftChildren.Count, rightChildren.Count);

        for (int i = 0; i < leftChildren.Count; i++)
        {
            AssertNodesEquivalent(leftChildren[i], rightChildren[i]);
        }
    }

    // ========== T179: Expression Round-Trip Tests ==========

    [Theory]
    [InlineData("1")]
    [InlineData("42")]
    [InlineData("3.14")]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("null")]
    [InlineData("\"hello\"")]
    [InlineData("'c'")]
    public void RoundTrip_Literals(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("x")]
    [InlineData("foo")]
    [InlineData("_bar")]
    public void RoundTrip_Identifiers(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("1 + 2")]
    [InlineData("a - b")]
    [InlineData("x * y")]
    [InlineData("a / b")]
    [InlineData("n % 2")]
    public void RoundTrip_BinaryArithmetic(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("a == b")]
    [InlineData("x != y")]
    [InlineData("a < b")]
    [InlineData("a <= b")]
    [InlineData("a > b")]
    [InlineData("a >= b")]
    public void RoundTrip_BinaryComparison(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("a && b")]
    [InlineData("x || y")]
    public void RoundTrip_BinaryLogical(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("-x")]
    [InlineData("+x")]
    [InlineData("!b")]
    [InlineData("++i")]
    [InlineData("--i")]
    public void RoundTrip_UnaryPrefix(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("i++")]
    [InlineData("i--")]
    [InlineData("x!!")]
    public void RoundTrip_UnaryPostfix(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("(x)")]
    [InlineData("(a + b)")]
    [InlineData("((x))")]
    public void RoundTrip_Parenthesized(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("1 + 2 * 3")]
    [InlineData("(1 + 2) * 3")]
    [InlineData("a + b + c")]
    [InlineData("a * b + c * d")]
    public void RoundTrip_PrecedencePreserved(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("a = b")]
    [InlineData("x += 1")]
    [InlineData("y -= 2")]
    [InlineData("z *= 3")]
    [InlineData("w /= 4")]
    [InlineData("n %= 5")]
    public void RoundTrip_Assignment(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("a.b")]
    [InlineData("a.b.c")]
    [InlineData("obj?.prop")]
    [InlineData("a?.b?.c")]
    [InlineData("a?[0]?.b(c)!!.d")]
    public void RoundTrip_MemberAccess(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("f()")]
    [InlineData("f(a)")]
    [InlineData("f(a, b)")]
    [InlineData("f(a, b, c)")]
    [InlineData("obj.method()")]
    [InlineData("f(label: value)")]
    public void RoundTrip_Call(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("a[0]")]
    [InlineData("arr[i]")]
    [InlineData("matrix[i][j]")]
    public void RoundTrip_Index(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("1...10")]
    [InlineData("0..<n")]
    public void RoundTrip_Range(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("x is Int")]
    [InlineData("x !is String")]
    [InlineData("x as Int")]
    [InlineData("x as? Int")]
    [InlineData("x as Int?")]
    [InlineData("x as (Int)?")]
    [InlineData("x as (Int?)?")]
    [InlineData("x as ((Int)?)")]
    [InlineData("x as ((A) -> B)?")]
    [InlineData("x as? Int!!")]
    [InlineData("x as? A?.b ?? c")]
    public void RoundTrip_TypeCheck(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("x in list")]
    [InlineData("x !in set")]
    public void RoundTrip_Containment(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("a ?? b")]
    [InlineData("a ?? b ?? c")]
    [InlineData("a ?? b > c")]
    [InlineData("a ?? (b || c)")]
    [InlineData("a?.b(c) ?? d!!")]
    [InlineData("a as T? ?? b")]
    public void RoundTrip_NullCoalescing(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("c ? a : b")]
    [InlineData("a ? b : c ? d : e")]
    [InlineData("(a ? b : c) ? d : e")]
    [InlineData("n <= 1 ? 1 : n * f(n - 1)")]
    [InlineData("c ? a ?? b : d")]
    [InlineData("c ? a?[0] : b!!")]
    [InlineData("(c ? a : b) + 1")]
    public void RoundTrip_Ternary(string source)
    {
        AssertRoundTrip(source);
    }

    // ========== T180: Declaration Round-Trip Tests ==========

    [Fact]
    public void RoundTrip_SimpleFunction()
    {
        AssertFunctionRoundTrip("func Foo() {}");
    }

    [Fact]
    public void RoundTrip_FunctionWithReturnType()
    {
        AssertFunctionRoundTrip("func Foo(): Int { return 42 }");
    }

    [Fact]
    public void RoundTrip_FunctionWithParameters()
    {
        AssertFunctionRoundTrip("func Add(a: Int, b: Int): Int = a + b");
    }

    [Theory]
    [InlineData("func F(vararg a: Int) {}")]
    [InlineData("func F(a: ref Int, b: ref T) {}")]
    [InlineData("func F(vararg a: ref Int) {}")]
    public void RoundTrip_ParameterModifiers(string source) => AssertFunctionRoundTrip(source);

    [Theory]
    [InlineData("func F(a: Int?, b: (Int)?): (Int?)? = a")]
    [InlineData("func F(a: ((A) -> B)?, b: (A) -> B?) {}")]
    [InlineData("func F(a: String?.() -> Int) {}")]
    public void RoundTrip_NullableTypes(string source) => AssertFunctionRoundTrip(source);

    [Fact]
    public void RoundTrip_FunctionWithDefaultValue()
    {
        AssertFunctionRoundTrip("func Greet(name: String = \"World\"): String = name");
    }

    [Fact]
    public void RoundTrip_FunctionWithTypeParameters()
    {
        AssertFunctionRoundTrip("func Identity<T>(x: T): T = x");
    }

    [Fact]
    public void RoundTrip_FunctionWithConstraints()
    {
        AssertFunctionRoundTrip("func Max<T>(a: T, b: T): T where T: Comparable = if a > b { a } else { b }");
    }

    [Fact]
    public void RoundTrip_FunctionWithModifiers()
    {
        AssertFunctionRoundTrip("public func Foo() {}");
    }

    // ========== T181: Control Flow Round-Trip Tests ==========

    [Theory]
    [InlineData("if true { 1 }")]
    [InlineData("if x > 0 { x } else { -x }")]
    [InlineData("if a { 1 } else if b { 2 } else { 3 }")]
    public void RoundTrip_IfExpression(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("when { else -> 0 }")]
    [InlineData("when x { 1 -> \"one\"; else -> \"other\" }")]
    public void RoundTrip_WhenExpression(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("try { x } catch { 0 }")]
    [InlineData("try { x } catch e: Exception { 0 }")]
    [InlineData("try { x } finally { cleanup() }")]
    [InlineData("try { x } catch { 0 } finally { cleanup() }")]
    [InlineData("try { x } catch a: FormatException { 0 } catch b: System.IO.IOException { throw b } catch { 1 }")]
    [InlineData("try { x } catch { y }.Length")]
    [InlineData("try { x } finally { y }!!.F(1)[2]")]
    [InlineData("try { 1 } catch { 2 } + 5")]
    [InlineData("a - try { 1 } catch { 2 } * 5")]
    public void RoundTrip_TryExpression(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("{ x -> x }")]
    [InlineData("{ x, y -> x + y }")]
    [InlineData("{ x: Int -> x * 2 }")]
    public void RoundTrip_Lambda(string source)
    {
        AssertRoundTrip(source);
    }

    [Theory]
    [InlineData("return")]
    [InlineData("return x")]
    [InlineData("break")]
    [InlineData("continue")]
    [InlineData("throw")]
    [InlineData("throw e")]
    [InlineData("a ?? throw")]
    [InlineData("throw c ? F() : try { a } catch { b }")]
    [InlineData("a ?? throw b ?? c")]
    [InlineData("c ? throw a : F(throw b)")]
    public void RoundTrip_JumpExpressions(string source)
    {
        AssertRoundTrip(source);
    }

    [Fact]
    public void RoundTrip_DelegatedPropertyAndLocal()
    {
        const string source = "class C { let P: Int by e }";
        Assert.Equal(source, Silk.Compiler.Tests.Helpers.PrettyPrinter.Print(ParseClass(source)));

        AssertFunctionRoundTrip("func F() { let x: Int by e }");
    }

    [Theory]
    [InlineData("let A: Int")]
    [InlineData("private var A: Int = 1")]
    [InlineData("var A: Int get() = field * 2")]
    [InlineData("var A = 0 get() { return field } private set(value) { field = value }")]
    [InlineData("var A = 0 set(v: Int) { F(v) } get")]
    [InlineData("var A: Int = 0 set(v) = F(v)")]
    [InlineData("var A: Int get() = 1 mutating set(v) { }")]
    [InlineData("init { A = 1; F() }")]
    [InlineData("init() { }")]
    [InlineData("private init(a: Int, b: String = \"b\") : self(a) { return }")]
    [InlineData("init(a: Int) : super(b: a, 1) { }")]
    [InlineData("var deinit: Int = field + deinit")]
    [InlineData("internal class D { init { } }")]
    public void RoundTrip_ClassMember(string member)
    {
        var source = $"class C {{ {member} }}";
        var original = ParseClass(source);

        Assert.IsNotType<ErrorNode>(Assert.Single(original.Members));
        Assert.Equal(source, Silk.Compiler.Tests.Helpers.PrettyPrinter.Print(original));
    }

    // ========== Property test: every BinaryOperatorTable entry round-trips ==========

    public static IEnumerable<object[]> AllBinaryOperatorEntries =>
        BinaryOperatorTable.ByKind.Keys.Select(object[] (kind) => [kind]);

    /// <summary>
    /// Parametrized property test that iterates every entry in
    /// <see cref="BinaryOperatorTable.ByKind"/>. Drift between the parser's and
    /// printer's understanding of any operator becomes a CI failure rather than a
    /// runtime surprise — and adding a new operator to the table automatically
    /// adds round-trip coverage with no per-operator hand-coded test case.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllBinaryOperatorEntries))]
    public void RoundTrip_OperatorTableEntry(Enum operatorKind)
    {
        var kind = (BinaryOperatorKind)operatorKind;
        var info = BinaryOperatorTable.ByKind[kind];
        var source = $"a {info.Spelling} b";

        var parsed = ParseExpression(source);
        var binary = Assert.IsType<BinaryExpression>(parsed);
        Assert.Equal(kind, binary.Operator.Kind);

        var printed = Silk.Compiler.Tests.Helpers.PrettyPrinter.Print(parsed);
        Assert.Equal(source, printed);
    }
}
