namespace Silk.Compiler.Lexer;

internal enum TokenKind
{
    Invalid,
    EndOfFile,

    Identifier,
    IntegerLiteral,
    LongLiteral,
    FloatLiteral,
    DoubleLiteral,
    CharacterLiteral,
    StringLiteral,
    RawStringLiteral,

    StringStart,
    StringContent,
    StringEnd,
    InterpolatedIdentifier,
    InterpolationStart,
    InterpolationEnd,

    AbstractKeyword,
    AsKeyword,
    BreakKeyword,
    CatchKeyword,
    ClassKeyword,
    ConstKeyword,
    ContinueKeyword,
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
    ByKeyword,
    ExtensionKeyword,
    FieldKeyword,
    InfixKeyword,
    ItKeyword,
    VarargKeyword,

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
    QuestionQuestion, // ??
    QuestionOpenBracket, // ?[ (safe index)
    Dot,            // .
    Backslash,      // \
    Tilde,          // ~
    Caret,          // ^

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
