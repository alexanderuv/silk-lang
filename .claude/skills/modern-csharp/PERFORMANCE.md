# Performance on .NET 10

Profile first, then benchmark the hot path (BenchmarkDotNet with `[MemoryDiagnoser]`). Off the hot path, the clearest code wins.

## Let the JIT work

- **Stack allocation.** Small fixed-size arrays and delegates that don't escape are stack-allocated. Escaping means being stored in a field, returned, captured, or passed to a method that isn't inlined. Keep scratch arrays local and helpers inlinable. Closure objects are still heap-allocated, so use `static` lambdas on hot paths.
- **`sealed` types** let the JIT devirtualize calls and make type checks cheap.
- **Small `readonly` structs** passed by value stay in registers.
- **Loops.** Simple counted loops over a span or array (`i < span.Length`) drop bounds checks and unroll. Array enumeration through `IEnumerable<T>` is now devirtualized, but the concrete array or span is still the cheapest.

## Idioms

```csharp
// Split and slice spans, with no strings allocated.
foreach (Range r in line.Split(','))
    if (!line[r].Trim().IsEmpty) count++;

// stackalloc with a pooled fallback. Constant size, ≤ ~1 KB, never inside a loop.
char[]? rented = null;
Span<char> buf = length <= 256 ? stackalloc char[256] : (rented = ArrayPool<char>.Shared.Rent(length));
try { /* use buf[..length] */ }
finally { if (rented is not null) ArrayPool<char>.Shared.Return(rented); }

// Build search and format objects once.
static readonly SearchValues<char> Delimiters = SearchValues.Create(",;|");
static readonly SearchValues<string> Reserved = SearchValues.Create(["class", "struct"], StringComparison.Ordinal);
static readonly CompositeFormat Fmt = CompositeFormat.Parse(runtimeFormat);
static readonly FrozenDictionary<string, TokenKind> Keywords = source.ToFrozenDictionary(StringComparer.Ordinal);

// One hash lookup to insert or update. The ref is invalid once the dictionary changes.
CollectionsMarshal.GetValueRefOrAddDefault(counts, key, out _)++;

// Span keys against a string-keyed dictionary, with no allocation.
var lookup = counts.GetAlternateLookup<ReadOnlySpan<char>>();
lookup.TryGetValue(line[r], out var n);

// A fixed-size buffer inside a struct, usable as a span.
[InlineArray(4)] public struct Buffer4<T> { private T _element0; }
```

- Interpolation into `StringBuilder.Append($"...")` or `span.TryWrite($"...", out n)` formats in place, with no intermediate string. Use `"..."u8` and `Utf8.TryWrite` for UTF-8 output.
- `CollectionsMarshal.AsSpan(list)` exposes the list's storage. Don't resize the list while you hold the span.
- Pre-size collections: `new List<T>(n)`, and `ImmutableArray.CreateBuilder<T>(n)` + `MoveToImmutable()`, which requires exactly `n` items.
- Use `ImmutableArray<T>` rather than `ImmutableList<T>` for build-once data.
- In hot loops, write a loop over the span instead of LINQ. Materialize once (`ToArray`, `ToFrozenSet`) when the result is enumerated more than once.
- Use `ValueTask` only for hot, usually-synchronous methods, and await it exactly once.

## Newer BCL APIs

| API | Since |
| --- | --- |
| `FrozenDictionary` / `FrozenSet`, `SearchValues<char>`, `TimeProvider`, `Random.Shared.Shuffle` / `GetItems`, `ThrowIfNegative` / `ThrowIfZero` | .NET 8 |
| `Lock`, `SearchValues<string>`, `GetAlternateLookup`, `OrderedDictionary<K,V>`, `Task.WhenEach`, `CountBy` / `AggregateBy` / `Index`, `Base64Url`, `Convert.ToHexStringLower`, `Guid.CreateVersion7`, `MemoryExtensions.Split` | .NET 9 |
| `LeftJoin` / `RightJoin` / `Shuffle` / `Enumerable.Sequence`, built-in `AsyncEnumerable`, `OrderedDictionary.TryAdd(k, v, out index)`, `CompareOptions.NumericOrdering`, UTF-8 `Convert.FromHexString(ReadOnlySpan<byte>)`, `JsonSerializerOptions.Strict`, async `ZipFile` / `ZipArchive` APIs | .NET 10 |
