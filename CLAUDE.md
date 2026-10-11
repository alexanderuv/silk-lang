# silk Development Guidelines

Silk is a statically-typed, Kotlin/Swift-inspired language that compiles to .NET IL. This repo holds the compiler (C# 12 / .NET 10, standard library only; IL is emitted with `System.Reflection.Metadata`).

## Project Structure

```text
src/Silk.Compiler/      Lexer, Parser (Syntax/), Binder (Binding/, Symbols/), Emitter (Emit/)
src/Silk.Cli/           `silk <file.silk> [-o out.dll]` command-line driver
tests/Silk.Compiler.Tests/      Unit tests per compiler phase
tests/Silk.Integration.Tests/   End-to-end tests over fixtures/*.silk
docs/lang-spec/         Language specification (what the language is)
docs/dotnet-runtime-semantics.md  How Silk constructs map onto the CLR
grammar/silk.ebnf       Authoritative grammar
plan/README.md          Roadmap: current state + index of `vertical` GitHub issues
CONTEXT.md              Glossary of parser-internal terms
```

## Commands

```bash
dotnet build
dotnet test
dotnet run --project src/Silk.Cli -- hello.silk -o out/hello.dll && dotnet out/hello.dll
```

## Authoritative Grammar

**`grammar/silk.ebnf` is THE AUTHORITATIVE GRAMMAR for the Silk language.** Any grammar fragments in markdown files (e.g., `docs/lang-spec/02-grammar.md`) are for easy reading only and may be out of date. Always refer to `grammar/silk.ebnf` as the ground truth when implementing parser features.

## Language Principles

Every design decision must align with these (expanded in `docs/lang-spec/00-introduction.md`):

1. **Readability first**: syntax favors human readability over brevity or cleverness. Code should be self-explanatory, operators and keywords behave consistently and predictably, and the language design keeps nesting shallow.
2. **.NET interoperability**: Silk compiles to valid IL. Every .NET type is usable from Silk without wrappers, Silk types are consumable from C#/F#, and standard tooling (NuGet, MSBuild, `dotnet`) works.
3. **Scoped Kotlin parity**: the core Kotlin constructs, adapted to .NET, are in scope: classes/structs/interfaces/objects, sealed types, properties, primary constructors and `init`, extensions, null safety, smart casts, `when`, lambdas, string templates, default and labeled arguments, destructuring, operator overloading, and delegation (`by`). Out of scope: DSL builders and receiver DSLs, coroutines and `suspend`, Flow and Channels (.NET has Task/async and LINQ).
4. **Explicit over implicit**: infer types only where they are obvious, allow no implicit conversions that lose data or precision, keep side effects and mutation visible at call sites, and default visibility to the most restrictive sensible option.

**Scope.** Silk targets general application development, ASP.NET backends, desktop apps (WPF/MAUI/Avalonia), libraries, and tooling, on .NET 8+ LTS with .NET Standard 2.1 library compatibility. **Non-goals:** systems programming, real-time or deterministic-GC work, DSL-heavy modeling, and async models beyond .NET's Task.

## Development Workflow: Skeleton-First TDD

1. **Skeleton**: define the API surface (types and method signatures) with stubs that throw `NotImplementedException`. The code must compile.
2. **Failing tests**: write tests against the skeleton covering happy paths, edge cases, and error conditions. They must all fail.
3. **Implement**: one component at a time, re-running tests after each change. A feature is done when its tests pass; refactor only on green.

## Testing

Every language feature is tested at two levels:

- **Unit tests** cover one behavior of one phase in isolation (lexer tokens, parser AST shape, binder type checking and resolution, emitter IL).
- **Integration tests** run the full pipeline (parse → bind → emit → **execute**) on `.silk` programs and assert on runtime output, not just successful compilation.

Also:
- Compiler changes include regression tests, and diagnostics are tested for wording and accuracy.
- .NET interop is verified by integration tests.
- `.silk` sample files are documentation, not tests; a fixture counts only when a test executes it.

## Code Quality

- Compiler code passes static analysis without suppressions.
- Public APIs have XML documentation.
- Performance-critical paths have benchmarks.
- Breaking changes follow semantic versioning.
- Commit messages follow Conventional Commits.

## Implementation Status

See `plan/README.md`. Work is organized as vertical slices (lexer → parser → binder → emitter → running program), one GitHub issue per vertical labelled `vertical`. A vertical is done only when an end-to-end test executes a program that uses it. Each vertical owns the grammar decisions and parser gaps listed in its issue.

## Agent skills

### Issue tracker

Issues are tracked in GitHub Issues for `alexanderuv/silk-lang`, via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Uses the five default labels: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: `CONTEXT.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.
