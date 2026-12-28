using System.Runtime.InteropServices;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Syntax;

/// <content>
/// Takes a hard keyword that is written where a name is due, as in <c>let out = 1</c>, for that name. It is reported,
/// and from then on it is an identifier, as it would be in backticks, so that nothing else fails because of it.
/// </content>
internal sealed partial class Parser
{
    /// <summary>What follows the name of a type.</summary>
    private static ReadOnlySpan<TokenKind> AfterTypeName
        => [TokenKind.OpenBrace, TokenKind.OpenParen, TokenKind.LessThan, TokenKind.Colon, TokenKind.CloseBrace, TokenKind.EndOfFile];

    /// <summary>What follows a part of the name of a namespace or an import.</summary>
    private static ReadOnlySpan<TokenKind> AfterNamePart => [TokenKind.Dot, TokenKind.AsKeyword, TokenKind.EndOfFile];

    /// <summary>
    /// The keywords reported so far as the name of a declaration, and whether they name a type. Their later uses are
    /// part of the same mistake.
    /// </summary>
    private readonly HashSet<(string Name, bool IsType)> _declaredKeywords = [];

    /// <summary>
    /// The keywords that are names in the file because they are in backticks, and whether they name a type.
    /// </summary>
    private HashSet<(string Name, bool IsType)>? _escapedKeywords;

    /// <summary>
    /// Whether the last declaration in the innermost body is a property with nothing after its type, so that an accessor
    /// may come next.
    /// </summary>
    private bool _isAccessorDue;

    /// <summary>
    /// Whether the current token, where a name is due, is a hard keyword that is meant as the name: one of
    /// <paramref name="next"/>, the tokens that follow such a name, is after it. <see cref="TokenKind.EndOfFile"/> stands
    /// for the end of the line too. A keyword on a new line starts something else, except in a list.
    /// </summary>
    private bool IsAtKeywordForName(ReadOnlySpan<TokenKind> next)
    {
        var kind = Current.Kind;
        if (!IsHardKeyword(kind)
            || (IsAtStartOfLine() && Peek(-1).Kind is not (TokenKind.OpenParen or TokenKind.OpenBrace or TokenKind.LessThan or TokenKind.Comma)))
            return false;

        if (!next.Contains(Peek(1).Kind))
            return next.Contains(TokenKind.EndOfFile) && (Peek(1).Kind == TokenKind.Semicolon || IsAtStartOfLine(1));

        var startsStatement = kind is TokenKind.IfKeyword or TokenKind.WhenKeyword or TokenKind.TryKeyword || IsLoopKeyword(kind);
        return Peek(1).Kind switch
        {
            // The declaration breaks off, and the next one follows.
            TokenKind.Equals => Peek(2).Kind != TokenKind.EndOfFile && !(IsAtNextDeclaration() && (IsAtStartOfLine(2) || HasNameOrParameters())),
            TokenKind.Colon => Peek(2).Kind != TokenKind.EndOfFile && !(IsAtStartOfLine(2) && IsAtNextDeclaration()),

            // The keyword starts a statement, as in 'func if (a) { }', or the name comes later, as in 'func private (a: A) F()'.
            TokenKind.OpenParen => IsAttachedToPrevious(1) || !(startsStatement || IsModifier(kind)),
            TokenKind.OpenBrace => !startsStatement,

            // The operator '<' or '<=', as in 'func operator<(other: A)'.
            TokenKind.LessThan => Peek(2).Kind is not (TokenKind.OpenParen or TokenKind.Equals),
            _ => true,
        };

        bool IsAtNextDeclaration()
            => Peek(2).Kind != TokenKind.ObjectKeyword && (IsModifier(Peek(2).Kind) || IsMemberKeyword(Peek(2).Kind));

        // As in 'let init = init(n: Int) { }' and 'let out = private var X', but not in 'let out = in + 1'.
        bool HasNameOrParameters()
        {
            var keyword = OffsetPastModifiers(2);
            return Peek(keyword).Kind is TokenKind.InitKeyword or TokenKind.SubscriptKeyword
                ? Peek(keyword + 1).Kind == TokenKind.OpenParen
                : IsMemberKeyword(Peek(keyword).Kind) && IsIdentifier(Peek(keyword + 1).Kind);
        }
    }

