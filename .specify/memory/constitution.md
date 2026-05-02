<!--
  Sync Impact Report
  ==================
  Version change: 1.1.0 → 1.2.0 (MINOR - Testing methodology expanded)

  Modified principles:
  - V. Test-Driven Development (Skeleton-First TDD) → V. Test-Driven Development (Skeleton-First TDD)
    - Added mandatory dual-layer testing requirement: unit tests AND integration tests
    - Removed sample files as testing mechanism; replaced with executable test suites
    - Clarified that unit tests verify isolated behavior, integration tests verify end-to-end

  Added sections:
  - "Dual-Layer Testing Requirement" subsection under Principle V
  - Explicit prohibition of sample files as substitute for tests

  Removed sections: None

  Templates requiring updates:
  - .specify/templates/plan-template.md: ✅ No updates needed (generic template)
  - .specify/templates/spec-template.md: ✅ No updates needed (generic template)
  - .specify/templates/tasks-template.md: ✅ No updates needed (already supports test tasks)
  - .specify/templates/checklist-template.md: ✅ No updates needed (generic template)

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
- Classes, structs, interfaces, objects, sealed classes/interfaces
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
- Default and labeled arguments
- Destructuring declarations
- Operator overloading
- Delegation (`by` keyword)
- Inline functions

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

### V. Test-Driven Development (Skeleton-First TDD)

All Silk language features MUST be validated through comprehensive tests. Development
MUST follow a rigorous skeleton-first TDD methodology.

**TDD Workflow (Three Phases)**:

1. **Phase 1 - Skeleton Creation**: Define ALL interfaces, classes, structs, and their
   method signatures with stub implementations:
   - Methods MUST throw `NotImplementedException` or return placeholder values
   - Properties MUST have minimal no-op implementations
   - The codebase MUST compile successfully with zero implementation
   - This phase establishes the complete API surface before any logic

2. **Phase 2 - Test Specification**: Write comprehensive tests against the skeleton:
   - All tests MUST execute and FAIL (100% failure rate expected)
   - Tests document expected behavior as executable specifications
   - Test coverage MUST include happy paths, edge cases, and error conditions
   - Tests serve as the authoritative specification for implementation

3. **Phase 3 - Implementation**: Implement actual logic to make tests pass:
   - Implement one component at a time, running tests after each change
   - A feature is complete when all its tests pass
   - Refactoring permitted only when tests are green

**Dual-Layer Testing Requirement**:

All language features MUST be tested at two distinct levels:

1. **Unit Tests (Isolation)**: Test individual components in isolation
   - Parser tests: Verify AST construction for specific syntax constructs
   - Lexer tests: Verify token generation for specific input patterns
   - Semantic tests: Verify type checking, resolution, and validation
   - Codegen tests: Verify IL emission for isolated constructs
   - Each test MUST exercise ONE specific behavior with minimal setup
   - Use mocks/stubs to isolate the component under test

2. **Integration Tests (End-to-End)**: Test features through the complete pipeline
   - Parse → Analyze → Compile → Execute complete programs
   - Verify that features work correctly when combined
   - Use `.silk` test fixture files containing valid Silk programs
   - Integration tests MUST verify runtime behavior, not just compilation

**Sample Files Are NOT Tests**:

Sample files (e.g., `samples/*.silk`) are for documentation and demonstration purposes
only. They MUST NOT substitute for proper test coverage. The distinction:

- **Sample files**: Show usage patterns, may not cover edge cases, not executed in CI
- **Unit tests**: Verify isolated behavior, cover edge cases, executed in CI, MUST pass
- **Integration tests**: Verify end-to-end behavior, executed in CI, MUST pass

**Testing Requirements Summary**:
- Language features MUST have unit tests demonstrating expected behavior in isolation
- Language features MUST have integration tests verifying end-to-end correctness
- Compiler changes MUST include regression tests for existing functionality
- Error messages MUST be tested for clarity and accuracy
- Interoperability with .NET MUST be verified through integration tests

**Rationale**: A programming language affects all code written in it. Defects have
multiplicative impact. Skeleton-first TDD ensures complete API design before
implementation, prevents scope creep, and documents expected behavior as executable
specifications. Dual-layer testing catches both component-level bugs (unit tests) and
integration issues (integration tests). Sample files provide documentation but cannot
replace the rigor and CI enforcement of proper test suites.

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

### Documentation Artifacts

Silk is a compiler and tooling project. Documentation MUST use artifacts appropriate
for compiler development:

**Required artifacts**:
- `spec.md` - Feature specification with acceptance criteria
- `plan.md` - Implementation plan with technical design
- `tasks.md` - Actionable implementation tasks
- `research.md` - Technical investigation and alternatives analysis

**Compiler-specific artifacts** (as needed):
- High-level architecture documents
- AST node specifications
- IL emission mappings
- Grammar amendments
- Error message catalogs

**Explicitly excluded** (cloud/web development artifacts):
- `quickstart.md` - Not applicable for compiler internals
- `data-model.md` - Use AST specifications instead
- API endpoint documentation - Not applicable
- Deployment guides - Not applicable for compiler development

### Contribution Guidelines

- Features require a specification document before implementation
- PRs MUST include both unit tests AND integration tests demonstrating the change
- Skeleton implementations MUST compile before tests are written
- Tests MUST fail before implementation begins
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
- TDD workflow compliance MUST be verified (skeleton → failing tests → implementation)
- Dual-layer testing compliance MUST be verified (unit tests AND integration tests)
- Deviations require explicit justification and core team approval

**Version**: 1.2.0 | **Ratified**: 2026-02-04 | **Last Amended**: 2026-02-07
