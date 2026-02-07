# Tasks: Minimal End-to-End Compiler

**Input**: Design documents from `/specs/003-minimal-e2e/`
**Prerequisites**: plan.md (required), spec.md (required), research.md, il-mapping.md

**Tests**: Included per TDD requirement from plan.md (V. TDD Skeleton-First principle)

**Organization**: Tasks are grouped by user story to enable independent implementation and testing of each story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

## Path Conventions

- **Source**: `src/Silk.Compiler/` (extending existing project)
- **CLI**: `src/Silk.Cli/` (new console application)
- **Unit Tests**: `tests/Silk.Compiler.Tests/`
- **Integration Tests**: `tests/Silk.Integration.Tests/`

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Project initialization and directory structure for new compiler components

- [ ] T001 Create Symbols directory at src/Silk.Compiler/Symbols/
- [ ] T002 Create Binding directory at src/Silk.Compiler/Binding/
- [ ] T003 Create Emit directory at src/Silk.Compiler/Emit/
- [ ] T004 Create Silk.Cli console project at src/Silk.Cli/Silk.Cli.csproj with reference to Silk.Compiler
- [ ] T005 [P] Create test directories tests/Silk.Compiler.Tests/Symbols/ and tests/Silk.Compiler.Tests/Binding/ and tests/Silk.Compiler.Tests/Emit/
- [ ] T006 [P] Create E2E fixture directory tests/Silk.Integration.Tests/fixtures/e2e/

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Core symbol and type infrastructure that MUST be complete before ANY user story can be implemented

**CRITICAL**: No user story work can begin until this phase is complete

### Skeleton Classes (TDD Phase 1)

- [ ] T007 [P] Create abstract Symbol base class in src/Silk.Compiler/Symbols/Symbol.cs with Name property
- [ ] T008 [P] Create TypeSymbol class in src/Silk.Compiler/Symbols/TypeSymbol.cs with static Int, String, Bool, Unit, Error instances
- [ ] T009 [P] Create FunctionSymbol class in src/Silk.Compiler/Symbols/FunctionSymbol.cs with Name, Parameters, ReturnType, IsBuiltIn
- [ ] T010 [P] Create VariableSymbol class in src/Silk.Compiler/Symbols/VariableSymbol.cs with Name, Type, IsMutable, LocalIndex
- [ ] T011 [P] Create ParameterSymbol class in src/Silk.Compiler/Symbols/ParameterSymbol.cs with Name, Type, Ordinal
- [ ] T012 [P] Create Scope base class in src/Silk.Compiler/Symbols/Scope.cs with TryLookup, TryDeclare, Parent
- [ ] T013 Create GlobalScope class in src/Silk.Compiler/Symbols/GlobalScope.cs extending Scope with built-in registration
- [ ] T014 Create BuiltInFunctions static class in src/Silk.Compiler/Symbols/BuiltInFunctions.cs with Print function symbol

### Bound Tree Skeleton Classes

- [ ] T015 [P] Create abstract BoundNode base class in src/Silk.Compiler/Binding/BoundNode.cs with Syntax property
- [ ] T016 [P] Create abstract BoundExpression base class in src/Silk.Compiler/Binding/BoundExpression.cs with Type property
- [ ] T017 [P] Create abstract BoundStatement base class in src/Silk.Compiler/Binding/BoundStatement.cs
- [ ] T018 [P] Create BoundLiteralExpression in src/Silk.Compiler/Binding/BoundLiteralExpression.cs
- [ ] T019 [P] Create BoundVariableExpression in src/Silk.Compiler/Binding/BoundVariableExpression.cs
- [ ] T020 [P] Create BoundCallExpression in src/Silk.Compiler/Binding/BoundCallExpression.cs
- [ ] T021 [P] Create BoundAssignmentExpression in src/Silk.Compiler/Binding/BoundAssignmentExpression.cs
- [ ] T022 [P] Create BoundErrorExpression in src/Silk.Compiler/Binding/BoundErrorExpression.cs
- [ ] T023 [P] Create BoundExpressionStatement in src/Silk.Compiler/Binding/BoundExpressionStatement.cs
- [ ] T024 [P] Create BoundVariableDeclaration in src/Silk.Compiler/Binding/BoundVariableDeclaration.cs
- [ ] T025 [P] Create BoundBlockStatement in src/Silk.Compiler/Binding/BoundBlockStatement.cs
- [ ] T026 [P] Create BoundReturnStatement in src/Silk.Compiler/Binding/BoundReturnStatement.cs
- [ ] T027 [P] Create BoundFunction class in src/Silk.Compiler/Binding/BoundFunction.cs with Symbol, Parameters, Body
- [ ] T028 [P] Create BoundProgram class in src/Silk.Compiler/Binding/BoundProgram.cs with Functions, MainFunction, Diagnostics
- [ ] T029 [P] Create BoundNodeVisitor abstract class in src/Silk.Compiler/Binding/BoundNodeVisitor.cs

