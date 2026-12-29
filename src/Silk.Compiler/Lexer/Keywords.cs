using System.Collections.Frozen;

namespace Silk.Compiler.Lexer;

/// <summary>
/// The keywords of the language: how each is written, whether it is also a name, and what it starts.
/// </summary>
internal static class Keywords
{
    [Flags]
    private enum Facts
    {
        None = 0,

        /// <summary>An ordinary name outside its own context.</summary>
        Soft = 1,

        /// <summary>Starts a declaration at the top level or in a block, after any modifiers.</summary>
        Declaration = 2,

        /// <summary>Starts a member in the body of a type, after any modifiers.</summary>
        Member = 4,

        /// <summary>Starts a loop.</summary>
        Loop = 8,

        /// <summary>Starts an expression.</summary>
        Expression = 16,
    }

    private sealed record Keyword(TokenKind Kind, string Text, Facts Facts = Facts.None);

    private static readonly Keyword[] All =
    [
        new(TokenKind.AbstractKeyword, "abstract"),
        new(TokenKind.AsKeyword, "as"),
        new(TokenKind.BreakKeyword, "break", Facts.Expression),
        new(TokenKind.ByKeyword, "by", Facts.Soft),
        new(TokenKind.CatchKeyword, "catch"),
        new(TokenKind.ClassKeyword, "class", Facts.Declaration | Facts.Member),
        new(TokenKind.ConstKeyword, "const"),
        new(TokenKind.ContinueKeyword, "continue", Facts.Expression),
        new(TokenKind.DoKeyword, "do", Facts.Loop),
        new(TokenKind.ElseKeyword, "else"),
        new(TokenKind.EnumKeyword, "enum", Facts.Declaration | Facts.Member),
        new(TokenKind.ExtensionKeyword, "extension", Facts.Soft | Facts.Declaration | Facts.Member),
        new(TokenKind.FalseKeyword, "false", Facts.Expression),
        new(TokenKind.FieldKeyword, "field", Facts.Soft),
        new(TokenKind.FinalKeyword, "final"),
        new(TokenKind.FinallyKeyword, "finally"),
        new(TokenKind.ForKeyword, "for", Facts.Loop),
        new(TokenKind.FuncKeyword, "func", Facts.Declaration | Facts.Member),
        new(TokenKind.GetKeyword, "get"),
        new(TokenKind.IfKeyword, "if", Facts.Expression),
        new(TokenKind.ImportKeyword, "import"),
        new(TokenKind.InKeyword, "in"),
        new(TokenKind.InfixKeyword, "infix", Facts.Soft),
        new(TokenKind.InitKeyword, "init", Facts.Member),
        new(TokenKind.InterfaceKeyword, "interface", Facts.Declaration | Facts.Member),
        new(TokenKind.InternalKeyword, "internal"),
        new(TokenKind.IsKeyword, "is"),
        new(TokenKind.ItKeyword, "it", Facts.Soft),
        new(TokenKind.LetKeyword, "let", Facts.Declaration | Facts.Member),
        new(TokenKind.LocalKeyword, "local"),
        new(TokenKind.MutatingKeyword, "mutating"),
        new(TokenKind.NamespaceKeyword, "namespace"),
        new(TokenKind.NullKeyword, "null", Facts.Expression),
        new(TokenKind.ObjectKeyword, "object", Facts.Declaration | Facts.Member | Facts.Expression),
        new(TokenKind.OpenKeyword, "open"),
        new(TokenKind.OperatorKeyword, "operator"),
        new(TokenKind.OutKeyword, "out"),
        new(TokenKind.OverrideKeyword, "override"),
        new(TokenKind.PrivateKeyword, "private"),
        new(TokenKind.ProtectedKeyword, "protected"),
        new(TokenKind.PublicKeyword, "public"),
        new(TokenKind.RefKeyword, "ref"),
        new(TokenKind.ReturnKeyword, "return", Facts.Expression),
        new(TokenKind.SealedKeyword, "sealed"),
        new(TokenKind.SelfKeyword, "self", Facts.Expression),
        new(TokenKind.SetKeyword, "set"),
        new(TokenKind.StackallocKeyword, "stackalloc", Facts.Expression),
        new(TokenKind.StructKeyword, "struct", Facts.Declaration | Facts.Member),
        new(TokenKind.SubscriptKeyword, "subscript", Facts.Member),
        new(TokenKind.SuperKeyword, "super", Facts.Expression),
        new(TokenKind.ThrowKeyword, "throw", Facts.Expression),
        new(TokenKind.TrueKeyword, "true", Facts.Expression),
        new(TokenKind.TryKeyword, "try", Facts.Expression),
        new(TokenKind.VarKeyword, "var", Facts.Declaration | Facts.Member),
        new(TokenKind.VarargKeyword, "vararg", Facts.Soft),
        new(TokenKind.WhenKeyword, "when", Facts.Expression),
        new(TokenKind.WhereKeyword, "where"),
        new(TokenKind.WhileKeyword, "while", Facts.Loop),
    ];

