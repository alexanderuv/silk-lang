# Silk

Silk is a statically-typed programming language for .NET. It takes Kotlin's expressive syntax and Swift's clarity and safety-first design, and compiles them to ordinary .NET assemblies.

```silk
struct Point(let X: Int, let Y: Int)

func Describe(p: Point): String = when {
    p.X == 0 && p.Y == 0 -> "origin"
    else -> "(${p.X}, ${p.Y})"
}

func Main() {
    Print(Describe(Point(3, 4)))
}
```

> **Status:** early development. Silk is built one language feature at a time, so the compiler does not support everything shown here or in the specification yet. See the [roadmap](plan/README.md) for what works today.

## Documentation

| Document | What it covers |
|----------|----------------|
| [Language Specification](docs/lang-spec/README.md) | Syntax and semantics: types, declarations, expressions, null safety, generics, operators, interop |
| [Grammar (`silk.ebnf`)](grammar/silk.ebnf) | The authoritative EBNF grammar; the spec's grammar chapter is a readable excerpt |
| [.NET Runtime Semantics](docs/dotnet-runtime-semantics.md) | How Silk constructs map onto CLR types, value/reference semantics, and IL |
| [Roadmap](plan/README.md) | Current state and the vertical slices still to build, each tracked as a GitHub issue |
| [CONTEXT.md](CONTEXT.md) | Glossary of compiler-internal terms |

## Building

Requires the .NET 10 SDK.

```bash
dotnet build
dotnet test

# Compile and run a Silk program
dotnet run --project src/Silk.Cli -- hello.silk -o out/hello.dll
dotnet out/hello.dll
```

## Repository Layout

```text
src/Silk.Compiler/   Lexer, parser, binder, IL emitter
src/Silk.Cli/        `silk` command-line driver
tests/               Unit tests (Silk.Compiler.Tests), end-to-end tests (Silk.Integration.Tests) and their shared harness (Silk.Testing)
docs/                Language specification and runtime-semantics notes
grammar/             Authoritative grammar
plan/                Roadmap (index of vertical issues)
```

## License

Silk is available under the [MIT License](LICENSE).
