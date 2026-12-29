# Silk Roadmap

Silk is built in **verticals**. A vertical is one language capability taken through every phase of the compiler, up to a program that runs. [workflow.md](../docs/agents/workflow.md) says when one is done.

Each vertical is a GitHub issue labelled [`vertical`](https://github.com/alexanderuv/silk-lang/issues?q=label%3Avertical), with its scope, a program that has to run, and what the parser and the grammar still lack. This file says which verticals there are, in what order, and what works today.

## Verticals

| # | Vertical | Issue | Depends on |
|---|----------|-------|------------|
| V1 | Core: primitives, operators, and functions | [#2](https://github.com/alexanderuv/silk-lang/issues/2) | none |
| V2 | Control flow | [#3](https://github.com/alexanderuv/silk-lang/issues/3) | V1 |
| V3 | Functions: named arguments, defaults, overloading (varargs moved to V14) | [#4](https://github.com/alexanderuv/silk-lang/issues/4) | V2 |
| V4 | Consuming .NET: imports, BCL types, and members | [#5](https://github.com/alexanderuv/silk-lang/issues/5) | V3 |
| V5 | Structs | [#6](https://github.com/alexanderuv/silk-lang/issues/6) | V4 |
| V6 | Classes and properties | [#7](https://github.com/alexanderuv/silk-lang/issues/7) | V5 |
| V7 | Inheritance and interfaces | [#8](https://github.com/alexanderuv/silk-lang/issues/8) | V6 |
| V8 | Null safety | [#9](https://github.com/alexanderuv/silk-lang/issues/9) | V7 |
| V9 | Error handling | [#10](https://github.com/alexanderuv/silk-lang/issues/10) | V4, V7, V8 |
| V10 | Generics | [#11](https://github.com/alexanderuv/silk-lang/issues/11) | V8, V9 |
| V11 | Lambdas and higher-order functions | [#12](https://github.com/alexanderuv/silk-lang/issues/12) | V10 |
| V12 | Sealed types, enums, and objects | [#13](https://github.com/alexanderuv/silk-lang/issues/13) | V10 |
| V13 | Extensions | [#14](https://github.com/alexanderuv/silk-lang/issues/14) | V10 |
| V14 | Standard library | [#15](https://github.com/alexanderuv/silk-lang/issues/15) | V11, V13 |
| V15 | Operators, subscripts, and destructuring | [#16](https://github.com/alexanderuv/silk-lang/issues/16) | V8, V10 |
| V16 | Delegation | [#17](https://github.com/alexanderuv/silk-lang/issues/17) | V11 |
| V17 | Exposing Silk to .NET: public API, attributes, async | [#18](https://github.com/alexanderuv/silk-lang/issues/18) | V7, V11 |
| V18 | Low-level value semantics: ref, local struct, stackalloc | [#19](https://github.com/alexanderuv/silk-lang/issues/19) | V5 |
| V19 | Multi-file projects and build integration | [#20](https://github.com/alexanderuv/silk-lang/issues/20) | V4 |
| V20 | Editor support (LSP) | [#21](https://github.com/alexanderuv/silk-lang/issues/21) | V19 |

V18 and V19 depend on less than their position suggests; pull them forward whenever they become useful.

### Grammar decisions

Three pieces of syntax are undecided, because the parser and `grammar/silk.ebnf` each have their own. The vertical that needs each one first settles it:

| Decision | Vertical |
|----------|----------|
| Enum syntax | V12 |
| Subscript return-type syntax | V15 |
| `stackalloc` syntax | V18 |

## Current State

V1 to V8 are built. V9 works too, but its issue is still open. This is what you can write now:

- **V1, core:** functions, `let` and `var`, numbers, strings with templates such as `"$name"`, and operators.
- **V2, control flow:** `if` and `when`, also as values, `while`, `do-while`, `for` over a range of integers, and `break` and `continue` with labels.
- **V3, functions:** overloads, default values and named arguments, and the ternary `c ? a : b`.
- **V4, .NET:** imports, and the types of .NET with their constructors, methods, properties, fields and indexers, such as `StringBuilder().Append("a")` and `Int.TryParse("5", &n)`.
- **V5, structs:** `struct Point(let X: Int, var Y: Int)` with methods, comparison by value, `Copy` and a readable text.
- **V6, classes:** constructors and `init` blocks, properties with accessors, nested types, visibility, and properties at the top level.
- **V7, inheritance:** base classes and interfaces, Silk's own and those of .NET, default members, `super`, and `is` and `as`.
- **V8, null safety:** `String?` and `Int?`, `?.`, `??`, `!!`, `as?`, and smart casts after a test.
- **V9, error handling:** `try`, `catch` and `finally`, also as a value, `throw`, and functions that return `Nothing`.

Being worked on: the last bugs of [V9](https://github.com/alexanderuv/silk-lang/issues/10), and the [architecture review](https://github.com/alexanderuv/silk-lang/issues/932), which has to be done before V10 starts.

What you will miss first:

- Generic types, so there are no lists or maps, and a program can use an array that .NET returns but not create one (V10).
- Lambdas (V11).
- Enums of your own (V12).
- `for` over anything but a range (V14).
- A program of more than one file (V19).

Using something that isn't built is a compile error. Some say "not yet supported", and others are ordinary syntax errors, because the parser doesn't know the feature yet.

## Architecture

```
.silk source
  → Lexer      (src/Silk.Compiler/Lexer)       tokens
  → Parser     (src/Silk.Compiler/Syntax)      syntax tree, recovery from syntax errors
  → Binder     (src/Silk.Compiler/Binding)     names and types → bound tree
  → Lowerer    (src/Silk.Compiler/Lowering)    the same program in fewer, simpler constructs
  → Flow       (src/Silk.Compiler/Analysis)    reachability, and what is assigned where
  → Emitter    (src/Silk.Compiler/Emit)        IL → assembly in memory
  → Output     (src/Silk.Compiler)             files on disk for the CLI, memory for the tests
```

| Aspect | Choice |
|--------|--------|
| Host language | C# 14 on .NET 10 |
| IL emission | `System.Reflection.Metadata` (no external dependencies) |
| Tests | xUnit: per-phase unit tests plus end-to-end tests that execute the output |
| Language target | .NET 10 for applications; .NET Standard 2.1 for libraries, not built yet (V17) |
