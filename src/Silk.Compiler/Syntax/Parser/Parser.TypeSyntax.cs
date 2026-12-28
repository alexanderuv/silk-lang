using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// Whether the parentheses that open at each token looked at so far hold only what a type may have and have
    /// a <c>-></c> after them.
    /// </summary>
    private readonly Dictionary<int, bool> _haveArrow = [];

    /// <summary>
    /// Parses a type (<c>type</c> in <c>silk.ebnf</c>). A <c>?</c> written against it makes it nullable. After
    /// <c>is</c> or <c>as</c>, one with whitespace before it is left to start a ternary (rule 5.9.7), and a
    /// <c>&lt;</c> starts type arguments and is no comparison (rule 5.5.12).
    /// </summary>
    private TypeSyntax ParseFullTypeSyntax()
    {
        var outer = EnterNested("type");
        var start = _position;
        var type = ParsePrimaryTypeSyntax();

        // Handle qualified types (A.B.C). A '.' after parentheses is no part of the type: 'x as (A).B' is '(x as (A)).B'.
        if (type is SimpleTypeSyntax)
        {
            while (IsAtDotAndIdentifier())
            {
                NestParsed("type", start);
                var dot = Advance();
                var rightName = Advance();
                var typeArgs = Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null;
                var right = new SimpleTypeSyntax(rightName, typeArgs);
                type = new QualifiedTypeSyntax(type, dot, right);
            }

            RejectDotAtEndOfLine();
        }

        // Handle nullable types (T?): the '?' is written against the type.
        if (Check(TokenKind.Question) && IsAttachedToPrevious())
        {
            var questionToken = Advance();
            type = new NullableTypeSyntax(type, questionToken);
        }

        LeaveNested(outer);
        return type;
    }

    /// <summary>
    /// Whether the current token is a <c>.</c> that continues a type with the name after it, and does not start the
    /// next entry of a <c>when</c>. A keyword that was reported as the name of a type is made an identifier.
    /// </summary>
    private bool IsAtDotAndIdentifier()
    {
        if (!Check(TokenKind.Dot) || IsAtEntryWithLeadingDot())
            return false;

        _position++;
        if (IsHardKeyword(Current.Kind) && !IsAtStartOfLine() && IsDeclaredKeyword(isType: true))
            UseKeyword(isType: true);
        var isIdentifier = IsAtIdentifier();
        _position--;
        return isIdentifier;
    }

    /// <summary>
    /// Reports a <c>.</c> that ends the line of a type and has no name after it on a later one. On its own line,
    /// what follows the dot may belong to something else, as the member in <c>x as T.class</c>.
    /// </summary>
    private void RejectDotAtEndOfLine()
    {
        if (!Check(TokenKind.Dot) || !(IsAtStartOfLine(1) || Peek(1).Kind == TokenKind.EndOfFile))
            return;

        Advance(); // .
        throw Error(DiagnosticDescriptors.Parser.ExpectedIdentifierAfterDot);
    }

    private TypeSyntax ParsePrimaryTypeSyntax()
    {
        if (IsAtKeywordOfType())
            UseKeyword(isType: true);

        // Function type: (params) -> return OR receiver.(params) -> return
        if (Check(TokenKind.OpenParen))
        {
            return ParseFunctionTypeSyntax(null, null);
        }

        // Simple type with optional type arguments
        if (IsAtIdentifier())
        {
            var name = Advance();
            var typeArgs = Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null;
            var simpleType = new SimpleTypeSyntax(name, typeArgs);

            // Check for function type with receiver: Type.() -> Return
            if (Check(TokenKind.Dot) && AreReceiversParametersNext())
            {
                return ParseFunctionTypeSyntax(simpleType, Advance());
            }

            // A nullable receiver, Type?.() -> Return: maximal munch reads '?.' as one
            // token, which here is the receiver's '?' followed by the receiver's '.'.
            if (Check(TokenKind.QuestionDot) && IsAttachedToPrevious() && AreReceiversParametersNext())
            {
                var questionDot = Advance();
                var question = new Token(TokenKind.Question, new TextSpan(questionDot.Span.Start, 1), null, questionDot.LeadingTrivia, []);
                var dot = new Token(TokenKind.Dot, new TextSpan(questionDot.Span.Start + 1, 1), null, [], questionDot.TrailingTrivia);
                return ParseFunctionTypeSyntax(new NullableTypeSyntax(simpleType, question), dot);
            }

            return simpleType;
        }

        throw Error(DiagnosticDescriptors.Parser.ExpectedType, DescribeCurrent());
    }

    /// <summary>
    /// Whether the parameters of a function type follow the current <c>.</c> or <c>?.</c>, which makes the type
    /// before it the receiver: a <c>(</c>. On a later line, it more likely starts a statement, as in
    /// <c>(a as B).F()</c>, unless only what a type may have is in the parentheses and a <c>-></c> follows them.
    /// </summary>
    private bool AreReceiversParametersNext()
    {
        if (Peek(1).Kind != TokenKind.OpenParen)
            return false;
        if (!IsAtStartOfLine(1))
            return true;

        if (!_haveArrow.TryGetValue(_position + 1, out var hasArrow))
        {
            LookPastParentheses(1);
            hasArrow = _haveArrow[_position + 1];
        }

        return hasArrow;
    }

    /// <summary>
    /// Records in <see cref="_haveArrow"/> the parentheses that open <paramref name="offset"/> places after the
    /// current token and all those in them, so that types nested in each other are looked at only once.
    /// </summary>
    private void LookPastParentheses(int offset)
    {
        Stack<int> open = [];
        do
        {
            var kind = Peek(offset).Kind;
            if (kind == TokenKind.OpenParen)
            {
                open.Push(_position + offset);
            }
            else if (kind == TokenKind.CloseParen)
            {
                _haveArrow[open.Pop()] = IsArrowNext(offset + 1);
            }
            else if (!IsIdentifier(kind)
                && kind is not (TokenKind.LessThan or TokenKind.GreaterThan or TokenKind.Minus or TokenKind.Comma
                    or TokenKind.Dot or TokenKind.Question or TokenKind.QuestionDot
                    or TokenKind.QuestionQuestion)) // 'Int??' is no type, but is meant as one.
            {
                // All that are still open hold this token.
                foreach (var position in open)
                    _haveArrow[position] = false;
                return;
            }

            offset++;
        }
        while (open.Count > 0);
    }

    private TypeSyntax ParseFunctionTypeSyntax(TypeSyntax? receiverType, Token? receiverDot)
    {
        var openParen = Advance(); // (
        var paramTypes = ImmutableArray.CreateBuilder<TypeSyntax>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        if (!Check(TokenKind.CloseParen))
        {
            paramTypes.Add(ParseFullTypeSyntax());
            while (Check(TokenKind.Comma))
            {
                separators.Add(Advance());
                paramTypes.Add(ParseFullTypeSyntax());
            }
        }

        var closeParen = Expect(TokenKind.CloseParen);

        // Expect ->
        if (!IsArrowNext())
        {
            // It's a parenthesized type, not a function type
            if (paramTypes.Count == 1 && receiverType is null)
            {
                return new ParenthesizedTypeSyntax(openParen, paramTypes[0], closeParen);
            }
            throw Error(DiagnosticDescriptors.Parser.ExpectedFunctionTypeArrow);
        }

        var arrowTokens = ExpectArrow();
        var returnType = ParseFullTypeSyntax();
        var paramList = new SeparatedList<TypeSyntax>(paramTypes.ToImmutable(), separators.ToImmutable());
        return new FunctionTypeSyntax(receiverType, receiverDot, openParen, paramList, closeParen, arrowTokens, returnType);
    }

    private TypeArgumentList ParseTypeArgumentList()
    {
        var lessThan = Advance(); // <
        var args = WithEntryBodyAt(null, () => ParseSeparatedList(
            ParseFullTypeSyntax,
            TokenKind.Comma,
            TokenKind.GreaterThan));
        var greaterThan = Expect(TokenKind.GreaterThan);

        return new TypeArgumentList(lessThan, args, greaterThan);
    }

    /// <summary>
    /// Whether the current token starts the type arguments of the name before it, in an
    /// expression (rule 5.5.12): a <c>&lt;</c> that touches the name, with a complete list of
    /// types after it, whose <c>&gt;</c> is touched by <c>(</c> or the <c>.</c> of a member
    /// access, or is followed by a trailing lambda. Any other <c>&lt;</c> is a comparison.
    /// </summary>
    private bool IsAtTypeArguments(in ExpressionContext ctx)
    {
        if (!Check(TokenKind.LessThan) || !IsAttachedToPrevious() || PeekPastTypeArguments() is not { } next)
            return false;

        return Peek(next).Kind switch
        {
            TokenKind.OpenParen => IsAttachedToPrevious(next),
            TokenKind.Dot => IsAttachedToPrevious(next) && !CheckSequence([TokenKind.Dot, TokenKind.Dot], next),
            TokenKind.OpenBrace => !ctx.IsTrailingLambdaSuppressed,
            _ => false,
        };
    }

    /// <summary>
    /// Parses a type that is only a name, or several separated by dots (<c>System.Text.Rune</c>).
    /// </summary>
    private TypeSyntax ParseTypeSyntax()
    {
        var outer = EnterNested("type");
        var start = _position;
        TypeSyntax type = ParseSimpleTypeName();
        while (IsAtDotAndIdentifier())
        {
            NestParsed("type", start);
            type = new QualifiedTypeSyntax(type, Advance(), ParseSimpleTypeName());
        }

        RejectDotAtEndOfLine();
        LeaveNested(outer);
        return type;
    }

    private SimpleTypeSyntax ParseSimpleTypeName()
    {
        if (IsAtKeywordOfType())
            UseKeyword(isType: true);

        return IsAtIdentifier()
            ? new SimpleTypeSyntax(Advance(), null)
            : throw Error(DiagnosticDescriptors.Parser.ExpectedType, DescribeCurrent());
    }

    private SeparatedList<TypeSyntax> ParseSeparatedTypeList()
    {
        var types = ImmutableArray.CreateBuilder<TypeSyntax>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        types.Add(ParseTypeSyntax());

        while (Check(TokenKind.Comma))
        {
            separators.Add(Advance()); // ,
            types.Add(ParseTypeSyntax());
        }

        return new SeparatedList<TypeSyntax>(types.ToImmutable(), separators.ToImmutable());
    }
}
