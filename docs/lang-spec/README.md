# Silk Language Specification

This document serves as the canonical reference for Silk's syntax and semantics. It defines what the language *is*, complementing the implementation roadmap which describes how to build it.

## Document Structure

| Chapter | Title | Description |
|---------|-------|-------------|
| [00](00-introduction.md) | Introduction | Goals, philosophy, notation conventions |
| [01](01-lexical-structure.md) | Lexical Structure | Tokens, keywords, literals, comments |
| [02](02-grammar.md) | Grammar | Formal EBNF grammar |
| [03](03-types.md) | Types | Type system, primitives, type inference |
| [04](04-declarations.md) | Declarations | Classes, functions, properties, interfaces |
| [05](05-expressions.md) | Expressions | All expression forms |
| [06](06-statements.md) | Statements | Control flow, assignments, blocks |
| [07](07-null-safety.md) | Null Safety | Nullable types, safe calls, smart casts |
| [08](08-generics.md) | Generics | Type parameters, constraints, variance |
| [09](09-operator-overloading.md) | Operator Overloading | Operator conventions and mappings |
| [10](10-interoperability.md) | .NET Interoperability | Integration with the .NET ecosystem |

## Appendices

| Appendix | Title | Description |
|----------|-------|-------------|
| [A](appendix-a-precedence.md) | Operator Precedence | Complete precedence table |
| [B](appendix-b-keywords.md) | Keywords | Reserved and soft keywords |
| [C](appendix-c-stdlib.md) | Standard Library | Core types and functions |

> **Note:** The authoritative grammar is in [`grammar/silk.ebnf`](../../grammar/silk.ebnf).

## Notation Conventions

This specification uses the following conventions:

- **EBNF notation** for grammar rules (see [Chapter 2](02-grammar.md))
- **Numbered prose rules** for semantic specifications
- **Code examples** in Silk syntax with comments
- `monospace` for code, keywords, and identifiers
- *italics* for technical terms on first use
- **bold** for emphasis

## Version

This specification describes Silk 1.0.

## Related Documents

- [Authoritative Grammar](../../grammar/silk.ebnf) - The EBNF grammar the parser implements
- [.NET Runtime Semantics](../dotnet-runtime-semantics.md) - How Silk constructs map onto the CLR
- [Implementation Roadmap](../../plan/) - Current implementation state and vertical roadmap
