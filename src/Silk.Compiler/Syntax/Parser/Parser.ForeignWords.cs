using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// What to write instead of the syntax of another language (see <see cref="ForeignWords"/>), as a note of the error that it causes.
/// </summary>
internal sealed partial class Parser
{
    // The token after the parameters of the last function, the one after the first namespace directive, and the first of the last base type.
    private int _afterParameters = -1;
    private int _afterNamespace = -1;
    private int _startOfBaseType = -1;
    // The names that the file seems to declare, which only an error needs.
    private HashSet<string>? _declaredNames;

    /// <summary>
    /// Gets the note for an error of <paramref name="descriptor"/> at <paramref name="start"/>, or none. What it says to write works there, or
    /// leads to an error about something else.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnForeignWord(DiagnosticDescriptor descriptor, int start)
    {
        var at = IndexOfTokenAt(start);
        if (descriptor == DiagnosticDescriptors.Parser.MissingSeparator || descriptor == DiagnosticDescriptors.Parser.ExpectedTokenAfter)
            at--;
        if (at < 0)
            return [];

        var word = _lexer.Source.GetText(_tokens[at].Span);
        return FindAdvice() is { } advice ? [new(_tokens[at].Span, advice)] : [];

        string? FindAdvice()
        {
            if (descriptor == DiagnosticDescriptors.Parser.ExpectedIdentifierAfterDot)
                return word is "*" && IsEndOfDirective(at + 1) && IsInImport(at) ? "leave out '.*'" : null;
            if (descriptor == DiagnosticDescriptors.Parser.ExpectedType)
                return word is "object" && at != _startOfBaseType && !IsOnNewLine(at) && (IsOnNewLine(at + 1) || !IsIdentifier(KindAt(at + 1))) ? Renamed() : null;
            if (descriptor == DiagnosticDescriptors.Parser.ExpectedTokenAfter)
                return word is "val" && KindAt(at + 2) == TokenKind.Colon && IsInPrimaryConstructor(at) ? Renamed() : null;
            if (word is "-" && at == _afterParameters && KindAt(at + 1) == TokenKind.GreaterThan && (IsIdentifier(KindAt(at + 2)) || KindAt(at + 2) is TokenKind.OpenParen or TokenKind.ObjectKeyword))
                return "write ':' instead of '->' before the return type";
            if (descriptor == DiagnosticDescriptors.Parser.MissingSeparator)
                return word is "val" && IsStartOfStatement(at) && KindAt(at + 2) is TokenKind.Equals or TokenKind.Colon ? Renamed() : null;
            if (descriptor == DiagnosticDescriptors.Parser.UnexpectedToken && word is "{" && at == _afterNamespace)
                return $"write 'namespace {NamespaceBefore(at)}' on a line of its own, without braces";

            var isMember = descriptor == DiagnosticDescriptors.Parser.ExpectedMemberDeclaration;
            if (!isMember && descriptor != DiagnosticDescriptors.Parser.UnexpectedToken && descriptor != DiagnosticDescriptors.Parser.ExpectedDeclarationAfterModifiers)
                return null;
            if (isMember && _constructedTypeName is { } type && (type.Equals(_tokens[at].Value) || word is AbandonedDeclaration.ConstructorWord)
                && KindAt(at + 1) == TokenKind.OpenParen && IsBodyOrCallAfter(at + 1))
            {
                return "Silk calls a constructor 'init'";
            }

            if (word is "val" && IsComputedProperty(at) && Renamed() is not null)
                return "write 'var', because the property is computed";
            return !IsOnNewLine(at + 1) && IsIdentifier(KindAt(at + 1))
                && (word is "fun" or "val" || word is "using" && descriptor == DiagnosticDescriptors.Parser.UnexpectedToken && IsQualifiedNameAlone(at + 1))
                    ? Renamed()
                    : null;
        }

        string? Renamed() => ForeignWords.Find(word) is { } name && !IsDeclaredSomewhere(word) && !IsDeclaredSomewhere(name) ? ForeignWords.Advice(name) : null;
    }

    /// <summary>
    /// Gets the index of the token that starts at <paramref name="start"/>, or a negative number if none does. What was skipped may lie between
    /// it and the current token.
    /// </summary>
    private int IndexOfTokenAt(int start)
    {
        var (low, high) = (0, _tokens.Count - 1);
        while (low <= high)
        {
            var middle = (low + high) / 2;
            switch (_tokens[middle].Span.Start.CompareTo(start))
            {
                case 0: return middle;
                case < 0: low = middle + 1; break;
                default: high = middle - 1; break;
            }
        }

        return -1;
    }

