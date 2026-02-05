# Feature Specification: Silk Parser Foundation

**Feature Branch**: `002-silk-parser`
**Created**: 2026-02-05
**Status**: Draft
**Input**: Parser foundation for the Silk compiler - AST node hierarchy, recursive descent parser for declarations, Pratt parser for expressions, and AST pretty-printer

## Clarifications

### Session 2026-02-05

- Q: What error recovery strategy should the parser use? → A: Error node insertion (create placeholder AST nodes for malformed input, continue parsing)
- Q: How should trivia (whitespace/comments) be attached to tokens? → A: Leading trivia (attach to the token that follows them)

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Parse Simple Expressions (Priority: P1)

Compiler developers need to parse arithmetic and logical expressions to build the foundation for all expression handling in Silk.

**Why this priority**: Expressions are the fundamental building blocks of any language. Without expression parsing, no meaningful Silk code can be processed. This provides immediate value as standalone functionality.

**Independent Test**: Can be fully tested by parsing expression strings like `1 + 2 * 3` and verifying the resulting AST structure respects operator precedence.

**Acceptance Scenarios**:

1. **Given** an expression `1 + 2 * 3`, **When** parsed, **Then** the AST shows multiplication binds tighter than addition (structure: `Add(1, Mul(2, 3))`)
2. **Given** an expression with parentheses `(1 + 2) * 3`, **When** parsed, **Then** parentheses override default precedence (structure: `Mul(Add(1, 2), 3)`)
3. **Given** a unary expression `-x!!`, **When** parsed, **Then** postfix operators bind tighter than prefix (structure: `Neg(NotNull(x))`)
4. **Given** a safe navigation chain `a?.b?.c`, **When** parsed, **Then** the AST represents sequential safe member access

---

### User Story 2 - Parse Function Declarations (Priority: P2)

Compiler developers need to parse function declarations including parameter labels, default values, and function bodies to enable processing Silk function definitions.

**Why this priority**: Functions are the primary unit of behavior in Silk. After expressions, function parsing enables creating compilable code units.

**Independent Test**: Can be fully tested by parsing function declarations and verifying the resulting AST captures all components.

**Acceptance Scenarios**:

1. **Given** a function `func Greet(_ name: String): String = "Hello"`, **When** parsed, **Then** the AST contains the underscore label, parameter name, type, return type, and expression body
2. **Given** a function with labeled parameters `func Send(to recipient: String, message: String)`, **When** parsed, **Then** both external labels and internal names are captured
3. **Given** a function with default parameter `func Create(count: Int = 0)`, **When** parsed, **Then** the default expression is captured in the AST
4. **Given** a function with type parameters `func Map<T, R>(transform: (T) -> R)`, **When** parsed, **Then** type parameters and function type are correctly parsed

---

### User Story 3 - Parse Class and Struct Declarations (Priority: P3)

Compiler developers need to parse class and struct declarations including primary constructors, inheritance, and body members to enable type definitions in Silk.

**Why this priority**: Types are essential for Silk's object-oriented features. Once functions work, type containers complete the declarative structure.

**Independent Test**: Can be fully tested by parsing type declarations and verifying the AST captures primary constructors, inheritance, and members.

**Acceptance Scenarios**:

1. **Given** a struct `struct Point(let X: Int, let Y: Int)`, **When** parsed, **Then** the AST contains the primary constructor with both let-bound parameters
2. **Given** a class with inheritance `class Dog(name: String) : Animal(name)`, **When** parsed, **Then** the constructor invocation in the delegation specifier is captured
3. **Given** a class with interface implementation `class Circle : Drawable, Named`, **When** parsed, **Then** all implemented interfaces are listed in the AST
4. **Given** a local struct `local struct Slice<T>(ptr: Ptr<T>, len: Int)`, **When** parsed, **Then** the local modifier is captured and the generic parameter is parsed

---

### User Story 4 - Parse Control Flow Expressions (Priority: P3)

Compiler developers need to parse if expressions, when expressions, loops, and jump statements to enable control flow in Silk programs.

**Why this priority**: Control flow completes the expression system and enables meaningful program logic.

**Independent Test**: Can be fully tested by parsing control flow constructs and verifying the AST structure.

**Acceptance Scenarios**:

1. **Given** an if expression `if a > b { a } else { b }`, **When** parsed, **Then** the AST contains condition, then-branch, and else-branch as expressions
2. **Given** a when expression with multiple conditions `when x { 1 -> "one", 2, 3 -> "few", else -> "many" }`, **When** parsed, **Then** each entry with its conditions and body is captured
3. **Given** a for loop `for i in 1...10 { Print(i) }`, **When** parsed, **Then** the iterator variable, range expression, and body are captured
4. **Given** labeled control flow `outer@ for i in items { break@outer }`, **When** parsed, **Then** labels are captured on both the loop and the break statement

