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

        var openBrace = ExpectOpener(TokenKind.OpenBrace, TokenKind.CloseBrace);
        var entries = ImmutableArray.CreateBuilder<WhenEntry>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        while (!openBrace.IsMissing && !IsAtEnd && !IsAtAwaitedCloser())
        {
            var start = _position;
            entries.Add(ParseWhenEntry());
            Debug.Assert(_position > start, "A 'when' entry consumed no token.");

            // Entries are terminated like statements: ';', a newline, or the closing brace.
            if (Check(TokenKind.Semicolon))
                separators.Add(Advance());
            else if (!IsAtEnd && !IsAtAwaitedCloser() && !IsAtStartOfLine())
                ReportError(DiagnosticDescriptors.Parser.MissingSeparator, "'when' entries");
        }

        var closeBrace = ExpectCloser(openBrace, TokenKind.CloseBrace);

        return new WhenExpression(whenKeyword, subject, openBrace, entries.ToImmutable(), separators.ToImmutable(), closeBrace);
    }

    private WhenEntry ParseWhenEntry()
    {
        // Check for else entry
        if (Check(TokenKind.ElseKeyword))
        {
            var elseKeyword = Advance();
            var arrow = ExpectArrow();
            var body = ParseWhenBody();
            return new WhenEntry([], [], arrow, body, isElse: true, elseKeyword);
        }

        // Parse conditions (comma-separated)
        var conditions = ImmutableArray.CreateBuilder<WhenCondition>();
        var commas = ImmutableArray.CreateBuilder<Token>();
        conditions.Add(ParseWhenCondition());

        while (Check(TokenKind.Comma) && !IsArrowNext())
        {
            commas.Add(Advance());
            conditions.Add(ParseWhenCondition());
        }

        var arrowToken = ExpectArrow();
        var entryBody = ParseWhenBody();

        return new WhenEntry(conditions.ToImmutable(), commas.ToImmutable(), arrowToken, entryBody, isElse: false, null);
    }

    /// <summary>
    /// Expects <c>-&gt;</c>, and returns it as one <see cref="TokenKind.Minus"/> token that
    /// spans both its tokens, or a missing one.
    /// </summary>
    private Token ExpectArrow()
    {
        if (IsArrowNext())
            return AdvanceArrow();

        return MissingToken(TokenKind.Minus, DiagnosticDescriptors.Parser.ExpectedArrow);
    }

    /// <summary>
    /// Consumes the <c>-&gt;</c> at the current token as one <see cref="TokenKind.Minus"/>
    /// token that spans both its tokens.
    /// </summary>
    private Token AdvanceArrow()
    {
        var minus = Advance();
        var greaterThan = Advance();
        return new Token(TokenKind.Minus, TextSpan.FromBounds(minus.Span.Start, greaterThan.Span.End), null,
            minus.LeadingTrivia, greaterThan.TrailingTrivia);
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
            var type = ParseTypeSyntax();
            return new IsWhenCondition(bangToken, isKeyword, type);
        }

        // in expression or !in expression, whose operand binds as the infix 'in' form's does
        if (op is { Tokens: [.., TokenKind.InKeyword] })
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var inKeyword = Advance();
            var range = ParseExpressionCore(op.RightOperandPrecedence, ExpressionContext.Default);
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
    /// next line is not taken for a containment test.
    /// </summary>
    private SyntaxNode ParseWhenBody()
    {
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
        var openBrace = ExpectOpener(TokenKind.OpenBrace, TokenKind.CloseBrace, "'object' header", closesTypeBody: true);
        var members = openBrace.IsMissing ? [] : ParseTypeMembers();
        var closeBrace = ExpectCloser(openBrace, TokenKind.CloseBrace, "'object' body");

        return new ObjectLiteralExpression(objectKeyword, colon, baseTypes, openBrace, members, closeBrace);
    }

    private StackallocExpression ParseStackallocExpression()
    {
        var stackallocKeyword = Advance(); // stackalloc
        var elementType = ParseTypeSyntax();
        Token openBracket;
        Expression size;
        if (Check(TokenKind.OpenBracket))
        {
            openBracket = OpenDelimiter(TokenKind.CloseBracket);
            size = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default.EnteringBrackets());
        }
        else
        {
            // With no '[', the size and ']' are missing where the '[' is.
            var message = ReportMissing(DiagnosticDescriptors.Parser.ExpectedTokenAfter, TokenSpelling.Of(TokenKind.OpenBracket), "'stackalloc' type");
            openBracket = Token.Missing(TokenKind.OpenBracket, PreviousTokenEnd);
            size = new ErrorExpression(openBracket.Span, message, []);
        }

        var skipped = SkipToCloser(openBracket, TokenKind.CloseBracket);
        var closeBracket = ExpectCloser(openBracket, TokenKind.CloseBracket, "'stackalloc' size");
        return new StackallocExpression(stackallocKeyword, elementType, openBracket, size, skipped, closeBracket);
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

        var openBrace = OpenDelimiter(TokenKind.CloseBrace);

        // Check for lambda with arrow
        if (IsLambdaStart())
        {
            return ParseLambdaExpressionBody(openBrace);
        }

        // Otherwise it's a lambda with implicit 'it' parameter (no explicit parameters)
        return new LambdaExpression([], [], null, ParseBlockBody(openBrace));
    }

    private bool IsLambdaStart()
    {
        // Save position for lookahead
        var savedPos = _position;

        // Check patterns:
        // identifier ->
        // identifier, ...
        // identifier: Type ->
        // ->

        // Check for immediate arrow
        if (IsArrowNext())
            return true;

        // Check for identifier patterns
        if (Check(TokenKind.Identifier))
        {
            Advance();

            // identifier ->
            if (IsArrowNext())
            {
                _position = savedPos;
                return true;
            }

            // identifier, ... -> (multiple params)
            if (Check(TokenKind.Comma))
            {
                // Skip ahead to find ->
                while (!IsAtEnd && !Check(TokenKind.CloseBrace))
                {
                    if (IsArrowNext())
                    {
                        _position = savedPos;
                        return true;
                    }
                    Advance();
                }
                _position = savedPos;
                return false;
            }

            // identifier: Type ->
            if (Check(TokenKind.Colon))
            {
                // Skip type and check for ->
                Advance(); // :
                while (!IsAtEnd && !Check(TokenKind.CloseBrace))
                {
                    if (IsArrowNext())
                    {
                        _position = savedPos;
                        return true;
                    }
                    if (Check(TokenKind.Comma))
                    {
                        Advance();
                        continue;
                    }
                    Advance();
                }
                _position = savedPos;
                return false;
            }
        }

        _position = savedPos;
        return false;
    }

    private LambdaExpression ParseLambdaExpressionBody(Token openBrace)
    {
        var parameters = ImmutableArray.CreateBuilder<LambdaParameter>();
        var commas = ImmutableArray.CreateBuilder<Token>();

        // Check for immediate arrow (no params)
        if (!IsArrowNext())
        {
            // Parse parameters
            parameters.Add(ParseLambdaParameter());
            while (Check(TokenKind.Comma))
            {
                commas.Add(Advance());
                parameters.Add(ParseLambdaParameter());
            }
        }

        var arrowToken = ExpectArrow();
        var body = ParseBlockBody(openBrace);
        return new LambdaExpression(parameters.ToImmutable(), commas.ToImmutable(), arrowToken, body);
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
