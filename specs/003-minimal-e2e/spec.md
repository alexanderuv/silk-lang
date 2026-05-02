# Feature Specification: Minimal End-to-End Compiler

**Feature Branch**: `003-minimal-e2e`
**Created**: 2026-02-07
**Status**: Draft
**Input**: User description: "Minimal End-to-End Compiler - implement basic symbol table, name resolution, IL emitter, and CLI tool to compile and run Hello World"

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Compile and Run Hello World (Priority: P1)

A developer writes a simple Silk program that prints "Hello, World!" and uses the compiler to produce a runnable .NET assembly.

**Why this priority**: This is the fundamental proof that the entire compilation pipeline works end-to-end. It validates lexing, parsing, semantic analysis, and code generation in one cohesive flow.

**Independent Test**: Can be fully tested by compiling a single-line `Print("Hello, World!")` program and executing the output assembly to verify the expected console output.

**Acceptance Scenarios**:

1. **Given** a file `hello.silk` containing `func Main() { Print("Hello, World!") }`, **When** the developer runs `silkc hello.silk`, **Then** a `hello.dll` assembly is produced in the same directory
2. **Given** a successfully compiled `hello.dll`, **When** the developer runs `dotnet hello.dll`, **Then** "Hello, World!" is printed to the console
3. **Given** a source file, **When** compilation succeeds, **Then** the compiler exits with code 0

---

### User Story 2 - Use Local Variables (Priority: P2)

A developer declares and uses local variables within a function, with the compiler correctly tracking variable scope and generating appropriate IL.

**Why this priority**: Variables are essential for any non-trivial program. This validates the symbol table and variable binding infrastructure.

**Independent Test**: Can be tested by compiling a program with `let` declarations and verifying the output uses the stored values correctly.

**Acceptance Scenarios**:

1. **Given** a program `func Main() { let msg = "Silk" Print(msg) }`, **When** compiled and run, **Then** "Silk" is printed to the console
2. **Given** a program `func Main() { let count = 42 Print(count) }`, **When** compiled and run, **Then** "42" is printed to the console
3. **Given** a variable declared with `let`, **When** referenced later in the same scope, **Then** the stored value is retrieved correctly

---

### User Story 3 - Define and Call Functions (Priority: P2)

A developer defines multiple functions and calls them from the Main function, with the compiler resolving function references correctly.

**Why this priority**: Function calls enable modular code organization. This validates function symbol resolution and call IL generation.

**Independent Test**: Can be tested by defining a helper function that prints a message, calling it from Main, and verifying the output.

**Acceptance Scenarios**:

1. **Given** a program with `func Greet() { Print("Hi") }` and `func Main() { Greet() }`, **When** compiled and run, **Then** "Hi" is printed
2. **Given** a function with a parameter `func Greet(name: String)`, **When** called with an argument, **Then** the parameter value is accessible within the function
3. **Given** multiple function definitions, **When** they call each other, **Then** all calls resolve correctly

---

### User Story 4 - Receive Clear Error Messages (Priority: P3)

When a developer makes an error (undefined variable or function), the compiler reports a clear error message with the source location.

**Why this priority**: Good error messages are essential for developer productivity. This validates the diagnostic infrastructure.

**Independent Test**: Can be tested by compiling programs with intentional errors and verifying error output format.

**Acceptance Scenarios**:

1. **Given** a program using undefined variable `x`, **When** compiled, **Then** an error is reported mentioning "undefined" and "x" with file location
2. **Given** a program calling undefined function `Foo()`, **When** compiled, **Then** an error is reported mentioning "undefined" and "Foo" with file location
3. **Given** any compilation error, **When** the compiler fails, **Then** it exits with code 1

---

### User Story 5 - Specify Output Path (Priority: P3)

A developer uses the `-o` flag to specify a custom output path for the compiled assembly.

**Why this priority**: Output path control is standard CLI functionality, but not essential for initial use.

**Independent Test**: Can be tested by compiling with `-o custom.dll` and verifying the file is created at the specified path.

**Acceptance Scenarios**:

1. **Given** the command `silkc hello.silk -o greeting.dll`, **When** compilation succeeds, **Then** `greeting.dll` is created (not `hello.dll`)
2. **Given** a relative output path, **When** used with `-o`, **Then** the assembly is placed at the specified relative location
3. **Given** an absolute output path, **When** used with `-o`, **Then** the assembly is placed at the specified absolute location

---

### Edge Cases

- What happens when the source file doesn't exist? Error message with file not found
- What happens when Main function is missing? Error message indicating entry point not found
- What happens when a variable is used before declaration? Error message with location
- What happens when output directory doesn't exist? Create parent directories automatically
- What happens with empty source files? Error indicating no Main function found

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST parse and analyze Silk source files using the existing lexer and parser
- **FR-002**: System MUST maintain a symbol table tracking function, variable, and parameter symbols
- **FR-003**: System MUST resolve identifier references to their declarations via scope chain lookup
- **FR-004**: System MUST report undefined identifier errors with source file location (line, column)
- **FR-005**: System MUST report undefined function errors with source file location
- **FR-006**: System MUST produce valid .NET assemblies that can be executed with `dotnet`
- **FR-007**: System MUST emit correct IL for integer literals (load constant)
- **FR-008**: System MUST emit correct IL for string literals (load string)
- **FR-009**: System MUST emit correct IL for local variable storage and retrieval
- **FR-010**: System MUST emit correct IL for function calls
- **FR-011**: System MUST map `Print(x)` calls to `System.Console.WriteLine`
- **FR-012**: System MUST mark the `Main` function as the assembly entry point
- **FR-013**: CLI MUST accept source file path as positional argument
- **FR-014**: CLI MUST support `-o` flag for custom output path
- **FR-015**: CLI MUST exit with code 0 on success, 1 on compilation errors
- **FR-016**: CLI MUST output errors to stderr with source locations

### Key Entities

- **Symbol**: Represents a named entity (function, variable, parameter) with its type and scope
- **Scope**: Represents a lexical scope containing symbols, with parent chain for nested lookups
- **BoundTree**: Represents the semantically analyzed AST with resolved types and symbols
- **Assembly**: The output .NET assembly containing compiled IL code

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Hello World program compiles and runs correctly, printing expected output
- **SC-002**: Programs with local variables compile and run, producing correct output
- **SC-003**: Programs with multiple functions compile and run, with calls executing correctly
- **SC-004**: Undefined identifier errors include the identifier name and source location
- **SC-005**: Compilation errors result in exit code 1 with no output assembly
- **SC-006**: Successful compilation results in exit code 0 with valid assembly
- **SC-007**: Output assemblies execute correctly under `dotnet` runtime

## Assumptions

- The lexer and parser from previous milestones (M1 and M2) are complete and functional
- Only four built-in types are supported: Int (32-bit integer), String, Bool (boolean), and Unit (void)
- `Print` is a compiler built-in, not part of a standard library
- All functions are top-level (no nested functions or methods)
- No type inference is required; types are explicit in parameters
- Assembly name defaults to source filename without extension when `-o` is not specified
