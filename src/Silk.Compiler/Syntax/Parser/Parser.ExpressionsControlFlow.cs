using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Syntax;

public sealed partial class Parser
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
            if (Check(TokenKind.IfKeyword))
            {
                elseBranch = ParseIfExpression();
            }
            else
            {
                elseBranch = ParseBlock();
            }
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

        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            entries.Add(ParseWhenEntry());

            // Entries are terminated like statements: ';', a newline, or the closing brace.
            if (Check(TokenKind.Semicolon))
                Advance();
            else if (!Check(TokenKind.CloseBrace) && !IsAtEnd && !IsAtStartOfLine())
                ReportError(ParserDiagnostics.MissingSeparator, "'when' entries");
        }

        var closeBrace = Expect(TokenKind.CloseBrace);

        return new WhenExpression(whenKeyword, subject, openBrace, entries.ToImmutable(), closeBrace);
    }

    private WhenEntry ParseWhenEntry()
    {
        // Check for else entry
        if (Check(TokenKind.ElseKeyword))
        {
            var elseKeyword = Advance();
            var arrow = ExpectArrow();
            var body = ParseWhenBody();
            return new WhenEntry(ImmutableArray<WhenCondition>.Empty, arrow, body, isElse: true, elseKeyword);
        }

        // Parse conditions (comma-separated)
        var conditions = ImmutableArray.CreateBuilder<WhenCondition>();
        conditions.Add(ParseWhenCondition());

        while (Check(TokenKind.Comma) && !IsArrowNext())
        {
            Advance(); // ,
            conditions.Add(ParseWhenCondition());
        }

        var arrowToken = ExpectArrow();
        var entryBody = ParseWhenBody();

        return new WhenEntry(conditions.ToImmutable(), arrowToken, entryBody, isElse: false, null);
    }

    private bool IsArrowNext()
    {
        return CheckSequence(TokenKind.Minus, TokenKind.GreaterThan);
    }

    private Token ExpectArrow()
    {
        if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
        {
            var minus = Advance();
            Advance(); // >
            return minus;
        }
        ReportError(ParserDiagnostics.ExpectedArrow);
        return Current;
    }

    private WhenCondition ParseWhenCondition()
    {
        // is Type or !is Type
        if (Check(TokenKind.IsKeyword) || (Check(TokenKind.Bang) && Peek(1).Kind == TokenKind.IsKeyword))
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var isKeyword = Advance();
            var type = ParseTypeSyntax();
            return new IsWhenCondition(bangToken, isKeyword, type);
        }

        // in expression or !in expression
        if (Check(TokenKind.InKeyword) || (Check(TokenKind.Bang) && Peek(1).Kind == TokenKind.InKeyword))
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var inKeyword = Advance();
            var range = ParseExpressionCore((int)Precedence.Containment + 1, ExpressionContext.Default);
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

        var statement = ParseStatement()!;
        return statement is ExpressionStatement { Expression: not AssignmentExpression } expressionStatement
            ? expressionStatement.Expression
            : statement;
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
            colon = Expect(TokenKind.Colon, ParserDiagnostics.ExpectedTokenAfter, ":", "catch parameter name");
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
            label = Expect(TokenKind.Identifier, ParserDiagnostics.ExpectedLabelName);
        }

        // The value is optional. A newline ends a bare `return`, like any other
        // statement, as do the tokens that close or separate the enclosing construct.
        Expression? value = null;
        if (!IsAtEnd && !CurrentIsSoftTerminator(ctx) &&
            !Check(TokenKind.CloseBrace) && !Check(TokenKind.Semicolon) &&
            !Check(TokenKind.CloseParen) && !Check(TokenKind.CloseBracket) && !Check(TokenKind.Comma) &&
            !Check(TokenKind.ElseKeyword) && !Check(TokenKind.CatchKeyword) && !Check(TokenKind.FinallyKeyword))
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
            label = Expect(TokenKind.Identifier, ParserDiagnostics.ExpectedLabelName);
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
            label = Expect(TokenKind.Identifier, ParserDiagnostics.ExpectedLabelName);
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
        var openBrace = Expect(TokenKind.OpenBrace, ParserDiagnostics.ExpectedTokenAfter, "{", "object");
        var members = ParseTypeMembers();
        var closeBrace = Expect(TokenKind.CloseBrace, ParserDiagnostics.ExpectedTokenAfter, "}", "object body");

        return new ObjectLiteralExpression(objectKeyword, colon, baseTypes, openBrace, members, closeBrace);
    }

    private StackallocExpression ParseStackallocExpression()
    {
        var stackallocKeyword = Advance(); // stackalloc
        var elementType = ParseTypeSyntax();
        var openBracket = Expect(TokenKind.OpenBracket, ParserDiagnostics.ExpectedTokenAfter, "[", "stackalloc type");
        var size = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default.EnteringBrackets());
        var closeBracket = Expect(TokenKind.CloseBracket, ParserDiagnostics.ExpectedTokenAfter, "]", "stackalloc size");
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
            var member = Expect(TokenKind.Identifier, ParserDiagnostics.ExpectedKeyPathMember);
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
            return new LambdaExpression(openBrace, ImmutableArray<LambdaParameter>.Empty, null,
                new Block(openBrace, ImmutableArray<SyntaxNode>.Empty, closeBrace), closeBrace);
        }

        // Check for lambda with arrow
        if (IsLambdaStart())
        {
            return ParseLambdaExpressionBody(openBrace);
        }

        // Otherwise it's treated as a lambda with implicit 'it' parameter
        // Parse the body as statements/expressions
        var statements = ImmutableArray.CreateBuilder<SyntaxNode>();
        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
            statements.Add(new ExpressionStatement(expr, null));
            if (Check(TokenKind.Semicolon))
                Advance();
        }

        var closeBraceToken = Expect(TokenKind.CloseBrace);
        var blockBody = new Block(openBrace, statements.ToImmutable(), closeBraceToken);

        // Return as lambda with implicit 'it' (no explicit parameters)
        return new LambdaExpression(openBrace, ImmutableArray<LambdaParameter>.Empty, null, blockBody, closeBraceToken);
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
        if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
            return true;

        // Check for identifier patterns
        if (Check(TokenKind.Identifier))
        {
            Advance();

            // identifier ->
            if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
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
                    if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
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
                    if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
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
        Token? arrowToken = null;

        // Check for immediate arrow (no params)
        if (!CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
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

        // Parse body (statements/expression)
        var statements = ImmutableArray.CreateBuilder<SyntaxNode>();
        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
            statements.Add(new ExpressionStatement(expr, null));
            if (Check(TokenKind.Semicolon))
                Advance();
        }

        var closeBrace = Expect(TokenKind.CloseBrace);
        var body = new Block(openBrace, statements.ToImmutable(), closeBrace);

        return new LambdaExpression(openBrace, parameters.ToImmutable(), arrowToken, body, closeBrace);
    }

    private LambdaParameter ParseLambdaParameter()
    {
        var name = Expect(TokenKind.Identifier, ParserDiagnostics.ExpectedName, "parameter");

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
