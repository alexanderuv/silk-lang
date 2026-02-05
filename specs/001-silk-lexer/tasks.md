# Tasks: Silk Lexer

**Input**: Design documents from `/specs/001-silk-lexer/`
**Prerequisites**: plan.md, spec.md, research.md

**Tests**: REQUIRED - Constitution mandates skeleton-first TDD: skeleton → failing tests → implementation. SC-009 requires >95% test coverage.

**Organization**: Tasks are grouped by user story to enable independent implementation and testing of each story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Project initialization and .NET solution structure

- [X] T001 Create solution file at repository root: `Silk.sln`
- [X] T002 Create compiler library project: `src/Silk.Compiler/Silk.Compiler.csproj` targeting .NET 8.0
- [X] T003 [P] Create test project: `tests/Silk.Compiler.Tests/Silk.Compiler.Tests.csproj` with xUnit
- [X] T004 [P] Create directory structure: `src/Silk.Compiler/Text/`, `src/Silk.Compiler/Lexer/`, `src/Silk.Compiler/Diagnostics/`
- [X] T005 [P] Create test directory structure: `tests/Silk.Compiler.Tests/Text/`, `tests/Silk.Compiler.Tests/Lexer/`, `tests/Silk.Compiler.Tests/Diagnostics/`
- [X] T006 [P] Create samples directory with empty placeholder files: `samples/hello.silk`, `samples/keywords.silk`, `samples/literals.silk`, `samples/strings.silk`, `samples/interpolation.silk`, `samples/comments.silk`

---

## Phase 2: Foundational (Blocking Prerequisites - Skeleton)

**Purpose**: Complete skeleton with all interfaces and `NotImplementedException` stubs per TDD constitution requirement

**CRITICAL**: No implementation code - only type signatures and `NotImplementedException` stubs

### Core Types Skeleton

- [X] T007 [P] Create `TextSpan` readonly struct skeleton in `src/Silk.Compiler/Text/TextSpan.cs` with Start, Length, End properties
- [X] T008 [P] Create `SourceText` class skeleton in `src/Silk.Compiler/Text/SourceText.cs` with From(string), indexer, GetLineAndColumn, Length properties
- [X] T009 [P] Create `DiagnosticSeverity` enum in `src/Silk.Compiler/Diagnostics/DiagnosticSeverity.cs` (Error, Warning, Info)
- [X] T010 [P] Create `DiagnosticDescriptor` record skeleton in `src/Silk.Compiler/Diagnostics/DiagnosticDescriptor.cs` with Id, Title, MessageFormat, Severity
- [X] T011 [P] Create `Diagnostic` record skeleton in `src/Silk.Compiler/Diagnostics/Diagnostic.cs` with Descriptor, Span, Message properties
- [X] T012 [P] Create `DiagnosticBag` class skeleton in `src/Silk.Compiler/Diagnostics/DiagnosticBag.cs` with Report, GetDiagnostics methods
- [X] T013 [P] Create `SyntaxTriviaKind` enum in `src/Silk.Compiler/Lexer/SyntaxTriviaKind.cs` (Whitespace, EndOfLine, SingleLineComment, MultiLineComment)
- [X] T014 [P] Create `SyntaxTrivia` readonly struct skeleton in `src/Silk.Compiler/Lexer/SyntaxTrivia.cs` with Kind, Span properties
- [X] T015 Create `TokenKind` enum in `src/Silk.Compiler/Lexer/TokenKind.cs` with all token types: Invalid, EndOfFile, Identifier, literals (Integer, Long, Float, Double, Char, String, RawString), string interpolation tokens (StringStart, StringContent, StringEnd, InterpolatedIdentifier, InterpolationStart, InterpolationEnd), all 53 hard keywords, all 6 soft keywords, all single-character operators, all punctuation
- [X] T016 Create `Token` readonly struct skeleton in `src/Silk.Compiler/Lexer/Token.cs` with Kind, Span, Value, LeadingTrivia, TrailingTrivia, Text properties (depends on T015)
- [X] T017 Create `Lexer` class skeleton in `src/Silk.Compiler/Lexer/Lexer.cs` with constructor(SourceText), Lex() returning IEnumerable<Token>, Diagnostics property (depends on T016)

**Checkpoint**: All types defined with `NotImplementedException` stubs - ready for tests

---

