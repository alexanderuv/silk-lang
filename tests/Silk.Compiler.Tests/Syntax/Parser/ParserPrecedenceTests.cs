using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.ParserTestHelper;
using static Silk.Compiler.Tests.Helpers.PrettyPrinter;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Tests for operator precedence and associativity in expression parsing, against the
/// levels in the Operator Precedence Summary of <c>grammar/silk.ebnf</c>.
/// </summary>
public sealed class ParserPrecedenceTests
{
    private static Expression Parse(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        return parser.ParseExpression();
    }

    private static AssignmentStatement ParseAssignment(string source)
        => Assert.IsType<AssignmentStatement>(ParseStatement(source));

    /// <summary>
    /// Parses <paramref name="source"/>, asserting it has no errors, and writes it back with
    /// parentheses around every operator form.
    /// </summary>
    private static string Group(string source)
    {
        var expression = ParseExpression(source, out var diagnostics);
        Assert.Empty(diagnostics);
        return Group(expression);
    }

    private static string Group(Expression expression) => expression switch
    {
        BinaryExpression e => $"({Group(e.Left)} {BinaryOperatorTable.ByKind[e.Operator.Kind].Spelling} {Group(e.Right)})",
        UnaryExpression { IsPrefix: true } e => $"({UnaryOperatorTable.ByKind[e.Kind].Spelling}{Group(e.Operand)})",
        UnaryExpression e => $"({Group(e.Operand)}{UnaryOperatorTable.ByKind[e.Kind].Spelling})",
        TernaryExpression e => $"({Group(e.Condition)} ? {Group(e.WhenTrue)} : {Group(e.WhenFalse)})",
        RangeExpression e => $"({Group(e.Start)}{(e.IsExclusive ? "..<" : "...")}{Group(e.End)})",
        InExpression e => $"({Group(e.Element)} {(e.IsNegated ? "!in" : "in")} {Group(e.Container)})",
        IsExpression e => $"({Group(e.Expression)} {(e.IsNegated ? "!is" : "is")} {Print(e.Type)})",
        AsExpression e => $"({Group(e.Expression)} {(e.IsSafe ? "as?" : "as")} {Print(e.Type)})",
        MemberAccessExpression e => $"({Group(e.Target)}{(e.IsSafeNavigation ? "?." : ".")}{e.Name})",
        IndexExpression e => $"({Group(e.Target)}{(e.IsSafeNavigation ? "?[" : "[")}{GroupAll(e.Arguments)}])",
        CallExpression e => $"({Group(e.Callee)}({GroupAll(e.Arguments)}))",
        ParenthesizedExpression e => $"[{Group(e.Expression)}]",
        IdentifierExpression or LiteralExpression => Print(expression),
        _ => throw new ArgumentException($"No grouping for {expression.GetType().Name}.", nameof(expression)),
    };

    private static string GroupAll(IEnumerable<Argument> arguments)
        => string.Join(", ", arguments.Select(argument => Group(argument.Expression)));

    #region Neighbouring Levels

    /// <summary>
    /// Every pair of neighbouring levels in the grammar's table down to the ternary, with the
    /// tighter operator on each side of the looser one where the looser one has an operand
    /// on that side.
    /// </summary>
    [Theory]
    // 16 postfix, 14 prefix
    [InlineData("-x!!", "(-(x!!))")]
    [InlineData("-x++", "(-(x++))")]
    [InlineData("-x--", "(-(x--))")]
    [InlineData("-a.b", "(-(a.b))")]
    [InlineData("!a?.b", "(!(a?.b))")]
    [InlineData("-f()", "(-(f()))")]
    [InlineData("-a[0]", "(-(a[0]))")]
    [InlineData("-a?[0]", "(-(a?[0]))")]
    [InlineData("++a.b", "(++(a.b))")]
    [InlineData("--a.b", "(--(a.b))")]
    // 14 prefix, 13 type cast
    [InlineData("-a as T", "((-a) as T)")]
    [InlineData("!a as? T", "((!a) as? T)")]
    // A postfix operator after the type applies to the cast.
    [InlineData("a as? T!!", "((a as? T)!!)")]
    [InlineData("-a as T!! as? U?.b", "(((((-a) as T)!!) as? U)?.b)")]
    [InlineData("a as T?.b(c)?[0]", "((((a as T)?.b)(c))?[0])")]
    [InlineData("a as (T).b", "((a as (T)).b)")]
    [InlineData("a as (T?).\n    b()", "(((a as (T?)).b)())")]
    [InlineData("a as (T) -> (U).b", "((a as (T) -> (U)).b)")]
    [InlineData("a as T? ?? b!!", "((a as T?) ?? (b!!))")]
    // 13 type cast, 12 multiplicative
    [InlineData("a as T * b", "((a as T) * b)")]
    [InlineData("a * b as T", "(a * (b as T))")]
    [InlineData("a / b as? T", "(a / (b as? T))")]
    // 12 multiplicative, 11 additive
    [InlineData("a * b + c", "((a * b) + c)")]
    [InlineData("a + b * c", "(a + (b * c))")]
    [InlineData("a - b / c", "(a - (b / c))")]
    [InlineData("a - b % c", "(a - (b % c))")]
    // 11 additive, 10 range
    [InlineData("a + b...c", "((a + b)...c)")]
    [InlineData("a..<b - c", "(a..<(b - c))")]
    // 10 range, 9 null coalescing
    [InlineData("a...b ?? c", "((a...b) ?? c)")]
    [InlineData("a ?? b...c", "(a ?? (b...c))")]
    [InlineData("a ?? b..<c", "(a ?? (b..<c))")]
    // 9 null coalescing, 8 containment
    [InlineData("a ?? b in r", "((a ?? b) in r)")]
    [InlineData("a ?? b !in r", "((a ?? b) !in r)")]
    [InlineData("a !in r ?? s", "(a !in (r ?? s))")]
    // 8 containment, 7 type check
    [InlineData("x in list is Bool", "((x in list) is Bool)")]
    [InlineData("x !in list !is Bool", "((x !in list) !is Bool)")]
    // 7 type check, 6 comparison
    [InlineData("a is T > b", "((a is T) > b)")]
    [InlineData("a < b is T", "(a < (b is T))")]
    [InlineData("a >= b !is T", "(a >= (b !is T))")]
    // 6 comparison, 5 equality
    [InlineData("a < b == c", "((a < b) == c)")]
    [InlineData("a != b <= c", "(a != (b <= c))")]
    [InlineData("a === b > c", "(a === (b > c))")]
    [InlineData("a !== b >= c", "(a !== (b >= c))")]
    // 5 equality, 4 conjunction
    [InlineData("a == b && c", "((a == b) && c)")]
    [InlineData("a && b !== c", "(a && (b !== c))")]
    // 4 conjunction, 3 disjunction
    [InlineData("a && b || c", "((a && b) || c)")]
    [InlineData("a || b && c", "(a || (b && c))")]
    // 3 disjunction, 2 ternary
    [InlineData("a || b ? c : d", "((a || b) ? c : d)")]
    [InlineData("a ? b : c || d", "(a ? b : (c || d))")]
    public void NeighbouringLevels_HigherBindsTighter(string source, string grouped)
        => Assert.Equal(grouped, Group(source));

    /// <summary>The lowest neighbours, 2 ternary and 1 assignment, which is a statement.</summary>
    [Theory]
    [InlineData("a = b ? c : d")]
    [InlineData("a += b ? c : d")]
    public void Ternary_BindsTighter_Than_Assignment(string source)
    {
        var assignment = ParseAssignment(source);

        Assert.Equal("a", Group(assignment.Target));
        Assert.Equal("(b ? c : d)", Group(assignment.Value));
    }

    #endregion

    #region Associativity

    [Theory]
    [InlineData("a as T as? U", "((a as T) as? U)")]
    [InlineData("a / b * c % d", "(((a / b) * c) % d)")]
    [InlineData("a - b + c", "((a - b) + c)")]
    [InlineData("a...b..<c", "((a...b)..<c)")]
    [InlineData("a in r !in s", "((a in r) !in s)")]
    [InlineData("a is T !is U", "((a is T) !is U)")]
    [InlineData("a < b >= c", "((a < b) >= c)")]
    [InlineData("a == b !== c", "((a == b) !== c)")]
    [InlineData("a && b && c", "((a && b) && c)")]
    [InlineData("a || b || c", "((a || b) || c)")]
    public void Level_IsLeftAssociative(string source, string grouped)
        => Assert.Equal(grouped, Group(source));

    [Theory]
    [InlineData("!-a", "(!(-a))")]
    [InlineData("a ?? b ?? c", "(a ?? (b ?? c))")]
    [InlineData("a ? b : c ? d : e", "(a ? b : (c ? d : e))")]
    public void Level_IsRightAssociative(string source, string grouped)
        => Assert.Equal(grouped, Group(source));

    /// <summary>An assignment is a statement, so it has no associativity and cannot be the value of another.</summary>
    [Fact]
    public void Assignment_IsNotAssociative()
    {
        ParseBlock("a = b = c", out var diagnostics);

        var error = Assert.Single(diagnostics);
        Assert.Equal("Consecutive statements on a line must be separated by ';' or a newline", error.Message);
        Assert.Equal(BodyStart + 6, error.Span.Start);
    }

    /// <summary>All postfix forms share one level, so they chain in the order they are written.</summary>
    [Theory]
    [InlineData("x++.Y", "((x++).Y)")]
    [InlineData("x--.Y", "((x--).Y)")]
    [InlineData("x!!.Y", "((x!!).Y)")]
    [InlineData("x.Y++", "((x.Y)++)")]
    [InlineData("x?.Y!!", "((x?.Y)!!)")]
    [InlineData("x!![0]", "((x!!)[0])")]
    [InlineData("x[0]!!", "((x[0])!!)")]
    [InlineData("f!!()", "((f!!)())")]
    [InlineData("f()!!.Y", "(((f())!!).Y)")]
    public void PostfixForms_ChainLeftToRight(string source, string grouped)
        => Assert.Equal(grouped, Group(source));

    #endregion

    #region Basic Precedence

    [Theory]
    [InlineData("a in r == b", "((a in r) == b)")]
    [InlineData("a < b in r", "(a < (b in r))")]
    [InlineData("a is T == b", "((a is T) == b)")]
    [InlineData("a is T && b", "((a is T) && b)")]
    [InlineData("!a is T", "((!a) is T)")]
    [InlineData("a + b is T", "((a + b) is T)")]
    [InlineData("a is T ? b : c", "((a is T) ? b : c)")]
    public void ContainmentAndTypeCheck_BindTighter_Than_LooserLevels(string source, string grouped)
        => Assert.Equal(grouped, Group(source));

    [Fact]
    public void Additive_BindsTighter_Than_Comparison()
    {
        // a + b < c should parse as (a + b) < c
        var expr = Parse("a + b < c");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.LessThan, binary.Operator.Kind);

        var left = Assert.IsType<BinaryExpression>(binary.Left);
        Assert.Equal(BinaryOperatorKind.Add, left.Operator.Kind);
    }

    [Theory]
    [InlineData("a ?? b > c", BinaryOperatorKind.GreaterThan)]
    [InlineData("a ?? b == c", BinaryOperatorKind.Equals)]
    [InlineData("a ?? b && c", BinaryOperatorKind.And)]
    [InlineData("a ?? b || c", BinaryOperatorKind.Or)]
    public void NullCoalescing_OnTheLeft_BindsTighter_Than(string source, Enum looser)
    {
        // a ?? b > c parses as (a ?? b) > c
        var binary = Assert.IsType<BinaryExpression>(Parse(source));

        Assert.Equal(looser, binary.Operator.Kind);
        AssertNullCoalescing(binary.Left, "a", "b");
        Assert.Equal("c", Assert.IsType<IdentifierExpression>(binary.Right).Name);
    }

    [Theory]
    [InlineData("a > b ?? c", BinaryOperatorKind.GreaterThan)]
    [InlineData("a == b ?? c", BinaryOperatorKind.Equals)]
    [InlineData("a && b ?? c", BinaryOperatorKind.And)]
    [InlineData("a || b ?? c", BinaryOperatorKind.Or)]
    public void NullCoalescing_OnTheRight_BindsTighter_Than(string source, Enum looser)
    {
        // a > b ?? c parses as a > (b ?? c)
        var binary = Assert.IsType<BinaryExpression>(Parse(source));

        Assert.Equal(looser, binary.Operator.Kind);
        Assert.Equal("a", Assert.IsType<IdentifierExpression>(binary.Left).Name);
        AssertNullCoalescing(binary.Right, "b", "c");
    }

    [Fact]
    public void NullCoalescing_InTheContainer_BindsTighter_Than_Containment()
    {
        // x in a ?? b parses as x in (a ?? b)
        var containment = Assert.IsType<InExpression>(Parse("x in a ?? b"));

        AssertNullCoalescing(containment.Container, "a", "b");
    }

    [Theory]
    [InlineData("a ?? b is Int", false)]
    [InlineData("a ?? b !is Int", true)]
    public void NullCoalescing_BindsTighter_Than_TypeCheck(string source, bool isNegated)
    {
        // a ?? b is Int parses as (a ?? b) is Int
        var check = Assert.IsType<IsExpression>(Parse(source));

        Assert.Equal(isNegated, check.IsNegated);
        AssertNullCoalescing(check.Expression, "a", "b");
    }

    private static void AssertNullCoalescing(Expression expression, string left, string right)
    {
        var binary = Assert.IsType<BinaryExpression>(expression);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, binary.Operator.Kind);
        Assert.Equal(left, Assert.IsType<IdentifierExpression>(binary.Left).Name);
        Assert.Equal(right, Assert.IsType<IdentifierExpression>(binary.Right).Name);
    }