    /// <summary>
    /// Whether the current token, after a <c>func</c> and <paramref name="explicitInterface"/>, more likely makes it another
    /// member than names it: a constructor, as in <c>func init(n: Int) { }</c>, a subscript, or an accessor of the property
    /// before it, as in <c>func get() = 1</c>.
    /// </summary>
    private bool IsAtOtherMember(ExplicitInterface? explicitInterface) => Current.Kind switch
    {
        TokenKind.InitKeyword => _constructedTypeName is { } type && (explicitInterface is null || Peek(-2).Value is string name && name == type),
        _ when explicitInterface is not null => false,
        TokenKind.SubscriptKeyword => _body is { Kind: BodyKind.Members, Owner: not null },

        // An accessor has no type after its parentheses.
        TokenKind.GetKeyword => Peek(1).Kind == TokenKind.OpenParen && Peek(2).Kind == TokenKind.CloseParen
            && ((_isAccessorDue && Peek(3).Kind != TokenKind.Colon && _body.Owner?.Kind != TokenKind.InterfaceKeyword) || IsAfterDeclarationOnLine()),

        // No parameter of a function is without a type.
        TokenKind.SetKeyword => Peek(1).Kind == TokenKind.OpenParen && IsIdentifier(Peek(2).Kind) && Peek(3).Kind == TokenKind.CloseParen,
        _ => false,
    };

    /// <summary>
    /// Whether the <c>func</c> before the current token follows a declaration on its line without a <c>;</c>.
    /// </summary>
    private bool IsAfterDeclarationOnLine()
        => !IsAtStartOfLine(-1) && Peek(-2).Kind is not (TokenKind.EndOfFile or TokenKind.Semicolon or TokenKind.OpenBrace or TokenKind.CloseBrace)
            && !IsModifier(Peek(-2).Kind);

    /// <summary>
    /// Whether <paramref name="node"/> is a function <c>get()</c> without backticks around its name, which may be meant
    /// as an accessor of the property before it.
    /// </summary>
    private static bool IsFunctionLikeGetter(SyntaxNode node)
        => node is FunctionDeclaration { Name: { Value: "get" } name, Parameters.Count: 0 } && IsKeywordTakenAsName(name);

    /// <summary>
    /// Whether the current token is a hard keyword that is meant as the label of the loop after it. After a jump, or
    /// <c>self</c> or <c>super</c>, the <c>@</c> starts the name of a label or a type.
    /// </summary>
    private bool IsAtKeywordAsLabel()
        => IsHardKeyword(Current.Kind)
            && Current.Kind is not (TokenKind.ReturnKeyword or TokenKind.BreakKeyword or TokenKind.ContinueKeyword or TokenKind.SelfKeyword or TokenKind.SuperKeyword)
            && Peek(1).Kind == TokenKind.At && IsLoopKeyword(Peek(2).Kind);

    /// <summary>
    /// Expects the name of a label or a type after an <c>@</c>. A hard keyword written against it is meant as the name.
    /// </summary>
    private Token ExpectLabelName()
    {
        if (IsHardKeyword(Current.Kind) && IsAttachedToPrevious())
            UseKeyword();
        return ExpectIdentifier([], DiagnosticDescriptors.Parser.ExpectedLabelName);
    }

    /// <summary>
    /// Reports the current token, a hard keyword that is the name of a declaration, and makes it an identifier.
    /// </summary>
    private void DeclareKeyword()
    {
        ReportKeywordAsName();
        _declaredKeywords.Add((NameOfCurrent, false));
        if (DeclaresType(Peek(-1).Kind))
            _declaredKeywords.Add((NameOfCurrent, true));
        MakeIdentifier();
    }

    /// <summary>
    /// Makes the current token, a hard keyword that uses a name, an identifier. It is reported unless its declaration was.
    /// </summary>
    private void UseKeyword(bool isType = false)
    {
        if (!IsDeclaredKeyword(isType))
            ReportKeywordAsName();
        MakeIdentifier();
    }

    private bool IsDeclaredKeyword(bool isType) => _declaredKeywords.Count > 0 && _declaredKeywords.Contains((NameOfCurrent, isType));

    /// <summary>
    /// Leaves the keywords that are values to their meaning after the function that they were a parameter or a variable of.
    /// </summary>
    /// <param name="isInType">Whether a member of a type comes next, where <c>self</c> and <c>super</c> have a meaning too.</param>
    private void ForgetKeywordsOfValues(bool isInType)
        => _declaredKeywords.RemoveWhere(keyword => keyword.Name is "true" or "false" or "null" || (isInType && keyword.Name is "self" or "super"));

    private string NameOfCurrent => _lexer.Source.GetText(Current.Span);

    private void ReportKeywordAsName() => Report(DiagnosticDescriptors.Parser.KeywordAsName, Current.Span, NameOfCurrent);

    private void MakeIdentifier()
        => _tokens[_position] = new Token(TokenKind.Identifier, Current.Span, NameOfCurrent, Current.LeadingTrivia, Current.TrailingTrivia);