## Phase 3: User Story 1 - Basic Token Recognition (Priority: P1) - MVP

**Goal**: Tokenize Silk source code producing correct tokens for keywords, identifiers, operators, and punctuation

**Independent Test**: Provide Silk source file, verify lexer produces correct token sequence with accurate positions

### Tests for User Story 1

> **NOTE: Write these tests FIRST, ensure they FAIL before implementation**

- [X] T018 [P] [US1] Create keyword tests in `tests/Silk.Compiler.Tests/Lexer/LexerKeywordTests.cs` testing all 53 hard keywords are recognized correctly (see FR-001 for complete list)
- [X] T019 [P] [US1] Create soft keyword tests in `tests/Silk.Compiler.Tests/Lexer/LexerKeywordTests.cs` testing all 6 soft keywords
- [X] T020 [P] [US1] Create identifier tests in `tests/Silk.Compiler.Tests/Lexer/LexerKeywordTests.cs` testing identifiers starting with keyword prefixes (e.g., `functionName` is identifier, not keyword)
- [X] T021 [P] [US1] Create operator tests in `tests/Silk.Compiler.Tests/Lexer/LexerOperatorTests.cs` testing all 16 single-character operators: `+`, `-`, `*`, `/`, `%`, `=`, `<`, `>`, `&`, `|`, `!`, `?`, `.`, `\`, `~`, `^`
- [X] T022 [P] [US1] Create punctuation tests in `tests/Silk.Compiler.Tests/Lexer/LexerOperatorTests.cs` testing: `(`, `)`, `{`, `}`, `[`, `]`, `,`, `:`, `;`, `@`
- [X] T023 [P] [US1] Create TextSpan tests in `tests/Silk.Compiler.Tests/Text/TextSpanTests.cs` testing Start, Length, End, equality
- [X] T024 [P] [US1] Create SourceText tests in `tests/Silk.Compiler.Tests/Text/SourceTextTests.cs` testing From, indexer, Length, substring extraction, line ending normalization (CRLF, LF, CR all normalized to LF)

### Implementation for User Story 1

- [X] T025 [P] [US1] Implement `TextSpan` in `src/Silk.Compiler/Text/TextSpan.cs` with Start, Length, End, equality, ToString
- [X] T026 [US1] Implement `SourceText` in `src/Silk.Compiler/Text/SourceText.cs` with From, indexer, Length, line tracking array (depends on T025)
- [X] T027 [US1] Implement keyword lookup tables (hard and soft keywords) as static dictionaries in `src/Silk.Compiler/Lexer/Lexer.cs` (depends on T015)
- [X] T028 [US1] Implement basic `Lexer` scanning loop in `src/Silk.Compiler/Lexer/Lexer.cs`: character iteration, position tracking, EOF handling (depends on T026)
- [X] T029 [US1] Implement identifier/keyword scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: scan identifier, check keyword table, return appropriate TokenKind (depends on T027, T028)
- [X] T030 [US1] Implement single-character operator and punctuation scanning in `src/Silk.Compiler/Lexer/Lexer.cs` (depends on T028)
- [X] T031 [US1] Run all US1 tests to verify implementation in `tests/Silk.Compiler.Tests/`

**Checkpoint**: Basic tokenization works - keywords, identifiers, operators, punctuation all recognized correctly

---

## Phase 4: User Story 2 - Number Literal Parsing (Priority: P1)

**Goal**: Tokenize numeric literals in decimal, hex, binary, with long/float suffixes and scientific notation

**Independent Test**: Provide source with various numeric formats, verify correct token types and values

### Tests for User Story 2

- [X] T032 [P] [US2] Create decimal integer tests in `tests/Silk.Compiler.Tests/Lexer/LexerLiteralTests.cs` testing `123`, `0`, `999999`
- [X] T033 [P] [US2] Create long literal tests in `tests/Silk.Compiler.Tests/Lexer/LexerLiteralTests.cs` testing `123L`, `123l` suffix
- [X] T034 [P] [US2] Create hex literal tests in `tests/Silk.Compiler.Tests/Lexer/LexerLiteralTests.cs` testing `0xFF`, `0X1A2B`
- [X] T035 [P] [US2] Create binary literal tests in `tests/Silk.Compiler.Tests/Lexer/LexerLiteralTests.cs` testing `0b1010`, `0B1111`
- [X] T036 [P] [US2] Create double literal tests in `tests/Silk.Compiler.Tests/Lexer/LexerLiteralTests.cs` testing `3.14`, `0.5`, `.5`
- [X] T037 [P] [US2] Create float literal tests in `tests/Silk.Compiler.Tests/Lexer/LexerLiteralTests.cs` testing `3.14f`, `3.14F`
- [X] T038 [P] [US2] Create scientific notation tests in `tests/Silk.Compiler.Tests/Lexer/LexerLiteralTests.cs` testing `1e10`, `1E-5`, `3.14e2`

### Implementation for User Story 2

- [X] T039 [US2] Implement decimal integer scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: digit sequence, long suffix detection
- [X] T040 [US2] Implement hex literal scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: `0x`/`0X` prefix, hex digits
- [X] T041 [US2] Implement binary literal scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: `0b`/`0B` prefix, binary digits
- [X] T042 [US2] Implement floating-point scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: decimal point, float suffix, scientific notation
- [X] T043 [US2] Implement numeric value parsing in `src/Silk.Compiler/Lexer/Lexer.cs`: convert text to appropriate numeric type for Token.Value
- [X] T044 [US2] Run all US2 tests to verify implementation in `tests/Silk.Compiler.Tests/`

**Checkpoint**: All numeric literal formats tokenize correctly with accurate values

---

## Phase 5: User Story 3 - String Literal Parsing (Priority: P1)

**Goal**: Tokenize regular strings with escape sequences and raw/multiline strings

**Independent Test**: Provide source with various string formats, verify correct token values

### Tests for User Story 3

- [X] T045 [P] [US3] Create basic string tests in `tests/Silk.Compiler.Tests/Lexer/LexerStringTests.cs` testing `"hello"`, `""`, `"a"`
- [X] T046 [P] [US3] Create escape sequence tests in `tests/Silk.Compiler.Tests/Lexer/LexerStringTests.cs` testing all 9 escapes: `\\`, `\"`, `\'`, `\n`, `\r`, `\t`, `\0`, `\b`, `\f`
- [X] T047 [P] [US3] Create raw string tests in `tests/Silk.Compiler.Tests/Lexer/LexerStringTests.cs` testing `"""multiline"""`, `"""with\nnewlines"""`
- [X] T048 [P] [US3] Create character literal tests in `tests/Silk.Compiler.Tests/Lexer/LexerStringTests.cs` testing `'a'`, `'\n'`, `'\''`

