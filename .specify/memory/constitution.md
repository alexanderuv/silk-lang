<!--
  Sync Impact Report
  ==================
  Version change: N/A → 1.0.0 (initial constitution)

  Added sections:
  - Core Principles: I. Readability-First, II. .NET Interoperability, III. Kotlin Parity,
    IV. Explicit Over Implicit, V. Test-Driven Development
  - Language Scope (constraints defining what Silk includes/excludes)
  - Development Standards (code quality and contribution guidelines)
  - Governance (amendment procedure and versioning)

  Removed sections: None (initial version)

  Modified principles: None (initial version)

  Templates requiring updates:
  - .specify/templates/plan-template.md: ✅ No updates needed (generic constitution reference)
  - .specify/templates/spec-template.md: ✅ No updates needed (generic template)
  - .specify/templates/tasks-template.md: ✅ No updates needed (generic template)
  - .specify/templates/checklist-template.md: ✅ No updates needed (generic template)
  - .specify/templates/agent-file-template.md: ✅ No updates needed (generic template)

  Follow-up TODOs: None
-->

# Silk Language Constitution

## Core Principles

### I. Readability-First

Silk syntax MUST prioritize human readability over brevity or cleverness.

- Code MUST be self-explanatory without requiring deep language knowledge
- Syntax SHOULD resemble natural language patterns where practical
- Operators and keywords MUST have consistent, predictable behavior
- Nesting depth SHOULD be minimized through language design choices

**Rationale**: Kotlin's success stems largely from its readable syntax. Silk inherits this
philosophy while targeting the .NET ecosystem. Code is read far more often than written.

### II. .NET Interoperability

Silk MUST compile to valid .NET IL and interoperate seamlessly with the .NET ecosystem.

- All .NET types MUST be usable from Silk without wrappers or adapters
- Silk types MUST be consumable from C#, F#, and other .NET languages
- Standard .NET tooling (NuGet, MSBuild, dotnet CLI) MUST work with Silk projects
- Platform-specific APIs (ASP.NET, MAUI, etc.) MUST be accessible

**Rationale**: A language without ecosystem adoption fails. By ensuring first-class .NET
interoperability, Silk leverages existing libraries, tools, and developer knowledge.

### III. Kotlin Parity (Scoped)

Silk MUST implement Kotlin's core language constructs adapted for .NET semantics.

Included features (Kotlin equivalents):
- Classes, interfaces, objects, data classes, sealed classes/interfaces
- Properties with custom getters/setters
- Primary constructors and init blocks
- Extension functions and properties
- Null safety with nullable types (`?`) and safe calls (`?.`, `?:`)
- Smart casts and type checking (`is`, `as`, `as?`)
- When expressions (pattern matching)
- Lambda expressions and higher-order functions
- Collection operators (map, filter, reduce, etc.)
- String templates
- Companion objects
- Default and named arguments
- Destructuring declarations
- Operator overloading
- Delegation (`by` keyword)
- Inline functions
- Reified type parameters

Explicitly excluded:
- DSL builders and receiver-based DSL syntax
- Coroutines and suspend functions
- Flow and Channel APIs

**Rationale**: Kotlin's core constructs provide significant productivity gains. DSLs and
coroutines add substantial complexity; .NET has Task/async-await and LINQ which serve
similar purposes natively.

### IV. Explicit Over Implicit

Silk MUST favor explicit declarations over implicit behavior where ambiguity could arise.

- Type inference is permitted where types are obvious from context
- Implicit conversions MUST NOT lose data or precision
- Side effects MUST be visible at call sites (no hidden mutability)
- Visibility defaults to the most restrictive sensible option (internal for top-level)

**Rationale**: Implicit behavior creates bugs and confusion. Explicit code is easier to
review, debug, and maintain. This principle balances Kotlin's conciseness with .NET's
explicitness tradition.

### V. Test-Driven Development

All Silk language features MUST be validated through comprehensive tests before release.

- Language features require specification tests demonstrating expected behavior
- Compiler changes require regression tests for existing functionality
- Error messages MUST be tested for clarity and accuracy
- Interoperability with .NET MUST be verified through integration tests

**Rationale**: A programming language affects all code written in it. Defects have
multiplicative impact. TDD ensures correctness and documents expected behavior.

## Language Scope

Silk targets developers who want Kotlin's ergonomics on the .NET platform.

### Target Use Cases

- General-purpose application development
- Web backends (ASP.NET Core)
- Desktop applications (WPF, MAUI, Avalonia)
- Libraries and frameworks
- Scripting and tooling

### Non-Goals

- Systems programming (use Rust or C++)
- Real-time applications requiring deterministic GC (use C++ or specialized runtimes)
- DSL-heavy domain modeling (use F# or dedicated DSL tooling)
- Async-first architectures beyond .NET's Task model (use existing C#/F# async)

### Compatibility Targets

- .NET 8.0+ (LTS releases)
- .NET Standard 2.1 for library compatibility
- C# 12+ interoperability

## Development Standards

### Code Quality

- All compiler code MUST pass static analysis without suppressions
- Public APIs MUST have XML documentation
- Performance-critical paths MUST have benchmarks
- Breaking changes MUST follow semantic versioning

### Contribution Guidelines

- Features require a specification document before implementation
- PRs MUST include tests demonstrating the change
- Commit messages MUST follow conventional commits format
- Code review required for all changes to main branch

## Governance

This constitution defines the foundational principles for Silk language development.
All design decisions MUST align with these principles.

### Amendment Procedure

1. Propose amendment via GitHub discussion with rationale
2. Community feedback period (minimum 7 days)
3. Core team review and vote (requires majority)
4. Document amendment with version bump and migration notes if needed

### Versioning Policy

Constitution versions follow semantic versioning:
- MAJOR: Principle removed or fundamentally redefined
- MINOR: New principle added or existing principle materially expanded
- PATCH: Clarifications, typo fixes, non-semantic changes

### Compliance

- All PRs MUST be checked against constitution principles
- Design documents MUST reference relevant principles
- Deviations require explicit justification and core team approval

**Version**: 1.0.0 | **Ratified**: 2026-02-04 | **Last Amended**: 2026-02-04
