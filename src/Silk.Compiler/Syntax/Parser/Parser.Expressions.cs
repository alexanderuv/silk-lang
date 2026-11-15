using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// Parses an expression using the Pratt parsing algorithm.
    /// </summary>
    public Expression ParseExpression(int minPrecedence = 0)
    {
        EnsureTokensInitialized();
        return ParseExpressionCore(minPrecedence, ExpressionContext.Default);
    }

    /// <summary>
    /// Core Pratt parser loop: a prefix form, then each infix form from the infix
    /// operator table that binds tighter than <paramref name="minPrecedence"/>.
    /// </summary>
    private Expression ParseExpressionCore(int minPrecedence, in ExpressionContext ctx)
    {
        var left = ParsePrefixExpression(ctx);

        while (NextInfixOperator(ctx) is { Parse: { } parse } op && (int)op.Precedence > minPrecedence)
        {
            var start = _position;
            left = parse(this, left, op, ctx);
            Debug.Assert(_position > start, $"The infix form at {string.Join(" ", op.Tokens)} consumed no token.");
        }

        return left;
    }

    /// <summary>
    /// Parses an expression in a condition context (if/while/for/when).
    /// A top-level '{' is the construct's body, not a trailing lambda.
    /// </summary>
    private Expression ParseConditionExpression()
    {
        return ParseExpressionCore((int)Precedence.None, ExpressionContext.Default.AsCondition());
    }

    /// <summary>
    /// The infix operator that may continue the expression at the current token, or
    /// <see langword="null"/> when none does.
    /// </summary>
    /// <remarks>
    /// Line continuation is asymmetric, as in Swift: an operator at the end of a line
    /// continues the expression onto the next, but one at the start of a line does not,
    /// so <c>a</c> then <c>+ b</c> on the next line are two statements. The rule is
    /// suppressed inside <c>(</c> and <c>[</c> so multi-line argument lists work. No
    /// statement starts with a lone <c>?</c>, so one at the start of a line continues
    /// the expression as a ternary, as a <c>:</c> on a new line does.
    /// </remarks>
    private InfixOperator? NextInfixOperator(in ExpressionContext ctx)
    {
        if (CurrentIsSoftTerminator(ctx) && Current.Kind != TokenKind.Question)
            return null;

        return MatchInfixOperator();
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

        // Loops are statements, so a loop or a label here is an error (see
        // ParseLoopInExpressionPosition).
        if (IsLoopKeyword(kind) || IsAtLabel())
            return ParseLoopInExpressionPosition(ctx);

        // A token added here must also be added to CanStartExpression.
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
            TokenKind.Identifier => ParseIdentifierExpression(),

            // Parenthesized expression
            TokenKind.OpenParen => ParseParenthesizedOrGroupedExpression(ctx),

            _ => CreateErrorExpression()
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
                    var identExpr = new IdentifierExpression(identToken);
                    parts.Add(new InterpolatedStringInterpolation(null, identExpr, null));
                    break;

                case TokenKind.InterpolationStart:
                    // Complex ${expression} interpolation
                    var interpStart = Advance();
                    var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
                    var skippedReported = SkipToInterpolationEnd();
                    var interpEnd = Check(TokenKind.InterpolationEnd) ? TakeExpected(TokenKind.InterpolationEnd)
                        : skippedReported ? UnreportedMissingToken(TokenKind.InterpolationEnd)
                        : MissingToken(TokenKind.InterpolationEnd, DiagnosticDescriptors.Parser.ExpectedTokenAfter, TokenSpelling.Of(TokenKind.InterpolationEnd), "the interpolated expression");
                    parts.Add(new InterpolatedStringInterpolation(interpStart, expr, interpEnd));
                    break;

                default:
                    SkipUnexpectedToken();
                    break;
            }
        }

        var stringEnd = Check(TokenKind.StringEnd) ? TakeExpected(TokenKind.StringEnd) : UnreportedMissingToken(TokenKind.StringEnd);
        return new InterpolatedStringExpression(startToken, parts.ToImmutable(), stringEnd);
    }

    /// <summary>
    /// Skips the tokens between an interpolation's expression and its <c>}</c>, reporting one
    /// diagnostic over them. A string nested in the skipped tokens is skipped whole, so its
    /// closers do not end the interpolation. A first token an earlier error already reported
    /// is not reported again; the tokens after it are. Returns whether it reported, so a
    /// missing <c>}</c> after the run is not reported a second time.
    /// </summary>
    private bool SkipToInterpolationEnd()
    {
        var start = _position;
        var openDelimiters = _awaitedClosers.Count;
        var nestedStrings = 0;
        while (!IsAtEnd && (nestedStrings > 0 || !Check(TokenKind.InterpolationEnd) && !Check(TokenKind.StringEnd)))
        {
            if (Check(TokenKind.StringStart))
                nestedStrings++;
            else if (Check(TokenKind.StringEnd))
                nestedStrings--;
            Advance();
        }
        CloseDelimitersAbove(openDelimiters);

        var reportFrom = IsReportedAt(start) ? start + 1 : start;
        if (reportFrom >= _position)
            return false;

        var span = TextSpan.FromBounds(_tokens[reportFrom].Span.Start, _tokens[_position - 1].Span.End);
        ReportAbout(reportFrom, DiagnosticDescriptors.Parser.ExpectedTokenAfter, span, TokenSpelling.Of(TokenKind.InterpolationEnd), "the interpolated expression");
        return true;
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
        var firstBranchMissing = !CanStartExpression(Current.Kind);
        var whenTrue = ParseTernaryBranch(questionToken, (int)Precedence.None, ctx);

        if (!Check(TokenKind.Colon))
        {
            // Report the missing ':' alone, unless the first branch is already reported
            // missing or the token where the ':' belongs already has an error. An expression
            // on the same line where the ':' belongs is taken as the second branch, so it is
            // not reported again.
            var colon = UnreportedMissingToken(TokenKind.Colon);
            var message = firstBranchMissing ? ((ErrorExpression)whenTrue).Message
                : IsReportedAt(_position) ? _lastReportedMessage
                : ReportAt(DiagnosticDescriptors.Parser.ExpectedTokenAfter, colon.Span, TokenSpelling.Of(TokenKind.Colon), "the first branch of a ternary");
            Expression second = !firstBranchMissing && CanStartExpression(Current.Kind) && !IsAtStartOfLine()
                ? ParseExpressionCore(op.RightOperandPrecedence, ctx)
                : new ErrorExpression(colon.Span, message, []);
            return new TernaryExpression(condition, questionToken, whenTrue, colon, second);
        }

        var colonToken = Advance(); // :
        var whenFalse = ParseTernaryBranch(colonToken, op.RightOperandPrecedence, ctx);
        return new TernaryExpression(condition, questionToken, whenTrue, colonToken, whenFalse);
    }

    private Expression ParseTernaryBranch(Token after, int minPrecedence, in ExpressionContext ctx)
    {
        if (CanStartExpression(Current.Kind))
            return ParseExpressionCore(minPrecedence, ctx);

        // Leave the token in place: it may be the ':' that follows a missing first branch.
        var missing = new TextSpan(PreviousTokenEnd, 0);
        var message = ReportAt(DiagnosticDescriptors.Parser.ExpectedTernaryBranch, missing, TokenSpelling.Of(after.Kind));
        return new ErrorExpression(missing, message, []);
    }

    /// <summary>
    /// Whether a token can begin an expression: a prefix operator or any token
    /// <see cref="ParsePrimaryExpression"/> accepts. Keep it in step with
    /// <see cref="ParsePrefixExpression"/> and <see cref="ParsePrimaryExpression"/>.
    /// A loop keyword is included: no expression is a loop, but a loop where one is
    /// expected is parsed to report it once.
    /// </summary>
    private static bool CanStartExpression(TokenKind kind) => kind is
        TokenKind.Plus or TokenKind.Minus or TokenKind.Bang or
        TokenKind.IntegerLiteral or TokenKind.LongLiteral or TokenKind.FloatLiteral or TokenKind.DoubleLiteral or
        TokenKind.CharacterLiteral or TokenKind.RawStringLiteral or TokenKind.StringStart or
        TokenKind.TrueKeyword or TokenKind.FalseKeyword or TokenKind.NullKeyword or
        TokenKind.IfKeyword or TokenKind.WhenKeyword or TokenKind.TryKeyword or
        TokenKind.ReturnKeyword or TokenKind.BreakKeyword or TokenKind.ContinueKeyword or TokenKind.ThrowKeyword or
        TokenKind.ForKeyword or TokenKind.WhileKeyword or TokenKind.DoKeyword or
        TokenKind.SelfKeyword or TokenKind.SuperKeyword or TokenKind.ObjectKeyword or TokenKind.StackallocKeyword or
        TokenKind.Backslash or TokenKind.OpenBrace or TokenKind.Identifier or TokenKind.OpenParen;

    /// <summary>
    /// Parses a loop, labeled or not, or a label, where an expression is expected.
    /// Loops are statements, so a loop is reported once, at its keyword, and parsed
    /// whole to recover. A label with no loop after it is reported at the token that
    /// follows it, and what stands where the loop belongs is skipped
    /// (<see cref="SkipMistypedLoop"/>). The error spans and keeps every token it consumed.
    /// </summary>
    private ErrorExpression ParseLoopInExpressionPosition(in ExpressionContext ctx)
    {
        var start = _position;
        Token? label = null, atToken = null;
        if (IsAtLabel())
        {
            label = Advance(); // identifier
            atToken = Advance(); // @
            if (!IsLoopKeyword(Current.Kind))
            {
                var labelMessage = ReportError(DiagnosticDescriptors.Parser.ExpectedLoopAfterLabel, DescribeCurrent());
                SkipMistypedLoop(ctx);
                return new ErrorExpression(TextSpan.FromBounds(label.Value.Span.Start, _tokens[_position - 1].Span.End),
                    labelMessage, [.. _tokens.GetRange(start, _position - start)]);
            }
        }

        // A loop that already has an error, such as a missing separator before it or its
        // label, is not reported again.
        var message = IsReportedAt(start) || IsReportedAt(_position)
            ? _lastReportedMessage
            : ReportError(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
        var loop = ParseLoopStatement(label, atToken);
        return new ErrorExpression(loop.Span, message, [.. _tokens.GetRange(start, _position - start)]);
    }

    /// <summary>
    /// Skips what stands where a label's loop belongs: the rest of the line, with its
    /// brackets, strings and interpolations balanced, up to a token that ends the
    /// enclosing construct (a closing bracket, the end of a string or interpolation,
    /// <c>,</c>, <c>:</c>, <c>;</c>, a <c>when</c> entry's <c>-&gt;</c> or an
    /// assignment operator) or, in a condition, the body's <c>{</c>.
    /// The tokens are not parsed, so a fragment such as a bare <c>if</c> adds no errors.
    /// </summary>
    private void SkipMistypedLoop(in ExpressionContext ctx)
    {
        // The skipped tokens open no delimiter, even when their brackets do not pair up.
        var openDelimiters = _awaitedClosers.Count;
        SkipMistypedLoopTokens(ctx);
        CloseDelimitersAbove(openDelimiters);
    }

    private void SkipMistypedLoopTokens(in ExpressionContext ctx)
    {
        var depth = 0;
        var first = true;
        while (!IsAtEnd)
        {
            var kind = Current.Kind;
            var op = MatchInfixOperator();
            if (depth == 0)
            {
                var endsConstruct = IsClosingDelimiter(kind)
                    || kind is TokenKind.Comma or TokenKind.Colon or TokenKind.Semicolon
                    || op is { Parse: null }; // an assignment operator or '->'
                if (endsConstruct || IsAtStartOfLine() || first && !CanStartExpression(kind)
                    || kind == TokenKind.OpenBrace && ctx.IsTrailingLambdaSuppressed)
                    return;
            }

            first = false;

            // A multi-token operator is skipped whole, so the '=' that ends '<=' or '!='
            // is not taken for an assignment.
            if (op is { Tokens.Length: > 1 })
            {
                AdvanceTokens(op.Tokens.Length);
                continue;
            }

            if (kind is TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.QuestionOpenBracket
                or TokenKind.OpenBrace or TokenKind.StringStart or TokenKind.InterpolationStart)
                depth++;
            else if (IsClosingDelimiter(kind))
                depth--;

            Advance();
        }
    }

    /// <summary>
    /// Whether a token closes a bracket, a string or an interpolation, so recovery inside
    /// the construct leaves it to the construct.
    /// </summary>
    private static bool IsClosingDelimiter(TokenKind kind) =>
        kind is TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace
            or TokenKind.StringEnd or TokenKind.InterpolationEnd;

    private UnaryExpression ParsePostfixUnary(UnaryOperatorKind kind, Expression operand, InfixOperator op)
        => new(kind, operand, AdvanceTokens(op.Tokens.Length), isPostfix: true);

    private Expression ParseMemberAccess(Expression target, in ExpressionContext ctx)
    {
        var operatorToken = Advance(); // . or ?.
        var memberName = ExpectName(DiagnosticDescriptors.Parser.ExpectedName, "member");
        var result = new MemberAccessExpression(target, operatorToken, memberName);

        // Check for trailing lambda: obj.method { ... } or obj?.method { ... }
        // Suppressed in top-level condition position (if/while/for/when), but lifted
        // inside brackets where the enclosing '(' already disambiguates the body.
        if (!ctx.IsTrailingLambdaSuppressed && Check(TokenKind.OpenBrace))
        {
            return ParseTrailingLambdaCall(result);
        }

        return result;
    }

    private Expression ParseCallExpression(Expression callee, in ExpressionContext ctx)
    {
        var openParen = Advance(); // (
        var inner = ctx.EnteringBrackets();
        var arguments = ParseArgumentList(TokenKind.CloseParen, inner);
        var closeParen = Expect(TokenKind.CloseParen);

        // Check for trailing lambda
        // Suppressed in top-level condition position (if/while/for/when), but lifted
        // inside brackets where the enclosing '(' already disambiguates the body.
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
        var arguments = ParseArgumentList(TokenKind.CloseBracket, inner);
        var closeBracket = Expect(TokenKind.CloseBracket);
        return new IndexExpression(target, openBracket, arguments, closeBracket);
    }

    private SeparatedList<Argument> ParseArgumentList(TokenKind endToken, in ExpressionContext ctx)
    {
        if (Check(endToken))
            return SeparatedList<Argument>.Empty;

        var items = ImmutableArray.CreateBuilder<Argument>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        items.Add(ParseArgument(ctx));

        while (Check(TokenKind.Comma))
        {
            separators.Add(Advance()); // ,
            items.Add(ParseArgument(ctx));
        }

        return new SeparatedList<Argument>(items.ToImmutable(), separators.ToImmutable());
    }

    private Argument ParseArgument(in ExpressionContext ctx)
    {
        // Check for named argument: identifier + colon
        if (Check(TokenKind.Identifier) && Peek(1).Kind == TokenKind.Colon)
        {
            var name = Advance();
            var colon = Advance();
            var expression = ParseExpressionCore((int)Precedence.None, ctx);
            return new Argument(name, colon, expression);
        }

        var expr = ParseExpressionCore((int)Precedence.None, ctx);
        return new Argument(null, null, expr);
    }

    private RangeExpression ParseRangeExpression(Expression start, InfixOperator op, in ExpressionContext ctx)
    {
        var tokens = AdvanceTokens(op.Tokens.Length); // . . (. or <)
        var end = ParseExpressionCore(op.RightOperandPrecedence, ctx);
        return new RangeExpression(start, tokens, tokens[^1].Kind == TokenKind.LessThan, end);
    }

    private Expression ParseIsExpression(Expression expression, bool negated)
    {
        Token? bangToken = null;
        if (negated)
            bangToken = Advance(); // !

        var isKeyword = Advance(); // is
        var type = ParseOperandType();
        return new IsExpression(expression, bangToken, isKeyword, type);
    }

    private Expression ParseAsExpression(Expression expression)
    {
        var asKeyword = Advance(); // as
        // 'as?' is written with the '?' against 'as'.
        Token? questionToken = null;
        if (Check(TokenKind.Question) && IsAttachedToPrevious())
            questionToken = Advance(); // ?

        var type = ParseOperandType();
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

    private Expression ParseIdentifierExpression()
    {
        var token = Advance();
        return new IdentifierExpression(token);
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
