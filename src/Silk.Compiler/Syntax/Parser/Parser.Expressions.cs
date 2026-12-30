using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>Parses an expression on its own. One with an error is returned as an error expression.</summary>
    public Expression ParseExpression(int minPrecedence = 0)
    {
        var (start, nesting) = (_tokens.Position, _nesting);
        try
        {
            return ParseExpressionCore(minPrecedence, ExpressionContext.Default);
        }
        catch (AbandonedSyntaxException abandoned)
        {
            _nesting = nesting;
            Report(abandoned.Error, _tokens.SpanFrom(start).Start);
            return new ErrorExpression(_tokens.SpanFrom(start), abandoned.Message, _tokens.TokensFrom(start));
        }
    }

    /// <summary>
    /// Parses a prefix form, then each infix form that binds tighter than <paramref name="minPrecedence"/>.
    /// </summary>
    private Expression ParseExpressionCore(int minPrecedence, in ExpressionContext ctx)
    {
        var outer = EnterNested("expression");
        var start = _tokens.Position;
        var left = ParsePrefixExpression(ctx);

        while (NextInfixOperator(ctx) is { Parse: { } parse } op && (int)op.Precedence > minPrecedence)
        {
            NestParsed("expression", start);
            var operatorStart = _tokens.Position;
            left = parse(this, left, op, ctx);
            Debug.Assert(_tokens.Position > operatorStart, $"The infix form at {string.Join(" ", op.Tokens)} consumed no token.");
        }

        LeaveNested(outer);
        return left;
    }

    /// <summary>
    /// Parses an expression that a body may follow, such as a condition. A <c>{</c> after it starts the body and not a
    /// trailing lambda.
    /// </summary>
    private Expression ParseConditionExpression()
    {
        return ParseExpressionCore((int)Precedence.None, ExpressionContext.Default.AsCondition());
    }

    /// <summary>
    /// Gets the operator that continues the expression, or one that ends it, such as <c>=</c>. Outside brackets, an
    /// operator at the start of a line does neither, except for those of <see cref="IsAtLineContinuation"/>.
    /// </summary>
    private InfixOperator? NextInfixOperator(in ExpressionContext ctx)
        => CurrentIsSoftTerminator(ctx) && (!IsAtLineContinuation() || IsAtEntryWithLeadingDot())
            ? null
            : MatchInfixOperator();

    /// <summary>
    /// Whether the token continues the expression even at the start of a line: a <c>.</c>, <c>?.</c>, <c>??</c>, or the
    /// <c>?</c> of a ternary.
    /// </summary>
    private bool IsAtLineContinuation()
        => MatchInfixOperator() is { Tokens: [TokenKind.Dot or TokenKind.QuestionDot or TokenKind.QuestionQuestion or TokenKind.Question] };

    /// <summary>
    /// Parses a prefix operator with its operand, or a primary expression. Calls bind tighter: <c>-foo()</c> is
    /// <c>-(foo())</c>.
    /// </summary>
    private Expression ParsePrefixExpression(in ExpressionContext ctx)
    {
        // The first token of each prefix operator must also be in IsExpressionStart.
        if (MatchPrefixOperator() is not { } op)
            return ParsePrimaryExpression(ctx);

        var tokens = AdvanceTokens(op.TokenSequence.Length);
        var operand = ParseExpressionCore((int)Precedence.Prefix, ctx);
        return new UnaryExpression(op.Kind, operand, tokens, isPostfix: false);
    }

    private ImmutableArray<Token> AdvanceTokens(int count)
    {
        var tokens = ImmutableArray.CreateBuilder<Token>(count);
        for (var i = 0; i < count; i++)
            tokens.Add(Advance());
        return tokens.MoveToImmutable();
    }

    private Expression ParsePrimaryExpression(in ExpressionContext ctx)
    {
        var kind = Current.Kind;

        // A loop is a statement, so one here is an error.
        if (Keywords.StartsLoop(kind) || IsAtLabel())
            throw LoopInExpressionPosition();

        // A keyword added here must also be added to Keywords, and any other token to IsExpressionStart.
        return kind switch
        {
            TokenKind.IntegerLiteral or TokenKind.LongLiteral or
            TokenKind.FloatLiteral or TokenKind.DoubleLiteral or
            TokenKind.CharacterLiteral or TokenKind.RawStringLiteral or
            TokenKind.TrueKeyword or TokenKind.FalseKeyword or TokenKind.NullKeyword
                => ParseLiteralExpression(),

            TokenKind.StringStart => ParseStringExpression(),

            TokenKind.IfKeyword => ParseIfExpression(),
            TokenKind.WhenKeyword => ParseWhenExpression(),
            TokenKind.TryKeyword => ParseTryExpression(),

            TokenKind.ReturnKeyword => ParseReturnExpression(ctx),
            TokenKind.BreakKeyword => ParseBreakExpression(),
            TokenKind.ContinueKeyword => ParseContinueExpression(),
            TokenKind.ThrowKeyword => ParseThrowExpression(ctx),

            TokenKind.SelfKeyword => ParseSelfExpression(),
            TokenKind.SuperKeyword => ParseSuperExpression(),

            TokenKind.ObjectKeyword => ParseObjectLiteralExpression(),

            TokenKind.StackallocKeyword => ParseStackallocExpression(),

            TokenKind.Backslash => ParseKeyPathExpression(),

            TokenKind.OpenBrace => ParseLambdaOrBlockExpression(),

            _ when IsAtIdentifier() => ParseIdentifierExpression(ctx),

            // Two dots are those of a range without its start.
            TokenKind.Dot when Peek(1).Kind != TokenKind.Dot => ParseImplicitMemberExpression(ctx),

            TokenKind.OpenParen => ParseParenthesizedOrGroupedExpression(ctx),

            _ => throw Expected(DiagnosticDescriptors.Parser.ExpectedToken, "expression")
        };
    }

    /// <summary>
    /// Makes one token of a string without interpolations. It covers both quotes, so that an error points at the
    /// opening one.
    /// </summary>
    private static Token MergeStringTokens(Token startToken, Token endToken, object? value)
        => new(
            TokenKind.StringContent,
            TextSpan.FromBounds(startToken.Span.Start, endToken.Span.End),
            value,
            startToken.LeadingTrivia,
            endToken.TrailingTrivia);

    private Expression ParseStringExpression()
    {
        var startToken = Advance();

        if (Check(TokenKind.StringEnd))
        {
            var endToken = Advance();
            return new LiteralExpression(MergeStringTokens(startToken, endToken, ""), LiteralKind.String, "");
        }

        if (Check(TokenKind.StringContent) && Peek(1).Kind == TokenKind.StringEnd)
        {
            var contentToken = Advance();
            var endToken = Advance();
            return new LiteralExpression(
                MergeStringTokens(startToken, endToken, contentToken.Value), LiteralKind.String, contentToken.Value);
        }

        var parts = ImmutableArray.CreateBuilder<InterpolatedStringPart>();

        while (!Check(TokenKind.StringEnd) && !IsAtEnd)
        {
            switch (Current.Kind)
            {
                case TokenKind.StringContent:
                    var textToken = Advance();
                    parts.Add(new InterpolatedStringText(textToken));
                    break;

                case TokenKind.InterpolatedIdentifier:
                    // The name is never a variable 'self', because that needs backticks.
                    var identToken = Advance();
                    Expression named = identToken.Value is "self"
                        ? new SelfExpression(identToken, atToken: null, label: null)
                        : new IdentifierExpression(identToken, typeArguments: null);
                    parts.Add(new InterpolatedStringInterpolation(null, named, null));
                    break;

                case TokenKind.InterpolationStart:
                    var interpStart = Advance();
                    var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
                    var interpEnd = Expect(TokenKind.InterpolationEnd);
                    parts.Add(new InterpolatedStringInterpolation(interpStart, expr, interpEnd));
                    break;

                default:
                    throw Expected(DiagnosticDescriptors.Parser.ExpectedToken, "expression");
            }
        }

        var stringEnd = Expect(TokenKind.StringEnd);
        return new InterpolatedStringExpression(startToken, parts.ToImmutable(), stringEnd);
    }

    private BinaryExpression ParseBinaryExpression(Expression left, BinaryOperatorKind kind, InfixOperator op, in ExpressionContext ctx)
    {
        var tokens = AdvanceTokens(op.Tokens.Length);
        var binaryOperator = new BinaryOperator(kind, TextSpan.FromBounds(tokens[0].Span.Start, tokens[^1].Span.End), tokens);
        var right = ParseExpressionCore(op.RightOperandPrecedence, ctx);
        return new BinaryExpression(left, binaryOperator, right);
    }

    /// <summary>Parses the branches of a ternary. <c>a ? b : c ? d : e</c> is <c>a ? b : (c ? d : e)</c>.</summary>
    private TernaryExpression ParseTernaryExpression(Expression condition, InfixOperator op, in ExpressionContext ctx)
    {
        var questionToken = Advance();
        var whenTrue = ParseTernaryBranch(questionToken, (int)Precedence.None, ctx);
        var colonToken = ExpectAfter(TokenKind.Colon, "the first branch of a ternary");
        var whenFalse = ParseTernaryBranch(colonToken, op.RightOperandPrecedence, ctx);
        return new TernaryExpression(condition, questionToken, whenTrue, colonToken, whenFalse);
    }

    private Expression ParseTernaryBranch(Token after, int minPrecedence, in ExpressionContext ctx)
    {
        if (!CanStartExpression())
            throw Expected(DiagnosticDescriptors.Parser.ExpectedTernaryBranch, TokenSpelling.Of(after.Kind));

        return ParseExpressionCore(minPrecedence, ctx);
    }

    private bool CanStartExpression() => IsAtIdentifier() || IsExpressionStart(Current.Kind);

    /// <summary>
    /// Whether a token that is no name can start an expression. A loop is none, but counts, so that it is reported
    /// once, at its keyword.
    /// </summary>
    internal static bool IsExpressionStart(TokenKind kind) => Keywords.StartsExpression(kind) || Keywords.StartsLoop(kind) || kind is
        TokenKind.Plus or TokenKind.Minus or TokenKind.Bang or
        TokenKind.IntegerLiteral or TokenKind.LongLiteral or TokenKind.FloatLiteral or TokenKind.DoubleLiteral or
        TokenKind.CharacterLiteral or TokenKind.RawStringLiteral or TokenKind.StringStart or
        TokenKind.Backslash or TokenKind.OpenBrace or TokenKind.OpenParen or TokenKind.Dot;

    /// <summary>Creates the error for a loop where an expression is due, or for a label without a loop.</summary>
    private AbandonedSyntaxException LoopInExpressionPosition()
    {
        if (IsAtLabel())
        {
            Advance(); // identifier
            Advance(); // @
            if (!Keywords.StartsLoop(Current.Kind))
                return Expected(DiagnosticDescriptors.Parser.ExpectedLoopAfterLabel);
        }

        return Expected(DiagnosticDescriptors.Parser.ExpectedToken, "expression");
    }

    private UnaryExpression ParsePostfixUnary(UnaryOperatorKind kind, Expression operand, InfixOperator op)
        => new(kind, operand, AdvanceTokens(op.Tokens.Length), isPostfix: true);

    private Expression ParseMemberAccess(Expression target, in ExpressionContext ctx)
    {
        var operatorToken = Advance(); // . or ?.
        var (memberName, typeArguments) = ParseNameAfterDot(ctx);
        return ParseTrailingLambdaOf(new MemberAccessExpression(target, operatorToken, memberName, typeArguments), ctx);
    }

    private Expression ParseImplicitMemberExpression(in ExpressionContext ctx)
    {
        var dot = Advance();
        var (memberName, typeArguments) = ParseNameAfterDot(ctx);
        return ParseTrailingLambdaOf(new ImplicitMemberExpression(dot, memberName, typeArguments), ctx);
    }

    private (Token MemberName, TypeArgumentList? TypeArguments) ParseNameAfterDot(in ExpressionContext ctx)
    {
        var memberName = ExpectMemberName(DiagnosticDescriptors.Parser.ExpectedName, "member");
        return (memberName, IsAtTypeArguments(ctx) ? ParseTypeArgumentList() : null);
    }

    /// <summary>
    /// Parses the trailing lambda of <paramref name="member"/>, as in <c>obj.method { ... }</c>, if it has one.
    /// </summary>
    private Expression ParseTrailingLambdaOf(MemberExpression member, in ExpressionContext ctx)
        => !ctx.IsTrailingLambdaSuppressed && Check(TokenKind.OpenBrace) ? ParseTrailingLambdaCall(member) : member;

    private Expression ParseCallExpression(Expression callee, in ExpressionContext ctx)
    {
        var openParen = Advance();
        var inner = ctx.EnteringBrackets();
        var arguments = ParseArgumentList(TokenKind.CloseParen, inner);
        var closeParen = Expect(TokenKind.CloseParen);

        LambdaExpression? trailingLambda = null;
        if (!ctx.IsTrailingLambdaSuppressed && Check(TokenKind.OpenBrace))
        {
            trailingLambda = ParseLambdaOrBlockExpression() as LambdaExpression;
        }

        return new CallExpression(callee, openParen, arguments, closeParen, trailingLambda);
    }

    private Expression ParseTrailingLambdaCall(Expression callee)
    {
        var trailingLambda = ParseLambdaOrBlockExpression() as LambdaExpression;

        // There are no parentheses, so empty tokens after the callee take their place.
        var syntheticToken = new Token(TokenKind.OpenParen, new TextSpan(callee.Span.End, 0), null,
            [], []);

        return new CallExpression(
            callee,
            syntheticToken, // synthetic open paren
            SeparatedList<Argument>.Empty,
            syntheticToken, // synthetic close paren
            trailingLambda);
    }

    private Expression ParseIndexExpression(Expression target, in ExpressionContext ctx)
    {
        var openBracket = Advance(); // [ or ?[
        var inner = ctx.EnteringBrackets();
        var arguments = ParseSeparated(ParsePositionalArgument, inner);
        var closeBracket = Expect(TokenKind.CloseBracket);
        return new IndexExpression(target, openBracket, arguments, closeBracket);
    }

    private SeparatedList<Argument> ParseArgumentList(TokenKind endToken, in ExpressionContext ctx)
        => Check(endToken) ? SeparatedList<Argument>.Empty : ParseSeparated(ParseArgument, ctx);

    private delegate Argument ArgumentParser(in ExpressionContext ctx);

    private SeparatedList<Argument> ParseSeparated(ArgumentParser parse, in ExpressionContext ctx)
    {
        var items = ImmutableArray.CreateBuilder<Argument>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        items.Add(parse(ctx));

        while (Check(TokenKind.Comma))
        {
            separators.Add(Advance());
            items.Add(parse(ctx));
        }

        return new SeparatedList<Argument>(items.ToImmutable(), separators.ToImmutable());
    }

    private Argument ParsePositionalArgument(in ExpressionContext ctx)
        => new(name: null, colon: null, ampersand: null, ParseExpressionCore((int)Precedence.None, ctx));

    private Argument ParseArgument(in ExpressionContext ctx)
    {
        var isNamed = IsIdentifier(Current.Kind) && Peek(1).Kind == TokenKind.Colon;
        Token? name = isNamed ? Advance() : null;
        Token? colon = isNamed ? Advance() : null;
        return Check(TokenKind.Ampersand)
            ? new Argument(name, colon, Advance(), ParsePostfixExpression(ctx))
            : new Argument(name, colon, ampersand: null, ParseExpressionCore((int)Precedence.None, ctx));
    }

    /// <summary>
    /// Parses an expression without prefix or infix operators, the only kind that <c>&amp;</c> takes.
    /// </summary>
    private Expression ParsePostfixExpression(in ExpressionContext ctx)
        => MatchPrefixOperator() is null
            ? ParseExpressionCore((int)Precedence.Prefix, ctx)
            : throw Expected(DiagnosticDescriptors.Parser.ExpectedToken, "expression");

    private RangeExpression ParseRangeExpression(Expression start, InfixOperator op, in ExpressionContext ctx)
    {
        var tokens = AdvanceTokens(op.Tokens.Length); // . . (. or <)
        var end = ParseExpressionCore(op.RightOperandPrecedence, ctx);
        return new RangeExpression(start, tokens, tokens[^1].Kind == TokenKind.LessThan, end);
    }

    /// <summary>
    /// Parses <c>is T</c> or <c>!is T</c>. An operator that binds tighter can't follow, as in <c>a is T + b</c>.
    /// </summary>
    private Expression ParseIsExpression(Expression expression, bool negated, in ExpressionContext ctx)
    {
        Token? bangToken = null;
        if (negated)
            bangToken = Advance();

        var isKeyword = Advance();
        var type = ParseFullTypeSyntax();
        if (NextInfixOperator(ctx) is { Precedence: > Precedence.TypeCheck } op)
        {
            var spelling = TextSpan.FromBounds(Current.Span.Start, Peek(op.Tokens.Length - 1).Span.End);
            throw Error(DiagnosticDescriptors.Parser.ExpectedToken, "end of expression", $"'{_source.GetText(spelling)}'");
        }

        return new IsExpression(expression, bangToken, isKeyword, type);
    }

    private Expression ParseAsExpression(Expression expression)
    {
        var asKeyword = Advance();
        // In 'as?', nothing is between the two.
        Token? questionToken = null;
        if (Check(TokenKind.Question) && IsAttachedToPrevious())
            questionToken = Advance();

        var type = ParseFullTypeSyntax();
        return new AsExpression(expression, asKeyword, questionToken, type);
    }

    private InExpression ParseInExpression(Expression element, InfixOperator op, in ExpressionContext ctx)
    {
        Token? bangToken = null;
        if (op.Tokens[0] == TokenKind.Bang)
            bangToken = Advance();

        var inKeyword = Advance();
        var container = ParseExpressionCore(op.RightOperandPrecedence, ctx);
        return new InExpression(element, bangToken, inKeyword, container);
    }

    private Expression ParseLiteralExpression()
    {
        var token = Advance();
        var (kind, value) = token.Kind switch
        {
            TokenKind.IntegerLiteral => (LiteralKind.Integer, token.Value),
            TokenKind.LongLiteral => (LiteralKind.Long, token.Value),
            TokenKind.FloatLiteral => (LiteralKind.Float, token.Value),
            TokenKind.DoubleLiteral => (LiteralKind.Double, token.Value),
            TokenKind.CharacterLiteral => (LiteralKind.Character, token.Value),
            TokenKind.StringLiteral => (LiteralKind.String, token.Value),
            TokenKind.RawStringLiteral => (LiteralKind.RawString, token.Value),
            TokenKind.TrueKeyword => (LiteralKind.True, (object?)true),
            TokenKind.FalseKeyword => (LiteralKind.False, (object?)false),
            TokenKind.NullKeyword => (LiteralKind.Null, null),
            _ => throw new UnreachableException($"Token kind {token.Kind} is not a literal."),
        };

        return new LiteralExpression(token, kind, value);
    }

    /// <summary>
    /// Parses a name with its type arguments. After those, a trailing lambda is parsed here too:
    /// <c>Apply&lt;Int&gt; { it }</c>.
    /// </summary>
    private Expression ParseIdentifierExpression(in ExpressionContext ctx)
    {
        var token = Advance();
        if (!IsAtTypeArguments(ctx))
            return new IdentifierExpression(token, typeArguments: null);

        var generic = new IdentifierExpression(token, ParseTypeArgumentList());
        return Check(TokenKind.OpenBrace) ? ParseTrailingLambdaCall(generic) : generic;
    }

    private Expression ParseParenthesizedOrGroupedExpression(in ExpressionContext ctx)
    {
        var openParen = Advance();
        var inner = ctx.EnteringBrackets();
        var expression = ParseExpressionCore((int)Precedence.None, inner);
        var closeParen = Expect(TokenKind.CloseParen);
        return new ParenthesizedExpression(openParen, expression, closeParen);
    }
}