    [Fact]
    public void NullCoalescing_BindsTighter_Than_Assignment()
    {
        // a = b ?? c should parse as a = (b ?? c)
        var assignment = ParseAssignment("a = b ?? c");

        var target = Assert.IsType<IdentifierExpression>(assignment.Target);
        Assert.Equal("a", target.Name);

        var value = Assert.IsType<BinaryExpression>(assignment.Value);
        Assert.Equal(BinaryOperatorKind.NullCoalescing, value.Operator.Kind);
    }

    #endregion

    #region Type Operators

    /// <summary>
    /// The grammar derives no operator that binds tighter after the type of <c>is</c>, so it is an error at that
    /// operator (rule 3.15.3), wherever the test is.
    /// </summary>
    [Theory]
    [InlineData("a is T in r", 7, "in")]
    [InlineData("a !is T !in r", 8, "!in")]
    [InlineData("a is T ?? b", 7, "??")]
    [InlineData("a is T...b", 6, "...")]
    [InlineData("a is T..<b", 6, "..<")]
    [InlineData("a is T + b", 7, "+")]
    [InlineData("a !is T - b", 8, "-")]
    [InlineData("a is T * b", 7, "*")]
    [InlineData("a is T as U", 7, "as")]
    [InlineData("a is T!!", 6, "!!")]
    [InlineData("a is T(b)", 6, "(")]
    [InlineData("a is T[b]", 6, "[")]
    [InlineData("a is T?.B", 6, "?.")]
    [InlineData("a is T.class", 6, ".")]
    [InlineData("a == b is T + c", 12, "+")]
    [InlineData("a is T is U + b", 12, "+")]
    [InlineData("(a is T + b)", 8, "+")]
    public void TighterOperator_AfterATypeCheck_IsAnError(string source, int position, string spelling)
    {
        ParseExpression(source, out var diagnostics);

        var error = Assert.Single(diagnostics);
        Assert.Equal(("SILK1002", $"Unexpected '{spelling}'"), (error.Descriptor.Id, error.Message));
        Assert.Equal(position, error.Span.Start);
    }

