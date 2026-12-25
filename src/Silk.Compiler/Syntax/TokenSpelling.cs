using System.Text.RegularExpressions;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The user-facing spelling of tokens in diagnostics. A token kind is spelled by
/// quoting its fixed text, such as <c>')'</c> or <c>'class'</c>, or by naming its
/// category, such as <c>identifier</c> or <c>end of file</c>. A token found in the
/// source is quoted as written, such as <c>'count'</c>, except where
/// <see cref="Of(Token, SourceText)"/> spells it by its kind instead.
/// <see cref="InCode"/> spells the names in code that a message shows for the user to write.
/// </summary>
internal static partial class TokenSpelling
{
    [GeneratedRegex(@"\w+")]
    private static partial Regex Word { get; }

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
        TokenKind.QuestionQuestion => "'??'",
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
    /// <item>a string or character literal, or a piece of one, whose text may carry
    /// quotes of its own or span lines;</item>
    /// <item>an invalid token, whose text may not print. The lexer has reported it, so no
    /// parser diagnostic shows this description.</item>
    /// </list>
    /// </summary>
    public static string Of(Token token, SourceText source)
    {
        if (token.Span.Length == 0 && token.Kind == TokenKind.InterpolationEnd)
            return Of(TokenKind.StringEnd);

        return token.Span.Length == 0 || token.Kind is TokenKind.Invalid or TokenKind.CharacterLiteral
                or TokenKind.StringLiteral or TokenKind.RawStringLiteral or TokenKind.StringStart
                or TokenKind.StringContent or TokenKind.StringEnd
            ? Of(token.Kind)
            : $"'{source.GetText(token.Span)}'";
    }

    /// <summary>
    /// Gets <paramref name="name"/>, that of a member or a type, as a program writes it, with each hard keyword in
    /// backticks: <c>Outer.`class`</c>. A message uses it in code that it shows for the user to write, and gives the name
    /// itself everywhere else.
    /// </summary>
    public static string InCode(string name)
        => Word.Replace(name, static word => Lexer.Lexer.IsHardKeyword(word.Value) ? $"`{word.Value}`" : word.Value);
}
