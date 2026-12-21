# Chapter 10: .NET Interoperability

This chapter specifies how Silk interoperates with the .NET ecosystem.

## 10.1 Overview

Silk compiles to .NET IL and provides seamless interoperability:

- **Consuming .NET**: Use any .NET library from Silk
- **Exposing to .NET**: Silk types are consumable from C#, F#, VB.NET

## 10.2 Importing .NET Types

### Import Syntax

```silk
import System.Collections.Generic.List
import System.Collections.Generic.Dictionary
import System.Text.StringBuilder
import System.Net.Http.HttpClient
```

### Using Imported Types

```silk
import System.Collections.Generic.List
import System.Text.StringBuilder

func Example() {
    let list = List<String>()
    list.Add("hello")
    list.Add("world")

    let sb = StringBuilder()
    sb.Append("Hello, ")
    sb.Append("World!")
    Print(sb.ToString())
}
```

## 10.3 Type Mappings

### Primitive Type Mappings

| Silk Type | .NET Type | C# Type |
|-----------|-----------|---------|
| `Int8` | `System.SByte` | `sbyte` |
| `Int16` | `System.Int16` | `short` |
| `Int32` | `System.Int32` | `int` |
| `Int64` | `System.Int64` | `long` |
| `UInt8` | `System.Byte` | `byte` |
| `UInt16` | `System.UInt16` | `ushort` |
| `UInt32` | `System.UInt32` | `uint` |
| `UInt64` | `System.UInt64` | `ulong` |
| `NInt` | `System.IntPtr` | `nint` |
| `NUInt` | `System.UIntPtr` | `nuint` |
| `Float` | `System.Single` | `float` |
| `Double` | `System.Double` | `double` |
| `Bool` | `System.Boolean` | `bool` |
| `Char` | `System.Char` | `char` |
| `String` | `System.String` | `string` |
| `Unit` | `System.Void` | `void` |
| `Any` | `System.Object` | `object` |
| `AnyObject` | `System.Object` | `object` |
| `Nothing` | (no instances) | - |

### Type Aliases

| Alias | Canonical Type | C# Equivalent |
|-------|----------------|---------------|
| `Int` | `Int32` | `int` |
| `Long` | `Int64` | `long` |
| `Byte` | `UInt8` | `byte` |

> **Note:** `NInt` and `NUInt` are platform-sized integers (32 bits on 32-bit platforms, 64 bits on 64-bit platforms). Use these for P/Invoke interop with native code.

### Collection Mappings

| Silk Type | .NET Type (`System.Collections.Generic`) |
|-----------|-------------------|
| `List<T>` | `IReadOnlyList<T>` |
| `MutableList<T>` | `List<T>` |
| `Set<T>` | `IReadOnlySet<T>` |
| `MutableSet<T>` | `HashSet<T>` |
| `Map<K, V>` | `IReadOnlyDictionary<K, V>` |
| `MutableMap<K, V>` | `Dictionary<K, V>` |
| `Array<T>` | `T[]` |

> **Rule 10.3.1:** A Silk collection type and its .NET type are the same type, so values pass between Silk and .NET code without wrapping or copying. `MutableList<Int>()` creates a .NET `List<int>`, and a C# method that returns `List<string>` returns a `MutableList<String>`. The rules are in [3.10](03-types.md#310-collection-types).

> **Rule 10.3.1.1:** Members of a collection behave as they do in .NET. In particular, `map[key]` throws `KeyNotFoundException` when the key is missing, and `list[i]` throws `ArgumentOutOfRangeException` when the index is out of range. `==` is an operator of the language, not a member, and compares contents (rule 5.5.5.1).

> **Rule 10.3.2:** .NET's other collection interfaces keep their .NET names. An `IList<T>` is neither a `List<T>` nor a `MutableList<T>`, because .NET's `IList<T>` does not extend `IReadOnlyList<T>`. Its own members can be called directly. To get a `MutableList<T>`, cast it when the object is a .NET `List<T>`, or copy it with `MutableList<T>(items)`. A read-only `List<T>` must be copied the same way for a .NET parameter that takes the class or `IList<T>`. The same goes for `ISet<T>` and `IDictionary<K, V>`. A list or map literal can be passed directly to an `IList<T>` or `IDictionary<K, V>` parameter (rule 3.13.3).

