using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The advice of errors about accessors that are written as in C# or Swift: in braces, or without parentheses.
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
        if (Peek(offset).Kind != TokenKind.CloseBrace || accessors.Exists(static accessor => !accessor.IsKnown))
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

        var braces = $"{{ {string.Join(' ', accessors.Select(accessor => $"{accessor.Text}{(Peek(accessor.End).Kind == TokenKind.Semicolon ? ";" : "")}"))} }}";
        if (setter is { Modifiers: not "" })
        {
            return Error(
                DiagnosticDescriptors.Parser.AccessorsInBraces,
                WithoutBraces,
                $"; {(isVar ? "" : "declare the property with 'var' and ")}write '{setter.Text}'{(hasInitialValue ? " after the initial value" : "")} instead of '{braces}'");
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
        _diagnostics.AddNoteToErrorAfter(errors, new DiagnosticNote(Peek(-1).Span, $"write '{ReadAccessor(-1).Corrected}'"));
        return error;
    }

    /// <summary>
    /// Reports at <paramref name="token"/> that a local cannot have accessors yet, where they do not parse either, and returns the exception
    /// that abandons it. The binder reports those that do.
    /// </summary>
    private AbandonedSyntaxException UnsupportedLocalAccessors(Token token)
        => new(Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, token.Span, LocalWithAccessors));

    /// <summary>
    /// Reads the accessor that starts <paramref name="start"/> tokens after the current one, up to the end of its block, a <c>;</c>, the next
    /// accessor or the end of the braces around it.
    /// </summary>
    private WrittenAccessor ReadAccessor(int start)
    {
        var keyword = OffsetPastModifiers(start);
        var body = keyword + 1;
        if (Peek(body).Kind == TokenKind.OpenParen)
        {
            while (Peek(body).Kind is not (TokenKind.CloseParen or TokenKind.EndOfFile))
                body++;
            body++;
        }

        var isBlock = Peek(body).Kind == TokenKind.OpenBrace;
        var end = body;
        for (var depth = 0; Peek(end).Kind != TokenKind.EndOfFile && !(depth == 0 && (IsEnd(end) || isBlock && end > body)); end++)
        {
            depth += Peek(end).Kind switch
            {
                TokenKind.OpenBrace or TokenKind.OpenParen or TokenKind.OpenBracket => 1,
                TokenKind.CloseBrace or TokenKind.CloseParen or TokenKind.CloseBracket => -1,
                _ => 0,
            };
        }

        var modifiers = string.Join(' ', Enumerable.Range(start, keyword - start).Select(TextAt));
        var hasBody = end > keyword + 1;
        return new WrittenAccessor(
            Peek(keyword).Kind == TokenKind.GetKeyword, modifiers, hasBody, !hasBody || isBlock || Peek(body).Kind == TokenKind.Equals, CorrectStart(keyword, body, end), end);

        // A member can be named like a keyword.
        bool IsEnd(int offset) => Peek(offset).Kind is TokenKind.Semicolon or TokenKind.CloseBrace
            || IsAccessorAt(offset) && Peek(offset - 1).Kind is not (TokenKind.Dot or TokenKind.QuestionDot);
    }

    private string TextAt(int offset) => _lexer.Source.GetText(Peek(offset).Span);

    /// <summary>
    /// Gets what to write for the start of the accessor whose <c>get</c> or <c>set</c> is <paramref name="keyword"/> tokens after the current
    /// one, or <see langword="null"/> if nothing is wrong with that. Its body is from <paramref name="body"/> to before
    /// <paramref name="end"/>. A setter without a parameter gets the one of C#, or that of Swift if its block uses that.
    /// </summary>
    private string? CorrectStart(int keyword, int body, int end)
    {
        var isArrow = CheckSequence([TokenKind.Equals, TokenKind.GreaterThan], body);
        var hasParentheses = body > keyword + 1;
        if (!isArrow && (hasParentheses || Peek(body).Kind is not (TokenKind.OpenBrace or TokenKind.Equals)))
            return null;

        var isGetter = Peek(keyword).Kind == TokenKind.GetKeyword;
        var usesNewValue = Peek(body).Kind == TokenKind.OpenBrace && Enumerable.Range(body, end - body).Any(offset => Peek(offset).Value is "newValue");
        var start = hasParentheses ? _lexer.Source.GetText(TextSpan.FromBounds(Peek(keyword).Span.Start, Peek(body - 1).Span.End))
            : isGetter ? "get()"
            : usesNewValue ? "set(newValue)"
            : "set(value)";
        // The body of a C# setter is an assignment, which is no expression.
        return !isArrow ? start : isGetter ? $"{start} =" : $"{start} {{ ... }}";
    }

    /// <summary>
    /// An accessor written in braces, or without parentheses.
    /// </summary>
    /// <param name="IsGetter">Whether it is a <c>get</c>, not a <c>set</c>.</param>
    /// <param name="Modifiers">The modifiers before it, separated by spaces.</param>
    /// <param name="HasBody">Whether anything follows the keyword.</param>
    /// <param name="IsKnown">Whether what follows it is a body, if there is anything.</param>
    /// <param name="Corrected">What to write for its start, or <see langword="null"/> if nothing is wrong with that.</param>
    /// <param name="End">The offset of the token after it.</param>
    private sealed record WrittenAccessor(bool IsGetter, string Modifiers, bool HasBody, bool IsKnown, string? Corrected, int End)
    {
        /// <summary>Gets the modifiers and the keyword.</summary>
        public string Text => $"{Modifiers}{(Modifiers is "" ? "" : " ")}{(IsGetter ? "get" : "set")}";
    }
}
