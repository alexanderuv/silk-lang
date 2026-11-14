namespace Silk.Compiler.Lexer;

/// <summary>
/// All possible token types in the Silk language.
/// </summary>
internal enum TokenKind
{
    // Special
    Invalid,
    EndOfFile,

    // Literals
    Identifier,
    IntegerLiteral,
    LongLiteral,
    FloatLiteral,
    DoubleLiteral,
    CharacterLiteral,
    StringLiteral,
    RawStringLiteral,

    // String interpolation
    StringStart,
    StringContent,
    StringEnd,
    InterpolatedIdentifier,
    InterpolationStart,
    InterpolationEnd,

    // Hard Keywords (53)
    AbstractKeyword,
    AsKeyword,
    BreakKeyword,
    CatchKeyword,
    ClassKeyword,
    ConstKeyword,
    ContinueKeyword,
    DeinitKeyword,
    DoKeyword,
    ElseKeyword,
    EnumKeyword,
    FalseKeyword,
    FinalKeyword,
    FinallyKeyword,
    ForKeyword,
    FuncKeyword,
    GetKeyword,
    IfKeyword,
    ImportKeyword,
    InKeyword,
    InitKeyword,
    InterfaceKeyword,
    InternalKeyword,
    IsKeyword,
    LetKeyword,
    LocalKeyword,
    MutatingKeyword,
    NamespaceKeyword,
    NullKeyword,
    ObjectKeyword,
    OpenKeyword,
    OperatorKeyword,
    OutKeyword,
    OverrideKeyword,
    PrivateKeyword,
    ProtectedKeyword,
    PublicKeyword,
    RefKeyword,
    ReturnKeyword,
    SealedKeyword,
    SelfKeyword,
    SetKeyword,
    StackallocKeyword,
    StructKeyword,
    SubscriptKeyword,
    SuperKeyword,
    ThrowKeyword,
    TrueKeyword,
    TryKeyword,
    VarKeyword,
    WhenKeyword,
    WhereKeyword,
    WhileKeyword,

    // Soft Keywords (6)
    ByKeyword,
    ExtensionKeyword,
    FieldKeyword,
    InfixKeyword,
    ItKeyword,
    VarargKeyword,

    // Single-character operators
    Plus,           // +
    Minus,          // -
    Star,           // *
    Slash,          // /
    Percent,        // %
    Equals,         // =
    LessThan,       // <
    GreaterThan,    // >
    Ampersand,      // &
    Pipe,           // |
    Bang,           // !
    Question,       // ?
    QuestionDot,    // ?.
    QuestionColon,  // ?:
    QuestionOpenBracket, // ?[ (safe index)
    Dot,            // .
    Backslash,      // \
    Tilde,          // ~
    Caret,          // ^

    // Punctuation
    OpenParen,      // (
    CloseParen,     // )
    OpenBrace,      // {
    CloseBrace,     // }
    OpenBracket,    // [
    CloseBracket,   // ]
    Comma,          // ,
    Colon,          // :
    Semicolon,      // ;
    At              // @
}
