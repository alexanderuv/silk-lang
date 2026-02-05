# Silk Compiler Implementation Plan

This directory contains the comprehensive roadmap for building the Silk compiler, a Kotlin-like language for .NET.

## Overview

- **Total Duration**: 40 weeks (20 milestones)
- **Milestone Length**: 2 weeks each
- **Target**: .NET 8.0+ with full ecosystem integration

## Milestones

| # | Name | Weeks | Focus |
|---|------|-------|-------|
| **Phase 1: Foundation** |
| [M1](milestones/m01-lexer.md) | Lexer | 1-2 | Tokenization, project setup |
| [M2](milestones/m02-parser.md) | Parser | 3-4 | AST, expressions, declarations |
| [M3](milestones/m03-minimal-e2e.md) | Minimal E2E | 5-6 | First working compiler |
| **Phase 2: Type System** |
| [M4](milestones/m04-type-system.md) | Type System | 7-8 | Primitives, type checking |
| [M5](milestones/m05-classes.md) | Classes | 9-10 | OOP basics |
| **Phase 3: Control Flow** |
| [M6](milestones/m06-control-flow.md) | Control Flow | 11-12 | if/when/for/while |
| **Phase 4: Functions** |
| [M7](milestones/m07-functions.md) | Functions | 13-14 | Overloading, defaults, varargs |
| **Phase 5: OOP Completion** |
| [M8](milestones/m08-inheritance.md) | Inheritance | 15-16 | Inheritance, interfaces |
| [M9](milestones/m09-null-safety.md) | Null Safety | 17-18 | Nullable types, smart casts |
| [M10](milestones/m10-special-classes.md) | Special Classes | 19-20 | Data, sealed, objects |
| **Phase 6: Extensions & Generics** |
| [M11](milestones/m11-extensions.md) | Extensions | 21-22 | Extension functions/properties |
| [M12](milestones/m12-generics.md) | Generics | 23-24 | Generic types, variance |
| **Phase 7: Functional** |
| [M13](milestones/m13-lambdas.md) | Lambdas | 25-26 | Lambdas, closures, HOFs |
| [M14](milestones/m14-advanced-features.md) | Advanced | 27-28 | Inline, operators, destructuring |
| **Phase 8: Delegation** |
| [M15](milestones/m15-delegation.md) | Delegation | 29-30 | Interface/property delegation |
| **Phase 9: Interop** |
| [M16](milestones/m16-dotnet-interop.md) | .NET Interop | 31-32 | Full .NET integration |
| **Phase 10: Library** |
| [M17](milestones/m17-stdlib.md) | Stdlib | 33-34 | Standard library |
| **Phase 11: Tooling** |
| [M18](milestones/m18-diagnostics.md) | Diagnostics | 35-36 | Error messages, warnings |
| [M19](milestones/m19-lsp.md) | LSP | 37-38 | IDE support, VS Code |
| **Phase 12: Build** |
| [M20](milestones/m20-build-system.md) | Build System | 39-40 | MSBuild, dotnet CLI |

## Quick Links

- [Full Roadmap](compiler-roadmap.md) - Detailed overview with architecture
- [Constitution](../.specify/memory/constitution.md) - Language principles

## Key Decisions

| Aspect | Choice | Rationale |
|--------|--------|-----------|
| Host Language | C# 12 | .NET ecosystem, performance |
| IL Emission | System.Reflection.Metadata | Modern, no external deps |
| Testing | xUnit | Standard .NET |
| LSP | OmniSharp.Extensions | Mature library |

## Getting Started

After M3, you'll have a working (minimal) compiler:

```bash
silkc hello.silk    # Compile
dotnet hello.dll    # Run
```

After M20, full tooling:

```bash
dotnet new silk-console -n MyApp
cd MyApp
dotnet build
dotnet run
```

## Dependencies

```
M1 → M2 → M3 (Foundation)
           ↓
     M4 → M5 (Types + Classes)
           ↓
          M6 (Control Flow)
           ↓
          M7 (Functions)
           ↓
     M8 → M9 → M10 (OOP)
           ↓
    M11 → M12 (Extensions + Generics)
           ↓
    M13 → M14 (Functional)
           ↓
         M15 (Delegation)
           ↓
         M16 (.NET Interop)
           ↓
         M17 (Stdlib)
           ↓
    M18 ──┬── M19 (Diagnostics + LSP)
           └── M20 (Build System)
```

## Success Metrics

| Metric | Target |
|--------|--------|
| Compilation Speed | 10,000 lines/sec |
| Test Coverage | >90% |
| Error Message Quality | 100% actionable |
| IDE Response Time | <500ms |