### Implementation for User Story 3

- [X] T049 [US3] Implement basic string scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: opening quote, content, closing quote
- [X] T050 [US3] Implement escape sequence processing in `src/Silk.Compiler/Lexer/Lexer.cs`: all 9 escapes (`\\`, `\"`, `\'`, `\n`, `\r`, `\t`, `\0`, `\b`, `\f`)
- [X] T051 [US3] Implement raw string scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: triple-quote detection, content preservation
- [X] T052 [US3] Implement character literal scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: single quotes, escape handling
- [X] T053 [US3] Run all US3 tests to verify implementation in `tests/Silk.Compiler.Tests/`

**Checkpoint**: All string formats parse correctly with escape sequences interpreted

---

## Phase 6: User Story 4 - String Interpolation Tokenization (Priority: P2)

**Goal**: Tokenize interpolated strings as multi-token sequences for parser consumption

**Independent Test**: Provide interpolated strings, verify correct token sequence structure

### Tests for User Story 4

- [X] T054 [P] [US4] Create simple interpolation tests in `tests/Silk.Compiler.Tests/Lexer/LexerInterpolationTests.cs` testing `"Hello, $name!"` produces StringStart, StringContent, InterpolatedIdentifier, StringContent, StringEnd
- [X] T055 [P] [US4] Create expression interpolation tests in `tests/Silk.Compiler.Tests/Lexer/LexerInterpolationTests.cs` testing `"${a + b}"` produces correct token sequence with InterpolationStart/End
- [X] T056 [P] [US4] Create nested bracket tests in `tests/Silk.Compiler.Tests/Lexer/LexerInterpolationTests.cs` testing `"${items[$i]}"` handles nested brackets correctly
- [X] T057 [P] [US4] Create interpolation-only tests in `tests/Silk.Compiler.Tests/Lexer/LexerInterpolationTests.cs` testing `"$x"` produces StringStart + InterpolatedIdentifier + StringEnd

