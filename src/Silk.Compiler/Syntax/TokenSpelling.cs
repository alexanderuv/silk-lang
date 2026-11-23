using System.Globalization;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The user-facing spelling of tokens in diagnostics. A token kind is spelled by
/// quoting its fixed text, such as <c>')'</c> or <c>'class'</c>, or by naming its
/// category, such as <c>identifier</c> or <c>end of file</c>. A token found in the
/// source is quoted as written, such as <c>'count'</c>, except where
/// <see cref="Of(Token, SourceText)"/> spells it by its kind instead.
/// </summary>
internal static class TokenSpelling
{
    /// <summary>
    /// Gets the spelling of what a token of <paramref name="kind"/> is, as used when
    /// a diagnostic says which token was expected.
    /// </summary>
    public static string Of(TokenKind kind) => kind switch
    {
        TokenKind.Invalid => "invalid token",
        TokenKind.EndOfFile => "end of file",

        TokenKind.Identifier => "identifier",
        TokenKind.IntegerLiteral => "integer literal",
        TokenKind.LongLiteral => "long literal",
        TokenKind.FloatLiteral => "float literal",
        TokenKind.DoubleLiteral => "double literal",
        TokenKind.CharacterLiteral => "character literal",
        TokenKind.StringLiteral => "string",
        TokenKind.RawStringLiteral => "raw string",

        TokenKind.StringStart => "string",
        TokenKind.StringContent => "string text",
        TokenKind.StringEnd => "end of string",
        TokenKind.InterpolatedIdentifier => "interpolated name",
        TokenKind.InterpolationStart => "'${'",
        TokenKind.InterpolationEnd => "'}'",

        TokenKind.AbstractKeyword => "'abstract'",
        TokenKind.AsKeyword => "'as'",
        TokenKind.BreakKeyword => "'break'",
        TokenKind.CatchKeyword => "'catch'",
        TokenKind.ClassKeyword => "'class'",
        TokenKind.ConstKeyword => "'const'",
        TokenKind.ContinueKeyword => "'continue'",
        TokenKind.DeinitKeyword => "'deinit'",
        TokenKind.DoKeyword => "'do'",
        TokenKind.ElseKeyword => "'else'",
        TokenKind.EnumKeyword => "'enum'",
        TokenKind.FalseKeyword => "'false'",
        TokenKind.FinalKeyword => "'final'",
        TokenKind.FinallyKeyword => "'finally'",
        TokenKind.ForKeyword => "'for'",
        TokenKind.FuncKeyword => "'func'",
        TokenKind.GetKeyword => "'get'",
        TokenKind.IfKeyword => "'if'",
        TokenKind.ImportKeyword => "'import'",
        TokenKind.InKeyword => "'in'",
        TokenKind.InitKeyword => "'init'",
        TokenKind.InterfaceKeyword => "'interface'",
        TokenKind.InternalKeyword => "'internal'",
        TokenKind.IsKeyword => "'is'",
        TokenKind.LetKeyword => "'let'",
        TokenKind.LocalKeyword => "'local'",
        TokenKind.MutatingKeyword => "'mutating'",
        TokenKind.NamespaceKeyword => "'namespace'",
        TokenKind.NullKeyword => "'null'",
        TokenKind.ObjectKeyword => "'object'",
        TokenKind.OpenKeyword => "'open'",
        TokenKind.OperatorKeyword => "'operator'",
        TokenKind.OutKeyword => "'out'",
        TokenKind.OverrideKeyword => "'override'",
        TokenKind.PrivateKeyword => "'private'",
        TokenKind.ProtectedKeyword => "'protected'",
        TokenKind.PublicKeyword => "'public'",
        TokenKind.RefKeyword => "'ref'",
        TokenKind.ReturnKeyword => "'return'",
        TokenKind.SealedKeyword => "'sealed'",
        TokenKind.SelfKeyword => "'self'",
        TokenKind.SetKeyword => "'set'",
        TokenKind.StackallocKeyword => "'stackalloc'",
        TokenKind.StructKeyword => "'struct'",
        TokenKind.SubscriptKeyword => "'subscript'",
        TokenKind.SuperKeyword => "'super'",
        TokenKind.ThrowKeyword => "'throw'",
        TokenKind.TrueKeyword => "'true'",
        TokenKind.TryKeyword => "'try'",
        TokenKind.VarKeyword => "'var'",
        TokenKind.WhenKeyword => "'when'",
        TokenKind.WhereKeyword => "'where'",
        TokenKind.WhileKeyword => "'while'",

        TokenKind.ByKeyword => "'by'",
        TokenKind.ExtensionKeyword => "'extension'",
        TokenKind.FieldKeyword => "'field'",
        TokenKind.InfixKeyword => "'infix'",
        TokenKind.ItKeyword => "'it'",
        TokenKind.VarargKeyword => "'vararg'",

        TokenKind.Plus => "'+'",
        TokenKind.Minus => "'-'",
        TokenKind.Star => "'*'",
        TokenKind.Slash => "'/'",
        TokenKind.Percent => "'%'",
        TokenKind.Equals => "'='",
        TokenKind.LessThan => "'<'",
        TokenKind.GreaterThan => "'>'",
        TokenKind.Ampersand => "'&'",
        TokenKind.Pipe => "'|'",
        TokenKind.Bang => "'!'",
        TokenKind.Question => "'?'",
        TokenKind.QuestionDot => "'?.'",
        TokenKind.QuestionColon => "'?:'",
        TokenKind.QuestionOpenBracket => "'?['",
        TokenKind.Dot => "'.'",
        TokenKind.Backslash => "'\\'",
        TokenKind.Tilde => "'~'",
        TokenKind.Caret => "'^'",

        TokenKind.OpenParen => "'('",
        TokenKind.CloseParen => "')'",
        TokenKind.OpenBrace => "'{'",
        TokenKind.CloseBrace => "'}'",
        TokenKind.OpenBracket => "'['",
        TokenKind.CloseBracket => "']'",
        TokenKind.Comma => "','",
        TokenKind.Colon => "':'",
        TokenKind.Semicolon => "';'",
        TokenKind.At => "'@'",

        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The token kind has no spelling."),
    };

