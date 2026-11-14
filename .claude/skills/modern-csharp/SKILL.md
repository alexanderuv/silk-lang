---
name: modern-csharp
description: Idiomatic, modern C# 14 on .NET 10, covering current language features, the BCL APIs that replace older idioms, and the performance patterns the .NET 10 JIT rewards. Use when writing, reviewing or refactoring C# code, choosing between an old and a new idiom, or tuning a hot path.
---

# Modern C# (C# 14 / .NET 10)

`net10.0` defaults to C# 14, so don't pin an older `LangVersion`. Choose a newer idiom when it reads more clearly or measurably runs faster, not just because it is newer. Syntax for the C# 13/14 features is in [FEATURES.md](FEATURES.md). Hot paths, which must be measured before they are changed, are covered in [PERFORMANCE.md](PERFORMANCE.md).

## Rules

- **Nullable is on.** Fix warnings at the source rather than with `!`, `#nullable disable` or suppressions. Annotate instead: `[NotNullWhen(true)]` and `[MaybeNullWhen(false)]` on `Try` methods, and `[MemberNotNull]` on helper methods that set fields.
- **Make classes `sealed`** unless the class is designed for inheritance.
- **Pick the type kind by semantics.** Use `record` for value-defined data, a class for anything with identity (nodes, symbols, services), and `readonly record struct` for small immutable values.
- **Primary constructor parameters are mutable captures.** For a value that must not change, copy it once into a get-only property or `readonly` field (`public Expr Left { get; } = left;`). Don't also use the raw parameter (CS9124).
- **Use `field`** instead of a hand-written backing field when one accessor needs logic.
- **Write new extensions as `extension` blocks.** Leave existing `this` methods alone. Don't extend a class or struct you own; add the member to it instead. Extending an enum or a constructed generic (`IEnumerable<Token>`) is fine.
- **Use guard helpers**: `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrEmpty`, `ArgumentOutOfRangeException.ThrowIfNegative` / `ThrowIfGreaterThan`. Mark impossible branches with `throw new UnreachableException()`.
- **Use collection expressions** (`[]`, `[a, b]`, `[.. xs, .. ys]`) for every collection except dictionaries, and except a collection you pre-size before filling it (`new List<T>(n)`).
- **Variadic APIs take `params ReadOnlySpan<T>`.**
- **Return `IReadOnlyList<T>` / `ImmutableArray<T>`; accept `IEnumerable<T>` / `ReadOnlySpan<T>`.**
- **`default(ImmutableArray<T>)` is not empty.** Check `IsDefaultOrEmpty`.
- **Do one lookup per dictionary operation**: `TryGetValue`, `TryAdd` or `GetValueOrDefault`, never `ContainsKey` followed by the indexer. Store static read-only tables as `FrozenDictionary` / `FrozenSet`.
- **Prefer patterns to casts**: switch expressions and patterns over `if` chains, and `is null` / `is not null` over `== null`.
- **Use null-conditional assignment** (`a?.B = c;`) only when skipping the assignment on null is intended.
- **Pass `StringComparison` explicitly.** Use `Ordinal` for identifiers, keywords and paths.
- **Format invariant text** with `string.Create(CultureInfo.InvariantCulture, $"...")`.
- **Use raw string literals** for multi-line text.
- **Scan text as spans.** Take `ReadOnlySpan<char>` and slice it instead of calling `Substring`. Arrays and strings now convert to spans implicitly, so span extensions apply without `.AsSpan()`. An instance method with the same name still wins, though: `str.Split(',')` is `string.Split`, so keep `.AsSpan()` there.
- **Lock on `System.Threading.Lock`** (`private readonly Lock _gate = new();`), and never cast it to `object`.
- **Keep async code async.** No `async void`, `.Result` or `.Wait()`. Thread a `CancellationToken` through every call, use `ConfigureAwait(false)` in library code, and inject `TimeProvider` for time.
- **LINQ over `IAsyncEnumerable` is built in** on .NET 10. Drop the `System.Linq.Async` package.

## Legacy → modern

| Instead of | Write |
| --- | --- |
| `new List<T>()`, `Array.Empty<T>()` | `[]` |
| `if (x == null) throw new ArgumentNullException(...)` | `ArgumentNullException.ThrowIfNull(x)` |
| backing field + property with validation | `set => field = Check(value);` |
| `IndexOfAny(new[] { ',', ';' })` | `static readonly SearchValues<char>` |
| `GroupBy(k)` only to count | `CountBy(k)` (yields `KeyValuePair<K, int>`) |
| `Select((v, i) => (i, v))` | `Index()` |
| `GroupJoin` + `SelectMany` + `DefaultIfEmpty` | `LeftJoin` / `RightJoin` |
| `OrderBy(_ => Random.Shared.Next())` | `Shuffle()` |
| `WhenAny` loop over remaining tasks | `await foreach (var t in Task.WhenEach(tasks))` |
| `"\u001b"` | `"\e"` |
| `BitConverter.ToString(b).Replace("-", "").ToLower()` | `Convert.ToHexStringLower(b)` |
| `Guid.NewGuid()` as a sortable key | `Guid.CreateVersion7()` |

## C# 13/14 traps

- **`field` is a keyword inside accessors.** Write an existing member named `field` as `this.field` or `@field`.
- **No type or alias may be named `extension`.**
- **Span conversions change overload resolution.** An array argument may now bind to a span overload. A covariant array (`object[] a = new string[1]`) reaching a `Span<T>` overload throws `ArrayTypeMismatchException`, and so does `.AsSpan()` on it. Pin the overload with `.AsEnumerable()` or an explicit `(ReadOnlySpan<T>)` cast.

## Checking a snippet

`dotnet run probe.cs` runs a single file with no project. Add `#:package Name@1.2.3` or `#:property LangVersion=preview` at the top as needed. Keep probes out of the repo.
