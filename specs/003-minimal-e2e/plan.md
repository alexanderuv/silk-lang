# Implementation Plan: Minimal End-to-End Compiler

**Branch**: `003-minimal-e2e` | **Date**: 2026-02-07 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/003-minimal-e2e/spec.md`

## Summary

This milestone delivers the first complete compilation pipeline for Silk, transforming source code into runnable .NET assemblies. Building on the completed lexer (M1) and parser (M2), we implement semantic analysis (symbol table, name resolution, bound tree) and code generation (IL emission via System.Reflection.Metadata) to compile Hello World programs with functions, variables, and string/integer literals.

## Technical Context

**Language/Version**: C# 12 / .NET 10.0 (matching existing Silk.Compiler project)
**Primary Dependencies**:
- System.Reflection.Metadata (IL emission)
- System.Reflection.PortableExecutable (PE file creation)
- Existing Silk.Compiler infrastructure (Lexer, Parser, Diagnostics)

**Storage**: N/A (in-memory AST construction, file-based assembly output)
**Testing**: xUnit (existing framework in Silk.Compiler.Tests and Silk.Integration.Tests)
**Target Platform**: Cross-platform .NET runtime (Windows, macOS, Linux)
**Project Type**: Single library + CLI tool
**Performance Goals**: Not critical for M3 (focus on correctness); future milestones address performance
**Constraints**:
- Must produce valid .NET assemblies executable with `dotnet` CLI
- Must support `System.Console.WriteLine` interop for `Print()` built-in
- Minimal type system (Int, String, Unit only)

**Scale/Scope**:
- Single-file compilation
- ~15 new source files (Symbol, Scope, Binder, BoundNode, Emitter, CLI)
- Approximately 2,000-3,000 lines of new code

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Status | Evidence/Notes |
|-----------|--------|----------------|
| I. Readability-First | PASS | Silk syntax unchanged; implementation is internal |
| II. .NET Interoperability | PASS | Produces standard .NET assemblies; uses System.Reflection.Metadata |
| III. Kotlin Parity | PASS | Functions and local variables match Kotlin semantics |
| IV. Explicit Over Implicit | PASS | Type annotations required on parameters (no inference yet) |
| V. TDD (Skeleton-First) | PENDING | Must follow skeleton → failing tests → implementation workflow |
| V.1 Dual-Layer Testing | PENDING | Must include unit tests + integration tests |

**Required Actions:**
- Phase 1 (Skeleton): All interfaces/classes defined with stub implementations
- Phase 2 (Tests): Comprehensive unit tests for each component + integration tests for end-to-end compilation
- Phase 3 (Implementation): Tests must fail before implementation begins

## Project Structure

### Documentation (this feature)

```text
specs/003-minimal-e2e/
├── spec.md              # Feature specification
├── plan.md              # This file
├── research.md          # Technical investigation (IL emission, symbol tables)
├── tasks.md             # Implementation tasks
└── il-mapping.md        # IL emission details for supported constructs
```

### Source Code (repository root)

```text
src/
└── Silk.Compiler/
    ├── Lexer/                    # [EXISTING] Lexer implementation
    ├── Syntax/                   # [EXISTING] Parser and AST nodes
    ├── Diagnostics/              # [EXISTING] Diagnostic infrastructure
    ├── Text/                     # [EXISTING] Source text handling
    ├── Symbols/                  # [NEW] Symbol infrastructure
    │   ├── Symbol.cs             # Base symbol class
    │   ├── FunctionSymbol.cs     # Function declarations
    │   ├── VariableSymbol.cs     # Local variables
    │   ├── ParameterSymbol.cs    # Function parameters
    │   ├── TypeSymbol.cs         # Built-in types (Int, String, Unit)
    │   ├── BuiltInFunctions.cs   # Print() and other built-ins
    │   ├── Scope.cs              # Scope management
    │   └── GlobalScope.cs        # Top-level scope with built-ins
    ├── Binding/                  # [NEW] Semantic analysis
    │   ├── Binder.cs             # Main semantic analyzer
    │   ├── BoundNode.cs          # Base for bound tree nodes
    │   ├── BoundNodeVisitor.cs   # Visitor pattern for bound tree
    │   ├── BoundExpression.cs    # Base for bound expressions
    │   ├── BoundLiteralExpression.cs
    │   ├── BoundVariableExpression.cs
    │   ├── BoundCallExpression.cs
    │   ├── BoundAssignmentExpression.cs
    │   ├── BoundStatement.cs     # Base for bound statements
    │   ├── BoundExpressionStatement.cs
    │   ├── BoundVariableDeclaration.cs
    │   ├── BoundBlockStatement.cs
    │   ├── BoundReturnStatement.cs
    │   ├── BoundFunction.cs      # Bound function with body
    │   └── BoundProgram.cs       # Top-level bound tree
    ├── Emit/                     # [NEW] IL code generation
    │   ├── Emitter.cs            # Main IL emitter
    │   └── TypeMapper.cs         # Silk types → .NET types
    └── Compilation.cs            # [NEW] Orchestrates compilation pipeline