### Binder and Emitter Skeletons

- [ ] T030 Create Binder class skeleton in src/Silk.Compiler/Binding/Binder.cs with stub Bind method
- [ ] T031 Create TypeMapper class in src/Silk.Compiler/Emit/TypeMapper.cs mapping TypeSymbol to .NET Type
- [ ] T032 Create Emitter class skeleton in src/Silk.Compiler/Emit/Emitter.cs with stub Emit method
- [ ] T033 Create Compilation class in src/Silk.Compiler/Compilation.cs orchestrating lexer, parser, binder, emitter

### Foundational Unit Tests (TDD Phase 2 - Must FAIL initially)

- [ ] T034 [P] Create ScopeTests in tests/Silk.Compiler.Tests/Symbols/ScopeTests.cs testing TryLookup, TryDeclare, parent chain
- [ ] T035 [P] Create SymbolTests in tests/Silk.Compiler.Tests/Symbols/SymbolTests.cs testing TypeSymbol static instances

**Checkpoint**: Foundation ready - user story implementation can now begin

---

## Phase 3: User Story 1 - Compile and Run Hello World (Priority: P1)

**Goal**: Compile `func Main() { Print("Hello, World!") }` to a runnable .NET assembly

**Independent Test**: Compile a single-line program with `Print("Hello, World!")`, execute with `dotnet`, verify output

### Tests for User Story 1

> **NOTE: Write these tests FIRST, ensure they FAIL before implementation**

- [ ] T036 [P] [US1] Create BinderLiteralTests in tests/Silk.Compiler.Tests/Binding/BinderLiteralTests.cs testing string and int literal binding
- [ ] T037 [P] [US1] Create BinderCallTests in tests/Silk.Compiler.Tests/Binding/BinderCallTests.cs testing Print() call binding
- [ ] T038 [P] [US1] Create EmitterTests in tests/Silk.Compiler.Tests/Emit/EmitterTests.cs testing basic IL emission structure
- [ ] T039 [US1] Create hello-world.silk fixture in tests/Silk.Integration.Tests/fixtures/e2e/hello-world.silk
- [ ] T040 [US1] Create CompilationTests in tests/Silk.Integration.Tests/CompilationTests.cs with HelloWorld_CompilesAndRuns test

### Implementation for User Story 1

- [ ] T041 [US1] Implement Binder.BindLiteralExpression for string and int literals in src/Silk.Compiler/Binding/Binder.cs
- [ ] T042 [US1] Implement Binder.BindCallExpression for function calls in src/Silk.Compiler/Binding/Binder.cs
- [ ] T043 [US1] Implement Binder.BindExpressionStatement in src/Silk.Compiler/Binding/Binder.cs
- [ ] T044 [US1] Implement Binder.BindFunctionDeclaration (first pass - declaration collection) in src/Silk.Compiler/Binding/Binder.cs
- [ ] T045 [US1] Implement Binder.BindBlockStatement in src/Silk.Compiler/Binding/Binder.cs
- [ ] T046 [US1] Implement GlobalScope.RegisterBuiltIns with Print function in src/Silk.Compiler/Symbols/GlobalScope.cs
- [ ] T047 [US1] Implement Emitter.EmitAssembly creating PE file with MetadataBuilder in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T048 [US1] Implement Emitter.EmitMethod for function body IL in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T049 [US1] Implement Emitter.EmitLiteralExpression (ldstr, ldc.i4) in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T050 [US1] Implement Emitter.EmitCallExpression mapping Print to Console.WriteLine in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T051 [US1] Implement Compilation.Compile orchestrating full pipeline in src/Silk.Compiler/Compilation.cs
- [ ] T052 [US1] Implement CLI Program.Main with source file argument parsing in src/Silk.Cli/Program.cs
- [ ] T053 [US1] Add entry point marking (.entrypoint) for Main function in Emitter in src/Silk.Compiler/Emit/Emitter.cs