    private TokenKind KindAt(int index) => index >= 0 && index < _tokens.Count ? _tokens[index].Kind : TokenKind.EndOfFile;

    private bool IsOnNewLine(int index) => index <= 0 || index >= _tokens.Count || _tokens[index - 1].IsLastOnLineBefore(_tokens[index]);

    private bool IsStartOfStatement(int index)
        => IsOnNewLine(index) || _tokens[index - 1].Kind is TokenKind.OpenBrace or TokenKind.CloseBrace or TokenKind.Semicolon;

    private bool IsEndOfDirective(int index) => IsOnNewLine(index) || _tokens[index].Kind is TokenKind.Semicolon or TokenKind.EndOfFile;

    private bool IsInImport(int index)
        => KindAt(_tokens.FindLastIndex(index - 1, static token => token.Kind != TokenKind.Dot && !IsIdentifier(token.Kind))) == TokenKind.ImportKeyword;

    /// <summary>
    /// Whether names with dots between them are all that is left of the line of token <paramref name="index"/>.
    /// </summary>
    private bool IsQualifiedNameAlone(int index)
    {
        while (KindAt(index + 1) == TokenKind.Dot && IsIdentifier(KindAt(index + 2)))
            index += 2;
        return IsEndOfDirective(index + 1);
    }

    /// <summary>
    /// Whether token <paramref name="index"/>, the word before the name of a property, starts one with a getter and no initializer.
    /// </summary>
    private bool IsComputedProperty(int index)
    {
        var next = index + 2;
        while (!IsOnNewLine(next) && (IsIdentifier(KindAt(next)) && KindAt(next) != TokenKind.GetKeyword
            || KindAt(next) is TokenKind.Colon or TokenKind.Dot or TokenKind.Question or TokenKind.LessThan or TokenKind.GreaterThan or TokenKind.Comma))
        {
            next++;
        }

        return KindAt(next) == TokenKind.GetKeyword;
    }

    private string NamespaceBefore(int index)
    {
        var keyword = _tokens.FindLastIndex(index - 1, static token => token.Kind == TokenKind.NamespaceKeyword);
        return _lexer.Source.GetText(TextSpan.FromBounds(_tokens[keyword + 1].Span.Start, _tokens[index - 1].Span.End));
    }

    /// <summary>
    /// Whether the parentheses that token <paramref name="open"/> opens are those of a constructor: its body, or the call of another
    /// constructor, follows them.
    /// </summary>
    private bool IsBodyOrCallAfter(int open)
    {
        var depth = 0;
        // Another one before the end belongs to the next constructor.
        for (var i = open; i < _tokens.Count && !(i > open && KindAt(i + 1) == TokenKind.OpenParen && Equals(_tokens[i].Value, _tokens[open - 1].Value)); i++)
        {
            depth += DepthOf(_tokens[i].Kind);
            if (depth == 0)
                return KindAt(i + 1) is TokenKind.OpenBrace or TokenKind.Colon;
        }

        return false;
    }

    /// <summary>
    /// Whether token <paramref name="index"/> is in the parentheses after the name of a class or struct.
    /// </summary>
    private bool IsInPrimaryConstructor(int index)
    {
        var depth = 0;
        for (var i = index - 1; i > 1; i--)
        {
            depth += DepthOf(_tokens[i].Kind);
            if (depth > 0)
                return _tokens[i - 2].Kind is TokenKind.ClassKeyword or TokenKind.StructKeyword;
        }

        return false;
    }

    private static int DepthOf(TokenKind kind) => kind switch { TokenKind.OpenParen => 1, TokenKind.CloseParen => -1, _ => 0 };

    /// <summary>
    /// Whether the file declares something with the name <paramref name="word"/>, which may then be what the word means.
    /// </summary>
    private bool IsDeclaredSomewhere(string word)
    {
        _declaredNames ??= [.. Enumerable.Range(0, _tokens.Count)
            .Where(i => _tokens[i].Kind == TokenKind.Identifier
                && (KindAt(i + 1) == TokenKind.Colon || IsDeclarationKeyword(KindAt(i - 1)) || KindAt(i - 1) is TokenKind.AsKeyword or TokenKind.ForKeyword))
            .Select(i => _tokens[i].Value)
            .OfType<string>()];
        return _declaredNames.Contains(word);
    }
}
