# Research: Silk Lexer

**Feature**: Silk Lexer
**Date**: 2026-02-05

## Research Tasks

### 1. Lexer Architecture Pattern

**Question**: What lexer architecture should Silk use?

**Decision**: Hand-written character-by-character scanner following Roslyn patterns

**Rationale**:
- Hand-written lexers provide maximum control over error recovery and diagnostics
- Roslyn's approach is proven for production compilers with excellent tooling support
- Allows incremental lexing (important for IDE integration in future milestones)
- Generator-based lexers (ANTLR, Flex) add complexity and limit error recovery options
- Performance is typically better with hand-written lexers due to lack of table lookups

**Alternatives Considered**:
- **ANTLR**: Rejected - adds external dependency, harder to customize error messages
- **Flex/Lex**: Rejected - C-based, poor .NET integration
- **Parser combinators**: Rejected - overkill for lexing, better suited for parsing

### 2. Token Representation

**Question**: How should tokens be represented in memory?

**Decision**: `Token` as a readonly struct with value semantics

**Rationale**:
- Structs avoid heap allocation per token (critical for performance)
- Readonly ensures immutability after creation
- Value semantics allow efficient passing without boxing
- Roslyn uses similar approach with `SyntaxToken` as a facade over internal data

**Implementation**:
```csharp
public readonly struct Token
{
    public TokenKind Kind { get; }
    public TextSpan Span { get; }
    public object? Value { get; }  // For literals (int, string, etc.)
    public ImmutableArray<SyntaxTrivia> LeadingTrivia { get; }
    public ImmutableArray<SyntaxTrivia> TrailingTrivia { get; }
}
```

**Alternatives Considered**:
- **Class-based Token**: Rejected - too many allocations
- **Discriminated union**: Rejected - C# doesn't have native support, would require complex pattern

### 3. Keyword Recognition Strategy

**Question**: How should keywords be distinguished from identifiers?

**Decision**: Hash-based lookup with keyword table

**Rationale**:
- First scan as identifier, then check keyword table
- Dictionary lookup is O(1) average case
- Allows easy addition of soft keywords with context flag
- Matches standard compiler implementations

**Implementation**:
```csharp
private static readonly Dictionary<string, TokenKind> Keywords = new()
{
    ["func"] = TokenKind.FuncKeyword,
    ["let"] = TokenKind.LetKeyword,
    // ... all 51 hard keywords
};

private static readonly Dictionary<string, TokenKind> SoftKeywords = new()
{
    ["by"] = TokenKind.ByKeyword,
    ["extension"] = TokenKind.ExtensionKeyword,
    // ... all 6 soft keywords
};
```

**Alternatives Considered**:
- **Trie-based lookup**: Rejected - more complex, marginal performance benefit
- **Perfect hash function**: Rejected - maintenance burden, limited benefit for 57 keywords

### 4. String Interpolation Tokenization

**Question**: How should interpolated strings be tokenized?

**Decision**: Multi-token sequence with explicit structure tokens

**Rationale**:
- Parser needs clear boundaries between string parts and expressions
- Uniform structure simplifies parser implementation
- Matches C# interpolated string handling

**Token Sequence for `"Hello, $name!"`**:
```
StringStart("")      // Opening quote, empty prefix
StringContent("Hello, ")
InterpolatedIdentifier(name)
StringContent("!")
StringEnd("")        // Closing quote, empty suffix
```

**Token Sequence for `"${a + b}"`**:
```
StringStart("")
InterpolationStart   // ${
Identifier(a)
Plus
Identifier(b)
InterpolationEnd     // }
StringEnd("")
```

**Alternatives Considered**:
- **Single string token with nested expression**: Rejected - shifts parsing to semantic phase
- **String segments as separate tokens without markers**: Rejected - parser can't detect interpolation boundaries

### 5. Trivia Handling

**Question**: How should whitespace and comments be preserved?

**Decision**: Attach trivia to adjacent tokens (leading/trailing)

**Rationale**:
- Roslyn pattern - proven for IDE tooling support
- Leading trivia: whitespace/comments before a token
- Trailing trivia: whitespace/comments after a token, same line
- Newlines typically end trailing trivia and begin leading trivia

**Rules**:
1. Whitespace at start of file → leading trivia of first token
2. Comment before token → leading trivia of that token
3. Whitespace after token, same line → trailing trivia
4. Newline → ends trailing trivia, next whitespace/comment is leading
5. End of file → trailing trivia of EOF token

**Alternatives Considered**:
- **Discard trivia**: Rejected - loses information needed for formatting/IDE
- **Separate trivia stream**: Rejected - complicates tree navigation

### 6. Position Tracking

**Question**: How should source positions be tracked?

**Decision**: Byte offset + lazy line/column calculation via line map

**Rationale**:
- Storing line/column for every token is expensive
- SourceText maintains a line start offset array
- Line/column computed on demand from offset
- Common pattern in production compilers

**Implementation**:
```csharp
public class SourceText
{
    private readonly string _text;
    private readonly int[] _lineStarts;  // Offset of each line start

    public (int Line, int Column) GetLineAndColumn(int offset)
    {
        int line = BinarySearch(_lineStarts, offset);
        int column = offset - _lineStarts[line];
        return (line + 1, column + 1);  // 1-based for user display
    }
}
```

**Alternatives Considered**:
- **Store line/column in each token**: Rejected - memory overhead
- **Character counting per request**: Rejected - O(n) performance