    [Theory]
    [InlineData("(a is T) in r", "([(a is T)] in r)")]
    [InlineData("(a is T) ?? b", "([(a is T)] ?? b)")]
    [InlineData("(a !is T) + b", "([(a !is T)] + b)")]
    [InlineData("(a is T).B", "([(a is T)].B)")]
    public void TighterOperator_AfterATypeCheckInParentheses_TakesItsResult(string source, string expected)
        => Assert.Equal(expected, Group(source));

    /// <summary>A line that starts with a sign or a parenthesis is a statement of its own, not an operator after the type.</summary>
    [Theory]
    [InlineData("a is T\n-b")]
    [InlineData("a is T\n(b)")]
    public void LineAfterATypeCheck_IsAnotherStatement(string source)
    {
        var block = ParseBlock(source, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(2, block.Statements.Length);
    }

    [Fact]
    public void TypeCast_BindsTighter_Than_Additive()
    {
        // a as Int + b should parse as (a as Int) + b
        var expr = Parse("a as Int + b");

        var binary = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Add, binary.Operator.Kind);

        var left = Assert.IsType<AsExpression>(binary.Left);
    }

    [Fact]
    public void Additive_BindsTighter_Than_Range()
    {
        // a...b+1 parses as a...(b+1)
        var range = Assert.IsType<RangeExpression>(Parse("a...b+1"));
        Assert.True(range.IsInclusive);
        Assert.IsType<IdentifierExpression>(range.Start);
        var end = Assert.IsType<BinaryExpression>(range.End);
        Assert.Equal(BinaryOperatorKind.Add, end.Operator.Kind);
    }

