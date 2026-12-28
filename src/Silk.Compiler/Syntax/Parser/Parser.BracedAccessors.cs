using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The errors about accessors in braces or without parentheses, and their advice.
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// What the binder reports for a local that has accessors.
    /// </summary>
    internal const string LocalWithAccessors = "A local variable with accessors";

    /// <summary>
    /// Whether the current token is a <c>{</c> with an accessor after it.
    /// </summary>
    private bool IsAtBracedAccessors() => Check(TokenKind.OpenBrace) && IsAccessorAt(1);

    private bool IsAccessorAt(int offset) => Peek(OffsetPastModifiers(offset)).Kind is TokenKind.GetKeyword or TokenKind.SetKeyword;

    /// <summary>
    /// Whether the property before the current token, a <c>{</c> with accessors after it, is right once the <c>{</c> and its <c>}</c> are
    /// removed. That is sure only for a computed property that has nothing but a getter in them: whether more is right may depend on the type
    /// around it.
    /// </summary>
    /// <param name="modifiers">The modifiers of the property.</param>
    /// <param name="property">Its <c>let</c> or <c>var</c>.</param>
    /// <param name="hasType">Whether it has a type.</param>
    /// <param name="hasInitialValue">Whether it has an initial value before the accessors.</param>
    private bool AreOnlyBracesWrong(ImmutableArray<Modifier> modifiers, Token property, bool hasType, bool hasInitialValue)
    {
        const int BodyStart = 4;
        if (!modifiers.IsEmpty || property.Kind != TokenKind.VarKeyword || !hasType || hasInitialValue
            || (Peek(1).Kind, Peek(2).Kind, Peek(3).Kind) is not (TokenKind.GetKeyword, TokenKind.OpenParen, TokenKind.CloseParen))
        {
            return false;
        }

        var isBlock = Peek(BodyStart).Kind == TokenKind.OpenBrace;
        if (!isBlock && !(Peek(BodyStart).Kind == TokenKind.Equals && (IsIdentifier(Peek(BodyStart + 1).Kind) || IsExpressionStart(Peek(BodyStart + 1).Kind))))
            return false;

        var end = BodyStart;
        for (var depth = 0; depth > 0 || Peek(end).Kind != TokenKind.CloseBrace; end++)
        {
            var token = Peek(end);
            var isAfterBody = depth == 0 && (token.Kind is TokenKind.Semicolon or TokenKind.Comma || isBlock && end > BodyStart || IsAccessorAt(end));
            // With a 'field', the property must also be assigned, which is not known here.
            if (isAfterBody || token.Kind is TokenKind.EndOfFile or TokenKind.FieldKeyword || token is { Kind: TokenKind.InterpolatedIdentifier, Value: "field" })
                return false;

            depth += token.Kind switch
            {
                TokenKind.OpenBrace or TokenKind.OpenParen or TokenKind.OpenBracket => 1,
                TokenKind.CloseBrace or TokenKind.CloseParen or TokenKind.CloseBracket => -1,
                _ => 0,
            };
        }

        var next = end + 1;
        return Peek(next).Kind is TokenKind.Semicolon or TokenKind.CloseBrace or TokenKind.EndOfFile
            || IsAtStartOfLine(next) && IsMemberKeyword(Peek(OffsetPastModifiers(next)).Kind);
    }

    /// <summary>
    /// Reports at the current token, a <c>{</c>, that a local cannot have accessors yet, and returns the exception that abandons it. The
    /// statement ends after the braces, also if they are on a new line.
    /// </summary>
    private AbandonedSyntaxException LocalAccessorsInBraces()
    {
        var error = UnsupportedLocalAccessors(Current);
        Advance();
        return error;
    }

    /// <summary>
    /// Reports that the accessor before the current token, its <c>get</c> or <c>set</c>, has a body but no parentheses, and returns the
    /// exception that abandons the property. A note says what to write.
    /// </summary>
    private AbandonedSyntaxException MissingParenthesesOfAccessor()
    {
        var errors = _diagnostics.Count;
        var error = MissingToken(TokenKind.OpenParen);
        var start = Peek(-1).Kind == TokenKind.GetKeyword ? "get()" : "set(value)";
        _diagnostics.AddNoteToErrorAfter(errors, new DiagnosticNote(Peek(-1).Span, $"write '{start}'"));
        return error;
    }

    /// <summary>
    /// Reports at <paramref name="token"/> that a local cannot have accessors yet, where they do not parse either, and returns the exception
    /// that abandons it. The binder reports those that do.
    /// </summary>
    private AbandonedSyntaxException UnsupportedLocalAccessors(Token token)
        => new(Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, token.Span, LocalWithAccessors));
}
