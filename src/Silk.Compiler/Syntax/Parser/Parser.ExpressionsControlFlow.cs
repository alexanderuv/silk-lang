using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    private (Expression Condition, Block Body) ParseConditionAndBody() => (ParseConditionExpression(), ParseBlock());

    private IfExpression ParseIfExpression()
    {
        var ifKeyword = Advance();
        var (condition, thenBranch) = ParseConditionAndBody();

        Token? elseKeyword = null;
        SyntaxNode? elseBranch = null;

        // An 'else ->' belongs to the 'when' around this 'if'.
        if (Check(TokenKind.ElseKeyword) && !IsArrowNext(offset: 1))
        {
            elseKeyword = Advance();
            if (Check(TokenKind.IfKeyword))
            {
                var outer = EnterNested("expression");
                elseBranch = ParseIfExpression();
                LeaveNested(outer);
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
        var whenKeyword = Advance();

        Expression? subject = null;
        if (!Check(TokenKind.OpenBrace))
        {
            subject = ParseConditionExpression();
        }

        var openBrace = Expect(TokenKind.OpenBrace);
        var entries = ImmutableArray.CreateBuilder<WhenEntry>();
        var semicolons = ImmutableArray.CreateBuilder<Token>();

        // Each entry is lowered to an 'if' in the 'else' of the one before it.
        var outer = _nesting;
        while (!IsAtBodyEnd)
        {
            var previous = EnterNested("expression");
            entries.Add(ParseWhenEntry());
            _nesting = _nesting with { Deepest = Math.Max(previous.Deepest, _nesting.Deepest) };

            if (Check(TokenKind.Semicolon))
                semicolons.Add(Advance());
            else if (!IsAtBodyEnd && !IsAtStartOfLine())
                throw Expected(DiagnosticDescriptors.Parser.MissingSeparator);
        }

        LeaveNested(outer);
        var closeBrace = ExpectCloseBrace();

        return new WhenExpression(whenKeyword, subject, openBrace, entries.ToImmutable(), semicolons.ToImmutable(), closeBrace);
    }

    private WhenEntry ParseWhenEntry()
    {
        if (Check(TokenKind.ElseKeyword))
        {
            var elseKeyword = Advance();
            var arrow = ExpectArrow();
            var body = ParseWhenBody();
            return new WhenEntry(SeparatedList<WhenCondition>.Empty, arrow, body, isElse: true, elseKeyword);
        }

        var conditions = ImmutableArray.CreateBuilder<WhenCondition>();
        var commas = ImmutableArray.CreateBuilder<Token>();
        var start = _tokens.Position;
        conditions.Add(ParseWhenCondition());

        while (Check(TokenKind.Comma) && !IsArrowNext())
        {
            // The conditions are lowered to 'a || b || c'.
            NestParsed("expression", start);
            commas.Add(Advance());
            conditions.Add(ParseWhenCondition());
        }

        var arrowTokens = ExpectArrow();
        var entryBody = ParseWhenBody();

        return new WhenEntry(new(conditions.ToImmutable(), commas.ToImmutable()), arrowTokens, entryBody, isElse: false, null);
    }

    private ImmutableArray<Token> ExpectArrow()
        => IsArrowNext() ? AdvanceTokens(ArrowOperator.Tokens.Length) : throw Expected(DiagnosticDescriptors.Parser.ExpectedArrow);

    private WhenCondition ParseWhenCondition()
    {
        var op = MatchInfixOperator();
        if (op is { Tokens: [.., TokenKind.IsKeyword] })
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var isKeyword = Advance();
            var type = ParseFullTypeSyntax();
            return new IsWhenCondition(bangToken, isKeyword, type);
        }

        if (op is { Tokens: [.., TokenKind.InKeyword] })
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var inKeyword = Advance();
            var range = ParseExpressionCore(op.RightOperandPrecedence, ExpressionContext.Default);
            return new InWhenCondition(bangToken, inKeyword, range);
        }

        var expression = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new ExpressionWhenCondition(expression);
    }

    /// <summary>
    /// Parses the body of an entry, which ends with its line. An expression is returned without a statement around it.
    /// </summary>
    private SyntaxNode ParseWhenBody()
    {
        if (Check(TokenKind.OpenBrace))
            return ParseBlock();

        var statement = WithEntryBody(new EntryBody(_tokens.BracketDepth), ParseStatement);
        return statement is ExpressionStatement expressionStatement ? expressionStatement.Expression : statement;
    }

    private TryExpression ParseTryExpression()
    {
        var tryKeyword = Advance();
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

            if (Check(TokenKind.CatchKeyword))
                throw Error(DiagnosticDescriptors.Parser.CatchAfterFinally);
            if (Check(TokenKind.FinallyKeyword))
                throw Error(DiagnosticDescriptors.Parser.RepeatedFinally);
        }

        return new TryExpression(tryKeyword, body, catchClauses.ToImmutable(), finallyClause);
    }

    private CatchClause ParseCatchClause()
    {
        var catchKeyword = Advance();

        Token? name = null;
        Token? colon = null;
        TypeSyntax? exceptionType = null;

        if (IsAtIdentifier())
        {
            name = Advance();
            colon = ExpectAfter(TokenKind.Colon, "'catch' parameter name");
            exceptionType = ParseFullTypeSyntax();
        }

        var body = ParseBlock();

        return new CatchClause(catchKeyword, name, colon, exceptionType, body);
    }

    private ReturnExpression ParseReturnExpression(in ExpressionContext ctx)
    {
        var returnKeyword = Advance();

        Token? atToken = null;
        Token? label = null;
        if (Check(TokenKind.At))
        {
            atToken = Advance();
            label = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedLabelName);
        }

        return new ReturnExpression(returnKeyword, atToken, label, ParseJumpValue(ctx));
    }

    private BreakExpression ParseBreakExpression()
    {
        var breakKeyword = Advance();

        Token? atToken = null;
        Token? label = null;

        if (Check(TokenKind.At))
        {
            atToken = Advance();
            label = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedLabelName);
        }

        return new BreakExpression(breakKeyword, atToken, label);
    }

    private ContinueExpression ParseContinueExpression()
    {
        var continueKeyword = Advance();

        Token? atToken = null;
        Token? label = null;

        if (Check(TokenKind.At))
        {
            atToken = Advance();
            label = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedLabelName);
        }

        return new ContinueExpression(continueKeyword, atToken, label);
    }

    private ThrowExpression ParseThrowExpression(in ExpressionContext ctx) => new(throwKeyword: Advance(), ParseJumpValue(ctx));

    /// <summary>
    /// Whether a <c>return</c> or <c>throw</c> has no value, because what is around it ends or goes on here. The
    /// <c>:</c> is that of a ternary: <c>c ? return : 1</c>.
    /// </summary>
    private bool IsAtEndOfJump(in ExpressionContext ctx) => IsAtBodyEnd || Current.Kind is TokenKind.Semicolon
        or TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.Comma or TokenKind.Colon
        || (ctx.IsTrailingLambdaSuppressed && Check(TokenKind.OpenBrace));

    /// <summary>
    /// Parses the value of a <c>return</c> or <c>throw</c>, if there is one. An assignment has none, so
    /// <c>return x = 2</c> is an error.
    /// </summary>
    private Expression? ParseJumpValue(in ExpressionContext ctx)
    {
        if (IsAtEndOfJump(ctx) || CurrentIsSoftTerminator(ctx) || Current.Kind is TokenKind.ElseKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword)
            return null;

        var value = ParseExpressionCore((int)Precedence.None, ctx);
        return NextInfixOperator(ctx)?.Assignment is { } assignment
            ? throw Error(DiagnosticDescriptors.Parser.ExpectedToken, "end of expression", $"'{assignment.Spelling}'")
            : value;
    }

    private SelfExpression ParseSelfExpression()
    {
        var selfKeyword = Advance();
        var (atToken, label) = ParseTypeLabel();
        return new SelfExpression(selfKeyword, atToken, label);
    }

    private SuperExpression ParseSuperExpression()
    {
        var superKeyword = Advance();
        Token? lessThan = null;
        TypeSyntax? baseType = null;
        Token? greaterThan = null;

        // 'super' is no value, so a '<' after it is no comparison. The binder reports one that is meant as such,
        // because no member follows 'super'.
        if (Check(TokenKind.LessThan) && (IsAttachedToPrevious() || PeekPastTypeArguments() is not null))
        {
            lessThan = Advance();
            baseType = WithEntryBody(null, ParseFullTypeSyntax);
            greaterThan = Expect(TokenKind.GreaterThan);
        }

        var (atToken, label) = ParseTypeLabel();
        return new SuperExpression(superKeyword, lessThan, baseType, greaterThan, atToken, label);
    }

    /// <summary>Parses the <c>@T</c> after <c>self</c> or <c>super</c>, if there is one.</summary>
    private (Token? AtToken, Token? Label) ParseTypeLabel()
        => Check(TokenKind.At) ? (Advance(), ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedLabelName)) : (null, null);

    private ObjectLiteralExpression ParseObjectLiteralExpression()
    {
        var objectKeyword = Advance();

        Token? colon = null;
        var baseTypes = SeparatedList<TypeSyntax>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            baseTypes = ParseSeparatedTypeList();
        }

        var openBrace = ExpectAfter(TokenKind.OpenBrace, "'object' header");
        var (members, semicolons) = ParseTypeMembers(objectKeyword.Kind);
        var closeBrace = ExpectCloseBrace("'object' body");

        return new ObjectLiteralExpression(objectKeyword, colon, baseTypes, openBrace, members, semicolons, closeBrace);
    }

    private StackallocExpression ParseStackallocExpression()
    {
        var stackallocKeyword = Advance();
        var elementType = ParseTypeSyntax();
        var openBracket = ExpectAfter(TokenKind.OpenBracket, "'stackalloc' type");
        var size = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default.EnteringBrackets());
        var closeBracket = ExpectAfter(TokenKind.CloseBracket, "'stackalloc' size");
        return new StackallocExpression(stackallocKeyword, elementType, openBracket, size, closeBracket);
    }

    private KeyPathExpression ParseKeyPathExpression()
    {
        var backslash = Advance();

        TypeSyntax? type = null;
        if (IsAtIdentifier())
        {
            // Every name after a dot is a component.
            type = ParseSimpleTypeName();
        }

        var components = ImmutableArray.CreateBuilder<KeyPathComponent>();
        while (Check(TokenKind.Dot) && !IsAtEntryWithLeadingDot())
        {
            var dot = Advance();
            var member = ExpectMemberName(DiagnosticDescriptors.Parser.ExpectedKeyPathMember);
            components.Add(new KeyPathComponent(dot, member));
        }

        return new KeyPathExpression(backslash, type, components.ToImmutable());
    }

    private Expression ParseLambdaOrBlockExpression()
    {
        var openBrace = Advance();

        // Without an arrow, a lambda declares no parameters and may use 'it'.
        var (parameters, arrowTokens) = IsLambdaStart()
            ? ParseLambdaParameters()
            : (SeparatedList<LambdaParameter>.Empty, []);

        var (statements, semicolons) = ParseStatementList();
        var closeBrace = ExpectCloseBrace();
        return new LambdaExpression(openBrace, parameters, arrowTokens, statements, semicolons, closeBrace);
    }

    /// <summary>
    /// Whether a lambda starts with parameters: there is an arrow at once, after a name, or somewhere after a name and
    /// a <c>,</c> or <c>:</c>.
    /// </summary>
    private bool IsLambdaStart()
    {
        if (IsArrowNext())
            return true;
        if (!IsAtIdentifier())
            return false;
        if (IsArrowNext(1))
            return true;
        if (Peek(1).Kind is not (TokenKind.Comma or TokenKind.Colon))
            return false;

        for (var offset = 2; !IsBodyEnd(Peek(offset).Kind); offset++)
        {
            if (IsArrowNext(offset))
                return true;
        }

        return false;
    }

    private (SeparatedList<LambdaParameter> Parameters, ImmutableArray<Token> ArrowTokens) ParseLambdaParameters()
    {
        var parameters = ImmutableArray.CreateBuilder<LambdaParameter>();
        var commas = ImmutableArray.CreateBuilder<Token>();

        if (!IsArrowNext())
        {
            parameters.Add(ParseLambdaParameter());
            while (Check(TokenKind.Comma))
            {
                commas.Add(Advance());
                parameters.Add(ParseLambdaParameter());
            }
        }

        var arrowTokens = ExpectArrow();
        return (new(parameters.ToImmutable(), commas.ToImmutable()), arrowTokens);
    }

    private LambdaParameter ParseLambdaParameter()
    {
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "parameter");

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
