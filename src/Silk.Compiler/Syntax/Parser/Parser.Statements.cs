using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// Parses a block, from its <c>{</c> through its <c>}</c>. A block whose <c>{</c> is
    /// missing is empty, and its <c>}</c> is missing too.
    /// </summary>
    private Block ParseBlock()
    {
        var openBrace = ExpectOpener(TokenKind.OpenBrace, TokenKind.CloseBrace);
        return openBrace.IsMissing
            ? new Block(openBrace, [], [], ExpectCloser(openBrace, TokenKind.CloseBrace))
            : ParseBlockBody(openBrace);
    }

    /// <summary>
    /// Parses the statements of a block whose <c>{</c> has been consumed and awaits its
    /// <c>}</c>, through that <c>}</c>. Each run of tokens that starts no statement is
    /// skipped into one error statement, reported once.
    /// </summary>
    private Block ParseBlockBody(Token openBrace)
    {
        var statements = ImmutableArray.CreateBuilder<Statement>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        while (!IsAtEnd && !IsAtAwaitedCloser())
        {
            var start = _position;
            statements.Add(CanStartStatement(this) ? ParseStatement() : SkipToErrorStatement());
            Debug.Assert(_position > start, "A statement consumed no token.");

            // Statement terminator: explicit ';', a newline before the next token,
            // or end of block. Two statements on one line without ';' is an error.
            if (Check(TokenKind.Semicolon))
                separators.Add(Advance());
            else if (!IsAtEnd && !IsAtAwaitedCloser() && !IsAtStartOfLine())
                ReportError(DiagnosticDescriptors.Parser.MissingSeparator, "statements");
        }

        var closeBrace = ExpectCloser(openBrace, TokenKind.CloseBrace);
        return new Block(openBrace, statements.ToImmutable(), separators.ToImmutable(), closeBrace);
    }

    /// <summary>
    /// Whether the current token starts a statement: an expression, a loop, a declaration,
    /// or a <c>;</c> that ends a statement. Tokens skipped in a block stop here.
    /// </summary>
    private static bool CanStartStatement(Parser parser) =>
        CanStartExpression(parser.Current.Kind) || parser.IsAtDeclarationStart()
            || parser.Current.Kind == TokenKind.Semicolon;

    /// <summary>
    /// Skips the tokens from the current one up to the next that starts a statement, and
    /// returns them as one error statement, reported once.
    /// </summary>
    private ExpressionStatement SkipToErrorStatement()
    {
        var (skipped, span, message) = SkipRun(CanStartStatement, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
        return new ExpressionStatement(new ErrorExpression(span, message, skipped), null);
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
        var openParen = OpenDelimiter(TokenKind.CloseParen);
        var names = ImmutableArray.CreateBuilder<Token>();
        var commas = ImmutableArray.CreateBuilder<Token>();
        names.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        while (Check(TokenKind.Comma))
        {
            commas.Add(Advance());
            names.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        }

        var skipped = SkipToCloser(openParen, TokenKind.CloseParen, static p => p.Current.Kind is TokenKind.InKeyword or TokenKind.OpenBrace);
        var closeParen = ExpectCloser(openParen, TokenKind.CloseParen, "destructured names");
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
