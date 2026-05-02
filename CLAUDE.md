# silk Development Guidelines

Auto-generated from all feature plans. Last updated: 2026-02-05

## Active Technologies
- C# 12 / .NET 8.0+ + None (standard library only; builds on M1 lexer infrastructure) (002-silk-parser)
- N/A (in-memory AST construction) (002-silk-parser)
- C# 12 / .NET 10.0 (matching existing Silk.Compiler project) (003-minimal-e2e)
- N/A (in-memory AST construction, file-based assembly output) (003-minimal-e2e)

- C# 12 / .NET 8.0+ + None (standard library only; System.Reflection.Metadata for IL in later milestones) (001-silk-lexer)

## Project Structure

```text
src/
tests/
```

## Commands

# Add commands for C# 12 / .NET 8.0+

## Code Style

C# 12 / .NET 8.0+: Follow standard conventions

## Recent Changes
- 003-minimal-e2e: Added C# 12 / .NET 10.0 (matching existing Silk.Compiler project)
- 002-silk-parser: Added C# 12 / .NET 8.0+ + None (standard library only; builds on M1 lexer infrastructure)

- 001-silk-lexer: Added C# 12 / .NET 8.0+ + None (standard library only; System.Reflection.Metadata for IL in later milestones)

<!-- MANUAL ADDITIONS START -->

## Authoritative Grammar

**`grammar/silk.ebnf` is THE AUTHORITATIVE GRAMMAR for the Silk language.** Any grammar fragments in markdown files (e.g., `docs/lang-spec/02-grammar.md`) are for easy reading only and may be out of date. Always refer to `grammar/silk.ebnf` as the ground truth when implementing parser features.

<!-- MANUAL ADDITIONS END -->
