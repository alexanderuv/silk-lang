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
    /// removed. Where that is not sure, as with a <c>mutating</c> setter, which only a struct can have, it is not.
    /// </summary>
    /// <param name="modifiers">The modifiers of the property.</param>
    /// <param name="property">Its <c>let</c> or <c>var</c>.</param>
    /// <param name="hasType">Whether it has a type.</param>
    /// <param name="hasInitialValue">Whether it has an initial value before the accessors.</param>
    private bool AreOnlyBracesWrong(ImmutableArray<Modifier> modifiers, Token property, bool hasType, bool hasInitialValue)
    {
        WrittenAccessor? getter = null;
        WrittenAccessor? setter = null;
        var offset = 1;
        while (IsAccessorAt(offset))
        {
            var accessor = ReadAccessor(offset);
            if (!accessor.IsWellFormed || (accessor.IsGetter ? getter : setter) is not null)
                return false;

            (getter, setter) = accessor.IsGetter ? (accessor, setter) : (getter, accessor);
            offset = accessor.End;
        }

        if (Peek(offset).Kind != TokenKind.CloseBrace || Peek(offset + 1).Kind == TokenKind.Equals)
            return false;

        // The getter has the visibility of the property, and that of the setter must be less (rule 4.22.6). No override can have a private one.
        if (getter is { Modifiers: not [] }
            || setter is { Modifiers: not ([] or [TokenKind.PrivateKeyword]) }
            || setter is { Modifiers: not [] } && modifiers.Any(static modifier => modifier.Kind is ModifierKind.Private or ModifierKind.Open or ModifierKind.Override))
        {
            return false;
        }

        // Only a property with a backing field has an initial value, and needs one if its setter has a body. A 'let' has the field and no
        // setter (rules 4.22.1, 4.22.3 and 4.22.4).
        var hasField = getter is not { HasBody: true, UsesField: false } || setter is { HasBody: false } or { UsesField: true };
        return hasField == hasInitialValue
            && (hasType || hasInitialValue)
            && (property.Kind == TokenKind.VarKeyword || hasField && setter is null);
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

    /// <summary>
    /// Reads the accessor in braces that starts <paramref name="start"/> tokens after the current one, up to the end of its block, the next
    /// accessor, a <c>;</c> or <c>,</c>, or the end of the braces around it.
    /// </summary>
    private WrittenAccessor ReadAccessor(int start)
    {
        var keyword = OffsetPastModifiers(start);
        var isGetter = Peek(keyword).Kind == TokenKind.GetKeyword;
        var body = keyword + 1;
        if (Peek(body).Kind == TokenKind.OpenParen)
        {
            while (Peek(body).Kind is not (TokenKind.CloseParen or TokenKind.EndOfFile))
                body++;
            body++;
        }

        var isBlock = Peek(body).Kind == TokenKind.OpenBrace;
        var usesField = false;
        var end = body;
        for (var depth = 0; Peek(end).Kind != TokenKind.EndOfFile && !(depth == 0 && (IsEnd(end) || isBlock && end > body)); end++)
        {
            usesField |= Peek(end).Kind == TokenKind.FieldKeyword || Peek(end) is { Kind: TokenKind.InterpolatedIdentifier, Value: "field" };
            depth += Peek(end).Kind switch
            {
                TokenKind.OpenBrace or TokenKind.OpenParen or TokenKind.OpenBracket => 1,
                TokenKind.CloseBrace or TokenKind.CloseParen or TokenKind.CloseBracket => -1,
                _ => 0,
            };
        }

        var hasBody = end > keyword + 1;
        var hasParameter = body > keyword + 3;
        var isBody = isBlock || Peek(body).Kind == TokenKind.Equals && (IsIdentifier(Peek(body + 1).Kind) || IsExpressionStart(Peek(body + 1).Kind));
        return new WrittenAccessor(
            isGetter,
            [.. Enumerable.Range(start, keyword - start).Select(offset => Peek(offset).Kind)],
            hasBody,
            !hasBody || isBody && body > keyword + 1 && hasParameter != isGetter,
            usesField,
            end);

        // A member can be named like a keyword.
        bool IsEnd(int offset) => Peek(offset).Kind is TokenKind.Semicolon or TokenKind.Comma or TokenKind.CloseBrace
            || IsAccessorAt(offset) && Peek(offset - 1).Kind is not (TokenKind.Dot or TokenKind.QuestionDot);
    }

    /// <summary>
    /// An accessor written in braces.
    /// </summary>
    /// <param name="IsGetter">Whether it is a <c>get</c>, not a <c>set</c>.</param>
    /// <param name="Modifiers">The modifiers before it.</param>
    /// <param name="HasBody">Whether anything follows the keyword.</param>
    /// <param name="IsWellFormed">Whether that is parentheses, with a parameter only in a setter, and a body, if there is anything.</param>
    /// <param name="UsesField">Whether its body has a <c>field</c>.</param>
    /// <param name="End">The offset of the token after it.</param>
    private sealed record WrittenAccessor(bool IsGetter, TokenKind[] Modifiers, bool HasBody, bool IsWellFormed, bool UsesField, int End);
}
