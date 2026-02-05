# Chapter 0: Introduction

## Overview

Silk is a statically-typed programming language for the .NET platform, drawing inspiration from both Kotlin and Swift. It combines Kotlin's expressive syntax with Swift's clarity and safety-first philosophy, adapted for .NET semantics. Silk compiles to .NET IL (Intermediate Language) and interoperates seamlessly with the .NET ecosystem.

## Design Goals

### 1. Readability-First

Silk syntax prioritizes human readability over brevity or cleverness.

- Code is self-explanatory without requiring deep language knowledge
- Syntax resembles natural language patterns where practical
- Operators and keywords have consistent, predictable behavior
- Nesting depth is minimized through language design choices

### 2. .NET Interoperability

Silk compiles to valid .NET IL and interoperates seamlessly with the .NET ecosystem.

- All .NET types are usable from Silk without wrappers or adapters
- Silk types are consumable from C#, F#, and other .NET languages
- Standard .NET tooling (NuGet, MSBuild, dotnet CLI) works with Silk projects
- Platform-specific APIs (ASP.NET, MAUI, etc.) are accessible

### 3. Modern Language Features

Silk adopts proven language constructs from Kotlin and Swift, adapted for .NET semantics.

**Included features (inspired by Kotlin and/or Swift):**
- Classes, structs, interfaces, objects, sealed classes/interfaces
- Properties with custom getters/setters
- Primary constructors and init blocks
- Extension functions and properties
- Null safety with nullable types (`?`) and safe calls (`?.`, `?:`)
- Smart casts and type checking (`is`, `as`, `as?`)
- When expressions (pattern matching)
- Lambda expressions and higher-order functions
- String templates
- Default and labeled arguments
- Argument labels (Swift-style, maps to parameter name for interop)
- Destructuring declarations
- Operator overloading

**Explicitly excluded:**
- DSL builders and receiver-based DSL syntax
- Coroutines and suspend functions (beyond .NET async/await mapping)
- Flow and Channel APIs

### 4. Explicit Over Implicit

Silk favors explicit declarations over implicit behavior where ambiguity could arise.

- Type inference is permitted where types are obvious from context
- Implicit conversions do not lose data or precision
- Side effects are visible at call sites (no hidden mutability)
- Visibility defaults to the most restrictive sensible option

## Language Inspirations

Silk is not a clone of any single language, but rather a synthesis of ideas from modern languages adapted for .NET:

### From Kotlin
- Primary constructors and `init` blocks
- Data classes and sealed class hierarchies
- Extension functions and properties
- Null safety operators (`?.`, `?:`)
- `when` expressions
- Contracts for compiler guarantees and smart casts

### From Swift
- Clear distinction between value and reference semantics
- Trailing closure syntax
- Strong emphasis on optionals and safe unwrapping
- Computed properties with explicit `get`/`set`
- Argument labels for call-site clarity

### Comparison with Source Languages

| Aspect | Kotlin | Swift | Silk |
|--------|--------|-------|------|
| Runtime | JVM | Apple platforms / LLVM | .NET CLR |
| Generics | Type erasure | Reified | Reified |
| Async | Coroutines/suspend | async/await | TBD |
| Null handling | `?` / `?.` / `?:` | Optionals / `?` / `??` | `?` / `?.` / `?:` |
| Interop | Java | Objective-C / C | C# / F# / .NET |

## Relationship to .NET

Silk is a first-class .NET language:

- Compiles to standard .NET assemblies
- References any .NET library via NuGet
- Exports types consumable by C#, F#, VB.NET
- Supports .NET 8.0+ (LTS releases)
- Compatible with .NET Standard 2.1 for library development

## Target Use Cases

- General-purpose application development
- Web backends (ASP.NET Core)
- Desktop applications (WPF, MAUI, Avalonia)
- Libraries and frameworks
- Scripting and tooling

## Non-Goals

- Systems programming (use Rust or C++)
- Real-time applications requiring deterministic GC
- DSL-heavy domain modeling (use F# or dedicated DSL tooling)
- Async-first architectures beyond .NET's Task model

## Notation Conventions

### EBNF Grammar Notation

This specification uses Extended Backus-Naur Form (EBNF) for grammar rules:

| Notation | Meaning |
|----------|---------|
| `=` | Definition |
| `\|` | Alternative |
| `( )` | Grouping |
| `[ ]` | Optional (0 or 1) |
| `{ }` | Repetition (0 or more) |
| `" "` | Terminal string |
| `' '` | Terminal string (alternative) |
| `(* *)` | Comment |
| `-` | Exception |

**Example:**
```ebnf
identifier = letter { letter | digit | "_" } ;
letter = "a" | "b" | ... | "z" | "A" | "B" | ... | "Z" ;
digit = "0" | "1" | ... | "9" ;
```

### Semantic Rules

Semantic rules are presented as numbered prose, often with accompanying examples:

> **Rule X.Y:** A variable declared with `let` is immutable and cannot be reassigned after initialization.

```silk
let x = 10
x = 20  // Error: let cannot be reassigned
```

### Type Notation

Type relationships use standard notation:

| Notation | Meaning |
|----------|---------|
| `T <: U` | T is a subtype of U |
| `T :> U` | T is a supertype of U |
| `T = U` | T and U are the same type |
| `T?` | Nullable type |
| `(A) -> B` | Function type |

## Document Conventions

Throughout this specification:

- `monospace` indicates code, keywords, operators, or identifiers
- *Italics* introduce technical terms on first use
- **Bold** provides emphasis
- Code blocks show Silk source code
- IL blocks show generated .NET IL where relevant
