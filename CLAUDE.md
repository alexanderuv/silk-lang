# silk Development Guidelines

Silk is a statically-typed, Kotlin/Swift-inspired language that compiles to .NET IL. This repo holds the compiler (C# 14 / .NET 10, standard library only; IL is emitted with `System.Reflection.Metadata`).

## Project Structure

```text
src/Silk.Compiler/      Lexer, Parser (Syntax/), Binder (Binding/, Symbols/), Lowerer (Lowering/), Flow analysis (Analysis/), Emitter (Emit/)
src/Silk.Cli/           `silk <file.silk> [-o out.dll]` command-line driver
tests/Silk.Cli.Tests/           CLI driver tests
tests/Silk.Compiler.Tests/      Unit tests per compiler phase
tests/Silk.Integration.Tests/   End-to-end tests; each fixtures/**/*.silk runs or fails under test
tests/Silk.Testing/             Shared harness: compile to memory, ILVerify, run in-process, assert
docs/language-principles.md  Design principles, scope and non-goals
docs/lang-spec/         Language specification (what was decided, and why)
docs/dotnet-runtime-semantics.md  How Silk constructs map onto the CLR
grammar/silk.ebnf       Authoritative grammar
plan/README.md          Roadmap: index of `vertical` GitHub issues
CONTEXT.md              Glossary of parser-internal terms
```

## Commands

```bash
dotnet build
dotnet test tests/Silk.Compiler.Tests --filter "FullyQualifiedName~BinderInterfaceTests"
dotnet run --project src/Silk.Cli -- hello.silk -o out/hello.dll && dotnet out/hello.dll
```

## Authoritative Grammar

**`grammar/silk.ebnf` is THE AUTHORITATIVE GRAMMAR for the Silk language.** Any grammar fragments in markdown files (e.g., `docs/lang-spec/02-grammar.md`) are for easy reading only and may be out of date. Always refer to `grammar/silk.ebnf` as the ground truth when implementing parser features.

## Language Principles

Every design decision must align with readability first, .NET interoperability, the semantics of .NET (Kotlin is a reference for syntax only), and explicit over implicit, within the language's scope and non-goals. See `docs/language-principles.md`.

## Testing

Every language feature is tested at two levels:

- **Unit tests** cover one behavior of one phase in isolation (lexer tokens, parser AST shape, binder type checking and resolution, emitter IL).
- **Integration tests** run the full pipeline (parse → bind → emit → **execute**) on `.silk` programs and assert on runtime output, not just successful compilation.

Locally, run only the tests for the code you changed, with `--filter`. CI runs the full suite on every push to a pull request, so nobody repeats it: not the implementer, the reviewer or whoever merges.

Also:
- Compiler changes include regression tests, and diagnostics are tested for wording and accuracy.
- .NET interop is verified by integration tests.
- A `.silk` file counts as a test only when a test executes it: every integration fixture runs or fails with pinned diagnostics. Parser samples under `tests/Silk.Compiler.Tests/Syntax/Parser/Samples/` are parse-only checks, not feature coverage.

## Code Quality

- Compiler code passes static analysis without suppressions.
- Public APIs have XML documentation.
- Comments give the reason themselves and don't cite the spec or the runtime document.
- Performance-critical paths have benchmarks.
- Breaking changes follow semantic versioning.
- Commit messages follow Conventional Commits.

## Implementation Status

See `plan/README.md`. Work is organized as vertical slices (lexer → parser → binder → emitter → running program), one GitHub issue per vertical labelled `vertical`. A vertical is done only when an end-to-end test executes a program that uses it. Each vertical owns the grammar decisions and parser gaps listed in its issue.

## Agent skills

### Workflow

Where a vertical's acceptance criteria are, what counts as the source of truth, and when a vertical is done. Read it before you work on a vertical or one of its sub-issues. See `docs/agents/workflow.md`.

### Specs and other docs

The code and its tests are the single source of truth for what Silk does. The docs hold decisions and their reasons, and never retell the code: a corner case is a test, not a sentence in the spec. Read this before you change a doc. See `docs/agents/specs.md`.

### Pull requests and merging

A pull request changes at most 1,000 lines, tests included, except the rewrite of an old doc. Merge only when review has no observations left and CI is green (a proven move needs no review). A change to the language specification or the grammar also needs the owner's own approval of that pull request, never only an agent's. Big features ship as stacks managed with `gh stack`. See `docs/agents/pull-requests.md`.

### Issue tracker

Issues are GitHub issues of `alexanderuv/silk-lang`. See `docs/agents/issue-tracker.md`.

### Triage labels

Uses the five default labels: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Design

Before you write or review production code, load the `system-design` skill. It is the design standard for engineers and reviewers alike. In this compiler, also:

- Looking up a name, type or member returns found, missing, ambiguous or unknown, and never reports. Only a check reports, and nothing that was reported is taken back.
- Broken code is never interpreted. The parser contains the mistake, and later phases stay silent about what is unknown.
- When the meaning of the language is in question, do what .NET does. Where .NET leaves a choice, C# is a possible answer and not the rule.
- When the design of the compiler is in question, check how the C# compiler solves it, and for parsing also the Kotlin compiler.

### C# code

Write and review C# with the `modern-csharp` skill (C# 14 / .NET 10 idioms and performance).

### Domain docs

Single-context: `CONTEXT.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.
