using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
    /// Parses the block of the construct that has <paramref name="owner"/>, its keyword, or the <c>{</c> itself.
    /// </summary>
    private Block ParseBlock(Token owner)
    {
        var openBrace = Expect(TokenKind.OpenBrace);
        var (statements, semicolons) = ParseStatementList(owner);
        var closeBrace = ExpectCloseBrace();
        return new Block(openBrace, statements, semicolons, closeBrace);
    }

    /// <summary>
    /// Parses the statements after a <c>{</c>, up to its end (<see cref="IsAtBodyEnd"/>),
    /// which is left unconsumed, with the <c>;</c> written after them. A <c>}</c> that belongs to a statement
    /// whose <c>{</c> is missing does not end them.
    /// </summary>
    private (ImmutableArray<Statement> Statements, ImmutableArray<Token> Semicolons) ParseStatementList(Token owner)
    {
        var (outer, outerError) = (_body, _unbracedBodyError);
        _body = _body.Enter(BodyKind.Statements, owner, _position);
        _isAccessorDue = false;
        List<BrokenStatement> broken = [];
        var statements = ImmutableArray.CreateBuilder<Statement>();
        var semicolons = ImmutableArray.CreateBuilder<Token>();

        while (true)
        {
            var positionBefore = _position;
            if (!IsAtBodyEnd)
            {
                ParseStatementOf(statements, broken);
            }
            else if (!TakeCloseBraceOf(broken, statements, semicolons))
            {
                break;
            }

            if (Check(TokenKind.Semicolon))
                semicolons.Add(Advance());
            Debug.Assert(_position > positionBefore, "A statement consumed no token.");
        }

        AddBodies(broken, statements);
        (_body, _unbracedBodyError) = (outer, outerError);
        return (statements.ToImmutable(), semicolons.ToImmutable());
    }

    /// <summary>
    /// Parses the next of <paramref name="statements"/>, up to what ends it: an explicit <c>;</c>, a newline before the
    /// next token, or the end of the block. What follows it on its line without a <c>;</c> is skipped as an error, but
    /// not a declaration after stray tokens (<see cref="IsAtDeclarationAfterStrays"/>). A statement that a later <c>}</c>
    /// may belong to is kept in <paramref name="broken"/>. In a body without braces, that of
    /// <paramref name="unbracedOwner"/>, what comes after the body on that line ends the statement too.
    /// </summary>
    private void ParseStatementOf(ImmutableArray<Statement>.Builder statements, List<BrokenStatement> broken, Token? unbracedOwner = null)
    {
        var (start, outer) = (_position, _body);
        _body = _body with { Construct = start };
        _unbracedBodyError = null;
        statements.Add(ParseStatementOrRecover());
        _body = outer;
        if (!Check(TokenKind.Semicolon) && !IsAtBodyEnd && !IsAtStartOfLine()
            && !IsAtDeclarationAfterStrays(statements[^1])
            && !(unbracedOwner is { } owner && IsAfterUnbracedBody(owner)))
            SkipAfterStatement(statements, start);
        KeepIfBodyIsDue(statements, broken, start);
    }

    /// <summary>
    /// Parses a statement: a declaration, a loop (labeled or not), an assignment or an
    /// expression. Loops and assignments are statements only, never expressions.
    /// </summary>
    private Statement ParseStatement()
    {
        var outer = EnterNested("statement");
        var statement = ParseStatementCore();
        LeaveNested(outer);
        return statement;
    }

    private Statement ParseStatementCore()
    {
        if (IsAtKeywordAsLabel())
            DeclareKeyword();
        else if (IsAtKeywordOfValue())
            UseKeyword();

        if (IsAtDeclarationStart())
            return ParseDeclarationStatement();

        if (IsAtMemberAfterMissingCloseBrace())
            return ParseMemberAsStatement();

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

        // 'vararg let x' misplaces the modifier: 'vararg' is a name only without the declaration.
        if (Check(TokenKind.VarargKeyword) && !IsAtStartOfLine(offset: 1)
            && (IsModifier(Peek(1).Kind) || IsDeclarationKeyword(Peek(1).Kind)))
        {
            throw Error(DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
        }

        var expr = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return NextInfixOperator(ExpressionContext.Default)?.Assignment is { } assignment
            ? ParseAssignmentStatement(expr, assignment)
            : new ExpressionStatement(expr, null);
    }

    /// <summary>
    /// Parses a declaration in a block: a <c>let</c> or <c>var</c> is a local, anything
    /// else (a function or a type) is kept as the declaration it is.
    /// </summary>
    private Statement ParseDeclarationStatement() => ParseDeclaration(isInBlock: true) switch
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

        // Assignments are not expressions, so the value cannot be another assignment.
        var value = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new AssignmentStatement(target, tokens, assignment.Kind, value);
    }

    /// <summary>
    /// Whether the current token starts a declaration where a statement can also start: a
    /// declaration keyword, after any modifiers. <c>infix</c> and <c>extension</c> are names
    /// there unless a declaration follows them.
    /// </summary>
    private bool IsAtDeclarationStart() => Current.Kind switch
    {
        TokenKind.InfixKeyword => IsAtInfixOnDeclarationLine() || PeekPastModifiers() == TokenKind.FuncKeyword,
        TokenKind.ExtensionKeyword => ExtendedTypeOffset() is not null,
        _ => IsDeclarationKeyword(PeekPastModifiers()),
    };

    /// <summary>
    /// Whether the current token starts a top-level declaration. No statement can start
    /// there, so an <c>infix</c> or <c>extension</c> that starts a line is no name.
    /// </summary>
    private bool IsAtTopLevelDeclarationStart()
        => IsAtDeclarationStart() || (IsAtStartOfLine() && IsDeclarationKeyword(PeekPastModifiers())) || IsAtDeclarationWithoutKeyword();

    /// <summary>
    /// Whether the current token starts a declaration that has modifiers but no keyword, as in
    /// <c>public Count: Int = 5</c>, <c>public Int Count = 5</c> or <c>static public Int Count = 5</c>, at the
    /// start of a line or after a <c>;</c> or <c>}</c>. It is an error, but one of its own.
    /// </summary>
    private bool IsAtDeclarationWithoutKeyword()
        => (IsModifier(Current.Kind) || IsIdentifier(Current.Kind))
            && (IsAtStartOfLine() || Peek(-1).Kind is TokenKind.Semicolon or TokenKind.CloseBrace)
            && AbandonedDeclaration.StartsWithoutKeyword(CollectionsMarshal.AsSpan(_tokens), _position);

    /// <summary>
    /// Whether the current <c>infix</c> has a declaration after it on its line, so that it is
    /// a modifier, though one that applies only to a <c>func</c>.
    /// </summary>
    private bool IsAtInfixOnDeclarationLine()
        => IsDeclarationKeyword(PeekPastModifiers()) && !IsAtStartOfLine(offset: 1);

    /// <summary>
    /// The offset of the type that the current <c>extension</c> extends: a name after it on
    /// its line, or after its type parameters. It is <see langword="null"/> when there is no
    /// such name, and <c>extension</c> is then a name itself. This reads <c>extension And b</c> as a declaration
    /// and not as a call of an infix function <c>And</c>. Without the name,
    /// <c>extension&lt;Int&gt;(2)</c> is a call and <c>extension &lt; a</c> a comparison.
    /// </summary>
    private int? ExtendedTypeOffset()
    {
        var typeOffset = Peek(1).Kind == TokenKind.LessThan ? PeekPastTypeParameters(1) : 1;
        return typeOffset is { } offset
            && !IsAtStartOfLine(offset: 1)
            && !IsAtStartOfLine(offset)
            && IsIdentifier(Peek(offset).Kind)
                ? offset
                : null;
    }

    /// <summary>
    /// The offset of the token after the type parameters whose <c>&lt;</c> is at
    /// <paramref name="offset"/>, or <see langword="null"/> when none are there. A name and
    /// then <c>&gt;</c>, <c>,</c> or <c>:</c> tell them from the operand of a comparison. The
    /// <c>&gt;</c> of a function type's <c>-&gt;</c> closes nothing.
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

    /// <summary>
    /// Whether the current token starts a type member: a member keyword, after any modifiers, or a member
    /// without its keyword (<see cref="IsAtDeclarationWithoutKeyword"/>). In a
    /// member that is skipped, an <c>object</c> without a name is an expression, and an
    /// <c>extension</c> on the line of other code is a name unless a type follows it.
    /// </summary>
    private bool IsAtMemberStart()
    {
        var offset = OffsetPastModifiers();
        return Peek(offset).Kind switch
        {
            TokenKind.ObjectKeyword => IsIdentifier(Peek(offset + 1).Kind),
            TokenKind.ExtensionKeyword => offset > 0 || IsAtStartOfLine() || ExtendedTypeOffset() is not null,
            var kind => IsMemberKeyword(kind) || IsAtDeclarationWithoutKeyword(),
        };
    }

    /// <summary>
    /// The kind of the first token from the current one that is not a modifier.
    /// </summary>
    private TokenKind PeekPastModifiers() => Peek(OffsetPastModifiers()).Kind;

    /// <summary>
    /// The offset of the first token from the one at <paramref name="offset"/> that is not a modifier.
    /// </summary>
    private int OffsetPastModifiers(int offset = 0)
    {
        while (IsModifier(Peek(offset).Kind))
            offset++;
        return offset;
    }

    internal static bool IsDeclarationKeyword(TokenKind kind) =>
        kind is TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.FuncKeyword
            or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
            or TokenKind.ObjectKeyword or TokenKind.ExtensionKeyword or TokenKind.EnumKeyword;

    private static bool IsMemberKeyword(TokenKind kind) =>
        kind is TokenKind.FuncKeyword or TokenKind.LetKeyword or TokenKind.VarKeyword
            or TokenKind.InitKeyword or TokenKind.SubscriptKeyword
            or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
            or TokenKind.ObjectKeyword or TokenKind.ExtensionKeyword or TokenKind.EnumKeyword;

    private static bool IsLoopKeyword(TokenKind kind) =>
        kind is TokenKind.ForKeyword or TokenKind.WhileKeyword or TokenKind.DoKeyword;

    /// <summary>
    /// Whether the current token starts a label: a name followed by <c>@</c>.
    /// </summary>
    private bool IsAtLabel() => IsIdentifier(Current.Kind) && Peek(1).Kind == TokenKind.At;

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
            var (patternIterable, patternBody) = ParseConditionAndBody(forKeyword);
            return new ForStatement(label, atToken, forKeyword, null, null, pattern,
                null, null, patternIn, patternIterable, patternBody);
        }

        // for name [: Type] in ... (a `let` or `var` is kept for the binder to reject)
        Token? bindingKeyword = Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword ? Advance() : null;
        var variableName = ExpectIdentifier([TokenKind.InKeyword, TokenKind.Colon], DiagnosticDescriptors.Parser.ExpectedName, "variable");

        Token? colon = null;
        TypeSyntax? variableType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            variableType = ParseFullTypeSyntax();
        }

        var inKeyword = ExpectAfter(TokenKind.InKeyword, "variable");
        var (iterable, body) = ParseConditionAndBody(forKeyword);

        return new ForStatement(label, atToken, forKeyword, bindingKeyword, variableName, null,
            colon, variableType, inKeyword, iterable, body);
    }

    private DestructuringPattern ParseDestructuringPattern()
    {
        var openParen = Advance(); // (
        var names = ImmutableArray.CreateBuilder<Token>();
        var commas = ImmutableArray.CreateBuilder<Token>();
        names.Add(ExpectIdentifier([TokenKind.Comma, TokenKind.CloseParen], DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        while (Check(TokenKind.Comma))
        {
            commas.Add(Advance());
            names.Add(ExpectIdentifier([TokenKind.Comma, TokenKind.CloseParen], DiagnosticDescriptors.Parser.ExpectedName, "variable"));
        }

        var closeParen = ExpectAfter(TokenKind.CloseParen, "destructured names");
        return new DestructuringPattern(openParen, names.ToImmutable(), commas.ToImmutable(), closeParen);
    }

    private WhileStatement ParseWhileStatement(Token? label, Token? atToken)
    {
        var whileKeyword = Advance(); // while
        var (condition, body) = ParseConditionAndBody(whileKeyword);

        return new WhileStatement(label, atToken, whileKeyword, condition, body);
    }

    private DoWhileStatement ParseDoWhileStatement(Token? label, Token? atToken)
    {
        var doKeyword = Advance(); // do
        var body = ParseBody(doKeyword);
        var whileKeyword = ExpectAfter(TokenKind.WhileKeyword, "'do' block");
        var condition = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);

        return new DoWhileStatement(label, atToken, doKeyword, body, whileKeyword, condition);
    }
}
