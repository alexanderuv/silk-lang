using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    private IfExpression ParseIfExpression()
    {
        var ifKeyword = Advance(); // if
        var condition = ParseConditionExpression();
        var thenBranch = ParseBlock();

        Token? elseKeyword = null;
        SyntaxNode? elseBranch = null;

        if (Check(TokenKind.ElseKeyword))
        {
            elseKeyword = Advance();
            // else if ...
            elseBranch = Check(TokenKind.IfKeyword) ? ParseIfExpression() : ParseBlock();
        }

        return new IfExpression(ifKeyword, condition, thenBranch, elseKeyword, elseBranch);
    }

    private WhenExpression ParseWhenExpression()
    {
        var whenKeyword = Advance(); // when

        // Optional subject
        Expression? subject = null;
        if (!Check(TokenKind.OpenBrace))
        {
            subject = ParseConditionExpression();
        }

        var openBrace = Expect(TokenKind.OpenBrace);
        var entries = ImmutableArray.CreateBuilder<WhenEntry>();

        // A 'when' whose '{' is missing before the file ends or an awaited closer has no
        // entries, so that closer is left to the enclosing construct.
        var skipsBody = SkipsBody(openBrace);
        while (!skipsBody && !IsAtBodyEnd(openBrace))
        {
            // A token that cannot start an entry is skipped and reported, rather than parsed
            // as a condition with no arrow.
            var skipped = false;
            while (!IsAtBodyEnd(openBrace) && !CanStartWhenEntry())
            {
                SkipUnexpectedToken();
                skipped = true;
            }
            if (IsAtBodyEnd(openBrace))
                break;

            var positionBefore = _position;
            entries.Add(ParseWhenEntry(openBrace, skippedBefore: skipped && !IsAtStartOfLine()));

            // A closer other than '}' left after the entry cannot end the 'when': skip it,
            // without reporting it twice. A newline before it still ends the entry.
            var endsLine = IsAtStartOfLine();
            while (IsAtForeignCloser() && !EndsBodyWithoutOpenBrace(openBrace))
                SkipUnexpectedToken();

            // An entry starts at a token that can begin one, so it consumes that token; the
            // skip below only guards release builds against a parser bug.
            Debug.Assert(_position > positionBefore, "A 'when' entry starts at a token that can begin one, so it consumes it.");
            if (_position == positionBefore)
                SkipUnexpectedToken();

            // Entries are terminated like statements: ';', a newline, or the closing brace.
            // A missing separator is reported when an entry can start at the next token and
            // that token has no error yet; any other token is left for the next entry to report.
            if (Check(TokenKind.Semicolon))
                Advance();
            else if (!Check(TokenKind.CloseBrace) && !IsAtEnd && !endsLine && !IsAtStartOfLine()
                && CanStartWhenEntry() && !IsReportedAt(_position))
                ReportError(DiagnosticDescriptors.Parser.MissingSeparator, "'when' entries");
        }

        var closeBrace = skipsBody ? MissingBodyCloseBrace(openBrace) : ExpectBodyCloseBrace(openBrace);

        return new WhenExpression(whenKeyword, subject, openBrace, entries.ToImmutable(), closeBrace);
    }

    /// <summary>
    /// True if a 'when' entry can start at the current token: <c>else</c>, an <c>is</c> or
    /// <c>in</c> condition, or an expression condition.
    /// </summary>
    private bool CanStartWhenEntry() =>
        Current.Kind is TokenKind.ElseKeyword or TokenKind.IsKeyword or TokenKind.InKeyword
        || CanStartExpression(Current.Kind);

    /// <summary>
    /// Parses a 'when' entry in the body after <paramref name="openBrace"/>. A condition,
    /// <c>is</c> type, <c>in</c> range or body missing before an arrow or a <c>;</c>, or a
    /// condition, type or range missing before a <c>,</c>, is reported at the gap before it;
    /// the arrow is left to the entry, the <c>;</c> to separate the entries and the <c>,</c>
    /// to separate the conditions. When <paramref name="skippedBefore"/>, a stray token was
    /// skipped and reported right before the entry on its line, and stands for a missing
    /// condition.
    /// </summary>
    private WhenEntry ParseWhenEntry(Token openBrace, bool skippedBefore)
    {
        // An entry written as '-> body' lacks its condition: report it before the arrow, unless
        // the arrow already has an error or a stray token skipped right before it on the same
        // line stands for the condition, and parse the arrow and body as usual.
        if (IsArrowNext())
        {
            var missing = skippedBefore
                ? new ErrorExpression(new TextSpan(PreviousTokenEnd, 0), _lastReportedMessage, [])
                : MissingExpression(ArrowDescription);
            var condition = new ExpressionWhenCondition(missing);
            var arrow = ExpectArrow();
            return new WhenEntry([condition], arrow, ParseWhenBody(arrow), isElse: false, null);
        }

        // Check for else entry
        if (Check(TokenKind.ElseKeyword))
        {
            var elseKeyword = Advance();
            SkipClosersBeforeArrow(openBrace);
            var arrow = ExpectArrow();
            var body = ParseWhenBody(arrow);
            return new WhenEntry([], arrow, body, isElse: true, elseKeyword);
        }

        // Parse conditions (comma-separated)
        var conditions = ImmutableArray.CreateBuilder<WhenCondition>();
        conditions.Add(ParseWhenCondition());

        while (Check(TokenKind.Comma))
        {
            Advance(); // ,

            // A condition missing after the comma is reported at the gap before the arrow,
            // ';' or ',' that follows, which is left in place.
            if (MissingBeforeEntryBoundary(commaEnds: true) is { } missingCondition)
            {
                conditions.Add(new ExpressionWhenCondition(missingCondition));
                continue;
            }

            conditions.Add(ParseWhenCondition());
        }

        SkipClosersBeforeArrow(openBrace);
        var arrowToken = ExpectArrow();
        var entryBody = ParseWhenBody(arrowToken);

        return new WhenEntry(conditions.ToImmutable(), arrowToken, entryBody, isElse: false, null);
    }

    /// <summary>
    /// Describes an arrow found where a part of a <c>when</c> entry is missing. The arrow is two
    /// tokens, <c>-</c> and <c>&gt;</c>, which the entry then takes whole, so it is described
    /// as written.
    /// </summary>
    private const string ArrowDescription = "'->'";

    /// <summary>
    /// Builds the zero-width error expression for a part of a 'when' entry missing before a
    /// token that ends it, which is left in place: an arrow, left to the entry; a <c>;</c>, left
    /// to separate the entries; or, when <paramref name="commaEnds"/>, a <c>,</c>, left to
    /// separate the conditions. Returns null when no such token is next.
    /// </summary>
    private ErrorExpression? MissingBeforeEntryBoundary(bool commaEnds = false) =>
        IsArrowNext() ? MissingExpression(ArrowDescription)
        : Check(TokenKind.Semicolon) || commaEnds && Check(TokenKind.Comma) ? MissingExpression()
        : null;

    /// <summary>
    /// Skips the closers other than <c>}</c> before a 'when' entry's arrow, each reported as
    /// unexpected, so the entry still finds its arrow. They are skipped only when an arrow
    /// follows them, and not past a closer an enclosing construct awaits while the <c>{</c> of
    /// the 'when', <paramref name="openBrace"/>, is missing. Otherwise they are left for the
    /// missing arrow to be reported before them.
    /// </summary>
    private void SkipClosersBeforeArrow(Token openBrace)
    {
        var ahead = 0;
        while (Peek(ahead).Kind != TokenKind.CloseBrace && IsClosingDelimiter(Peek(ahead).Kind))
            ahead++;
        if (ahead == 0 || !IsArrowAt(ahead))
            return;

        while (IsAtForeignCloser() && !EndsBodyWithoutOpenBrace(openBrace))
            SkipUnexpectedToken();
    }

    private Token ExpectArrow()
    {
        if (IsArrowNext())
        {
            var minus = Advance();
            Advance(); // >
            return minus;
        }
        // A present '->' is stored as its '-' token, so a missing one is a missing '-'.
        return MissingToken(TokenKind.Minus, DiagnosticDescriptors.Parser.ExpectedArrow);
    }

    private WhenCondition ParseWhenCondition()
    {
        // is Type or !is Type
        var op = MatchInfixOperator();
        if (op is { Tokens: [.., TokenKind.IsKeyword] })
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var isKeyword = Advance();
            var type = IsArrowNext() ? CreateMissingType(ArrowDescription) : ParseTypeSyntax();
            return new IsWhenCondition(bangToken, isKeyword, type);
        }

        // in expression or !in expression, whose operand binds as the infix 'in' form's does
        if (op is { Tokens: [.., TokenKind.InKeyword] })
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var inKeyword = Advance();
            var range = MissingBeforeEntryBoundary(commaEnds: true)
                ?? ParseExpressionCore(op.RightOperandPrecedence, ExpressionContext.Default);
            return new InWhenCondition(bangToken, inKeyword, range);
        }

        // Expression condition
        var expression = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new ExpressionWhenCondition(expression);
    }

    /// <summary>
    /// Parses a <c>when</c> entry's body: a block or a statement (<c>controlBody</c>).
    /// An expression body is returned as the expression itself. The body ends at the
    /// end of its line (a soft terminator), so an entry starting with <c>in</c> on the
    /// next line is not taken for a containment test. When the arrow is missing at the end
    /// of a line or before a <c>;</c>, another entry follows, so the body is a zero-width error
    /// expression standing with the missing arrow's error. A body missing before another
    /// arrow or a <c>;</c> is a zero-width error expression before it.
    /// </summary>
    /// <param name="arrow">The entry's <c>-&gt;</c>, real or missing.</param>
    private SyntaxNode ParseWhenBody(Token arrow)
    {
        if (arrow.IsMissing && (IsAtStartOfLine() || Check(TokenKind.Semicolon)))
            return new ErrorExpression(arrow.Span, _lastReportedMessage, []);

        // A body missing before the next entry's arrow, or before a ';', is reported at the
        // gap before it, which is left in place.
        if (MissingBeforeEntryBoundary() is { } missingBody)
            return missingBody;

        if (Check(TokenKind.OpenBrace))
            return ParseBlock();

        var statement = ParseStatement();
        return statement is ExpressionStatement expressionStatement ? expressionStatement.Expression : statement;
    }

    private TryExpression ParseTryExpression()
    {
        var tryKeyword = Advance(); // try
        var body = ParseBlock();

        var catchClauses = ImmutableArray.CreateBuilder<CatchClause>();
        while (Check(TokenKind.CatchKeyword))
        {
            catchClauses.Add(ParseCatchClause());
        }

        FinallyClause? finallyClause = null;
        if (Check(TokenKind.FinallyKeyword))
        {
            var finallyKeyword = Advance();
            var finallyBody = ParseBlock();
            finallyClause = new FinallyClause(finallyKeyword, finallyBody);
        }

        return new TryExpression(tryKeyword, body, catchClauses.ToImmutable(), finallyClause);
    }

    private CatchClause ParseCatchClause()
    {
        var catchKeyword = Advance(); // catch

        Token? name = null;
        Token? colon = null;
        TypeSyntax? exceptionType = null;

        // Check for parameter: name: Type or just { for catch-all
        if (Check(TokenKind.Identifier))
        {
            name = Advance();
            colon = ExpectAfter(TokenKind.Colon, "'catch' parameter name");
            exceptionType = ParseTypeSyntax();
        }

        var body = ParseBlock();

        return new CatchClause(catchKeyword, name, colon, exceptionType, body);
    }

    private ReturnExpression ParseReturnExpression(in ExpressionContext ctx)
    {
        var returnKeyword = Advance(); // return

        Token? atToken = null;
        Token? label = null;
        if (Check(TokenKind.At))
        {
            atToken = Advance();
            label = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedLabelName);
        }

        // The value is optional. A newline ends a bare `return`, like any other
        // statement, as do the tokens that close or separate the enclosing construct,
        // including the ':' after a ternary's first branch (`c ? return : 1`).
        Expression? value = null;
        if (!IsAtEnd && !CurrentIsSoftTerminator(ctx) &&
            Current.Kind is not (TokenKind.CloseBrace or TokenKind.Semicolon
                or TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.Comma or TokenKind.Colon
                or TokenKind.ElseKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword))
        {
            value = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        return new ReturnExpression(returnKeyword, atToken, label, value);
    }

    private BreakExpression ParseBreakExpression()
    {
        var breakKeyword = Advance(); // break

        Token? atToken = null;
        Token? label = null;

        // Check for @label
        if (Check(TokenKind.At))
        {
            atToken = Advance();
            label = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedLabelName);
        }

        return new BreakExpression(breakKeyword, atToken, label);
    }

    private ContinueExpression ParseContinueExpression()
    {
        var continueKeyword = Advance(); // continue

        Token? atToken = null;
        Token? label = null;

        // Check for @label
        if (Check(TokenKind.At))
        {
            atToken = Advance();
            label = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedLabelName);
        }

        return new ContinueExpression(continueKeyword, atToken, label);
    }

    private ThrowExpression ParseThrowExpression()
    {
        var throwKeyword = Advance(); // throw
        var expression = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new ThrowExpression(throwKeyword, expression);
    }

    private SelfExpression ParseSelfExpression()
    {
        var selfKeyword = Advance(); // self
        return new SelfExpression(selfKeyword);
    }

    private SuperExpression ParseSuperExpression()
    {
        var superKeyword = Advance(); // super
        return new SuperExpression(superKeyword);
    }

    private ObjectLiteralExpression ParseObjectLiteralExpression()
    {
        var objectKeyword = Advance(); // object

        // Optional base types
        Token? colon = null;
        var baseTypes = SeparatedList<TypeSyntax>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance(); // :
            baseTypes = ParseSeparatedTypeList();
        }

        // Parse body
        var openBrace = ExpectAfter(TokenKind.OpenBrace, "'object' header");
        var skipsBody = SkipsBody(openBrace);
        var members = skipsBody ? [] : ParseTypeMembers(openBrace);
        var closeBrace = skipsBody ? MissingBodyCloseBrace(openBrace) : ExpectBodyCloseBrace(openBrace, "'object' body");

        return new ObjectLiteralExpression(objectKeyword, colon, baseTypes, openBrace, members, closeBrace);
    }

    private StackallocExpression ParseStackallocExpression()
    {
        var stackallocKeyword = Advance(); // stackalloc
        var elementType = ParseTypeSyntax();
        var openBracket = ExpectAfter(TokenKind.OpenBracket, "'stackalloc' type");
        var size = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default.EnteringBrackets());
        var closeBracket = ExpectClosing(openBracket, TokenKind.CloseBracket, "'stackalloc' size");
        return new StackallocExpression(stackallocKeyword, elementType, openBracket, size, closeBracket);
    }

    private KeyPathExpression ParseKeyPathExpression()
    {
        var backslash = Advance(); // \

        // Optional type
        TypeSyntax? type = null;
        if (Check(TokenKind.Identifier))
        {
            type = ParseTypeSyntax();
        }

        // Parse components (.member, .member, ...)
        var components = ImmutableArray.CreateBuilder<KeyPathComponent>();
        while (Check(TokenKind.Dot))
        {
            var dot = Advance();
            var member = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedKeyPathMember);
            components.Add(new KeyPathComponent(dot, member));
        }

        return new KeyPathExpression(backslash, type, components.ToImmutable());
    }

    private Expression ParseLambdaOrBlockExpression()
    {
        // Lookahead to determine if this is a lambda or a block
        // Lambda patterns:
        // { x -> ... }
        // { x, y -> ... }
        // { x: Type -> ... }
        // { -> ... } (no params)
        // { ... } (implicit 'it' parameter, treated as lambda with no explicit params)

        var openBrace = Advance(); // {

        // Empty lambda
        if (Check(TokenKind.CloseBrace))
        {
            var closeBrace = Advance();
            return new LambdaExpression(openBrace, [], null,
                new Block(openBrace, [], closeBrace), closeBrace);
        }

        // Check for lambda with arrow
        if (IsLambdaStart())
        {
            return ParseLambdaExpressionBody(openBrace);
        }

        // Otherwise it's a lambda with implicit 'it' parameter (no explicit parameters)
        var blockBody = ParseBlockBody(openBrace);
        return new LambdaExpression(openBrace, [], null, blockBody, blockBody.CloseBrace);
    }

    /// <summary>
    /// True if the brace just consumed starts a lambda with parameters: its parameters end at
    /// <c>-&gt;</c>, as in <c>{ -&gt;</c>, <c>{ x -&gt;</c>, <c>{ x, y -&gt;</c> or <c>{ x: Type -&gt;</c>.
    /// Looks ahead without consuming anything.
    /// </summary>
    private bool IsLambdaStart()
    {
        if (IsArrowNext())
            return true;
        if (!Check(TokenKind.Identifier))
            return false;
        if (IsArrowAt(1))
            return true;
        if (Peek(1).Kind is not (TokenKind.Comma or TokenKind.Colon))
            return false;

        for (var offset = 2; Peek(offset).Kind is not (TokenKind.EndOfFile or TokenKind.CloseBrace); offset++)
        {
            if (IsArrowAt(offset))
                return true;
        }
        return false;
    }

    private LambdaExpression ParseLambdaExpressionBody(Token openBrace)
    {
        var parameters = ImmutableArray.CreateBuilder<LambdaParameter>();
        Token? arrowToken = null;

        // Check for immediate arrow (no params)
        if (!IsArrowNext())
        {
            // Parse parameters
            parameters.Add(ParseLambdaParameter());
            while (Check(TokenKind.Comma))
            {
                Advance(); // ,
                parameters.Add(ParseLambdaParameter());
            }
        }

        // Expect arrow
        arrowToken = ExpectArrow();

        var body = ParseBlockBody(openBrace);
        return new LambdaExpression(openBrace, parameters.ToImmutable(), arrowToken, body, body.CloseBrace);
    }

    private LambdaParameter ParseLambdaParameter()
    {
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "parameter");

        Token? colon = null;
        TypeSyntax? type = null;

        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            type = ParseTypeSyntax();
        }

        return new LambdaParameter(name, colon, type);
    }
}