    /// <summary>
    /// Whether the current token, where a type is due, is a hard keyword that names a type of the file.
    /// </summary>
    private bool IsAtKeywordOfType() => IsHardKeyword(Current.Kind) && !IsAtStartOfLine() && IsNameInFile(isType: true);

    /// <summary>
    /// Whether the current token, where an expression or a statement is due, is a hard keyword that uses a name of the
    /// file, because what follows a value is after it. One that was reported as a name is one also where it could be the
    /// keyword, because the file is not valid anyway. One that is a name only in backticks is not
    /// (<see cref="CanBeKeywordItself"/>).
    /// </summary>
    /// <param name="isBodyNext">Whether a <c>{</c> after the expression opens a body, as after the condition of an <c>if</c>.</param>
    private bool IsAtKeywordOfValue(bool isBodyNext = false)
    {
        var kind = Current.Kind;
        if (!IsHardKeyword(kind) || kind is TokenKind.ReturnKeyword or TokenKind.BreakKeyword or TokenKind.ContinueKeyword) // Always a jump.
            return false;

        var next = Peek(1).Kind;
        if (!IsDeclaredKeyword(isType: false))
            return !CanBeKeywordItself() && (CanFollowValue(next) || next == TokenKind.OpenBrace || IsAtStartOfLine(1)) && IsNameInFile(isType: false);

        return kind switch
        {
            TokenKind.SelfKeyword or TokenKind.SuperKeyword or TokenKind.TrueKeyword or TokenKind.FalseKeyword or TokenKind.NullKeyword
                => next != TokenKind.At,
            _ when next == TokenKind.OpenBrace => isBodyNext || !IsExpressionStart(kind),
            TokenKind.ObjectKeyword when next == TokenKind.Colon => !IsAtObjectLiteral(),
            _ when IsAtStartOfLine(1) => true,
            _ when IsExpressionStart(kind) && kind != TokenKind.ObjectKeyword => CanFollowValue(next) && !IsOperandNext(),
            _ => CanFollowValue(next),
        };

        // After 'if' or 'throw', an operand may start with some of them: one is written against the operator, and not against
        // the keyword.
        bool IsOperandNext() => next switch
        {
            TokenKind.Dot => !IsAttachedToPrevious(1),
            TokenKind.Plus or TokenKind.Minus => !IsAttachedToPrevious(1) && IsAttachedToPrevious(2) && Peek(2).Kind != TokenKind.Equals,
            TokenKind.Bang => !IsAttachedToPrevious(1) && Peek(2).Kind != TokenKind.Equals,
            TokenKind.OpenParen => !(IsAttachedToPrevious(1) && IsCall()),
            _ => false,
        };

        // No body follows the parentheses on their line, as in 'if(a) { }' or 'while(a) F()'.
        bool IsCall()
            => AbandonedDeclaration.PastBrackets(CollectionsMarshal.AsSpan(_tokens), _position + 1) is { } end
                && (IsAtStartOfLine(end - _position) || !(IsIdentifier(_tokens[end].Kind) || IsExpressionStart(_tokens[end].Kind))
                    || _tokens[end].Kind is TokenKind.Dot or TokenKind.Plus or TokenKind.Minus or TokenKind.Bang);
    }

    /// <summary>
    /// Whether the hard keyword at the current token, where an expression or a statement is due, can be itself with the
    /// token after it, or be meant so. This holds also for what is not parsed yet, as <c>let (x, y) = p</c>.
    /// </summary>
    private bool CanBeKeywordItself()
    {
        var kind = Current.Kind;
        if (kind is TokenKind.SelfKeyword or TokenKind.SuperKeyword or TokenKind.TrueKeyword or TokenKind.FalseKeyword or TokenKind.NullKeyword)
            return true;

        var hasOperand = IsExpressionStart(kind) && kind != TokenKind.ObjectKeyword;
        var startsSomething = hasOperand || IsModifier(kind) || IsMemberKeyword(kind);
        return Peek(1).Kind switch
        {
            TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.OpenBrace => startsSomething,
            TokenKind.Dot or TokenKind.Plus or TokenKind.Minus or TokenKind.Bang => hasOperand,
            TokenKind.Colon => kind == TokenKind.ObjectKeyword,
            var next => startsSomething && !CanFollowValue(next),
        };
    }

