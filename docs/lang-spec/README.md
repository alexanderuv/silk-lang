# Silk Language Specification

The specification gives direction: it says what was decided about the language, and why. What Silk does in every detail is in the compiler and its tests, and what may go into these chapters is in [specs.md](../agents/specs.md).

## Document Structure

| Chapter | Title | Description |
|---------|-------|-------------|
| [00](00-introduction.md) | Introduction | What the chapters are about, and how to read the examples |
| [01](01-lexical-structure.md) | Lexical Structure | Tokens, keywords, literals, comments |
| [02](02-grammar.md) | Grammar | Where the grammar is, and how to read it |
| [03](03-types.md) | Types | Type system, primitives, type inference |
| [04](04-declarations.md) | Declarations | Files, structs, classes, properties |
| [04a](04a-inheritance.md) | Inheritance and Interfaces | Base classes, overriding, interfaces, sealed classes |
| [04b](04b-functions.md) | Functions | Parameters, overloads, lookup, extensions |
| [05](05-expressions.md) | Expressions | All expression forms |
| [06](06-statements.md) | Statements | Control flow, assignments, blocks |
| [07](07-null-safety.md) | Null Safety | Nullable types, safe calls, smart casts |
| [08](08-generics.md) | Generics | Type parameters, constraints, variance |
| [09](09-operator-overloading.md) | Operator Overloading | Operator conventions and mappings |
| [10](10-interoperability.md) | .NET Interoperability | Integration with the .NET ecosystem |

## Appendices

| Appendix | Title | Description |
|----------|-------|-------------|
| [A](appendix-a-precedence.md) | Operator Precedence | All operators, from the tightest to the loosest |
| [B](appendix-b-keywords.md) | Keywords | Reserved and soft keywords |
| [C](appendix-c-stdlib.md) | Standard Library | Core types and functions |

> **Note:** The authoritative grammar is in [`grammar/silk.ebnf`](../../grammar/silk.ebnf).

## Notation Conventions

This specification uses the following conventions:

- **EBNF notation** for grammar rules, explained at the top of the [grammar](../../grammar/silk.ebnf)
- **Code examples** in Silk syntax with comments
- `monospace` for code, keywords, and identifiers
- *italics* for technical terms on first use
- **bold** for emphasis

## Version

This specification describes Silk 1.0.

## Related Documents

- [Authoritative Grammar](../../grammar/silk.ebnf) - The EBNF grammar the parser implements
- [.NET Runtime Semantics](../dotnet-runtime-semantics.md) - How Silk constructs map onto the CLR
- [Implementation Roadmap](../../plan/) - The verticals, and which of them are built