---

### User Story 5 - Visualize AST for Debugging (Priority: P4)

Compiler developers need to convert an AST back to Silk source code (pretty-print) to verify parsing correctness and debug the parser.

**Why this priority**: Developer tooling that validates the parser works correctly, but not required for basic parsing functionality.

**Independent Test**: Can be fully tested by round-tripping: parse source, pretty-print, parse again, and verify equivalent ASTs.

**Acceptance Scenarios**:

1. **Given** a parsed function declaration AST, **When** pretty-printed, **Then** the output is valid Silk syntax that can be re-parsed
2. **Given** a complex expression AST, **When** pretty-printed with minimal parentheses, **Then** precedence is preserved and the output matches expected formatting
3. **Given** an AST with nested class declarations, **When** pretty-printed, **Then** indentation reflects the nesting structure

---

### Edge Cases

- What happens when an unexpected token is encountered mid-expression?
  - Parser should report a meaningful error with location and recover to continue parsing
- How does the parser handle incomplete input (e.g., missing closing brace)?
  - Parser should report the missing token and its expected location
- What happens with deeply nested expressions (e.g., 1000 levels)?
  - Parser should handle reasonable nesting depths; implementation may set a configurable limit
- How does the parser distinguish `a < b` (comparison) from `a<T>` (generic)?
  - Context-sensitive lookahead determines whether `<` starts a type argument list
- What happens with ambiguous trailing lambda syntax?
  - `list.Map { x }` vs `list.Map({ x })` should produce equivalent ASTs

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Parser MUST produce a complete AST for any syntactically valid Silk source
- **FR-002**: Parser MUST respect the operator precedence table from the Silk language specification (15 levels, see grammar)
- **FR-003**: Parser MUST support all declaration types: class, struct, interface, object, extension, function, property, subscript, enum
- **FR-004**: Parser MUST handle all expression forms including literals, operators, member access, calls, lambdas, if/when/try expressions
- **FR-005**: Parser MUST preserve source location information (line, column) for all AST nodes
- **FR-006**: Parser MUST handle trailing lambda syntax where the final function argument can be placed outside parentheses
- **FR-007**: Parser MUST handle string interpolation by decomposing templates into literal and expression parts
- **FR-008**: Parser MUST report syntax errors with specific location and descriptive message
- **FR-009**: Parser MUST recover from errors by inserting error placeholder nodes in the AST and continuing to parse, enabling multiple errors to be reported in one pass
- **FR-010**: Pretty-printer MUST produce syntactically valid Silk source from any valid AST
- **FR-011**: Parser MUST correctly handle all parameter label forms: `name: Type`, `label name: Type`, and `_ name: Type`
- **FR-012**: Parser MUST support variance modifiers (`in`, `out`) on type parameters
- **FR-013**: Parser MUST support type constraints with the `where` clause

### Key Entities

- **SyntaxNode**: Base type for all nodes in the abstract syntax tree; contains source span information
- **SyntaxToken**: Represents a terminal from the lexer with leading trivia (whitespace/comments attach to the token that follows them)
- **Expression**: Category of nodes that produce values (literals, operators, calls, lambdas, etc.)
- **Statement**: Category of nodes that perform actions (assignments, loops, declarations in local scope)
- **Declaration**: Category of nodes that define named entities (classes, functions, properties, etc.)
- **Type**: Category of nodes representing type syntax (named types, nullable types, function types)
- **CompilationUnit**: Root node representing an entire source file with namespace, imports, and declarations
- **ErrorNode**: Placeholder node inserted when parsing fails; preserves surrounding valid structure and enables continued parsing

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Parser successfully processes 100% of valid Silk sample files without errors
- **SC-002**: All 15 operator precedence levels are correctly implemented and verified by unit tests
- **SC-003**: Round-trip test (parse -> pretty-print -> parse) produces equivalent ASTs for all test cases
- **SC-004**: Parser reports at least 3 meaningful errors when given a file with 5+ syntax errors (error recovery)
- **SC-005**: Error messages include file location (line:column) in 100% of syntax error reports
- **SC-006**: Parser test coverage exceeds 90% of AST node types and parsing paths

## Assumptions

- The lexer (M1) provides a complete token stream including trivia (whitespace, comments)
- The lexer handles string interpolation by producing appropriate tokens for template parts
- Token types from the lexer match expectations for all Silk keywords and operators
- Input files are UTF-8 encoded and newlines are normalized
- Maximum expression nesting depth of 200 levels is sufficient for practical Silk code
