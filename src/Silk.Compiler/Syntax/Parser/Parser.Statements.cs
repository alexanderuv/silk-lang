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
    /// <summary>
    /// Parses a block. A block whose <c>{</c> is missing opened nothing, so it is empty and its
    /// <c>}</c> is missing too.
    /// </summary>
    private Block ParseBlock()
    {
        var openBrace = Expect(TokenKind.OpenBrace);
        return ParseDelimitedContents(openBrace, () => ParseBlockBody(openBrace),
            () => new Block(openBrace, [], [], ExpectClosing(openBrace, TokenKind.CloseBrace)));
    }

    /// <summary>
    /// Parses the statements of a block after its <c>{</c> through its <c>}</c>. The block ends
    /// at a closer an open delimiter awaits, its own <c>}</c> or an enclosing construct's
    /// closer, or at the end of the file. Tokens that cannot start a statement are skipped
    /// into one error statement.
    /// </summary>
    private Block ParseBlockBody(Token openBrace)
    {
        var statements = ImmutableArray.CreateBuilder<Statement>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        while (!IsAtEnd && !IsAtAwaitedCloser())
        {
            if (!CanStartStatement())
            {
                statements.Add(new ExpressionStatement(SkipToRecoverySetAsExpression(RecoveryConstruct.Block), null));
                continue;
            }

            var positionBefore = _position;
            statements.Add(ParseStatement());
            // A statement consumes the token that starts it; the guard keeps release builds
            // making progress should a parser bug break that.
            Debug.Assert(_position > positionBefore, "A statement consumes the token that starts it.");
            if (_position == positionBefore)
                statements.Add(new ExpressionStatement(CreateErrorExpression(), null));

            // Statement terminator: explicit ';', a newline before the next token, or the end
            // of the block. Two statements on one line without ';' is an error.
            if (Check(TokenKind.Semicolon))
                separators.Add(Advance());
            else if (!IsAtStartOfLine() && CanStartStatement())
                ReportError(DiagnosticDescriptors.Parser.MissingSeparator, "statements");
        }

        var closeBrace = ExpectClosing(openBrace, TokenKind.CloseBrace);
        return new Block(openBrace, statements.ToImmutable(), separators.ToImmutable(), closeBrace);
    }

    /// <summary>
    /// Parses a statement: a declaration, a loop (labeled or not), an assignment or an
    /// expression. Loops and assignments are statements only, never expressions.
    /// </summary>
    private Statement ParseStatement()
    {
        if (IsAtDeclarationStart())
            return ParseDeclarationStatement();

        if (IsLoopKeyword(Current.Kind))
            return ParseLoopStatement(null, null);

        // A label names the loop after it; a label with no loop is reported by
        // expression parsing, which then carries on from the error.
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
    /// True if a statement can start at the current token: a declaration, a loop or an
    /// expression, which covers a label and an assignment target.
    /// </summary>
    private bool CanStartStatement() =>
        IsAtDeclarationStart() || IsLoopKeyword(Current.Kind) || CanStartExpression(Current.Kind);

    private bool IsAtDeclarationStart()
    {
        var kind = Current.Kind;

        // Direct declaration keywords
        if (IsDeclarationKeyword(kind))
            return true;

        // Check for modifier followed by declaration
        if (IsModifierKeyword(kind))
        {
            // Look ahead to see if this leads to a declaration
            var pos = _position;
            while (pos < _tokens.Count && IsModifierKeyword(_tokens[pos].Kind))
                pos++;
            if (pos < _tokens.Count)
                return IsDeclarationKeyword(_tokens[pos].Kind);
        }

        return false;
    }

    private static bool IsDeclarationKeyword(TokenKind kind) =>
        kind is TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.FuncKeyword
            or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
            or TokenKind.ObjectKeyword or TokenKind.ExtensionKeyword or TokenKind.EnumKeyword;

    private static bool IsModifierKeyword(TokenKind kind) =>
        kind is TokenKind.PublicKeyword or TokenKind.PrivateKeyword
            or TokenKind.ProtectedKeyword or TokenKind.InternalKeyword
            or TokenKind.OpenKeyword or TokenKind.FinalKeyword
            or TokenKind.AbstractKeyword or TokenKind.OverrideKeyword
            or TokenKind.SealedKeyword or TokenKind.ConstKeyword
            or TokenKind.OperatorKeyword or TokenKind.InfixKeyword
            or TokenKind.MutatingKeyword or TokenKind.VarargKeyword
            or TokenKind.LocalKeyword;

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

        var skipped = SkipToCloser(TokenKind.CloseParen);
        var closeParen = ExpectClosing(openParen, TokenKind.CloseParen, "destructured names");
        return new DestructuringPattern(openParen, names.ToImmutable(), commas.ToImmutable(), skipped, closeParen);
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
