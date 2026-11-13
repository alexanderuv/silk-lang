# Silk Grammar

This directory contains the authoritative grammar specification for the Silk compiler.

## Files

- `silk.ebnf` - Complete EBNF grammar for the Silk language

## Purpose

This grammar is the **single source of truth** for the compiler implementation. The grammar fragments in `docs/lang-spec/` are for human documentation and may lag behind this file.

When implementing parser components, always reference `silk.ebnf` rather than the documentation chapters.

## Key Differences from Documentation

The grammar incorporates design decisions from `docs/dotnet-runtime-semantics.md`:

| Feature | Documentation | This Grammar |
|---------|---------------|--------------|
| Function keyword | `fun` (Kotlin-style) | `func` |
| Package directive | `package` | `namespace` |
| Stack-only types | N/A | `local struct` |
| Mutating methods | N/A | `mutating` modifier |
| Parameter passing | N/A | `ref` and `mutating` type modifiers (`x: ref Int`) |
| Stack allocation | N/A | `stackalloc` expression |

## Updating the Grammar

When modifying the language:

1. Update `silk.ebnf` first
2. Update the corresponding documentation chapters
3. Update the grammar excerpt in `docs/lang-spec/02-grammar.md` to stay in sync
