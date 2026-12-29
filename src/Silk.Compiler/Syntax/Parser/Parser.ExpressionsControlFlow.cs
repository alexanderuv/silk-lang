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
    private IfExpression ParseIfExpression()
    {
        var ifKeyword = Advance(); // if
        var (condition, thenBranch) = ParseConditionAndBody(ifKeyword);

        Token? elseKeyword = null;
        SyntaxNode? elseBranch = null;

        // An 'else ->' is an entry of the 'when' around this 'if'.
        if (Check(TokenKind.ElseKeyword) && !IsArrowNext(offset: 1))
        {
            elseKeyword = Advance();
            // else if ...
            if (Check(TokenKind.IfKeyword))
            {
                var outer = EnterNested("expression");
                elseBranch = ParseIfExpression();
                LeaveNested(outer);
            }
            else
            {
                elseBranch = ParseBody(elseKeyword.Value);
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
        var semicolons = ImmutableArray.CreateBuilder<Token>();

        // Each entry is lowered to an 'if' in the 'else' of the one before it.
        var (outer, outerBody) = (_nesting, _body);
        _body = _body.Enter(BodyKind.WhenEntries, openBrace, _position);
        while (!IsAtBodyEnd)
        {
            var previous = EnterNested("expression");
            _body = _body with { Construct = _position };
            entries.Add(ParseWhenEntry());
            _nesting = _nesting with { Deepest = Math.Max(previous.Deepest, _nesting.Deepest) };

            // Entries are terminated like statements: ';', a newline, or the closing brace.
            if (Check(TokenKind.Semicolon))
                semicolons.Add(Advance());
            else if (!IsAtBodyEnd && !IsAtStartOfLine())
                throw new AbandonedSyntaxException(ReportMissingSeparator(_position, "'when' entries"));
        }

        LeaveNested(outer);
        _body = outerBody;
        var closeBrace = ExpectCloseBrace();

        return new WhenExpression(whenKeyword, subject, openBrace, entries.ToImmutable(), semicolons.ToImmutable(), closeBrace);
    }

    private WhenEntry ParseWhenEntry()
    {
        // Check for else entry
        if (Check(TokenKind.ElseKeyword))
        {
            var elseKeyword = Advance();
            var arrow = ExpectArrow();
            var body = ParseWhenBody();
            return new WhenEntry(SeparatedList<WhenCondition>.Empty, arrow, body, isElse: true, elseKeyword);
        }

        // Parse conditions (comma-separated)
        var conditions = ImmutableArray.CreateBuilder<WhenCondition>();
        var commas = ImmutableArray.CreateBuilder<Token>();
        var start = _position;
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

    /// <summary>
    /// Consumes the <c>-</c> and <c>&gt;</c> of a <c>-&gt;</c> and returns them.
    /// </summary>
    private ImmutableArray<Token> ExpectArrow()
        => IsArrowNext() ? AdvanceTokens(ArrowOperator.Tokens.Length) : throw Error(DiagnosticDescriptors.Parser.ExpectedArrow);

    private WhenCondition ParseWhenCondition()
    {
        if (IsAtKeywordOfCondition())
            UseKeyword();

        // is Type or !is Type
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
    /// next line is not taken for a containment test. So does an entry that starts with a
    /// <c>.</c> (<see cref="IsAtEntryWithLeadingDot"/>).
    /// </summary>
    private SyntaxNode ParseWhenBody()
    {
        if (Check(TokenKind.OpenBrace))
            return ParseBlock(Current);

        var statement = WithEntryBodyAt(BracketDepth, ParseStatement);
        return statement is ExpressionStatement expressionStatement ? expressionStatement.Expression : statement;
    }

    private TryExpression ParseTryExpression()
    {
        var tryKeyword = Advance(); // try
        var body = ParseBody(tryKeyword);

        var catchClauses = ImmutableArray.CreateBuilder<CatchClause>();
        while (Check(TokenKind.CatchKeyword))
        {
            catchClauses.Add(ParseCatchClause());
        }

        FinallyClause? finallyClause = null;
        if (Check(TokenKind.FinallyKeyword))
        {
            var finallyKeyword = Advance();
            var finallyBody = ParseBody(finallyKeyword);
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
        var catchKeyword = Advance(); // catch

        Token? name = null;
        Token? colon = null;
        TypeSyntax? exceptionType = null;

        if (IsAtKeywordForName([TokenKind.Colon]))
            DeclareKeyword();

        // Check for parameter: name: Type or just { for catch-all. Without the {, a name may start the body.
        if (IsAtIdentifier()
            && (Peek(1).Kind == TokenKind.Colon || !(IsAtStartOfLine() || Peek(1).Kind is TokenKind.OpenParen or TokenKind.Dot)))
        {
            name = Advance();
            colon = ExpectAfter(TokenKind.Colon, "'catch' parameter name");
            exceptionType = ParseFullTypeSyntax();
        }

        var body = ParseBody(catchKeyword);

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
            label = ExpectLabelName();
        }

        // The value is optional. A newline ends a bare `return`, like any other
        // statement, as do the tokens that close or separate the enclosing construct,
        // including the ':' after a ternary's first branch (`c ? return : 1`) and the '{' of
        // the body after a condition, but not an `else` that was reported as the name of a value.
        Expression? value = null;
        if (!IsAtEndOfJump(ctx) && !CurrentIsSoftTerminator(ctx) &&
            (Current.Kind is not (TokenKind.ElseKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword) ||
                (IsDeclaredKeyword(isType: false) && Peek(1).Kind != TokenKind.OpenBrace && IsAtKeywordOfValue())))
        {
            value = ParseJumpValue(ctx);
        }
        else
        {
            _bareReturnEnd = _position;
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
            label = ExpectLabelName();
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
            label = ExpectLabelName();
        }

        return new ContinueExpression(continueKeyword, atToken, label);
    }

    private ThrowExpression ParseThrowExpression(in ExpressionContext ctx)
    {
        var throwKeyword = Advance(); // throw
        var isAtLoop = IsLoopKeyword(Current.Kind) || (IsAtLabel() && IsLoopKeyword(Peek(2).Kind));
        if (IsAtEndOfJump(ctx)
            || (IsAtStartOfLine() && (isAtLoop || !CanStartExpression() || IsAtNegatedTestOfEntry() || _throwsWithoutOperand.Contains(_position))))
        {
            // The jump is known all the same, so the code around it is still checked.
            var message = Report(DiagnosticDescriptors.Parser.ThrowWithoutException, throwKeyword.Span);

            // A ')' or ',' that nothing around the 'throw' takes belongs to the same error.
            if (!IsAtBodyEnd && !IsAtStartOfLine())
                _lastErrorStart = Current.Span.Start;
            return WithoutOperand(message);
        }

        if (!IsAtStartOfLine())
            return new ThrowExpression(throwKeyword, ParseJumpValue(ctx));

        var (start, errors, isInStatements) = (_position, _diagnostics.Count, _body.Kind == BodyKind.Statements && !IsInBracketsOfStatement);
        var expression = ParseExpressionCore((int)Precedence.None, ctx);
        var isAssignment = NextInfixOperator(ctx)?.Assignment is not null;
        if (!isAssignment && !IsAfterConditionOfEntry(start))
            return new ThrowExpression(throwKeyword, expression, isOperandOnLaterLine: true);

        // The assignment is the next statement, or the condition starts the next entry, and is not the exception. It is parsed again as
        // that, with the errors in it.
        if (isAssignment && !isInStatements)
            throw new AbandonedSyntaxException(Report(DiagnosticDescriptors.Parser.ThrowWithoutException, throwKeyword.Span));
        _diagnostics.Truncate(errors);
        _takenCloseBraces.RemoveWhere(position => position >= start);
        _position = start;
        _throwsWithoutOperand.Add(start);
        return WithoutOperand(Report(DiagnosticDescriptors.Parser.ThrowWithoutException, throwKeyword.Span));

        ThrowExpression WithoutOperand(string error)
            => new(throwKeyword, new ErrorExpression(new TextSpan(throwKeyword.Span.End, 0), error, []));
    }

    /// <summary>
    /// Whether the current token closes or separates what is around a <c>return</c> or <c>throw</c>, and starts no operand
    /// of it. The <c>:</c> is that of a ternary, as in <c>c ? return : 1</c>, and the <c>{</c> after a condition opens the body.
    /// </summary>
    private bool IsAtEndOfJump(in ExpressionContext ctx) => IsAtBodyEnd || Current.Kind is TokenKind.Semicolon
        or TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.Comma or TokenKind.Colon
        || (ctx.IsTrailingLambdaSuppressed && Check(TokenKind.OpenBrace));

    /// <summary>
    /// Parses the value of a <c>return</c> or <c>throw</c>. An assignment has no value (rule 6.9.1), so
    /// in <c>return x = 2</c> the <c>=</c> is unexpected, and the jump is not the target of an assignment.
    /// </summary>
    private Expression ParseJumpValue(in ExpressionContext ctx)
    {
        var value = ParseExpressionCore((int)Precedence.None, ctx);
        return NextInfixOperator(ctx)?.Assignment is { } assignment
            ? throw Error(DiagnosticDescriptors.Parser.UnexpectedToken, $"'{assignment.Spelling}'")
            : value;
    }

    private SelfExpression ParseSelfExpression()
    {
        var selfKeyword = Advance(); // self
        var (atToken, label) = ParseTypeLabel();
        return new SelfExpression(selfKeyword, atToken, label);
    }

    private SuperExpression ParseSuperExpression()
    {
        var superKeyword = Advance(); // super
        Token? lessThan = null;
        TypeSyntax? baseType = null;
        Token? greaterThan = null;

        // 'super' is no value, so a '<' after it is no comparison. One that is meant as such is left for the binder,
        // which reports that a member must follow 'super'.
        if (Check(TokenKind.LessThan) && (IsAttachedToPrevious() || PeekPastTypeArguments() is not null))
        {
            lessThan = Advance();
            baseType = WithEntryBodyAt(null, ParseFullTypeSyntax);
            greaterThan = Expect(TokenKind.GreaterThan);
        }

        var (atToken, label) = ParseTypeLabel();
        return new SuperExpression(superKeyword, lessThan, baseType, greaterThan, atToken, label);
    }

    /// <summary>
    /// Parses the <c>@T</c> after <c>self</c> or <c>super</c>, if there is one (rule 5.5.10).
    /// </summary>
    private (Token? AtToken, Token? Label) ParseTypeLabel()
        => Check(TokenKind.At) ? (Advance(), ExpectLabelName()) : (null, null);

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
        var (members, semicolons) = ParseTypeMembers(objectKeyword);
        var closeBrace = ExpectCloseBrace("'object' body");

        return new ObjectLiteralExpression(objectKeyword, colon, baseTypes, openBrace, members, semicolons, closeBrace);
    }

    private StackallocExpression ParseStackallocExpression()
    {
        var stackallocKeyword = Advance(); // stackalloc
        var elementType = ParseTypeSyntax();
        var openBracket = ExpectAfter(TokenKind.OpenBracket, "'stackalloc' type");
        var size = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default.EnteringBrackets());
        var closeBracket = ExpectAfter(TokenKind.CloseBracket, "'stackalloc' size");
        return new StackallocExpression(stackallocKeyword, elementType, openBracket, size, closeBracket);
    }

    private KeyPathExpression ParseKeyPathExpression()
    {
        var backslash = Advance(); // \

        // Optional type
        TypeSyntax? type = null;
        if (IsAtIdentifier())
        {
            // Every name after a dot is a component.
            type = ParseSimpleTypeName();
        }

        // Parse components (.member, .member, ...)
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
        // Lookahead to determine if this is a lambda or a block
        // Lambda patterns:
        // { x -> ... }
        // { x, y -> ... }
        // { x: Type -> ... }
        // { -> ... } (no params)
        // { ... } (implicit 'it' parameter, treated as lambda with no explicit params)

        var openBrace = Advance(); // {

        // A lambda with an arrow declares its parameters before it; any other declares
        // none and may use the implicit 'it' parameter.
        var (parameters, arrowTokens) = IsLambdaStart()
            ? ParseLambdaParameters()
            : (SeparatedList<LambdaParameter>.Empty, []);

        var (statements, semicolons) = ParseStatementList(openBrace);
        var closeBrace = ExpectCloseBrace();
        return new LambdaExpression(openBrace, parameters, arrowTokens, statements, semicolons, closeBrace);
    }

    private bool IsLambdaStart()
    {
        // The first parameter may be a keyword.
        if (IsAtKeywordOfLambda())
            DeclareKeyword();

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
        if (IsAtIdentifier())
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
                while (!IsAtBodyEnd)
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
                while (!IsAtBodyEnd)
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

    /// <summary>
    /// Parses a lambda's parameters, if any, and the <c>-&gt;</c> after them.
    /// </summary>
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
        var name = ExpectIdentifier([TokenKind.Comma, TokenKind.Colon, TokenKind.Minus], DiagnosticDescriptors.Parser.ExpectedName, "parameter");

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