**Checkpoint**: User Story 1 fully functional - Hello World compiles and runs

---

## Phase 4: User Story 2 - Use Local Variables (Priority: P2)

**Goal**: Compile programs with `let` declarations that store and retrieve values

**Independent Test**: Compile `func Main() { let msg = "Silk" Print(msg) }`, verify output is "Silk"

### Tests for User Story 2

- [ ] T054 [P] [US2] Create BinderVariableTests in tests/Silk.Compiler.Tests/Binding/BinderVariableTests.cs testing variable declaration and reference binding
- [ ] T055 [P] [US2] Create variables.silk fixture in tests/Silk.Integration.Tests/fixtures/e2e/variables.silk with let declarations
- [ ] T056 [US2] Add Variables_CompilesAndRuns integration test in tests/Silk.Integration.Tests/CompilationTests.cs

### Implementation for User Story 2

- [ ] T057 [US2] Implement Binder.BindVariableDeclaration for let statements in src/Silk.Compiler/Binding/Binder.cs
- [ ] T058 [US2] Implement Binder.BindIdentifierExpression resolving variable references in src/Silk.Compiler/Binding/Binder.cs
- [ ] T059 [US2] Implement FunctionScope for local variable tracking in src/Silk.Compiler/Symbols/FunctionScope.cs
- [ ] T060 [US2] Implement Emitter.EmitVariableDeclaration (stloc) in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T061 [US2] Implement Emitter.EmitVariableExpression (ldloc) in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T062 [US2] Implement local variable index assignment during binding in src/Silk.Compiler/Binding/Binder.cs
- [ ] T063 [US2] Implement .locals init directive in method body emission in src/Silk.Compiler/Emit/Emitter.cs

**Checkpoint**: User Stories 1 AND 2 both work independently

---

## Phase 5: User Story 3 - Define and Call Functions (Priority: P2)

**Goal**: Compile programs with multiple user-defined functions calling each other

**Independent Test**: Compile `func Greet() { Print("Hi") } func Main() { Greet() }`, verify output is "Hi"

### Tests for User Story 3

- [ ] T064 [P] [US3] Create BinderFunctionTests in tests/Silk.Compiler.Tests/Binding/BinderFunctionTests.cs testing function resolution and parameters
- [ ] T065 [P] [US3] Create functions.silk fixture in tests/Silk.Integration.Tests/fixtures/e2e/functions.silk with multiple functions
- [ ] T066 [US3] Add Functions_CompilesAndRuns integration test in tests/Silk.Integration.Tests/CompilationTests.cs

### Implementation for User Story 3

- [ ] T067 [US3] Implement two-pass binding (declaration collection then body binding) in src/Silk.Compiler/Binding/Binder.cs
- [ ] T068 [US3] Implement user-defined function call resolution in Binder.BindCallExpression in src/Silk.Compiler/Binding/Binder.cs
- [ ] T069 [US3] Implement parameter binding in Binder.BindFunctionDeclaration in src/Silk.Compiler/Binding/Binder.cs
- [ ] T070 [US3] Implement Binder.BindIdentifierExpression for parameter references in src/Silk.Compiler/Binding/Binder.cs
- [ ] T071 [US3] Implement Emitter.EmitCallExpression for user-defined functions (call token) in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T072 [US3] Implement argument loading (ldarg) in Emitter for parameter access in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T073 [US3] Emit all user functions as static methods in Program class in src/Silk.Compiler/Emit/Emitter.cs