### Implementation for User Story 4

- [X] T058 [US4] Implement interpolation state machine in `src/Silk.Compiler/Lexer/Lexer.cs`: track Normal, InString, InExpression states with brace depth
- [X] T059 [US4] Implement simple identifier interpolation in `src/Silk.Compiler/Lexer/Lexer.cs`: `$identifier` detection and token emission
- [X] T060 [US4] Implement expression interpolation in `src/Silk.Compiler/Lexer/Lexer.cs`: `${...}` with nested brace tracking
- [X] T061 [US4] Implement string segment emission in `src/Silk.Compiler/Lexer/Lexer.cs`: StringStart, StringContent, StringEnd tokens with correct values
- [X] T062 [US4] Run all US4 tests to verify implementation in `tests/Silk.Compiler.Tests/`

**Checkpoint**: String interpolation tokenizes into correct multi-token sequences

---

## Phase 7: User Story 5 - Comment Handling (Priority: P2)

**Goal**: Recognize comments as trivia attached to tokens, supporting nested block comments

**Independent Test**: Provide source with comments, verify captured as trivia with correct text

### Tests for User Story 5

- [X] T063 [P] [US5] Create line comment tests in `tests/Silk.Compiler.Tests/Lexer/LexerCommentTests.cs` testing `// comment\ncode` attaches comment as leading trivia
- [X] T064 [P] [US5] Create block comment tests in `tests/Silk.Compiler.Tests/Lexer/LexerCommentTests.cs` testing `/* comment */` as trivia
- [X] T065 [P] [US5] Create nested comment tests in `tests/Silk.Compiler.Tests/Lexer/LexerCommentTests.cs` testing `/* outer /* nested */ outer */` as single trivia
- [X] T066 [P] [US5] Create trivia tests in `tests/Silk.Compiler.Tests/Lexer/LexerTriviaTests.cs` testing whitespace attachment, leading vs trailing trivia rules

### Implementation for User Story 5

- [X] T067 [US5] Implement `SyntaxTrivia` struct in `src/Silk.Compiler/Lexer/SyntaxTrivia.cs` with Kind, Span
- [X] T068 [US5] Implement line comment scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: `//` to end of line
- [X] T069 [US5] Implement block comment scanning in `src/Silk.Compiler/Lexer/Lexer.cs`: depth-tracked nested `/* */`
- [X] T070 [US5] Implement trivia attachment in `src/Silk.Compiler/Lexer/Lexer.cs`: collect leading trivia before token, trailing trivia same-line after token
- [X] T071 [US5] Implement whitespace trivia in `src/Silk.Compiler/Lexer/Lexer.cs`: spaces, tabs, newlines as trivia
- [X] T072 [US5] Run all US5 tests to verify implementation in `tests/Silk.Compiler.Tests/`

**Checkpoint**: Comments and whitespace preserved as trivia with correct attachment

---

## Phase 8: User Story 6 - Error Recovery and Diagnostics (Priority: P2)

**Goal**: Handle invalid input gracefully with meaningful diagnostics while continuing tokenization

**Independent Test**: Provide invalid source, verify diagnostics produced and lexer continues

### Tests for User Story 6

- [X] T073 [P] [US6] Create invalid character tests in `tests/Silk.Compiler.Tests/Lexer/LexerErrorTests.cs` testing `#` produces diagnostic and tokenization continues
- [X] T074 [P] [US6] Create unterminated string tests in `tests/Silk.Compiler.Tests/Lexer/LexerErrorTests.cs` testing `"hello` produces diagnostic
- [X] T075 [P] [US6] Create unterminated comment tests in `tests/Silk.Compiler.Tests/Lexer/LexerErrorTests.cs` testing `/* comment` produces diagnostic
- [X] T076 [P] [US6] Create numeric overflow tests in `tests/Silk.Compiler.Tests/Lexer/LexerErrorTests.cs` testing overflow produces error token with diagnostic
- [X] T077 [P] [US6] Create diagnostic tests in `tests/Silk.Compiler.Tests/Diagnostics/DiagnosticTests.cs` testing DiagnosticBag, Diagnostic, DiagnosticDescriptor

### Implementation for User Story 6