### 7. Unicode Identifier Support

**Question**: How should Unicode identifiers be validated?

**Decision**: Use .NET's `char.IsLetter` and `char.GetUnicodeCategory` for UAX #31-like support

**Rationale**:
- .NET provides Unicode category classification
- Spec requires Swift-style identifiers bounded by CLR/IL validity
- CLR allows most Unicode letters as identifier characters
- Simple implementation using existing .NET APIs

**Implementation**:
```csharp
private bool IsIdentifierStart(char c)
{
    return char.IsLetter(c) || c == '_';
}

private bool IsIdentifierPart(char c)
{
    return char.IsLetterOrDigit(c) || c == '_';
}
```

**Alternatives Considered**:
- **Full UAX #31 implementation**: Rejected - overkill, .NET APIs sufficient
- **ASCII only**: Rejected - spec requires Unicode support

### 8. Error Recovery Strategy

**Question**: How should the lexer handle invalid input?

**Decision**: Emit error token + diagnostic, skip invalid character, continue

**Rationale**:
- Single invalid character shouldn't abort lexing
- Error tokens preserve position for diagnostics
- DiagnosticBag collects all errors for batch reporting
- Matches C# Roslyn behavior

**Implementation**:
```csharp
private Token ScanInvalidCharacter()
{
    char c = Current;
    _diagnostics.Report(DiagnosticDescriptors.InvalidCharacter,
        new TextSpan(_position, 1), c);
    Advance();
    return new Token(TokenKind.Invalid, span, null, trivia);
}
```

**Alternatives Considered**:
- **Throw exception**: Rejected - prevents further lexing
- **Silent skip**: Rejected - user needs to know about errors

### 9. Numeric Literal Parsing

**Question**: How should numeric overflow be handled?

**Decision**: Emit error token with diagnostic, continue lexing (C# Roslyn behavior)

**Rationale**:
- Spec explicitly states C# behavior for overflow
- Parser can still operate on invalid token
- User gets clear diagnostic about the issue

**Overflow Detection**:
```csharp
// For integers: try parse, check overflow
if (!long.TryParse(text, style, out var value))
{
    _diagnostics.Report(DiagnosticDescriptors.NumericOverflow, span, text);
    return new Token(TokenKind.Invalid, span, null, trivia);
}
```

### 10. Nested Block Comment Handling

**Question**: How should nested block comments be implemented?

**Decision**: Counter-based nesting depth tracking

**Rationale**:
- Simple state machine with depth counter
- Increment on `/*`, decrement on `*/`
- Continue until depth reaches 0
- Handle unterminated by checking EOF

**Implementation**:
```csharp
private SyntaxTrivia ScanBlockComment()
{
    int depth = 1;
    Advance(2);  // Skip /*

    while (depth > 0 && !IsAtEnd)
    {
        if (Current == '/' && Peek() == '*') { depth++; Advance(2); }
        else if (Current == '*' && Peek() == '/') { depth--; Advance(2); }
        else Advance();
    }

    if (depth > 0)
        _diagnostics.Report(DiagnosticDescriptors.UnterminatedBlockComment, span);

    return new SyntaxTrivia(SyntaxTriviaKind.BlockComment, span);
}
```

## Keyword Reconciliation

The spec and various documents list keywords slightly differently. Here is the authoritative list based on reconciling all sources:

### Hard Keywords (51)

From FR-001 in spec.md, these are the authoritative 51 hard keywords:
```
abstract, as, break, catch, class, const, continue, deinit, do, else,
enum, false, final, finally, for, func, get, if, import, in, init,
interface, internal, is, let, local, mutating, namespace, null, object,
open, operator, out, override, private, protected, public, ref, return,
sealed, self, set, stackalloc, struct, subscript, super, throw, true,
try, var, when, where, while
```

Count: 53 keywords listed but spec says 51. Let me recount:
1. abstract 2. as 3. break 4. catch 5. class 6. const 7. continue 8. deinit
9. do 10. else 11. enum 12. false 13. final 14. finally 15. for 16. func
17. get 18. if 19. import 20. in 21. init 22. interface 23. internal 24. is
25. let 26. local 27. mutating 28. namespace 29. null 30. object 31. open
32. operator 33. out 34. override 35. private 36. protected 37. public 38. ref
39. return 40. sealed 41. self 42. set 43. stackalloc 44. struct 45. subscript
46. super 47. throw 48. true 49. try 50. var 51. when 52. where 53. while

**Note**: The spec says 51 hard keywords but lists 53. The lang-spec/01-lexical-structure.md lists 54 (includes `by` and `vararg` as hard). The grammar lists 51 in comments.

**Resolution**: Follow FR-001 in spec.md as authoritative (53 keywords listed), treat the "51" count as a typo. The implementation will support all keywords listed in the spec.

### Soft Keywords (6)

From FR-002 in spec.md:
```
by, extension, field, infix, it, vararg
```

## Summary of Decisions

| Topic | Decision |
|-------|----------|
| Architecture | Hand-written scanner |
| Token type | Readonly struct |
| Keywords | Hash-based lookup |
| Interpolation | Multi-token sequence |
| Trivia | Leading/trailing attachment |
| Positions | Byte offset + lazy line map |
| Unicode | .NET char category APIs |
| Errors | Error token + diagnostic + continue |
| Overflow | Error token (Roslyn behavior) |
| Nested comments | Depth counter |

All NEEDS CLARIFICATION items from Technical Context have been resolved.