src/
└── Silk.Cli/                     # [NEW] CLI tool project
    ├── Silk.Cli.csproj           # Console application project
    └── Program.cs                # Entry point, argument parsing

tests/
├── Silk.Compiler.Tests/
│   ├── Symbols/                  # [NEW] Symbol and scope unit tests
│   │   ├── ScopeTests.cs
│   │   └── SymbolTests.cs
│   ├── Binding/                  # [NEW] Binder unit tests
│   │   ├── BinderTests.cs
│   │   ├── BoundExpressionTests.cs
│   │   └── BoundStatementTests.cs
│   └── Emit/                     # [NEW] Emitter unit tests
│       └── EmitterTests.cs
└── Silk.Integration.Tests/
    ├── CompilationTests.cs       # [NEW] End-to-end compilation tests
    └── fixtures/
        └── e2e/                  # [NEW] E2E test fixture files
            ├── hello-world.silk
            ├── variables.silk
            ├── functions.silk
            └── errors/
                ├── undefined-variable.silk
                └── undefined-function.silk
```

**Structure Decision**: Extension of existing single-project structure. New directories (`Symbols/`, `Binding/`, `Emit/`) added to Silk.Compiler. Separate CLI project (`Silk.Cli`) for the command-line tool to keep library concerns separate.

## Constitution Check (Post-Design)

*Re-evaluated after Phase 1 design completion.*

| Principle | Status | Evidence/Notes |
|-----------|--------|----------------|
| I. Readability-First | PASS | Silk syntax unchanged; bound tree follows Roslyn patterns |
| II. .NET Interoperability | PASS | Uses System.Reflection.Metadata; outputs standard .NET assemblies |
| III. Kotlin Parity | PASS | Functions and `let` variables match Kotlin semantics |
| IV. Explicit Over Implicit | PASS | Type annotations required on parameters; no inference in M3 |
| V. TDD (Skeleton-First) | READY | Implementation must follow: skeleton → failing tests → implementation |
| V.1 Dual-Layer Testing | READY | Plan includes unit tests (Symbols, Binding, Emit) + integration tests (CompilationTests) |

**All gates pass. Ready for task generation and implementation.**

## Complexity Tracking

*No violations requiring justification. Design follows constitution principles.*

## Generated Artifacts

| Artifact | Path | Description |
|----------|------|-------------|
| Implementation Plan | `specs/003-minimal-e2e/plan.md` | This file |
| Research Document | `specs/003-minimal-e2e/research.md` | IL emission, symbol tables, bound trees |
| IL Mapping | `specs/003-minimal-e2e/il-mapping.md` | Silk → IL emission patterns |

## Next Steps

1. Run `/speckit.tasks` to generate implementation tasks
2. Follow skeleton-first TDD workflow:
   - Phase 1: Create all skeleton classes with stub implementations
   - Phase 2: Write comprehensive tests (unit + integration)
   - Phase 3: Implement to make tests pass