    private static readonly FrozenDictionary<string, Keyword> ByText = All.ToFrozenDictionary(static keyword => keyword.Text, StringComparer.Ordinal);

    /// <summary>
    /// The keyword of each kind of token. An array, because the parser asks about almost every token.
    /// </summary>
    private static readonly Keyword?[] ByKind = IndexByKind();

    /// <summary>
    /// Gets the kind of the keyword that is written <paramref name="text"/>, or <see langword="null"/> if none is.
    /// </summary>
    public static TokenKind? KindOf(string text) => ByText.GetValueOrDefault(text)?.Kind;

    /// <summary>
    /// Gets how the keyword <paramref name="kind"/> is written, or <see langword="null"/> if it is no keyword.
    /// </summary>
    public static string? TextOf(TokenKind kind) => ByKind[(int)kind]?.Text;

    /// <summary>
    /// Gets whether <paramref name="kind"/> is a hard keyword, which is a name only in backticks.
    /// </summary>
    public static bool IsHard(TokenKind kind) => ByKind[(int)kind] is { } keyword && IsHard(keyword);

    /// <summary>
    /// Gets whether <paramref name="text"/> is a hard keyword, which is a name only in backticks.
    /// </summary>
    public static bool IsHard(string text) => ByText.TryGetValue(text, out var keyword) && IsHard(keyword);

    /// <summary>
    /// Gets whether <paramref name="kind"/> is a soft keyword, which is an ordinary name outside its own context.
    /// </summary>
    public static bool IsSoft(TokenKind kind) => Has(kind, Facts.Soft);

    /// <summary>
    /// Gets whether <paramref name="kind"/> starts a declaration at the top level or in a block, after any modifiers.
    /// </summary>
    public static bool StartsDeclaration(TokenKind kind) => Has(kind, Facts.Declaration);

    /// <summary>
    /// Gets whether <paramref name="kind"/> starts a member in the body of a type, after any modifiers.
    /// </summary>
    public static bool StartsMember(TokenKind kind) => Has(kind, Facts.Member);

    /// <summary>
    /// Gets whether <paramref name="kind"/> starts a loop, which is a statement and no expression.
    /// </summary>
    public static bool StartsLoop(TokenKind kind) => Has(kind, Facts.Loop);

    /// <summary>
    /// Gets whether <paramref name="kind"/> is a keyword that starts an expression. No soft one is, because it is a name there.
    /// </summary>
    public static bool StartsExpression(TokenKind kind) => Has(kind, Facts.Expression);

    private static Keyword?[] IndexByKind()
    {
        var keywords = All.ToDictionary(static keyword => keyword.Kind);
        var kinds = Enumerable.Range(0, (int)Enum.GetValues<TokenKind>().Max() + 1);
        return [.. kinds.Select(kind => keywords.GetValueOrDefault((TokenKind)kind))];
    }

    private static bool IsHard(Keyword keyword) => (keyword.Facts & Facts.Soft) == 0;

    private static bool Has(TokenKind kind, Facts fact) => ByKind[(int)kind] is { } keyword && (keyword.Facts & fact) != 0;
}
