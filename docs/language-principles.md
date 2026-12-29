# Language Principles

Every design decision must align with these. The language specification expands on them in `docs/lang-spec/00-introduction.md`.

1. **Readability first**: syntax favors human readability over brevity or cleverness. Code should be self-explanatory, operators and keywords behave consistently and predictably, and the language design keeps nesting shallow. The hints in error messages say what Silk does and needs at that place. They never guess that somebody has another language in mind, and they recognize no words or syntax of one.
2. **.NET interoperability**: Silk compiles to valid IL. Every .NET type is usable from Silk without wrappers, Silk types are consumable from C#/F#, and standard tooling (NuGet, MSBuild, `dotnet`) works.
3. **The semantics of .NET**: a construct means what it means in .NET, and in C# where .NET leaves it open, so that Silk never surprises somebody who knows .NET. Kotlin is a reference for syntax only, and never a reason for how something behaves. Only the owner makes an exception, and it is recorded with its reason.
4. **Scoped Kotlin syntax**: these constructs are in scope: classes/structs/interfaces/objects, sealed types, properties, primary constructors and `init`, extensions, null safety, smart casts, `when`, lambdas, string templates, default and named arguments, destructuring, operator overloading, and delegation (`by`). Out of scope: DSL builders and receiver DSLs, coroutines and `suspend`, Flow and Channels (.NET has Task/async and LINQ).
5. **Explicit over implicit**: infer types only where they are obvious, allow no implicit conversions that lose data or precision, keep side effects and mutation visible at call sites, and default visibility to the most restrictive sensible option.

## Scope

Silk targets general application development, ASP.NET backends, desktop apps (WPF/MAUI/Avalonia), libraries, and tooling, with .NET 10 LTS as the minimum application target and .NET Standard 2.1 library compatibility.

**Non-goals:** DSL-heavy modeling.