> **Rule 10.3.3:** Importing `System.Collections.Generic.List` makes `List` mean .NET's mutable class in that file, which is Silk's `MutableList`. Prefer the Silk names.

### Function Type Mappings

| Silk Type | .NET Type |
|-----------|-----------|
| `() -> Unit` | `System.Action` |
| `() -> T` | `System.Func<T>` |
| `(T) -> Unit` | `System.Action<T>` |
| `(T) -> R` | `System.Func<T, R>` |
| `(T1, T2) -> R` | `System.Func<T1, T2, R>` |
| ... | Up to 16 parameters |

## 10.4 Calling .NET Code

### Instance Methods

```silk
let list = System.Collections.Generic.List<String>()
list.Add("hello")              // Instance method
let count = list.Count         // Property
let first = list[0]            // Indexer
```

### Static Methods

```silk
let guid = System.Guid.NewGuid()
let now = System.DateTime.Now
let max = System.Math.Max(10, 20)
```

### Extension Methods (LINQ)

```silk
import System.Linq

let numbers = [1, 2, 3, 4, 5]
let sum = numbers.Sum()
let evens = numbers.Where { it % 2 == 0 }.ToList()
let doubled = numbers.Select { it * 2 }
```

### Constructors

```silk
let list = System.Collections.Generic.List<Int>()
let dict = System.Collections.Generic.Dictionary<String, Int>()
let date = System.DateTime(2024, 1, 15)
```

### Properties

```silk
let sb = System.Text.StringBuilder()
sb.Capacity = 100              // Set property
let cap = sb.Capacity          // Get property
```

### Indexers

```silk
let list = System.Collections.Generic.List<String>()
list.Add("hello")
let item = list[0]             // Get via indexer
list[0] = "world"              // Set via indexer
```

## 10.5 Exposing Silk to .NET

Silk classes and functions are accessible from C# and other .NET languages:

### Silk Code

```silk
namespace com.example

class Calculator {
    func Add(a: Int, b: Int): Int = a + b
}

func Greet(name: String): String = "Hello, $name!"
```

### C# Usage

```csharp
using Com.Example;

var calc = new Calculator();
int sum = calc.Add(2, 3);  // 5

string greeting = Program.Greet("World");
```

### Default Parameters

A literal default is visible to C#: the parameter is optional, and C# callers may omit its argument. A literal default is one of:

- a literal of type `Int8`, `Int16`, `Int`, `Long`, `UInt8`, `UInt16`, `UInt32`, `UInt64`, `Float`, `Double`, `Bool`, `Char` or `String`;
- a negated numeric literal, such as `-1` or `-0.5`;
- such a literal converted implicitly to the parameter's numeric type, such as `'a'` for an `Int` parameter (97) or `1.5f` for a `Double` parameter.

Any other default, such as an operator expression, a call, a string template or a reference to an earlier parameter, is not visible to C#, and C# callers must pass that argument.

```silk
func Now(): String = "now"

func Greet(name: String, greeting: String = "Hello", stamp: String = Now()): String =
    "$greeting, $name! ($stamp)"
```

```csharp
Program.Greet("World", stamp: "today");             // "Hello, World! (today)"
Program.Greet("World", "Hi", "today");              // "Hi, World! (today)"
```

C# writes the default into each of its calls, so a C# caller sees a changed literal default only when it is recompiled. Silk callers always evaluate the default at the time of the call (rule 4.16.3).

> **Rule 10.5.1:** A parameter with a literal default is optional to .NET callers, with the literal's value, converted to the parameter's type, as its default value. Any other parameter is required.

### Visibility Mapping

