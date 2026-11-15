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
    /// Parses a block. A block whose <c>{</c> is missing has no statements when nothing follows
    /// it (<see cref="SkipsBody"/>), so an enclosing construct keeps its closer.
    /// </summary>
    private Block ParseBlock()
    {
        var openBrace = Expect(TokenKind.OpenBrace);
        return SkipsBody(openBrace)
            ? new Block(openBrace, [], MissingBodyCloseBrace(openBrace))
            : ParseBlockBody(openBrace);
    }

    /// <summary>
    /// Parses the statements of a block after its <c>{</c>, real or missing, through its
    /// <c>}</c>. A missing <c>{</c> opened no delimiter, so its <c>}</c> ends none, and the
    /// block also ends at a closer an enclosing construct awaits.
    /// </summary>
    private Block ParseBlockBody(Token openBrace)
    {
        var statements = ImmutableArray.CreateBuilder<Statement>();

        while (!IsAtBodyEnd(openBrace))
        {
            var positionBefore = _position;
            statements.Add(ParseStatement());

            // A closer other than '}' left after the statement cannot end the block: skip
            // it, without reporting it twice. A newline before it still ends the statement.
            var endsLine = IsAtStartOfLine();
            while (IsAtForeignCloser() && !EndsBodyWithoutOpenBrace(openBrace))
                SkipUnexpectedToken();

            // A statement that consumed nothing stopped at a closer other than '}' that this
            // block does not end at, now skipped; the skip below only guards release builds
            // against a parser bug.
            Debug.Assert(_position > positionBefore, "A statement consumes a token or stops at a closer other than '}' that the block does not end at, which is skipped.");
            if (_position == positionBefore)
                SkipUnexpectedToken();

            // Statement terminator: explicit ';', a newline before the next token,
            // or end of block. Two statements on one line without ';' is an error,
            // reported when a statement can start at the next token and that token has
            // no error yet; any other token is left for the next statement to report.
            if (Check(TokenKind.Semicolon))
            {
                Advance();
            }
            else if (!Check(TokenKind.CloseBrace) && !IsAtEnd && !endsLine && !IsAtStartOfLine()
                && CanStartStatement() && !IsReportedAt(_position))
            {
                ReportError(DiagnosticDescriptors.Parser.MissingSeparator, "statements");
            }
        }

        var closeBrace = ExpectBodyCloseBrace(openBrace);
        return new Block(openBrace, statements.ToImmutable(), closeBrace);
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
        return IsAssignmentOperator() ? ParseAssignmentStatement(expr) : new ExpressionStatement(expr, null);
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

    private bool IsAssignmentOperator() => Current.Kind switch
    {
        TokenKind.Equals => !CheckSequence(TokenKind.Equals, TokenKind.Equals), // = but not == or ===
        TokenKind.Plus or TokenKind.Minus or TokenKind.Star or TokenKind.Slash or TokenKind.Percent
            => CheckSequence(Current.Kind, TokenKind.Equals), // +=, -=, *=, /=, %=
        _ => false,
    };

    /// <summary>
    /// The assignment operator at the current token and the number of tokens that spell it.
    /// Call only where <see cref="IsAssignmentOperator"/> holds.
    /// </summary>
    private (AssignmentOperatorKind Kind, int TokenCount) CurrentAssignmentOperator() => Current.Kind switch
    {
        TokenKind.Equals => (AssignmentOperatorKind.Assign, 1),
        TokenKind.Plus => (AssignmentOperatorKind.AddAssign, 2),
        TokenKind.Minus => (AssignmentOperatorKind.SubtractAssign, 2),
        TokenKind.Star => (AssignmentOperatorKind.MultiplyAssign, 2),
        TokenKind.Slash => (AssignmentOperatorKind.DivideAssign, 2),
        TokenKind.Percent => (AssignmentOperatorKind.ModuloAssign, 2),
        _ => throw new UnreachableException("IsAssignmentOperator admits only these token kinds."),
    };

    private AssignmentStatement ParseAssignmentStatement(Expression target)
    {
        var (opKind, tokenCount) = CurrentAssignmentOperator();
        var tokens = AdvanceTokens(tokenCount);

        // Assignments are not expressions, so the value cannot be another assignment.
        var value = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new AssignmentStatement(target, tokens, opKind, value);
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
            return new ForStatement(label, atToken, forKeyword, null, pattern.Names[0], pattern,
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
        names.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        while (Check(TokenKind.Comma))
        {
            Advance(); // ,
            names.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        }

        var closeParen = ExpectAfter(TokenKind.CloseParen, "destructured names");
        return new DestructuringPattern(openParen, names.ToImmutable(), closeParen);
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