**Checkpoint**: All user stories 1-3 should now be independently functional

---

## Phase 6: User Story 4 - Receive Clear Error Messages (Priority: P3)

**Goal**: Report undefined variable and function errors with source location

**Independent Test**: Compile program with undefined variable, verify error message contains variable name and location

### Tests for User Story 4

- [ ] T074 [P] [US4] Create undefined-variable.silk fixture in tests/Silk.Integration.Tests/fixtures/e2e/errors/undefined-variable.silk
- [ ] T075 [P] [US4] Create undefined-function.silk fixture in tests/Silk.Integration.Tests/fixtures/e2e/errors/undefined-function.silk
- [ ] T076 [P] [US4] Create BinderErrorTests in tests/Silk.Compiler.Tests/Binding/BinderErrorTests.cs testing error diagnostics
- [ ] T077 [US4] Add UndefinedVariable_ReportsError integration test in tests/Silk.Integration.Tests/CompilationTests.cs
- [ ] T078 [US4] Add UndefinedFunction_ReportsError integration test in tests/Silk.Integration.Tests/CompilationTests.cs
- [ ] T078a [P] [US4] Create use-before-declaration.silk fixture in tests/Silk.Integration.Tests/fixtures/e2e/errors/use-before-declaration.silk
- [ ] T078b [US4] Add UseBeforeDeclaration_ReportsError integration test in tests/Silk.Integration.Tests/CompilationTests.cs

### Implementation for User Story 4

- [ ] T079 [US4] Add undefined identifier diagnostic to DiagnosticDescriptor in src/Silk.Compiler/Diagnostics/ or Binding/
- [ ] T080 [US4] Add undefined function diagnostic to DiagnosticDescriptor in src/Silk.Compiler/Diagnostics/ or Binding/
- [ ] T081 [US4] Implement error reporting with TextSpan location in Binder.BindIdentifierExpression in src/Silk.Compiler/Binding/Binder.cs
- [ ] T082 [US4] Implement error reporting in Binder.BindCallExpression for undefined functions in src/Silk.Compiler/Binding/Binder.cs
- [ ] T083 [US4] Implement CLI error output to stderr with file:line:column format in src/Silk.Cli/Program.cs
- [ ] T084 [US4] Implement exit code 1 on compilation errors in src/Silk.Cli/Program.cs
- [ ] T084a [US4] Implement use-before-declaration error detection in Binder.BindIdentifierExpression in src/Silk.Compiler/Binding/Binder.cs

**Checkpoint**: Error reporting complete with source locations

---

## Phase 7: User Story 5 - Specify Output Path (Priority: P3)

**Goal**: Support `-o` flag for custom assembly output path

**Independent Test**: Compile with `-o custom.dll`, verify file is created at specified path

### Tests for User Story 5

- [ ] T085 [P] [US5] Create CLI argument parsing tests in tests/Silk.Integration.Tests/CliTests.cs testing -o flag
- [ ] T086 [US5] Add OutputPath_CreatesAtSpecifiedLocation integration test in tests/Silk.Integration.Tests/CompilationTests.cs

### Implementation for User Story 5

- [ ] T087 [US5] Implement -o/--output argument parsing in src/Silk.Cli/Program.cs
- [ ] T088 [US5] Implement default output path (source filename.dll) logic in src/Silk.Cli/Program.cs
- [ ] T089 [US5] Implement parent directory creation for output path in src/Silk.Cli/Program.cs
- [ ] T090 [US5] Implement --help usage message in src/Silk.Cli/Program.cs

**Checkpoint**: CLI feature complete

---

## Phase 8: Polish & Cross-Cutting Concerns

**Purpose**: Edge cases, validation, and code quality