| Silk | .NET |
|------|------|
| `public` | `public` |
| `internal` | `internal` |
| `protected` | `protected` |
| `private` | `private` |

### Properties

Silk properties become .NET properties:

```silk
class Person(let Name: String, var Age: Int)
```

```csharp
// C# usage
var p = new Person("Alice", 30);
string name = p.Name;  // Property getter
p.Age = 31;            // Property setter
```

## 10.6 Nullability Interop

### Reading .NET Nullability Annotations

C# records nullable reference types as `[NullableContext]` and `[Nullable]` metadata on otherwise unchanged signatures. Silk reads that metadata:

| .NET declaration | Silk type |
|------------------|-----------|
| `string?` in nullable-enabled code | `String?` |
| `string` in nullable-enabled code | `String` |
| `string` in nullable-oblivious code (no annotations) | `String!` (platform type) |
| `int?` (`System.Nullable<int>`) | `Int?` |

```silk
// C# (nullable enabled): string? GetNickname()
let nickname: String? = person.GetNickname()

// C# (nullable enabled): string GetName()
let name: String = person.GetName()

// C# (nullable oblivious): string GetValue()
let value = person.GetValue()  // Platform type String!
```

> **Rule 10.1:** A .NET reference type's nullability comes from its `[Nullable]`/`[NullableContext]` metadata. Oblivious or missing metadata produces a platform type.

The flow-analysis attributes `[MaybeNull]`, `[NotNull]`, `[AllowNull]` and `[NotNullWhen]` refine a member's contract but are not part of its type. How Silk uses them is not yet specified.

### Emitting Nullability

Silk emits the same nullable metadata as C#, so C# callers see Silk's nullability:

```silk
func Process(name: String, nickname: String?, count: Int?): String?
```

```csharp
// As seen from C#
string? Process(string name, string? nickname, int? count)
```

- `String` and `String?` both compile to `string`. The difference is recorded in `[Nullable]` metadata.
- `Int?` compiles to the separate type `System.Nullable<int>`, as in C#.