    /// <summary>
    /// Whether <paramref name="next"/> can come after a value on its line, other than the <c>{</c> of a lambda.
    /// </summary>
    private static bool CanFollowValue(TokenKind next) => next is TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace
        or TokenKind.InterpolationEnd or TokenKind.Comma or TokenKind.Semicolon or TokenKind.Colon or TokenKind.EndOfFile
        or TokenKind.Dot or TokenKind.QuestionDot or TokenKind.QuestionQuestion or TokenKind.QuestionOpenBracket or TokenKind.Question
        or TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.Equals or TokenKind.Plus or TokenKind.Minus or TokenKind.Star
        or TokenKind.Slash or TokenKind.Percent or TokenKind.LessThan or TokenKind.GreaterThan or TokenKind.Ampersand or TokenKind.Pipe
        or TokenKind.Bang or TokenKind.InKeyword or TokenKind.IsKeyword or TokenKind.AsKeyword;

    /// <summary>
    /// Whether the current <c>object</c> with a <c>:</c> after it starts an object literal: its base types, which may have
    /// type arguments or, by mistake, arguments, lead to a <c>{</c>.
    /// </summary>
    private bool IsAtObjectLiteral()
    {
        int start, offset = 2;
        do
        {
            start = offset;
            offset = SkipTypeArguments(offset);
            if (Peek(offset).Kind == TokenKind.OpenParen)
                offset = AbandonedDeclaration.PastBrackets(CollectionsMarshal.AsSpan(_tokens), _position + offset) - _position ?? offset;
            else if (IsIdentifier(Peek(offset).Kind) || Peek(offset).Kind is TokenKind.Dot or TokenKind.Comma)
                offset++;
        }
        while (offset > start);
        return offset > 2 && Peek(offset).Kind == TokenKind.OpenBrace;
    }

    /// <summary>
    /// Whether the current token, where an argument is due, is a hard keyword that is meant as its name.
    /// </summary>
    private bool IsAtKeywordOfArgument()
        => IsAtKeywordForName([TokenKind.Colon]) && !(Check(TokenKind.ObjectKeyword) && IsAtObjectLiteral());

    /// <summary>
    /// Whether the current token, after the <c>{</c> of a lambda, is a hard keyword that is meant as its first parameter.
    /// </summary>
    private bool IsAtKeywordOfLambda()
        => IsHardKeyword(Current.Kind)
            && (IsArrowNext(1)
                || (Peek(1).Kind == TokenKind.Comma && !IsExpressionStart(Current.Kind))
                || (IsAtKeywordForName([TokenKind.Colon]) && !(Check(TokenKind.ObjectKeyword) && IsAtObjectLiteral())));

    /// <summary>
    /// Whether the current token, where a condition of a <c>when</c> is due, is an <c>in</c> or <c>is</c> that was reported
    /// as a name and has no operand after it.
    /// </summary>
    private bool IsAtKeywordOfCondition()
        => Current.Kind is TokenKind.InKeyword or TokenKind.IsKeyword && IsDeclaredKeyword(isType: false)
            && (IsArrowNext(1) || !(IsIdentifier(Peek(1).Kind) || IsExpressionStart(Peek(1).Kind)));

    /// <summary>
    /// Whether <paramref name="token"/> is a hard keyword without backticks that was taken for a name.
    /// </summary>
    internal static bool IsKeywordTakenAsName(Token token)
        => token is { Kind: TokenKind.Identifier, Value: string name } && token.Span.Length == name.Length && Lexer.Lexer.IsHardKeyword(name);

    /// <summary>
    /// Whether the hard keyword at the current token is a name somewhere in the file: one in backticks, or one that was
    /// reported as the name of a declaration.
    /// </summary>
    private bool IsNameInFile(bool isType)
    {
        if (IsDeclaredKeyword(isType))
            return true;

        _escapedKeywords ??= FindEscapedKeywords();
        return _escapedKeywords.Contains((NameOfCurrent, isType));

        HashSet<(string Name, bool IsType)> FindEscapedKeywords()
        {
            var names = new HashSet<(string Name, bool IsType)>();
            for (var i = 1; i < _tokens.Count; i++)
            {
                if (_tokens[i] is not { Kind: TokenKind.Identifier, Value: string name } || !Lexer.Lexer.IsHardKeyword(name)
                    || IsKeywordTakenAsName(_tokens[i]))
                    continue;

                var previous = _tokens[i - 1].Kind;
                if (previous is not (TokenKind.Dot or TokenKind.QuestionDot))
                    names.Add((name, false));
                if (DeclaresType(previous))
                    names.Add((name, true));
            }

            return names;
        }
    }

    /// <summary>
    /// Whether the name after <paramref name="kind"/> is that of a type, which the alias of an import may be.
    /// </summary>
    private static bool DeclaresType(TokenKind kind)
        => kind is TokenKind.AsKeyword or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword or TokenKind.ObjectKeyword or TokenKind.EnumKeyword;
}
