using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    private Block ParseBlock()
    {
        var openBrace = Expect(TokenKind.OpenBrace);
        var (statements, semicolons) = ParseStatementList();
        var closeBrace = Expect(TokenKind.CloseBrace);
        return new Block(openBrace, statements, semicolons, closeBrace);
    }

    /// <summary>
    /// Parses the statements after a <c>{</c>, up to its <c>}</c>, which is left unconsumed,
    /// with the <c>;</c> written after them.
    /// </summary>
    private (ImmutableArray<Statement> Statements, ImmutableArray<Token> Semicolons) ParseStatementList()
    {
        var statements = ImmutableArray.CreateBuilder<Statement>();
        var semicolons = ImmutableArray.CreateBuilder<Token>();

        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var positionBefore = _position;
            statements.Add(ParseStatementOrRecover());

            // Statement terminator: explicit ';', a newline before the next token,
            // or end of block. What follows a statement on its line without ';' is
            // skipped as an error.
            if (!Check(TokenKind.Semicolon) && !Check(TokenKind.CloseBrace) && !IsAtEnd && !IsAtStartOfLine())
                statements.Add(SkipStatementRun(DiagnosticDescriptors.Parser.MissingSeparator, "statements"));

            if (Check(TokenKind.Semicolon))
                semicolons.Add(Advance());
            Debug.Assert(_position > positionBefore, "A statement consumed no token.");
        }

        return (statements.ToImmutable(), semicolons.ToImmutable());
    }

    /// <summary>
    /// Parses a statement: a declaration, a loop (labeled or not), an assignment or an
    /// expression. Loops and assignments are statements only, never expressions.
    /// </summary>
    private Statement ParseStatement()
    {
        if (IsAtLocalDeclarationStart())
            return ParseDeclarationStatement();

        if (IsLoopKeyword(Current.Kind))
            return ParseLoopStatement(null, null);

        // A label names the loop after it; a label with no loop is reported by
        // expression parsing, which abandons the statement.
        if (IsAtLabel() && IsLoopKeyword(Peek(2).Kind))
        {
            var label = Advance(); // identifier
            var atToken = Advance(); // @
            return ParseLoopStatement(label, atToken);
        }

        var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return MatchInfixOperator()?.Assignment is { } assignment
            ? ParseAssignmentStatement(expr, assignment)
            : new ExpressionStatement(expr, null);
    }

    /// <summary>
    /// Parses a declaration in a block: a <c>let</c> or <c>var</c> is a local, anything
    /// else (a function or a type) is kept as the declaration it is.
    /// </summary>
    private Statement ParseDeclarationStatement() => ParseDeclaration() switch
    {
        PropertyDeclaration local => new LocalDeclarationStatement(local.Modifiers, local.Keyword, local.Name,
            local.Colon, local.Type, local.EqualsToken, local.Initializer, local.Accessors),
        Declaration declaration => new DeclarationStatement(declaration),
        _ => throw new UnreachableException("A declaration start always parses as a declaration."),
    };

    private AssignmentStatement ParseAssignmentStatement(Expression target, AssignmentOperatorInfo assignment)
    {
        var tokens = AdvanceTokens(assignment.TokenSequence.Length);

        // Assignments are not expressions, so the value cannot be another assignment.
        var value = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new AssignmentStatement(target, tokens, assignment.Kind, value);
    }

    /// <summary>
    /// Whether the current token starts a declaration in a block: a declaration keyword,
    /// after any modifiers but <c>ref</c>, which does not start a local declaration.
    /// </summary>
    private bool IsAtLocalDeclarationStart() => IsDeclarationKeyword(PeekPastModifiers(passRef: false));

    /// <summary>
    /// Whether the current token starts a top-level declaration: a declaration keyword, after any modifiers.
    /// </summary>
    private bool IsAtDeclarationStart() => IsDeclarationKeyword(PeekPastModifiers(passRef: true));

    /// <summary>
    /// Whether the current token starts a type member: a member keyword, after any modifiers.
    /// </summary>
    private bool IsAtMemberStart() => IsMemberKeyword(PeekPastModifiers(passRef: true));

    /// <summary>
    /// The kind of the first token from the current one that is not a modifier, passing
    /// over <c>ref</c> only when <paramref name="passRef"/> is set.
    /// </summary>
    private TokenKind PeekPastModifiers(bool passRef)
    {
        var offset = 0;
        while (Peek(offset).Kind is var kind && IsModifier(kind) && (passRef || kind != TokenKind.RefKeyword))
            offset++;
        return Peek(offset).Kind;
    }

    internal static bool IsDeclarationKeyword(TokenKind kind) =>
        kind is TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.FuncKeyword
            or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
            or TokenKind.ObjectKeyword or TokenKind.ExtensionKeyword or TokenKind.EnumKeyword;

    private static bool IsMemberKeyword(TokenKind kind) =>
        kind is TokenKind.FuncKeyword or TokenKind.LetKeyword or TokenKind.VarKeyword
            or TokenKind.InitKeyword or TokenKind.DeinitKeyword or TokenKind.SubscriptKeyword
            or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
            or TokenKind.EnumKeyword;

    private static bool IsLoopKeyword(TokenKind kind) =>
        kind is TokenKind.ForKeyword or TokenKind.WhileKeyword or TokenKind.DoKeyword;

    /// <summary>
    /// Whether the current token starts a label: a name followed by <c>@</c>.
    /// </summary>
    private bool IsAtLabel() => Current.Kind == TokenKind.Identifier && Peek(1).Kind == TokenKind.At;

    /// <summary>
    /// Parses the loop at the current loop keyword, under <paramref name="label"/> if it has one.
    /// </summary>
    private Statement ParseLoopStatement(Token? label, Token? atToken) => Current.Kind switch
    {
        TokenKind.ForKeyword => ParseForStatement(label, atToken),
        TokenKind.WhileKeyword => ParseWhileStatement(label, atToken),
        TokenKind.DoKeyword => ParseDoWhileStatement(label, atToken),
        _ => throw new UnreachableException("Call only at a loop keyword."),
    };

    private ForStatement ParseForStatement(Token? label, Token? atToken)
    {
        var forKeyword = Advance(); // for

        // for (a, b) in ...
        if (Check(TokenKind.OpenParen))
        {
            var pattern = ParseDestructuringPattern();
            var patternIn = ExpectAfter(TokenKind.InKeyword, "variable");
            var patternIterable = ParseConditionExpression();
            var patternBody = ParseBlock();
            return new ForStatement(label, atToken, forKeyword, null, null, pattern,
                null, null, patternIn, patternIterable, patternBody);
        }

        // for name [: Type] in ... (a `let` or `var` is kept for the binder to reject)
        Token? bindingKeyword = Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword ? Advance() : null;
        var variableName = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "variable");

        Token? colon = null;
        TypeSyntax? variableType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            variableType = ParseFullTypeSyntax();
        }

        var inKeyword = ExpectAfter(TokenKind.InKeyword, "variable");
        var iterable = ParseConditionExpression();
        var body = ParseBlock();

        return new ForStatement(label, atToken, forKeyword, bindingKeyword, variableName, null,
            colon, variableType, inKeyword, iterable, body);
    }

    private DestructuringPattern ParseDestructuringPattern()
    {
        var openParen = Advance(); // (
        var names = ImmutableArray.CreateBuilder<Token>();
        var commas = ImmutableArray.CreateBuilder<Token>();
        names.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        while (Check(TokenKind.Comma))
        {
            commas.Add(Advance());
            names.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        }

        var closeParen = ExpectAfter(TokenKind.CloseParen, "destructured names");
        return new DestructuringPattern(openParen, names.ToImmutable(), commas.ToImmutable(), closeParen);
    }

    private WhileStatement ParseWhileStatement(Token? label, Token? atToken)
    {
        var whileKeyword = Advance(); // while
        var condition = ParseConditionExpression();
        var body = ParseBlock();

        return new WhileStatement(label, atToken, whileKeyword, condition, body);
    }

    private DoWhileStatement ParseDoWhileStatement(Token? label, Token? atToken)
    {
        var doKeyword = Advance(); // do
        var body = ParseBlock();
        var whileKeyword = ExpectAfter(TokenKind.WhileKeyword, "'do' block");
        var condition = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);

        return new DoWhileStatement(label, atToken, doKeyword, body, whileKeyword, condition);
    }
}
