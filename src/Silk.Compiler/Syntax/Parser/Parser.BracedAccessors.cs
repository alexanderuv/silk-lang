using System.Text.RegularExpressions;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The advice of errors about accessors that are written as in C# or Swift: in braces, or without parentheses.
/// </summary>
internal sealed partial class Parser
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace { get; }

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
    /// Reports the accessors in braces at the current token, and returns the exception that abandons the property.
    /// </summary>
    /// <param name="property">The <c>let</c> or <c>var</c> of the property.</param>
    private AbandonedSyntaxException AccessorsInBraces(Token property)
    {
        const string WithoutBraces = "Property accessors are written without braces";
        List<WrittenAccessor> accessors = [];
        var (offset, isSeparated) = (1, false);
        while (IsAccessorAt(offset))
        {
            var accessor = ReadAccessor(offset);
            accessors.Add(accessor);
            for (offset = accessor.End; Peek(offset).Kind == TokenKind.Semicolon; offset++)
                isSeparated |= IsAccessorAt(offset + 1);
        }

        // It is not known what else is in the braces, such as the 'init' of C#, or where they end.
        if (Peek(offset).Kind != TokenKind.CloseBrace)
            return Error(DiagnosticDescriptors.Parser.AccessorsInBraces, WithoutBraces, "");

        // No modifier says that in Silk (rule 4.22.6), and it is not known what to do instead.
        if (accessors.Exists(static accessor => accessor is { IsGetter: true, HasBody: false, Modifiers: not ("" or "mutating") }))
            return Error(DiagnosticDescriptors.Parser.AccessorsInBraces, "A getter always has the visibility of its property", "");

        var isVar = property.Kind == TokenKind.VarKeyword;
        var hasInitialValue = Peek(offset + 1).Kind == TokenKind.Equals;
        var setter = accessors.Find(static accessor => !accessor.IsGetter);
        if (accessors.Exists(static accessor => accessor.HasBody || accessor is { IsGetter: true, Modifiers: not "" }))
        {
            string[] corrected = [.. accessors.Select(static accessor => accessor.Corrected).OfType<string>().Select(static start => $"'{start}'")];
            var separators = isSeparated ? " and the ';' between them" : "";
            var write = corrected is [] ? "" : $"{(isSeparated ? "," : "")} and write {string.Join(" and ", corrected)}";
            var move = hasInitialValue ? ", and put them after the initial value" : "";
            return Error(
                DiagnosticDescriptors.Parser.AccessorsInBraces,
                WithoutBraces,
                $"; remove the '{{' and '}}' around them{separators}{write}{move}");
        }

        var braces = Whitespace.Replace(_lexer.Source.GetText(TextSpan.FromBounds(Current.Span.Start, Peek(offset).Span.End)), " ");
        if (setter is { Modifiers: not "" and var modifiers })
        {
            return Error(
                DiagnosticDescriptors.Parser.AccessorsInBraces,
                WithoutBraces,
                $"; {(isVar ? "" : "declare the property with 'var' and ")}write '{modifiers} set'{(hasInitialValue ? " after the initial value" : "")} instead of '{braces}'");
        }

        var (statement, advice) = (isVar, setter is not null) switch
        {
            (true, false) => ("A property with only a getter is declared with 'let'", $"write 'let' instead of 'var' and remove '{braces}'"),
            (false, true) => ("A property with a setter is declared with 'var'", $"write 'var' instead of 'let' and remove '{braces}'"),
            _ => ("A property has these accessors without writing them", $"remove '{braces}'"),
        };
        return Error(DiagnosticDescriptors.Parser.AccessorsInBraces, statement, $"; {advice}");
    }

    /// <summary>
    /// Reports that the accessor before the current token, its <c>get</c> or <c>set</c>, has a body but no parentheses, and returns the
    /// exception that abandons the property. A note says what to write.
    /// </summary>
    private AbandonedSyntaxException MissingParenthesesOfAccessor()
    {
        var errors = _diagnostics.Count;
        var error = MissingToken(TokenKind.OpenParen);
        _diagnostics.AddNoteToErrorAfter(errors, new DiagnosticNote(Peek(-1).Span, $"write '{CorrectStart(-1, ReadAccessor(-1).End)}'"));
        return error;
    }

    /// <summary>
    /// Reports at <paramref name="token"/> that a local cannot have accessors yet, where they do not parse either, and returns the exception
    /// that abandons it. The binder reports those that do.
    /// </summary>
    private AbandonedSyntaxException UnsupportedLocalAccessors(Token token)
        => new(Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, token.Span, LocalWithAccessors));

    /// <summary>
    /// Reads the accessor that starts <paramref name="start"/> tokens after the current one, up to a <c>;</c>, the next accessor or the end
    /// of the braces around it.
    /// </summary>
    private WrittenAccessor ReadAccessor(int start)
    {
        var keyword = OffsetPastModifiers(start);
        var end = keyword + 1;
        for (var depth = 0; !(Peek(end).Kind is TokenKind.EndOfFile || depth == 0 && IsEnd(end)); end++)
        {
            depth += Peek(end).Kind switch
            {
                TokenKind.OpenBrace or TokenKind.OpenParen or TokenKind.OpenBracket => 1,
                TokenKind.CloseBrace or TokenKind.CloseParen or TokenKind.CloseBracket => -1,
                _ => 0,
            };
        }

        var isGetter = Peek(keyword).Kind == TokenKind.GetKeyword;
        var modifiers = string.Join(' ', Enumerable.Range(start, keyword - start).Select(offset => _lexer.Source.GetText(Peek(offset).Span)));
        return new WrittenAccessor(isGetter, modifiers, end > keyword + 1, CorrectStart(keyword, end), end);

        // A member can be named like a keyword.
        bool IsEnd(int offset) => Peek(offset).Kind is TokenKind.Semicolon or TokenKind.CloseBrace
            || IsAccessorAt(offset) && Peek(offset - 1).Kind is not (TokenKind.Dot or TokenKind.QuestionDot);
    }

    /// <summary>
    /// Gets what to write for the start of the accessor whose <c>get</c> or <c>set</c> is <paramref name="keyword"/> tokens after the current
    /// one, or <see langword="null"/> if its body does not follow without parentheses. The parameter of a setter has the name that the body
    /// uses, which ends before <paramref name="end"/>: that of C#, or that of Swift.
    /// </summary>
    private string? CorrectStart(int keyword, int end)
    {
        if (Peek(keyword + 1).Kind is not (TokenKind.OpenBrace or TokenKind.Equals))
            return null;

        var isArrow = CheckSequence([TokenKind.Equals, TokenKind.GreaterThan], keyword + 1);
        if (Peek(keyword).Kind == TokenKind.GetKeyword)
            return isArrow ? "get() =" : "get()";

        var parameter = Enumerable.Range(keyword, end - keyword).Any(offset => Peek(offset).Value is "newValue") ? "newValue" : "value";
        // The body of a C# setter is an assignment, which is no expression.
        return isArrow ? $"set({parameter}) {{ ... }}" : $"set({parameter})";
    }

    /// <summary>
    /// An accessor in braces.
    /// </summary>
    /// <param name="IsGetter">Whether it is a <c>get</c>, not a <c>set</c>.</param>
    /// <param name="Modifiers">The modifiers before it, separated by spaces.</param>
    /// <param name="HasBody">Whether anything follows the keyword.</param>
    /// <param name="Corrected">What to write for its start, or <see langword="null"/> if nothing is wrong with that.</param>
    /// <param name="End">The offset of the token after it.</param>
    private sealed record WrittenAccessor(bool IsGetter, string Modifiers, bool HasBody, string? Corrected, int End);
}