- [ ] T091 Add missing Main function error diagnostic in src/Silk.Compiler/Binding/Binder.cs or Compilation.cs
- [ ] T092 Add source file not found error handling in src/Silk.Cli/Program.cs
- [ ] T093 Add empty source file handling (no Main) in src/Silk.Compiler/Compilation.cs
- [ ] T094 Implement .maxstack calculation in Emitter based on IL emission in src/Silk.Compiler/Emit/Emitter.cs
- [ ] T095 [P] Add missing-main.silk fixture in tests/Silk.Integration.Tests/fixtures/e2e/errors/missing-main.silk
- [ ] T096 Add MissingMain_ReportsError integration test in tests/Silk.Integration.Tests/CompilationTests.cs
- [ ] T097 Run all tests and verify green state
- [ ] T098 Run quickstart validation with Hello World example

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies - can start immediately
- **Foundational (Phase 2)**: Depends on Setup completion - BLOCKS all user stories
- **User Stories (Phases 3-7)**: All depend on Foundational phase completion
  - User Story 1 (P1) must complete first (core infrastructure)
  - User Stories 2-3 (P2) can proceed after US1
  - User Stories 4-5 (P3) can proceed after US1-3
- **Polish (Phase 8)**: Depends on all user stories being complete

### User Story Dependencies

- **User Story 1 (P1)**: Can start after Foundational - No dependencies on other stories (MVP)
- **User Story 2 (P2)**: Depends on US1 (uses same binder/emitter infrastructure)
- **User Story 3 (P2)**: Depends on US1 (uses same binder/emitter infrastructure)
- **User Story 4 (P3)**: Depends on US1-3 (validates error paths for existing features)
- **User Story 5 (P3)**: Depends on US1 (CLI infrastructure must exist)

### Within Each User Story

- Tests MUST be written and FAIL before implementation
- Skeleton/stub classes before binding implementation
- Binding implementation before emission implementation
- Emission implementation before CLI integration
- Story complete before moving to next priority

### Parallel Opportunities

- All Setup tasks marked [P] can run in parallel
- All Foundational skeleton tasks marked [P] can run in parallel (T007-T012, T015-T029)
- All tests within a story marked [P] can run in parallel
- Different developers can work on different user stories after US1 completes

---

## Parallel Example: Foundational Skeleton Phase

```bash
# Launch all symbol skeletons together:
Task: "Create abstract Symbol base class in src/Silk.Compiler/Symbols/Symbol.cs"
Task: "Create TypeSymbol class in src/Silk.Compiler/Symbols/TypeSymbol.cs"
Task: "Create FunctionSymbol class in src/Silk.Compiler/Symbols/FunctionSymbol.cs"
Task: "Create VariableSymbol class in src/Silk.Compiler/Symbols/VariableSymbol.cs"
Task: "Create ParameterSymbol class in src/Silk.Compiler/Symbols/ParameterSymbol.cs"
Task: "Create Scope base class in src/Silk.Compiler/Symbols/Scope.cs"

# Launch all bound node skeletons together:
Task: "Create BoundLiteralExpression in src/Silk.Compiler/Binding/BoundLiteralExpression.cs"
Task: "Create BoundVariableExpression in src/Silk.Compiler/Binding/BoundVariableExpression.cs"
Task: "Create BoundCallExpression in src/Silk.Compiler/Binding/BoundCallExpression.cs"
# ... (all BoundX classes)
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup
2. Complete Phase 2: Foundational (CRITICAL - blocks all stories)
3. Complete Phase 3: User Story 1
4. **STOP and VALIDATE**: `func Main() { Print("Hello, World!") }` compiles and runs
5. Deploy/demo if ready

### Incremental Delivery

1. Complete Setup + Foundational -> Foundation ready
2. Add User Story 1 -> Hello World works -> Deploy/Demo (MVP!)
3. Add User Story 2 -> Variables work -> Deploy/Demo
4. Add User Story 3 -> Functions work -> Deploy/Demo
5. Add User Story 4 -> Error messages work -> Deploy/Demo
6. Add User Story 5 -> CLI flags work -> Deploy/Demo
7. Each story adds value without breaking previous stories

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Each user story should be independently completable and testable
- Verify tests fail before implementing
- Commit after each task or logical group
- Stop at any checkpoint to validate story independently
- Avoid: vague tasks, same file conflicts, cross-story dependencies that break independence