See [.NET Runtime Semantics §10.4](../dotnet-runtime-semantics.md#104-nullability-metadata) for the encoding.

## 10.7 Async/Await

> **Future Feature:** Async/await support is planned but not yet specified. This section is a placeholder.

Silk will provide seamless interoperability with .NET's `Task<T>` and `async`/`await` patterns. The exact syntax and semantics are to be determined.

## 10.8 Exception Handling

### Catching .NET Exceptions

```silk
import System.FormatException
import System.IO.IOException

try {
    RiskyOperation()
} catch (e: FormatException) {
    Print("Format error: ${e.Message}")
} catch (e: IOException) {
    Print("IO error: ${e.Message}")
} catch (e: Exception) {
    Print("Unknown error: ${e.Message}")
}
```

### Throwing Exceptions

```silk
func Validate(input: String) {
    if input.IsEmpty() {
        throw System.ArgumentException("Input cannot be empty", "input")
    }
}
```

### Exception Hierarchy

Silk uses the .NET exception hierarchy:
- `System.Exception` - base class
- `System.SystemException` - system exceptions
- `System.ApplicationException` - application exceptions

## 10.9 Attributes

### Using .NET Attributes

```silk
@System.Serializable
class User(let Name: String, let Age: Int)

@System.Obsolete("Use NewMethod instead")
func OldMethod() { }

@System.Runtime.CompilerServices.MethodImpl(
    System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining
)
func FastMethod() { }
```

### Attribute Targets

```silk
@file:System.Runtime.CompilerServices.InternalsVisibleTo("Tests")

class MyClass {
    @field:System.NonSerialized
    let TransientData: String = ""

    @get:System.ComponentModel.Description("The name property")
    let Name: String = ""
}
```

### Common Attribute Mappings

| Silk Annotation | .NET Attribute |
|-----------------|----------------|
| `@Deprecated("msg")` | `[Obsolete("msg")]` |
| `@Target(...)` | `[AttributeUsage(...)]` |

## 10.10 Events

### Subscribing to Events

```silk
let button = System.Windows.Forms.Button()
button.Click += { sender, args ->
    Print("Button clicked!")
}
```

### Unsubscribing

```silk
let handler = EventHandler { sender, args ->
    Print("Clicked")
}
button.Click += handler
// Later:
button.Click -= handler
```

## 10.11 Generics Interop

### Using .NET Generic Types

```silk
let list = System.Collections.Generic.List<String>()
let dict = System.Collections.Generic.Dictionary<String, Int>()
```

### Constraints

Silk constraints map to .NET constraints:

```silk
func Use<T : IDisposable>(resource: T, action: (T) -> Unit) {
    try {
        action(resource)
    } finally {
        resource.Dispose()
    }
}
```

> **Rule 10.11.1:** The `AnyObject` constraint is .NET's `class` constraint, in both directions: a C# `where T : class` is read as `T : AnyObject`, and `where T : class?` as `T : AnyObject?`. A `class` constraint without nullability metadata accepts both nullable and non-nullable reference types.

> **Rule 10.11.2:** Used as a type, `AnyObject` compiles to `object`. A C# `object` is therefore read as `Any`, except as the type argument for a parameter with the `class` constraint, where it is read as `AnyObject`: `WeakReference<object>` is a `WeakReference<AnyObject>`. C# code can pass a boxed value where Silk declares `AnyObject`. Two overloads that differ only in `Any` and `AnyObject` have the same .NET signature, which is an error.

### Variance

.NET variance annotations are respected:

```silk
// IEnumerable<out T> in .NET is covariant
let strings: IEnumerable<String> = ["a", "b"]
let objects: IEnumerable<Any> = strings  // OK, covariant
```

## 10.12 Value Types

### .NET Structs

.NET value types (structs) work in Silk:

```silk
let point = System.Drawing.Point(10, 20)
let guid = System.Guid.NewGuid()
let span = System.TimeSpan.FromHours(2.0)
```

A `let` local that holds a .NET struct never changes. When neither a method nor its struct is marked `readonly`, the method can still be called on it, but runs on a copy ([Rule 4.4.3](04-declarations.md)).

### Boxing

Value types are automatically boxed when needed:

```silk
let point = System.Drawing.Point(10, 20)
let obj: Any = point  // Boxing occurs
```

## 10.13 Delegates

### Using .NET Delegates

```silk
let comparison = System.Comparison<Int> { a, b -> a.CompareTo(b) }
list.Sort(comparison)

let action = System.Action { Print("Hello") }
action.Invoke()
```

### Creating Delegate Instances

```silk
let handler = System.EventHandler { sender, args ->
    Print("Event received from $sender")
}
```

## 10.14 NuGet Packages

### Referencing Packages

Silk projects can reference NuGet packages through the project file:

```xml
<ItemGroup>
    <PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
    <PackageReference Include="Microsoft.Extensions.Logging" Version="8.0.0" />
</ItemGroup>
```

### Using Package Types

```silk
import Newtonsoft.Json.JsonConvert

struct User(let Name: String, let Age: Int)

func Serialize(user: User): String = JsonConvert.SerializeObject(user)
func Deserialize(json: String): User = JsonConvert.DeserializeObject<User>(json)
```

## 10.15 Best Practices

### Prefer Silk Idioms

```silk
// Prefer Silk's literals and collection types over the .NET names
let list = [1, 2, 3]                                // Good
let list2 = MutableList<Int>()                      // Good
let list3 = System.Collections.Generic.List<Int>()  // Same type as list2, but verbose

// Use Silk's null safety
let name: String? = obj.GetName()?.Trim()
```

### Handle Platform Types Explicitly

```silk
// Make platform types explicit
let result: String = NetMethod() ?: ""  // Handle null
let result: String? = NetMethod()        // Or accept nullable
```

### Use Extension Functions for .NET APIs

```silk
// Wrap .NET APIs with Silk-style extensions
func StringBuilder.Append(value: Any): StringBuilder {
    self.Append(value)
    return self
}
```