    [Fact]
    public void Additive_OnBothSides_NestsInsideExclusiveRange()
    {
        // a+1..<b-1 parses as (a+1)..<(b-1)
        var range = Assert.IsType<RangeExpression>(Parse("a+1..<b-1"));
        Assert.True(range.IsExclusive);
        Assert.Equal(BinaryOperatorKind.Add, Assert.IsType<BinaryExpression>(range.Start).Operator.Kind);
        Assert.Equal(BinaryOperatorKind.Subtract, Assert.IsType<BinaryExpression>(range.End).Operator.Kind);
    }

    [Fact]
    public void Multiplicative_NestsInsideRange()
    {
        // 0...n*2 parses as 0...(n*2)
        var range = Assert.IsType<RangeExpression>(Parse("0...n*2"));
        Assert.IsType<LiteralExpression>(range.Start);
        Assert.Equal(BinaryOperatorKind.Multiply, Assert.IsType<BinaryExpression>(range.End).Operator.Kind);
    }

    [Fact]
    public void Range_ZeroToNMinusOne_EndIsTheSubtraction()
    {
        var range = Assert.IsType<RangeExpression>(Parse("0...n-1"));
        Assert.Equal(BinaryOperatorKind.Subtract, Assert.IsType<BinaryExpression>(range.End).Operator.Kind);
    }