- [X] T078 [P] [US6] Implement `DiagnosticDescriptor` record in `src/Silk.Compiler/Diagnostics/DiagnosticDescriptor.cs`
- [X] T079 [P] [US6] Implement `Diagnostic` record in `src/Silk.Compiler/Diagnostics/Diagnostic.cs`
- [X] T080 [US6] Implement `DiagnosticBag` class in `src/Silk.Compiler/Diagnostics/DiagnosticBag.cs`: Report methods, diagnostic collection
- [X] T081 [US6] Create standard `DiagnosticDescriptors` static class in `src/Silk.Compiler/Diagnostics/DiagnosticDescriptors.cs` with InvalidCharacter, UnterminatedString, UnterminatedComment, NumericOverflow
- [X] T082 [US6] Implement invalid character recovery in `src/Silk.Compiler/Lexer/Lexer.cs`: emit Invalid token, report diagnostic, continue
- [X] T083 [US6] Implement unterminated string recovery in `src/Silk.Compiler/Lexer/Lexer.cs`: emit token at EOF/newline, report diagnostic
- [X] T084 [US6] Implement unterminated comment recovery in `src/Silk.Compiler/Lexer/Lexer.cs`: emit trivia at EOF, report diagnostic
- [X] T085 [US6] Implement numeric overflow handling in `src/Silk.Compiler/Lexer/Lexer.cs`: emit Invalid token with diagnostic
- [X] T086 [US6] Run all US6 tests to verify implementation in `tests/Silk.Compiler.Tests/`

**Checkpoint**: Lexer handles all error cases gracefully with helpful diagnostics

---

## Phase 9: User Story 7 - Position Tracking (Priority: P2)

**Goal**: Accurate line/column information for every token supporting error reporting and IDE features

**Independent Test**: Tokenize multi-line source, verify each token reports correct position

### Tests for User Story 7

- [X] T087 [P] [US7] Create multi-line position tests in `tests/Silk.Compiler.Tests/Lexer/LexerPositionTests.cs` testing tokens on lines 1, 2, 3 report correct line numbers
- [X] T088 [P] [US7] Create column position tests in `tests/Silk.Compiler.Tests/Lexer/LexerPositionTests.cs` testing column numbers within lines
- [X] T089 [P] [US7] Create Unicode position tests in `tests/Silk.Compiler.Tests/Lexer/LexerPositionTests.cs` testing position tracking with Unicode characters
- [X] T090 [P] [US7] Create diagnostic position tests in `tests/Silk.Compiler.Tests/Lexer/LexerPositionTests.cs` testing diagnostic messages show correct "line X, column Y"

### Implementation for User Story 7

- [X] T091 [US7] Implement line start tracking array in `src/Silk.Compiler/Text/SourceText.cs`: build array of line start offsets during construction
- [X] T092 [US7] Implement `GetLineAndColumn` in `src/Silk.Compiler/Text/SourceText.cs`: binary search line starts, compute column offset (1-based for display)
- [X] T093 [US7] Implement Token.Line and Token.Column properties in `src/Silk.Compiler/Lexer/Token.cs`: compute from SourceText and Span
- [X] T094 [US7] Implement diagnostic message formatting with positions in `src/Silk.Compiler/Diagnostics/Diagnostic.cs`
- [X] T095 [US7] Run all US7 tests to verify implementation in `tests/Silk.Compiler.Tests/`

**Checkpoint**: All tokens and diagnostics report accurate line/column positions

---

## Phase 10: Polish & Cross-Cutting Concerns

**Purpose**: Final validation, edge cases, and sample files

