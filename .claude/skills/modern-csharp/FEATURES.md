# C# 13/14 syntax

Every example compiles on `net10.0` in context.

```csharp
// Extension members (C# 14): properties, static members and operators, not just methods.
public static class Extensions
{
    extension<T>(IEnumerable<T> source)            // instance: tokens.IsEmpty
    {
        public bool IsEmpty => !source.Any();
    }

    extension(string)                              // static: string.IsAsciiIdentifier(s)
    {
        public static bool IsAsciiIdentifier(string s) =>
            s.Length > 0 && !char.IsAsciiDigit(s[0]) && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
    }
}

// field keyword (C# 14). The initializer sets the backing field without running the setter.
public string Name { get; set => field = value?.Trim() ?? throw new ArgumentNullException(nameof(value)); } = "";
public List<string> Tags => field ??= [];

// Null-conditional assignment (C# 14). The right-hand side runs only if the receiver is non-null.
// ++ and -- are not allowed.
customer?.Order = GetCurrentOrder();
counters?["hits"] += 1;

// Implicit span conversions (C# 14): arrays and strings reach span extensions directly.
int i = words.IndexOf("b");                         // words is string[]
bool hit = "a;b".ContainsAny(separators);           // separators is SearchValues<char>

// Lambda parameter modifiers without types (C# 14).
delegate bool TryParse<T>(string text, out T result);
TryParse<int> parse = (text, out result) => int.TryParse(text, out result);

// nameof with unbound generics (C# 14).
nameof(List<>);              // "List"
nameof(Dictionary<,>.Count); // "Count"

// In-place compound operators (C# 14). Only for types where mutation is the real semantics.
public sealed class Accumulator
{
    public int Total { get; private set; }
    public void operator +=(int value) => Total += value;
    public void operator ++() => Total++;
}

// Partial constructors and events (C# 14), mainly for source generators.
public partial ViewModel(int id);                    // defining declaration
public partial ViewModel(int id) { Id = id; }        // implementing; only it may call this()/base()

// params collections (C# 13): no array allocation at the call site.
public static int Sum(params ReadOnlySpan<int> values) { /* ... */ }

// Lock (C# 13): keep the field typed as Lock.
private readonly Lock _gate = new();
lock (_gate) { /* ... */ }

// Partial properties (C# 13), e.g. a generated regex.
[GeneratedRegex(@"^\d+$")]
public static partial Regex Digits { get; }

// ^ in object initializers (C# 13).
var b = new Buffer { Data = { [^1] = 0 } };
```

C# 13 also added `ref` / `ref struct` locals in async methods and iterators (they can't cross an `await` or `yield`), the `where T : allows ref struct` constraint, interfaces on `ref struct` types, and `[OverloadResolutionPriority(n)]` for steering callers to a new overload.