    [Fact]
    public void Range_BindsTighter_Than_Comparison()
    {
        // a < b...c parses as a < (b...c)
        var comparison = Assert.IsType<BinaryExpression>(Parse("a < b...c"));
        Assert.Equal(BinaryOperatorKind.LessThan, comparison.Operator.Kind);
        Assert.IsType<RangeExpression>(comparison.Right);
    }

    [Theory]
    [InlineData("a ?? throw e", typeof(ThrowExpression))]
    [InlineData("a ?? return", typeof(ReturnExpression))]
    [InlineData("a ?? return b", typeof(ReturnExpression))]
    public void Jump_IsARightOperandOfNullCoalescing(string source, Type jump)
    {
        var coalescing = Assert.IsType<BinaryExpression>(Parse(source));
        Assert.Equal(BinaryOperatorKind.NullCoalescing, coalescing.Operator.Kind);
        Assert.IsType(jump, coalescing.Right);
    }

    [Fact]
    public void Range_BindsTighter_Than_Containment()
    {
        // x in a...b+1 parses as x in (a...(b+1))
        var inExpr = Assert.IsType<InExpression>(Parse("x in a...b+1"));
        var range = Assert.IsType<RangeExpression>(inExpr.Container);
        Assert.IsType<BinaryExpression>(range.End);
    }

    #endregion

    #region Complex Expressions

    [Fact]
    public void Complex_ArithmeticExpression()
    {
        // 1 + 2 * 3 - 4 / 2 should parse correctly
        var expr = Parse("1 + 2 * 3 - 4 / 2");

        // Should be: ((1 + (2 * 3)) - (4 / 2))
        var sub = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Subtract, sub.Operator.Kind);

        var add = Assert.IsType<BinaryExpression>(sub.Left);
        Assert.Equal(BinaryOperatorKind.Add, add.Operator.Kind);

        var mul = Assert.IsType<BinaryExpression>(add.Right);
        Assert.Equal(BinaryOperatorKind.Multiply, mul.Operator.Kind);

        var div = Assert.IsType<BinaryExpression>(sub.Right);
        Assert.Equal(BinaryOperatorKind.Divide, div.Operator.Kind);
    }

    [Fact]
    public void Complex_LogicalExpression()
    {
        // a && b || c && d should parse as ((a && b) || (c && d))
        var expr = Parse("a && b || c && d");

        var or = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Or, or.Operator.Kind);

        var leftAnd = Assert.IsType<BinaryExpression>(or.Left);
        Assert.Equal(BinaryOperatorKind.And, leftAnd.Operator.Kind);

        var rightAnd = Assert.IsType<BinaryExpression>(or.Right);
        Assert.Equal(BinaryOperatorKind.And, rightAnd.Operator.Kind);
    }

    [Fact]
    public void Parentheses_OverridePrecedence()
    {
        // (1 + 2) * 3 should parse with grouping
        var expr = Parse("(1 + 2) * 3");

        var mul = Assert.IsType<BinaryExpression>(expr);
        Assert.Equal(BinaryOperatorKind.Multiply, mul.Operator.Kind);

        var paren = Assert.IsType<ParenthesizedExpression>(mul.Left);
        var add = Assert.IsType<BinaryExpression>(paren.Expression);
        Assert.Equal(BinaryOperatorKind.Add, add.Operator.Kind);
    }

    #endregion
}