- [X] T096 [P] Create sample file `samples/hello.silk` with basic `func Main() { }` example
- [X] T097 [P] Create sample file `samples/keywords.silk` demonstrating all 53 hard keywords and 6 soft keywords
- [X] T098 [P] Create sample file `samples/literals.silk` with all numeric literal formats
- [X] T099 [P] Create sample file `samples/strings.silk` with regular strings, escapes, raw strings
- [X] T100 [P] Create sample file `samples/interpolation.silk` with interpolation examples
- [X] T101 [P] Create sample file `samples/comments.silk` with line, block, and nested comments
- [X] T102 Add Unicode identifier support tests in `tests/Silk.Compiler.Tests/Lexer/LexerKeywordTests.cs` testing `let caf = 5`, emoji rejection
- [X] T103 Add empty source file test in `tests/Silk.Compiler.Tests/Lexer/LexerKeywordTests.cs` testing only EOF token at (0,0)
- [X] T104 Add `$` outside string test in `tests/Silk.Compiler.Tests/Lexer/LexerErrorTests.cs` testing error diagnostic
- [X] T105 Run full test suite and verify >95% coverage per SC-009
- [X] T106 Verify all success criteria from spec.md are met (SC-001 through SC-010)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Phase 1 (Setup)**: No dependencies - can start immediately
- **Phase 2 (Foundational/Skeleton)**: Depends on Setup - BLOCKS all user stories
- **User Stories (Phases 3-9)**: All depend on Phase 2 skeleton completion
  - US1 (P1): Basic Token Recognition - MVP, no story dependencies
  - US2 (P1): Number Literals - no story dependencies
  - US3 (P1): String Literals - no story dependencies
  - US4 (P2): String Interpolation - builds on US3 string infrastructure
  - US5 (P2): Comments - no story dependencies
  - US6 (P2): Error Recovery - integrates with all scanning code
  - US7 (P2): Position Tracking - integrates with SourceText
- **Phase 10 (Polish)**: Depends on all user stories complete

### User Story Dependencies

- **US1, US2, US3**: Can start in parallel after Phase 2 (independent scanning)
- **US4**: Depends on US3 (builds on string scanning infrastructure)
- **US5, US6, US7**: Can start in parallel after Phase 2 (independent concerns)
- **US6**: Should integrate after core scanning (US1-US5) to add error paths

### Within Each User Story (TDD Order)

1. **Tests FIRST**: Write all tests, verify they FAIL
2. **Implementation**: Make tests pass
3. **Verify**: Run tests to confirm

### Parallel Opportunities

**Phase 2 (Skeleton)**:
```
T007, T008, T009, T010, T011, T012, T013, T014 (all parallel - different files)
```

**User Story 1 Tests**:
```
T018, T019, T020, T021, T022, T023, T024 (all parallel - different test files)
```

**User Story 2-7 Tests**:
```
Each story's tests can run in parallel (different test files)
```

**Phase 10 Sample Files**:
```
T096, T097, T098, T099, T100, T101 (all parallel - different files)
```

---

## Parallel Example: Phase 2 Skeleton

```bash
# Launch all skeleton types in parallel:
Task: "Create TextSpan in src/Silk.Compiler/Text/TextSpan.cs"
Task: "Create SourceText in src/Silk.Compiler/Text/SourceText.cs"
Task: "Create DiagnosticSeverity in src/Silk.Compiler/Diagnostics/DiagnosticSeverity.cs"
Task: "Create DiagnosticDescriptor in src/Silk.Compiler/Diagnostics/DiagnosticDescriptor.cs"
Task: "Create Diagnostic in src/Silk.Compiler/Diagnostics/Diagnostic.cs"
Task: "Create DiagnosticBag in src/Silk.Compiler/Diagnostics/DiagnosticBag.cs"
Task: "Create SyntaxTriviaKind in src/Silk.Compiler/Lexer/SyntaxTriviaKind.cs"
Task: "Create SyntaxTrivia in src/Silk.Compiler/Lexer/SyntaxTrivia.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup (.NET solution)
2. Complete Phase 2: Skeleton (all types with stubs)
3. Complete Phase 3: User Story 1 (basic tokenization)
4. **STOP and VALIDATE**: Can tokenize keywords, identifiers, operators, punctuation
5. Can be used by parser for basic expression parsing

### Incremental Delivery (P1 Stories)

1. Setup + Skeleton → Types ready
2. US1: Basic Tokens → Can recognize structure
3. US2: Numbers → Can parse numeric expressions
4. US3: Strings → Can parse string literals
5. **MVP COMPLETE**: Core lexer functional for basic programs

### Full Feature (P2 Stories)

6. US4: Interpolation → Advanced string handling
7. US5: Comments → Trivia for tooling
8. US6: Errors → Robust error recovery
9. US7: Positions → IDE-quality diagnostics
10. Polish → Samples and validation

---

## Notes

- TDD is MANDATORY per constitution: write failing tests before implementation
- All tests should verify `NotImplementedException` from skeleton phase
- Commit after each task or logical group
- Stop at any checkpoint to validate independently
- Avoid: implementing without tests, skipping skeleton phase
