# Feature Specification: Silk Lexer

**Feature Branch**: `001-silk-lexer`
**Created**: 2026-02-05
**Status**: Draft
**Input**: User description: "Implement complete lexer for Silk programming language with keyword recognition, operators, number/string literals, string interpolation, comments, and diagnostic infrastructure"

## Clarifications

### Session 2026-02-05

- Q: How should the lexer handle numeric literal overflow? → A: Emit error token + diagnostic, continue lexing (C# behavior)
- Q: What is the implementation language for the Silk lexer? → A: C# (.NET target language, deep runtime integration, IL emission libraries)
- Q: Which Unicode identifier standard should Silk follow? → A: Swift-style Unicode identifiers (UAX #31-like) bounded by CLR/IL validity requirements
- Q: How should the lexer handle mixed line endings? → A: Normalize all to LF internally, accept any format (CRLF, LF, CR) in input
- Q: How should the lexer handle `$` outside a string literal? → A: Error - `$` has no standalone meaning and cannot start identifiers
- Q: How does the lexer handle empty source files? → A: Emit only an EOF token at position (0,0) - standard compiler behavior
- Q: What happens with consecutive operators like `++--` or `===`? → A: Lexer emits single-character tokens only; parser combines as needed (avoids `>>` generic ambiguity)
- Q: How does the lexer handle a string containing only interpolation `"$x"`? → A: Emit StringStart + InterpolatedIdentifier + StringEnd (uniform structure)
- Q: What should be explicitly out-of-scope for the lexer? → A: Semantic analysis, type checking, and symbol resolution (later compiler phases)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Basic Token Recognition (Priority: P1)

A compiler developer needs to tokenize Silk source code to produce a stream of tokens for the parser. The lexer must correctly identify keywords, identifiers, operators, and punctuation in valid Silk code.

**Why this priority**: Token recognition is the foundation of the entire compilation pipeline. Without accurate tokenization, no further compilation stages can proceed.

**Independent Test**: Can be fully tested by providing a Silk source file and verifying the lexer produces the correct sequence of tokens with accurate positions.

**Acceptance Scenarios**:

1. **Given** a source file containing `func Main() { let x = 5 }`, **When** the lexer processes it, **Then** it produces tokens: `func`, `Main`, `(`, `)`, `{`, `let`, `x`, `=`, `5`, `}` with correct token types.
2. **Given** a source file containing all 53 hard keywords, **When** the lexer processes it, **Then** each keyword is recognized with its specific token type (not as an identifier).
3. **Given** a source file with the identifier `functionName`, **When** the lexer processes it, **Then** it produces an identifier token (not a keyword), even though it starts with `func`.

---

### User Story 2 - Number Literal Parsing (Priority: P1)

A compiler developer needs to tokenize numeric literals in various formats including integers, longs, floats, doubles, hexadecimal, and binary representations.

**Why this priority**: Numeric literals are fundamental to any programming language. Incorrect parsing leads to wrong program behavior.

**Independent Test**: Can be fully tested by providing source code with various numeric formats and verifying correct token values.

**Acceptance Scenarios**:

1. **Given** source code `123`, **When** the lexer processes it, **Then** it produces an integer literal token with value 123.
2. **Given** source code `123L`, **When** the lexer processes it, **Then** it produces a long literal token with value 123.
3. **Given** source code `0xFF`, **When** the lexer processes it, **Then** it produces an integer literal token with value 255.
4. **Given** source code `0b1010`, **When** the lexer processes it, **Then** it produces an integer literal token with value 10.
5. **Given** source code `3.14`, **When** the lexer processes it, **Then** it produces a double literal token with value 3.14.
6. **Given** source code `3.14f`, **When** the lexer processes it, **Then** it produces a float literal token with value 3.14.
7. **Given** source code `1e10`, **When** the lexer processes it, **Then** it produces a double literal token with value 10000000000.

---

### User Story 3 - String Literal Parsing (Priority: P1)

A compiler developer needs to tokenize string literals including regular strings, raw/multiline strings, and strings with escape sequences.

**Why this priority**: String handling is essential for any practical program. The lexer must correctly handle escapes and multiline syntax.

**Independent Test**: Can be fully tested by providing source code with various string formats and verifying correct token values.

**Acceptance Scenarios**:

1. **Given** source code `"hello"`, **When** the lexer processes it, **Then** it produces a string literal token with value "hello".
2. **Given** source code `"hello\nworld"`, **When** the lexer processes it, **Then** it produces a string literal token with the newline escape interpreted.
3. **Given** source code `"""multiline\nstring"""`, **When** the lexer processes it, **Then** it produces a raw string literal token preserving the content.

---

### User Story 4 - String Interpolation Tokenization (Priority: P2)

A compiler developer needs to tokenize string interpolation expressions, splitting interpolated strings into appropriate token sequences for the parser.

**Why this priority**: String interpolation is a core language feature but builds on basic string parsing. It requires careful token design for parser integration.

**Independent Test**: Can be fully tested by providing interpolated strings and verifying the correct token sequence is produced.

**Acceptance Scenarios**:

1. **Given** source code `"Hello, $name!"`, **When** the lexer processes it, **Then** it produces a token sequence representing string parts and the interpolated identifier.
2. **Given** source code `"Result: ${a + b}"`, **When** the lexer processes it, **Then** it produces a token sequence representing string parts and the interpolated expression.
3. **Given** source code `"Nested: ${items[$i]}"`, **When** the lexer processes it, **Then** it correctly handles nested brackets within the interpolation.

---

### User Story 5 - Comment Handling (Priority: P2)

A compiler developer needs the lexer to recognize and handle comments, preserving them as trivia for tooling support while not treating them as program tokens.

**Why this priority**: Comments are important for code documentation and tooling. Supporting nested block comments is a Silk-specific requirement.

**Independent Test**: Can be fully tested by providing source code with comments and verifying they are captured as trivia.

**Acceptance Scenarios**:

1. **Given** source code `// line comment\ncode`, **When** the lexer processes it, **Then** the line comment is captured as leading trivia on the `code` token.
2. **Given** source code `/* block comment */`, **When** the lexer processes it, **Then** the block comment is captured as trivia.
3. **Given** source code `/* outer /* nested */ outer */`, **When** the lexer processes it, **Then** the entire nested block comment is captured as a single trivia item.

---

### User Story 6 - Error Recovery and Diagnostics (Priority: P2)

A compiler developer needs the lexer to gracefully handle invalid input, producing meaningful error messages while continuing to tokenize the remaining source code.

**Why this priority**: Robust error handling enables better developer experience and tooling support. The lexer should not crash on invalid input.

**Independent Test**: Can be fully tested by providing invalid source code and verifying appropriate diagnostics are produced while tokenization continues.

**Acceptance Scenarios**:

1. **Given** source code containing an invalid character like `#invalid`, **When** the lexer processes it, **Then** it produces a diagnostic for the invalid character and continues tokenizing.
2. **Given** source code with an unterminated string `"hello`, **When** the lexer processes it, **Then** it produces a diagnostic and recovers appropriately.
3. **Given** source code with an unterminated block comment `/* comment`, **When** the lexer processes it, **Then** it produces a diagnostic for the unterminated comment.

---

### User Story 7 - Position Tracking (Priority: P2)

A compiler developer needs accurate line and column information for each token to support error reporting and IDE features like go-to-definition.

**Why this priority**: Accurate position tracking is essential for error messages and tooling integration. Without it, developers cannot locate issues in their code.

**Independent Test**: Can be fully tested by tokenizing source code and verifying each token's reported position matches its actual location.

**Acceptance Scenarios**:

1. **Given** source code spanning multiple lines, **When** the lexer processes it, **Then** each token reports correct line and column numbers.
2. **Given** source code with Unicode characters, **When** the lexer processes it, **Then** column positions are counted as UTF-16 code unit indices (matching .NET string indexing).
3. **Given** a token at line 5, column 10, **When** a diagnostic references it, **Then** the diagnostic message shows "line 5, column 10".

---

### Edge Cases

- **Numeric overflow**: When a number literal overflows all applicable types (int → long for integers, double for floats), emit an error token with diagnostic and continue lexing remaining source (C# Roslyn behavior).
- **Empty source files**: Emit only an EOF token at position (0,0) - standard compiler behavior.
- **Line endings**: Accept any format (CRLF, LF, CR) in input, normalize all to LF internally for consistent position tracking.
- **Unicode identifiers**: Follow Swift-style UAX #31 rules bounded by CLR/IL validity (e.g., `let café = 5` is valid).
- **`$` outside strings**: Emit error diagnostic - `$` has no standalone meaning and cannot start identifiers; only valid within string interpolation context.
- **Consecutive operators**: Lexer emits single-character operator/symbol tokens only; parser combines into compound operators as needed. This avoids the `>>` ambiguity with nested generic type arguments (e.g., `List<Map<K, V>>`).
- **Interpolation-only strings**: `"$x"` emits StringStart("") + InterpolatedIdentifier(x) + StringEnd("") for uniform token structure; optimization can replace with `x.ToString()` later.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST recognize all 53 hard keywords: `abstract`, `as`, `break`, `catch`, `class`, `const`, `continue`, `deinit`, `do`, `else`, `enum`, `false`, `final`, `finally`, `for`, `func`, `get`, `if`, `import`, `in`, `init`, `interface`, `internal`, `is`, `let`, `local`, `mutating`, `namespace`, `null`, `object`, `open`, `operator`, `out`, `override`, `private`, `protected`, `public`, `ref`, `return`, `sealed`, `self`, `set`, `stackalloc`, `struct`, `subscript`, `super`, `throw`, `true`, `try`, `var`, `when`, `where`, `while`
- **FR-002**: System MUST recognize all 6 soft keywords: `by`, `extension`, `field`, `infix`, `it`, `vararg`
- **FR-003**: System MUST recognize single-character operator tokens: `+`, `-`, `*`, `/`, `%`, `=`, `<`, `>`, `&`, `|`, `!`, `?`, `.`, `\`, `~`, `^`. Multi-character operators (e.g., `==`, `!=`, `&&`, `->`, `...`) are formed by the parser from single-character tokens to avoid generic closing `>>` ambiguity.
- **FR-004**: System MUST recognize all punctuation: `(`, `)`, `{`, `}`, `[`, `]`, `,`, `.`, `:`, `;`, `@` (note: `$` is only valid within string interpolation, not as standalone punctuation)
- **FR-005**: System MUST parse integer literals in decimal, hexadecimal (`0x`/`0X`), and binary (`0b`/`0B`) formats
- **FR-006**: System MUST parse long literals with `L` suffix (case-insensitive)
- **FR-007**: System MUST parse floating-point literals with optional `f`/`F` suffix and scientific notation (`e`/`E`)
- **FR-008**: System MUST parse regular string literals with escape sequences: `\\` (backslash), `\"` (double quote), `\'` (single quote), `\n` (newline), `\r` (carriage return), `\t` (tab), `\0` (null), `\b` (backspace), `\f` (form feed)
- **FR-009**: System MUST parse raw/multiline string literals delimited by `"""`
- **FR-010**: System MUST tokenize string interpolation with `$identifier` and `${expression}` syntax
- **FR-011**: System MUST handle line comments starting with `//`
- **FR-012**: System MUST handle block comments delimited by `/*` and `*/` with nesting support
- **FR-013**: System MUST preserve whitespace and comments as trivia attached to tokens
- **FR-014**: System MUST track source positions (line, column, offset) for every token
- **FR-015**: System MUST support Unicode characters in identifiers following Swift-style rules (UAX #31) bounded by CLR/IL validity requirements
- **FR-016**: System MUST produce diagnostics for invalid characters without crashing
- **FR-017**: System MUST produce diagnostics for unterminated strings and comments
- **FR-018**: System MUST continue tokenization after encountering errors (error recovery)
- **FR-019**: System MUST distinguish between soft keywords (contextual) and hard keywords

### Key Entities

- **SourceText**: Represents the immutable source code being tokenized, with line/column mapping and substring extraction capabilities
- **TextSpan**: Represents a range in the source text with start position and length
- **Token**: Represents a lexical unit with kind, text span, optional value (for literals), and attached trivia
- **TokenKind**: Enumeration of all possible token types (keywords, operators, literals, etc.)
- **SyntaxTrivia**: Represents whitespace, comments, or other non-semantic content attached to tokens
- **Diagnostic**: Represents an error, warning, or informational message with severity, location, and message
- **DiagnosticBag**: Collection for accumulating diagnostics during lexing

### Out-of-Scope

- **OOS-001**: Semantic analysis (name binding, scope resolution)
- **OOS-002**: Type checking and type inference
- **OOS-003**: Symbol table construction and management
- **OOS-004**: Code generation or IL emission
- **OOS-005**: Parse tree or AST construction (parser responsibility)

### Technical Constraints

- **TC-001**: Implementation language is C# targeting .NET runtime
- **TC-002**: Silk is a .NET language requiring deep runtime integration from the start
- **TC-003**: Leverage existing .NET IL emission libraries (System.Reflection.Emit or Mono.Cecil)
- **TC-004**: Follow Roslyn patterns where applicable for consistency with .NET compiler ecosystem

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: All 51 hard keywords are correctly identified with 100% accuracy
- **SC-002**: All 16 single-character operator tokens are correctly recognized; parser combines into multi-character operators as needed
- **SC-003**: All number literal formats (decimal, hex, binary, float, double, scientific) parse correctly with accurate values
- **SC-004**: String literals with all escape sequences produce correct string values
- **SC-005**: String interpolation tokenization produces correct token sequences for parser consumption
- **SC-006**: Nested block comments are handled correctly to arbitrary nesting depth
- **SC-007**: Position tracking is accurate to the character for every token
- **SC-008**: Invalid input produces helpful diagnostics without causing lexer crashes
- **SC-009**: Test coverage on lexer module exceeds 95%
- **SC-010**: Lexer processes source files with less than 200 bytes overhead per token on average (allocation-efficient design)
