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
    /// <summary>
    /// Parses an expression using the Pratt parsing algorithm.
    /// </summary>
    /// <remarks>
    /// An error abandons the expression: it is returned as an error expression holding
    /// the tokens consumed up to the error.
    /// </remarks>
    public Expression ParseExpression(int minPrecedence = 0)
    {
        EnsureTokensInitialized();
        var (start, nesting) = (_position, _nesting);
        try
        {
            return ParseExpressionCore(minPrecedence, ExpressionContext.Default);
        }
        catch (AbandonedSyntaxException abandoned)
        {
            _nesting = nesting;
            return new ErrorExpression(SpanFrom(start), abandoned.Message, TokensFrom(start));
        }
    }

    /// <summary>
    /// Core Pratt parser loop: a prefix form, then each infix form from the infix
    /// operator table that binds tighter than <paramref name="minPrecedence"/>.
    /// </summary>
    private Expression ParseExpressionCore(int minPrecedence, in ExpressionContext ctx)
    {
        var outer = EnterNested("expression");
        var start = _position;
        var left = ParsePrefixExpression(ctx);

        while (NextInfixOperator(ctx) is { Parse: { } parse } op && (int)op.Precedence > minPrecedence)
        {
            NestParsed("expression", start);
            var operatorStart = _position;
            left = parse(this, left, op, ctx);
            Debug.Assert(_position > operatorStart, $"The infix form at {string.Join(" ", op.Tokens)} consumed no token.");
        }

        LeaveNested(outer);
        return left;
    }

    /// <summary>
    /// Parses an expression that a body may follow: the condition of if/while/for/when, or
    /// the delegate of a base type. A top-level '{' is the construct's body, not a trailing lambda.
    /// </summary>
    private Expression ParseConditionExpression()
    {
        return ParseExpressionCore((int)Precedence.None, ExpressionContext.Default.AsCondition());
    }

    /// <summary>
    /// The infix operator table's entry at the current token, or <see langword="null"/> when
    /// there is none or the token starts a line that does not continue the one before it.
    /// The entry may be one that ends the expression: an assignment operator or <c>-&gt;</c>.
    /// </summary>
    /// <remarks>
    /// Line continuation is asymmetric, as in Swift: an operator at the end of a line
    /// continues the expression onto the next, but one at the start of a line does not,
    /// so <c>a</c> then <c>+ b</c> on the next line are two statements. The rule is
    /// suppressed inside <c>(</c> and <c>[</c> so multi-line argument lists work. A
    /// <c>.</c>, <c>?.</c>, <c>??</c> or lone <c>?</c> continues the expression from the start
    /// of a line too (<see cref="IsAtLineContinuation"/>), as the <c>:</c> of a ternary does,
    /// unless a <c>.</c> starts the next entry of a <c>when</c>.
    /// </remarks>
    private InfixOperator? NextInfixOperator(in ExpressionContext ctx)
        => CurrentIsSoftTerminator(ctx) && (!IsAtLineContinuation() || !ctx.IsWhenCondition && IsAtEntryWithLeadingDot())
            ? null
            : MatchInfixOperator();

    /// <summary>
    /// Whether the current token, at the start of a line, continues the expression before
    /// it: a <c>.</c>, <c>?.</c> or <c>??</c>, or a lone <c>?</c>, which starts the branches of a
    /// ternary. The <c>.</c> of a range operator continues nothing.
    /// </summary>
    private bool IsAtLineContinuation()
        => MatchInfixOperator() is { Tokens: [TokenKind.Dot or TokenKind.QuestionDot or TokenKind.QuestionQuestion or TokenKind.Question] };

    /// <summary>
    /// Whether the current token, at the start of a line, is the <c>.</c> of a member that starts a
    /// <c>when</c> entry, as in <c>.Monday -> 1</c>: its line leads to a <c>-></c> outside any brackets. A
    /// line that ends in a <c>,</c> goes on, and so does one whose <c>-></c> starts the next. Nothing
    /// but an entry has a <c>-></c> there, so where the line is not in a <c>when</c>, this is false or the
    /// <c>-></c> is an error anyway.
    /// </summary>
    private bool IsAtEntryWithLeadingDot()
    {
        if (!Check(TokenKind.Dot))
            return false;

        var open = new Stack<TokenKind>();
        for (var offset = 1; ; offset++)
        {
            var kind = Peek(offset).Kind;
            if (open.Count == 0)
            {
                if (IsArrowNext(offset))
                    return true;
                if (kind == TokenKind.Semicolon || (IsAtStartOfLine(offset) && Peek(offset - 1).Kind != TokenKind.Comma))
                    return false;
            }

            if (CloserOf(kind) is { } closer)
                open.Push(closer);
            else if (open.TryPeek(out var awaited) && awaited == kind)
                open.Pop();
            else if (kind is TokenKind.EndOfFile or TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace or TokenKind.InterpolationEnd)
                return false;
        }
    }

    /// <summary>
    /// Parses a prefix unary operator and its operand, or a primary expression. The
    /// operand is parsed at <see cref="Precedence.Prefix"/>, so call, member access and
    /// index bind to it: <c>-foo()</c> is <c>-(foo())</c>.
    /// </summary>
    private Expression ParsePrefixExpression(in ExpressionContext ctx)
    {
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

        // Loops are statements, so a loop or a label here is an error.
        if (IsLoopKeyword(kind) || IsAtLabel())
            throw LoopInExpressionPosition();

        // A token added here must also be added to IsExpressionStart.
        return kind switch
        {
            // Literals
            TokenKind.IntegerLiteral or TokenKind.LongLiteral or
            TokenKind.FloatLiteral or TokenKind.DoubleLiteral or
            TokenKind.CharacterLiteral or TokenKind.RawStringLiteral or
            TokenKind.TrueKeyword or TokenKind.FalseKeyword or TokenKind.NullKeyword
                => ParseLiteralExpression(),

            // String literals
            TokenKind.StringStart => ParseStringExpression(),

            // Control flow expressions
            TokenKind.IfKeyword => ParseIfExpression(),
            TokenKind.WhenKeyword => ParseWhenExpression(),
            TokenKind.TryKeyword => ParseTryExpression(),

            // Jump expressions
            TokenKind.ReturnKeyword => ParseReturnExpression(ctx),
            TokenKind.BreakKeyword => ParseBreakExpression(),
            TokenKind.ContinueKeyword => ParseContinueExpression(),
            TokenKind.ThrowKeyword => ParseThrowExpression(),

            // Self/super expressions
            TokenKind.SelfKeyword => ParseSelfExpression(),
            TokenKind.SuperKeyword => ParseSuperExpression(),

            // Object literal expression
            TokenKind.ObjectKeyword => ParseObjectLiteralExpression(),

            // Stackalloc expression
            TokenKind.StackallocKeyword => ParseStackallocExpression(),

            // Key path expression
            TokenKind.Backslash => ParseKeyPathExpression(),

            // Lambda/block expression
            TokenKind.OpenBrace => ParseLambdaOrBlockExpression(),

            // Identifier
            _ when IsAtIdentifier() => ParseIdentifierExpression(ctx),

            // Member of the expected type. Two dots are those of a range without its start.
            TokenKind.Dot when Peek(1).Kind != TokenKind.Dot => ParseImplicitMemberExpression(ctx),

            // Parenthesized expression
            TokenKind.OpenParen => ParseParenthesizedOrGroupedExpression(ctx),

            _ => throw Error(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent())
        };
    }

    /// <summary>
    /// Builds a single token for a non-interpolated string literal whose span covers
    /// both quotes, so diagnostics on the literal point at its opening quote.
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
        var startToken = Advance(); // StringStart

        // Check if it's an empty string
        if (Check(TokenKind.StringEnd))
        {
            var endToken = Advance();
            return new LiteralExpression(MergeStringTokens(startToken, endToken, ""), LiteralKind.String, "");
        }

        // Simple string: StringStart + StringContent + StringEnd
        if (Check(TokenKind.StringContent) && Peek(1).Kind == TokenKind.StringEnd)
        {
            var contentToken = Advance();
            var endToken = Advance();
            return new LiteralExpression(
                MergeStringTokens(startToken, endToken, contentToken.Value), LiteralKind.String, contentToken.Value);
        }

        // Interpolated string: StringStart + (StringContent | InterpolatedIdentifier | InterpolationStart...InterpolationEnd)* + StringEnd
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
                    // Simple $identifier interpolation
                    var identToken = Advance();
                    var identExpr = new IdentifierExpression(identToken, typeArguments: null);
                    parts.Add(new InterpolatedStringInterpolation(null, identExpr, null));
                    break;

                case TokenKind.InterpolationStart:
                    // Complex ${expression} interpolation
                    var interpStart = Advance();
                    var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
                    var interpEnd = Expect(TokenKind.InterpolationEnd);
                    parts.Add(new InterpolatedStringInterpolation(interpStart, expr, interpEnd));
                    break;

                default:
                    throw Error(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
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

    /// <summary>
    /// Parses the branches of a ternary <c>condition ? whenTrue : whenFalse</c>. The
    /// first branch extends to the <c>:</c>; the second binds like the ternary's right
    /// operand, so <c>a ? b : c ? d : e</c> is <c>a ? b : (c ? d : e)</c>.
    /// </summary>
    private TernaryExpression ParseTernaryExpression(Expression condition, InfixOperator op, in ExpressionContext ctx)
    {
        var questionToken = Advance(); // ?
        var whenTrue = ParseTernaryBranch(questionToken, (int)Precedence.None, ctx);
        var colonToken = ExpectAfter(TokenKind.Colon, "the first branch of a ternary");
        var whenFalse = ParseTernaryBranch(colonToken, op.RightOperandPrecedence, ctx);
        return new TernaryExpression(condition, questionToken, whenTrue, colonToken, whenFalse);
    }

    private Expression ParseTernaryBranch(Token after, int minPrecedence, in ExpressionContext ctx)
    {
        if (!CanStartExpression())
            throw Error(DiagnosticDescriptors.Parser.ExpectedTernaryBranch, TokenSpelling.Of(after.Kind));

        return ParseExpressionCore(minPrecedence, ctx);
    }

    /// <summary>
    /// Whether the current token can begin an expression: an identifier or another token that
    /// does (<see cref="IsExpressionStart"/>).
    /// </summary>
    private bool CanStartExpression() => IsAtIdentifier() || IsExpressionStart(Current.Kind);

    /// <summary>
    /// Whether a token of <paramref name="kind"/>, which is no identifier, can begin an
    /// expression: a prefix operator or any token <see cref="ParsePrimaryExpression"/> accepts.
    /// Keep it in step with <see cref="ParsePrefixExpression"/> and <see cref="ParsePrimaryExpression"/>.
    /// A loop keyword is included: no expression is a loop, but a loop where one is
    /// expected is reported once, at its keyword, and abandons the statement.
    /// </summary>
    internal static bool IsExpressionStart(TokenKind kind) => kind is
        TokenKind.Plus or TokenKind.Minus or TokenKind.Bang or
        TokenKind.IntegerLiteral or TokenKind.LongLiteral or TokenKind.FloatLiteral or TokenKind.DoubleLiteral or
        TokenKind.CharacterLiteral or TokenKind.RawStringLiteral or TokenKind.StringStart or
        TokenKind.TrueKeyword or TokenKind.FalseKeyword or TokenKind.NullKeyword or
        TokenKind.IfKeyword or TokenKind.WhenKeyword or TokenKind.TryKeyword or
        TokenKind.ReturnKeyword or TokenKind.BreakKeyword or TokenKind.ContinueKeyword or TokenKind.ThrowKeyword or
        TokenKind.ForKeyword or TokenKind.WhileKeyword or TokenKind.DoKeyword or
        TokenKind.SelfKeyword or TokenKind.SuperKeyword or TokenKind.ObjectKeyword or TokenKind.StackallocKeyword or
        TokenKind.Backslash or TokenKind.OpenBrace or TokenKind.OpenParen or TokenKind.Dot;

    /// <summary>
    /// Reports a loop, labeled or not, or a label with no loop, where an expression is
    /// expected: loops are statements. A loop is reported at its keyword, a label with no
    /// loop at the token that follows it.
    /// </summary>
    private AbandonedSyntaxException LoopInExpressionPosition()
    {
        if (IsAtLabel())
        {
            Advance(); // identifier
            Advance(); // @
            if (!IsLoopKeyword(Current.Kind))
                return Error(DiagnosticDescriptors.Parser.ExpectedLoopAfterLabel, DescribeCurrent());
        }

        return Error(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
    }

    private UnaryExpression ParsePostfixUnary(UnaryOperatorKind kind, Expression operand, InfixOperator op)
        => new(kind, operand, AdvanceTokens(op.Tokens.Length), isPostfix: true);

    private Expression ParseMemberAccess(Expression target, in ExpressionContext ctx)
    {
        var operatorToken = Advance(); // . or ?.
        var (memberName, typeArguments) = ParseNameAfterDot(ctx);
        return ParseTrailingLambdaOf(new MemberAccessExpression(target, operatorToken, memberName, typeArguments), ctx);
    }

    /// <summary>
    /// Parses a member of the expected type, <c>.Monday</c>. The arguments of a call follow it as
    /// they follow any callee.
    /// </summary>
    private Expression ParseImplicitMemberExpression(in ExpressionContext ctx)
    {
        var dot = Advance(); // .
        var (memberName, typeArguments) = ParseNameAfterDot(ctx);
        return ParseTrailingLambdaOf(new ImplicitMemberExpression(dot, memberName, typeArguments), ctx);
    }

    private (Token MemberName, TypeArgumentList? TypeArguments) ParseNameAfterDot(in ExpressionContext ctx)
    {
        var memberName = ExpectMemberName(DiagnosticDescriptors.Parser.ExpectedName, "member");
        return (memberName, IsAtTypeArguments(ctx) ? ParseTypeArgumentList() : null);
    }

    /// <summary>
    /// Parses the trailing lambda after <paramref name="member"/>, as in <c>obj.method { ... }</c>, or
    /// returns <paramref name="member"/> if it has none or a top-level <c>{</c> opens a body here (see
    /// <see cref="ExpressionContext"/>).
    /// </summary>
    private Expression ParseTrailingLambdaOf(MemberExpression member, in ExpressionContext ctx)
        => !ctx.IsTrailingLambdaSuppressed && Check(TokenKind.OpenBrace) ? ParseTrailingLambdaCall(member) : member;

    private Expression ParseCallExpression(Expression callee, in ExpressionContext ctx)
    {
        var openParen = Advance(); // (
        var inner = ctx.EnteringBrackets();
        var arguments = ParseArgumentList(TokenKind.CloseParen, inner);
        var closeParen = Expect(TokenKind.CloseParen);

        // Check for trailing lambda
        // Suppressed where a top-level '{' opens a body (see ExpressionContext).
        LambdaExpression? trailingLambda = null;
        if (!ctx.IsTrailingLambdaSuppressed && Check(TokenKind.OpenBrace))
        {
            trailingLambda = ParseLambdaOrBlockExpression() as LambdaExpression;
        }

        return new CallExpression(callee, openParen, arguments, closeParen, trailingLambda);
    }

    private Expression ParseTrailingLambdaCall(Expression callee)
    {
        // Call with only trailing lambda (no parentheses): foo { ... }
        var trailingLambda = ParseLambdaOrBlockExpression() as LambdaExpression;

        // Create synthetic tokens for paren positions using the callee's span end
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

    /// <summary>
    /// Parses one or more arguments, each with <paramref name="parse"/>, separated by commas.
    /// </summary>
    private SeparatedList<Argument> ParseSeparated(ArgumentParser parse, in ExpressionContext ctx)
    {
        var items = ImmutableArray.CreateBuilder<Argument>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        items.Add(parse(ctx));

        while (Check(TokenKind.Comma))
        {
            separators.Add(Advance()); // ,
            items.Add(parse(ctx));
        }

        return new SeparatedList<Argument>(items.ToImmutable(), separators.ToImmutable());
    }

    /// <summary>
    /// Parses an argument without a name, the only kind there is between <c>[</c> and <c>]</c>.
    /// </summary>
    private Argument ParsePositionalArgument(in ExpressionContext ctx)
        => new(name: null, colon: null, ampersand: null, ParseExpressionCore((int)Precedence.None, ctx));

    /// <summary>
    /// Parses an argument of a call: a value, or a variable after <c>&amp;</c>, either of which may
    /// have a name.
    /// </summary>
    private Argument ParseArgument(in ExpressionContext ctx)
    {
        // Check for named argument: identifier + colon
        var isNamed = IsIdentifier(Current.Kind) && Peek(1).Kind == TokenKind.Colon;
        Token? name = isNamed ? Advance() : null;
        Token? colon = isNamed ? Advance() : null;
        return Check(TokenKind.Ampersand)
            ? new Argument(name, colon, Advance(), ParsePostfixExpression(ctx))
            : new Argument(name, colon, ampersand: null, ParseExpressionCore((int)Precedence.None, ctx));
    }

    /// <summary>
    /// Parses an expression without prefix or infix operators, the only kind there is after <c>&amp;</c>.
    /// </summary>
    private Expression ParsePostfixExpression(in ExpressionContext ctx)
        => MatchPrefixOperator() is null
            ? ParseExpressionCore((int)Precedence.Prefix, ctx)
            : throw Error(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());

    private RangeExpression ParseRangeExpression(Expression start, InfixOperator op, in ExpressionContext ctx)
    {
        var tokens = AdvanceTokens(op.Tokens.Length); // . . (. or <)
        var end = ParseExpressionCore(op.RightOperandPrecedence, ctx);
        return new RangeExpression(start, tokens, tokens[^1].Kind == TokenKind.LessThan, end);
    }

    private Expression ParseIsExpression(Expression expression, bool negated, in ExpressionContext ctx)
    {
        Token? bangToken = null;
        if (negated)
            bangToken = Advance(); // !

        var isKeyword = Advance(); // is
        var type = ParseOperandType(ctx);
        return new IsExpression(expression, bangToken, isKeyword, type);
    }

    private Expression ParseAsExpression(Expression expression, in ExpressionContext ctx)
    {
        var asKeyword = Advance(); // as
        // 'as?' is written with the '?' against 'as'.
        Token? questionToken = null;
        if (Check(TokenKind.Question) && IsAttachedToPrevious())
            questionToken = Advance(); // ?

        var type = ParseOperandType(ctx);
        return new AsExpression(expression, asKeyword, questionToken, type);
    }

    private InExpression ParseInExpression(Expression element, InfixOperator op, in ExpressionContext ctx)
    {
        Token? bangToken = null;
        if (op.Tokens[0] == TokenKind.Bang)
            bangToken = Advance(); // !

        var inKeyword = Advance(); // in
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
    /// Parses a name, with its type arguments if it has any. The call with only a trailing
    /// lambda that may follow type arguments, <c>Apply&lt;Int&gt; { it }</c>, is parsed here too.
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
