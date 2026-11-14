using Silk.Compiler.Diagnostics;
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
/// Tests for the ternary <c>condition ? whenTrue : whenFalse</c>: its shape, its
/// precedence and associativity, how it sits next to the other uses of <c>?</c>, and
/// its errors.
/// </summary>
public sealed class ParserTernaryTests
{
    private static Expression Parse(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var expression = parser.ParseExpression();
        Assert.Empty(parser.Diagnostics);
        return expression;
    }

    private static (CompilationUnit Unit, DiagnosticBag Diagnostics) ParseUnit(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        return (parser.Parse(), parser.Diagnostics);
    }

    private static IReadOnlyList<SyntaxNode> ParseBody(string body)
    {
        var (unit, diagnostics) = ParseUnit($"func F() {{\n{body}\n}}");
        Assert.Empty(diagnostics);
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        return Assert.IsType<BlockFunctionBody>(function.Body).Block.Statements;
    }

    private static string Name(Expression expression) => Assert.IsType<IdentifierExpression>(expression).Name;

    [Fact]
    public void Ternary_HasConditionBranchesAndTokens()
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse("c ? a : b"));

        Assert.Equal("c", Name(ternary.Condition));
        Assert.Equal("a", Name(ternary.WhenTrue));
        Assert.Equal("b", Name(ternary.WhenFalse));
        Assert.Equal(new TextSpan(2, 1), ternary.QuestionToken.Span);
        Assert.Equal(new TextSpan(6, 1), ternary.ColonToken.Span);
        Assert.Equal(new TextSpan(0, 9), ternary.Span);
    }

    [Fact]
    public void Disjunction_BindsTighter_Than_Ternary()
    {
        // a || b ? c : d parses as (a || b) ? c : d
        var ternary = Assert.IsType<TernaryExpression>(Parse("a || b ? c : d"));

        Assert.Equal(BinaryOperatorKind.Or, Assert.IsType<BinaryExpression>(ternary.Condition).Operator.Kind);
    }

    [Fact]
    public void Comparison_And_Arithmetic_BindTighter_Than_Ternary()
    {
        // n <= 1 ? 1 : n * f(n - 1) parses as (n <= 1) ? 1 : (n * f(n - 1))
        var ternary = Assert.IsType<TernaryExpression>(Parse("n <= 1 ? 1 : n * f(n - 1)"));

        Assert.Equal(BinaryOperatorKind.LessThanOrEqual, Assert.IsType<BinaryExpression>(ternary.Condition).Operator.Kind);
        Assert.IsType<LiteralExpression>(ternary.WhenTrue);
        Assert.Equal(BinaryOperatorKind.Multiply, Assert.IsType<BinaryExpression>(ternary.WhenFalse).Operator.Kind);
    }

    [Fact]
    public void Ternary_BindsTighter_Than_Assignment()
    {
        // x = c ? a : b parses as x = (c ? a : b)
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(ParseBody("x = c ? a : b")));
        var assignment = Assert.IsType<AssignmentExpression>(statement.Expression);

        Assert.IsType<TernaryExpression>(assignment.Value);
    }

    [Fact]
    public void Ternary_IsRightAssociative()
    {
        // a ? b : c ? d : e parses as a ? b : (c ? d : e)
        var ternary = Assert.IsType<TernaryExpression>(Parse("a ? b : c ? d : e"));

        Assert.Equal("a", Name(ternary.Condition));
        Assert.Equal("b", Name(ternary.WhenTrue));
        var nested = Assert.IsType<TernaryExpression>(ternary.WhenFalse);
        Assert.Equal("c", Name(nested.Condition));
        Assert.Equal("d", Name(nested.WhenTrue));
        Assert.Equal("e", Name(nested.WhenFalse));
    }

    [Fact]
    public void Ternary_NestsInItsTrueBranch()
    {
        // a ? b ? c : d : e parses as a ? (b ? c : d) : e
        var ternary = Assert.IsType<TernaryExpression>(Parse("a ? b ? c : d : e"));

        Assert.IsType<TernaryExpression>(ternary.WhenTrue);
        Assert.Equal("e", Name(ternary.WhenFalse));
    }

    [Fact]
    public void Elvis_InBranches_BindsTighter_Than_Ternary()
    {
        // c ? a ?: b : d ?: e parses as c ? (a ?: b) : (d ?: e)
        var ternary = Assert.IsType<TernaryExpression>(Parse("c ? a ?: b : d ?: e"));

        Assert.Equal(BinaryOperatorKind.Elvis, Assert.IsType<BinaryExpression>(ternary.WhenTrue).Operator.Kind);
        Assert.Equal(BinaryOperatorKind.Elvis, Assert.IsType<BinaryExpression>(ternary.WhenFalse).Operator.Kind);
    }

    [Fact]
    public void Elvis_InCondition_BindsTighter_Than_Ternary()
    {
        // a ?: b ? c : d parses as (a ?: b) ? c : d
        var ternary = Assert.IsType<TernaryExpression>(Parse("a ?: b ? c : d"));

        Assert.Equal(BinaryOperatorKind.Elvis, Assert.IsType<BinaryExpression>(ternary.Condition).Operator.Kind);
        Assert.Equal("c", Name(ternary.WhenTrue));
    }

    [Fact]
    public void SafeCall_InBranch_StaysASafeCall()
    {
        var ternary = Assert.IsType<TernaryExpression>(Parse("c ? a?.b : d"));

        var member = Assert.IsType<MemberAccessExpression>(ternary.WhenTrue);
        Assert.NotNull(member.QuestionToken);
        Assert.Equal("a", Name(member.Target));
    }

    [Fact]
    public void SpacedQuestionColon_IsATernaryMissingItsFirstBranch_NotElvis()
    {
        // '?:' is written without a space; 'a ? : b' is a ternary with no first branch.
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From("a ? : b")));

        var ternary = Assert.IsType<TernaryExpression>(parser.ParseExpression());

        Assert.IsType<ErrorExpression>(ternary.WhenTrue);
        Assert.Equal("b", Name(ternary.WhenFalse));
        Assert.Equal("SILK1017", Assert.Single(parser.Diagnostics).Descriptor.Id);
    }

    [Fact]
    public void TypeCheck_FollowedByQuestion_IsATernary()
    {
        // x is Int ? a : b: the '?' after the type starts a ternary
        var ternary = Assert.IsType<TernaryExpression>(Parse("x is Int ? a : b"));

        var isExpression = Assert.IsType<IsExpression>(ternary.Condition);
        Assert.IsType<SimpleTypeSyntax>(isExpression.Type);
    }

    [Fact]
    public void Cast_FollowedByASpacedQuestion_IsATernary()
    {
        // x as Int ? a : b: a '?' set apart from the type starts a ternary
        var ternary = Assert.IsType<TernaryExpression>(Parse("x as Int ? a : b"));

        var cast = Assert.IsType<AsExpression>(ternary.Condition);
        Assert.IsType<SimpleTypeSyntax>(cast.Type);
        Assert.Null(cast.QuestionToken);
    }

    [Theory]
    // A nullable type's '?' and the '?' of 'as?' are written attached.
    [InlineData("func F() { let x: Int ? = 1 }", "'?' must be written right after the type, without a space", 22)]
    [InlineData("func F(s: String ?): Int = 1", "'?' must be written right after the type, without a space", 17)]
    [InlineData("func F() = s as ? String", "'?' must be written right after 'as', without a space", 16)]
    public void SpacedQuestion_InATypeOrCast_IsReportedOnce(string source, string expectedMessage, int start)
    {
        var (_, diagnostics) = ParseUnit(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("SILK1018", diagnostic.Descriptor.Id);
        Assert.Equal(expectedMessage, diagnostic.Message);
        Assert.Equal(new TextSpan(start, 1), diagnostic.Span);
    }

    [Fact]
    public void SpacedQuestion_InADeclaredType_IsStillNullable()
    {
        var (unit, _) = ParseUnit("func F() { let x: Int ? = 1 }");

        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        var statement = Assert.Single(Assert.IsType<BlockFunctionBody>(function.Body).Block.Statements);
        Assert.IsType<NullableTypeSyntax>(Assert.IsType<PropertyDeclaration>(statement).Type);
    }

    [Theory]
    // A spaced '? [' or '? .' is a ternary's '?', not a safe index or safe call.
    [InlineData("c ? [x] : y")]
    [InlineData("c ? .b : y")]
    public void SpacedQuestion_BeforeBracketOrDot_StartsATernary(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));

        var expression = parser.ParseExpression();

        var nodes = Descendants(expression).ToList();
        Assert.Contains(nodes, node => node is TernaryExpression { WhenTrue: ErrorExpression });
        Assert.DoesNotContain(nodes, node => node is IndexExpression { QuestionToken: not null });
        Assert.DoesNotContain(nodes, node => node is MemberAccessExpression { QuestionToken: not null });
        var diagnostic = parser.Diagnostics.First();
        Assert.Equal("Expected an expression after '?' in a ternary", diagnostic.Message);
        Assert.Equal(new TextSpan(4, 1), diagnostic.Span);
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node)
        => node.Children.SelectMany(Descendants).Prepend(node);

    [Fact]
    public void NullableType_NextToATernaryInitializer()
    {
        var declaration = Assert.IsType<PropertyDeclaration>(Assert.Single(ParseBody("let x: Int? = c ? 1 : null")));

        Assert.IsType<NullableTypeSyntax>(declaration.Type);
        Assert.IsType<TernaryExpression>(declaration.Initializer);
    }

    [Fact]
    public void Ternary_InNamedArgument_NextToOtherNamedArguments()
    {
        var call = Assert.IsType<CallExpression>(Parse("F(a: c ? 1 : 2, b: d ? x : y)"));

        Assert.Equal(2, call.Arguments.Count);
        Assert.Equal("a", call.Arguments[0].Name?.Value);
        Assert.IsType<TernaryExpression>(call.Arguments[0].Expression);
        Assert.Equal("b", call.Arguments[1].Name?.Value);
        Assert.IsType<TernaryExpression>(call.Arguments[1].Expression);
    }

    [Fact]
    public void Ternary_InPositionalArgument_BeforeANamedArgument()
    {
        var call = Assert.IsType<CallExpression>(Parse("F(c ? x : y, b: 3)"));

        Assert.Null(call.Arguments[0].Name);
        var ternary = Assert.IsType<TernaryExpression>(call.Arguments[0].Expression);
        Assert.Equal("y", Name(ternary.WhenFalse));
        Assert.Equal("b", call.Arguments[1].Name?.Value);
    }

    [Fact]
    public void Ternary_InIfCondition_StopsAtTheBody()
    {
        var statement = Assert.IsType<ExpressionStatement>(Assert.Single(ParseBody("if c ? a : b { Print(1) }")));
        var ifExpression = Assert.IsType<IfExpression>(statement.Expression);

        Assert.IsType<TernaryExpression>(ifExpression.Condition);
        Assert.IsType<Block>(ifExpression.ThenBranch);
    }

    [Fact]
    public void Cast_ToAnAttachedNullableType_IsNotATernary()
    {
        var cast = Assert.IsType<AsExpression>(Parse("x as Int?"));

        Assert.IsType<NullableTypeSyntax>(cast.Type);
    }

    [Fact]
    public void TypeCheck_AgainstAnAttachedNullableType_IsNotATernary()
    {
        var isExpression = Assert.IsType<IsExpression>(Parse("x is Int?"));

        Assert.IsType<NullableTypeSyntax>(isExpression.Type);
    }

    [Fact]
    public void Elvis_AfterANullableCast_AppliesToTheCast()
    {
        // x as Int? ?: y is (x as Int?) ?: y
        var elvis = Assert.IsType<BinaryExpression>(Parse("x as Int? ?: y"));

        Assert.Equal(BinaryOperatorKind.Elvis, elvis.Operator.Kind);
        Assert.IsType<NullableTypeSyntax>(Assert.IsType<AsExpression>(elvis.Left).Type);
    }

    [Fact]
    public void NullableCast_ThenATernaryQuestion_IsATernary()
    {
        // x as Int? ? a : b: the attached '?' is the type's, the spaced one the ternary's
        var ternary = Assert.IsType<TernaryExpression>(Parse("x as Int? ? a : b"));

        Assert.IsType<NullableTypeSyntax>(Assert.IsType<AsExpression>(ternary.Condition).Type);
    }

    [Fact]
    public void Cast_ToAnAttachedNullableType_FollowedByBranches_IsNotATernary()
    {
        // x as Int? a : b: the '?' belongs to the type, so 'a : b' is left over
        var (unit, diagnostics) = ParseUnit("func F() = x as Int? a : b");

        var diagnostic = diagnostics.First();
        Assert.Equal("Unexpected token 'Identifier'", diagnostic.Message);
        Assert.Equal(new TextSpan(21, 1), diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        var body = Assert.IsType<ExpressionFunctionBody>(function.Body);
        Assert.IsType<NullableTypeSyntax>(Assert.IsType<AsExpression>(body.Expression).Type);
    }

    [Fact]
    public void LineStartingWithQuestion_IsReportedOnce_AndRecoveredAsTheTernary()
    {
        var (unit, diagnostics) = ParseUnit("func F() {\n    let y = c\n    ? 10 : 20\n}");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("SILK1019", diagnostic.Descriptor.Id);
        Assert.Equal("A line cannot start with '?'; put the '?' at the end of the previous line", diagnostic.Message);
        Assert.Equal(new TextSpan(29, 1), diagnostic.Span);
        var function = Assert.IsType<FunctionDeclaration>(unit.Declarations[0]);
        var declaration = Assert.IsType<PropertyDeclaration>(Assert.Single(Assert.IsType<BlockFunctionBody>(function.Body).Block.Statements));
        Assert.IsType<TernaryExpression>(declaration.Initializer);
    }

    [Theory]
    // A '?' attached both to the type and to a following ':', '.' or '[' spells
    // '?:', '?.' or '?[', so the type stays non-nullable.
    [InlineData("x as Int?: y")]
    [InlineData("x is Int?: y")]
    public void AttachedElvis_AfterAnOperandType_IsElvisOverANonNullableType(string source)
    {
        var elvis = Assert.IsType<BinaryExpression>(Parse(source));

        Assert.Equal(BinaryOperatorKind.Elvis, elvis.Operator.Kind);
        var type = elvis.Left switch
        {
            AsExpression cast => cast.Type,
            IsExpression check => check.Type,
            _ => throw new Xunit.Sdk.XunitException($"Unexpected left operand {elvis.Left.GetType().Name}"),
        };
        Assert.IsType<SimpleTypeSyntax>(type);
    }

    [Fact]
    public void AttachedSafeCall_AfterACastType_IsASafeCallOnTheCast()
    {
        var member = Assert.IsType<MemberAccessExpression>(Parse("x as Int?.foo"));

        Assert.NotNull(member.QuestionToken);
        Assert.IsType<SimpleTypeSyntax>(Assert.IsType<AsExpression>(member.Target).Type);
    }

    [Fact]
    public void AttachedSafeIndex_AfterACastType_IsASafeIndexOnTheCast()
    {
        var index = Assert.IsType<IndexExpression>(Parse("x as Int?[0]"));

        Assert.NotNull(index.QuestionToken);
        Assert.IsType<SimpleTypeSyntax>(Assert.IsType<AsExpression>(index.Target).Type);
    }

    [Fact]
    public void Ternary_ContinuesAcrossLines_AfterTheQuestionAndBeforeTheColon()
    {
        var statements = ParseBody("let x = c ?\n    1\n    : 2");

        var declaration = Assert.IsType<PropertyDeclaration>(Assert.Single(statements));
        Assert.IsType<TernaryExpression>(declaration.Initializer);
    }

    [Theory]
    // A missing ':' is reported where it was expected.
    [InlineData("func F(c: Bool) = c ? 1", "SILK1012", "Expected ':' after the first branch of a ternary", 23, 0)]
    [InlineData("func F(c: Bool) = c ? 1 2", "SILK1012", "Expected ':' after the first branch of a ternary", 24, 1)]
    // A missing branch is reported where the branch should start.
    [InlineData("func F(c: Bool) = c ? : 2", "SILK1017", "Expected an expression after '?' in a ternary", 22, 1)]
    [InlineData("func F(c: Bool) = c ? 1 :", "SILK1017", "Expected an expression after ':' in a ternary", 25, 0)]
    [InlineData("func F(c: Bool) = c ? 1 : )", "SILK1017", "Expected an expression after ':' in a ternary", 26, 1)]
    public void Error_ReportsWordingAndSpan(string source, string expectedId, string expectedMessage, int start, int length)
    {
        var (_, diagnostics) = ParseUnit(source);

        var diagnostic = diagnostics.First();
        Assert.Equal(expectedId, diagnostic.Descriptor.Id);
        Assert.Equal(expectedMessage, diagnostic.Message);
        Assert.Equal(new TextSpan(start, length), diagnostic.Span);
    }

    [Theory]
    [InlineData("func F(c: Bool) = c ? 1")]
    [InlineData("func F(c: Bool) = c ? : 2")]
    [InlineData("func F(c: Bool) = c ? 1 :")]
    public void Error_IsReportedOnce(string source)
    {
        var (_, diagnostics) = ParseUnit(source);

        Assert.Single(diagnostics);
    }
}