    /// <summary>
    /// Describes the token actually found in <paramref name="source"/>: its source
    /// text in quotes, or the spelling of its kind when quoting its text would not
    /// read well:
    /// <list type="bullet">
    /// <item>a token with no text, such as <c>end of file</c>; a <c>}</c> with no text is
    /// where the lexer ended an interpolation left open with its string, so it is
    /// <c>end of string</c>;</item>
    /// <item>a string or character literal, a piece of one, or an unterminated raw
    /// string (an invalid token that starts with <c>"</c>), whose text may carry
    /// quotes of its own, span lines, or run to the end of the line or file;</item>
    /// <item>text that does not print as written: a control, format, private-use or
    /// unassigned character, half of a surrogate pair, a space, line or paragraph
    /// separator other than an ordinary space, or a leading combining mark, which
    /// would join the opening quote.</item>
    /// </list>
    /// </summary>
    public static string Of(Token token, SourceText source)
    {
        if (token.Span.Length == 0 && token.Kind == TokenKind.InterpolationEnd)
            return Of(TokenKind.StringEnd);

        if (token.Span.Length == 0 || token.Kind is TokenKind.CharacterLiteral or TokenKind.StringLiteral
                or TokenKind.RawStringLiteral or TokenKind.StringStart or TokenKind.StringContent
                or TokenKind.StringEnd)
            return Of(token.Kind);

        var text = source.GetText(token.Span);
        var isUnterminatedRawString = token.Kind == TokenKind.Invalid && text.StartsWith('"');
        return !isUnterminatedRawString && IsPrintable(text) ? $"'{text}'" : Of(token.Kind);
    }

    private static bool IsPrintable(string text)
    {
        if (char.GetUnicodeCategory(text[0]) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark)
            return false;

        foreach (var c in text)
        {
            var printable = char.GetUnicodeCategory(c) switch
            {
                UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
                    or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned
                    or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => false,
                UnicodeCategory.SpaceSeparator => c == ' ',
                _ => true,
            };
            if (!printable)
                return false;
        }
        return true;
    }
}
