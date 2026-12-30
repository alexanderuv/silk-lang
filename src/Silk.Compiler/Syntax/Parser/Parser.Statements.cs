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
        var closeBrace = ExpectCloseBrace();
        return new Block(openBrace, statements, semicolons, closeBrace);
    }

    /// <summary>
    /// Parses statements up to the end of the body, which is left unconsumed. What follows a statement on its line
    /// without a <c>;</c> is skipped as an error.
    /// </summary>
    private (ImmutableArray<Statement> Statements, ImmutableArray<Token> Semicolons) ParseStatementList()
    {
        var statements = ImmutableArray.CreateBuilder<Statement>();
        var semicolons = ImmutableArray.CreateBuilder<Token>();

        while (!IsAtBodyEnd)
        {
            var positionBefore = _tokens.Position;
            statements.Add(ParseStatementOrRecover());
            if (!Check(TokenKind.Semicolon) && !IsAtBodyEnd && !IsAtStartOfLine())
                statements.Add(SkipRestOfLine());

            if (Check(TokenKind.Semicolon))
                semicolons.Add(Advance());
            Debug.Assert(_tokens.Position > positionBefore, "A statement consumed no token.");
        }

        return (statements.ToImmutable(), semicolons.ToImmutable());
    }

    private Statement ParseStatement()
    {
        var outer = EnterNested("statement");
        var statement = ParseStatementCore();
        LeaveNested(outer);
        return statement;
    }

    private Statement ParseStatementCore()
    {
        if (IsAtDeclarationStart())
            return ParseDeclarationStatement();

        if (Keywords.StartsLoop(Current.Kind))
            return ParseLoopStatement(null, null);

        // A label with no loop is reported where an expression is parsed.
        if (IsAtLabel() && Keywords.StartsLoop(Peek(2).Kind))
        {
            var label = Advance();
            var atToken = Advance();
            return ParseLoopStatement(label, atToken);
        }

        var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return NextInfixOperator(ExpressionContext.Default)?.Assignment is { } assignment
            ? ParseAssignmentStatement(expr, assignment)
            : new ExpressionStatement(expr, null);
    }

    private Statement ParseDeclarationStatement() => ParseDeclaration() switch
    {
        PropertyDeclaration local => new LocalDeclarationStatement(local.Modifiers, local.Keyword, local.Name,
            local.Colon, local.Type, local.EqualsToken, local.Initializer,
            local.ByKeyword, local.DelegateTarget, local.Accessors),
        Declaration declaration => new DeclarationStatement(declaration),
        _ => throw new UnreachableException("A declaration start always parses as a declaration."),
    };

    private AssignmentStatement ParseAssignmentStatement(Expression target, AssignmentOperatorInfo assignment)
    {
        var tokens = AdvanceTokens(assignment.TokenSequence.Length);

        var value = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new AssignmentStatement(target, tokens, assignment.Kind, value);
    }

    /// <summary>
    /// Whether a declaration starts here and not a statement. <c>infix</c> and <c>extension</c> are names unless a
    /// declaration follows them.
    /// </summary>
    private bool IsAtDeclarationStart() => Current.Kind switch
    {
        TokenKind.InfixKeyword => IsAtInfixOnDeclarationLine() || PeekPastModifiers() == TokenKind.FuncKeyword,
        TokenKind.ExtensionKeyword => ExtendedTypeOffset() is not null,
        _ => Keywords.StartsDeclaration(PeekPastModifiers()),
    };

    /// <summary>
    /// Whether a declaration or directive starts here. No statement can, so an <c>infix</c> or <c>extension</c> at the
    /// start of a line is no name.
    /// </summary>
    private bool IsAtTopLevelStart()
        => Current.Kind is TokenKind.NamespaceKeyword or TokenKind.ImportKeyword
            || IsAtDeclarationStart() || (IsAtStartOfLine() && Keywords.StartsDeclaration(PeekPastModifiers()));

    /// <summary>
    /// Whether the <c>infix</c> is a modifier, because a declaration follows it on its line. The binder reports one
    /// before anything but a <c>func</c>.
    /// </summary>
    private bool IsAtInfixOnDeclarationLine(int offset = 0)
        => Keywords.StartsDeclaration(PeekPastModifiers(offset)) && !IsAtStartOfLine(offset + 1);

    /// <summary>
    /// Finds the offset of the type that an <c>extension</c> extends, or <see langword="null"/> if no name follows on
    /// its line. <c>extension And b</c> is a declaration, and <c>extension&lt;Int&gt;(2)</c> a call.
    /// </summary>
    private int? ExtendedTypeOffset(int offset = 0)
    {
        var next = offset + 1;
        var end = Peek(next).Kind == TokenKind.LessThan ? PeekPastTypeParameters(next) : next;
        return end is { } typeOffset
            && !IsAtStartOfLine(next)
            && !IsAtStartOfLine(typeOffset)
            && IsIdentifier(Peek(typeOffset).Kind)
                ? typeOffset
                : null;
    }

    /// <summary>
    /// Finds the offset after the type parameters that start at <paramref name="offset"/>, or <see langword="null"/> if
    /// it is a comparison. The <c>&gt;</c> of an arrow closes nothing.
    /// </summary>
    private int? PeekPastTypeParameters(int offset)
    {
        if (!IsIdentifier(Peek(offset + 1).Kind)
            || Peek(offset + 2).Kind is not (TokenKind.GreaterThan or TokenKind.Comma or TokenKind.Colon))
        {
            return null;
        }

        for (var depth = 0; Peek(offset).Kind is not (TokenKind.OpenBrace or TokenKind.CloseBrace or TokenKind.EndOfFile); offset++)
        {
            if (Peek(offset).Kind == TokenKind.LessThan)
                depth++;
            else if (Peek(offset).Kind == TokenKind.GreaterThan && Peek(offset - 1).Kind != TokenKind.Minus && --depth == 0)
                return offset + 1;
        }

        return null;
    }

    private bool IsAtMemberStart() => Keywords.StartsMember(PeekPastModifiers());

    private TokenKind PeekPastModifiers(int offset = 0) => Peek(OffsetPastModifiers(offset)).Kind;

    private int OffsetPastModifiers(int offset = 0)
    {
        while (IsModifier(Peek(offset).Kind))
            offset++;
        return offset;
    }

    /// <summary>Whether a label is here: a name and a <c>@</c>.</summary>
    private bool IsAtLabel() => IsIdentifier(Current.Kind) && Peek(1).Kind == TokenKind.At;

    private Statement ParseLoopStatement(Token? label, Token? atToken) => Current.Kind switch
    {
        TokenKind.ForKeyword => ParseForStatement(label, atToken),
        TokenKind.WhileKeyword => ParseWhileStatement(label, atToken),
        TokenKind.DoKeyword => ParseDoWhileStatement(label, atToken),
        _ => throw new UnreachableException("Call only at a loop keyword."),
    };

    private ForStatement ParseForStatement(Token? label, Token? atToken)
    {
        var forKeyword = Advance();

        if (Check(TokenKind.OpenParen))
        {
            var pattern = ParseDestructuringPattern();
            var patternIn = ExpectAfter(TokenKind.InKeyword, "variable");
            var (patternIterable, patternBody) = ParseConditionAndBody();
            return new ForStatement(label, atToken, forKeyword, null, null, pattern,
                null, null, patternIn, patternIterable, patternBody);
        }

        // A 'let' or 'var' is an error, which the binder reports.
        Token? bindingKeyword = Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword ? Advance() : null;
        var variableName = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "variable");

        Token? colon = null;
        TypeSyntax? variableType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            variableType = ParseFullTypeSyntax();
        }

        var inKeyword = ExpectAfter(TokenKind.InKeyword, "variable");
        var (iterable, body) = ParseConditionAndBody();

        return new ForStatement(label, atToken, forKeyword, bindingKeyword, variableName, null,
            colon, variableType, inKeyword, iterable, body);
    }

    private DestructuringPattern ParseDestructuringPattern()
    {
        var openParen = Advance();
        var names = ImmutableArray.CreateBuilder<Token>();
        var commas = ImmutableArray.CreateBuilder<Token>();
        names.Add(ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        while (Check(TokenKind.Comma))
        {
            commas.Add(Advance());
            names.Add(ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        }

        var closeParen = ExpectAfter(TokenKind.CloseParen, "destructured names");
        return new DestructuringPattern(openParen, names.ToImmutable(), commas.ToImmutable(), closeParen);
    }

    private WhileStatement ParseWhileStatement(Token? label, Token? atToken)
    {
        var whileKeyword = Advance();
        var (condition, body) = ParseConditionAndBody();

        return new WhileStatement(label, atToken, whileKeyword, condition, body);
    }

    private DoWhileStatement ParseDoWhileStatement(Token? label, Token? atToken)
    {
        var doKeyword = Advance();
        var body = ParseBlock();
        var whileKeyword = ExpectAfter(TokenKind.WhileKeyword, "'do' block");
        var condition = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);

        return new DoWhileStatement(label, atToken, doKeyword, body, whileKeyword, condition);
    }
}
