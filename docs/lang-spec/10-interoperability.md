# Chapter 10: .NET Interoperability

This chapter specifies how Silk interoperates with the .NET ecosystem.

## 10.1 Overview

Silk compiles to .NET IL and provides seamless interoperability:

- **Consuming .NET**: Use any .NET library from Silk
- **Exposing to .NET**: Silk types are consumable from C#, F#, VB.NET

## 10.2 Importing .NET Types

### Import Syntax

```silk
import System.Text   // every type in the namespace
import System.Collections.Generic.List
import System.Collections.Generic.Dictionary
import System.Text.StringBuilder
import System.Net.Http.HttpClient
```

The types of the namespace `System`, such as `Math` and `Exception`, need no import. The rules are in [4.1](04-declarations.md#41-namespaces-and-imports).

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
| `Nothing` | `System.Void`, with `[DoesNotReturn]` on the method | `void` |

### Type Aliases

| Alias | Canonical Type | C# Equivalent |
|-------|----------------|---------------|
| `Int` | `Int32` | `int` |
| `Long` | `Int64` | `long` |
| `Byte` | `UInt8` | `byte` |

> **Note:** `NInt` and `NUInt` are platform-sized integers (32 bits on 32-bit platforms, 64 bits on 64-bit platforms). Use these for P/Invoke interop with native code.

> **Rule 10.3.0:** A Silk primitive type has the members of its .NET type, and they behave as in .NET: `Int.MaxValue`, `"abc".Length`, `Int.Parse("42")`. So `true.ToString()` is `True`, and `ToString()` and `Parse` on `Float` and `Double` use the current culture. For Silk's own text form, use a template: `"$x"`. The numeric types also have Silk's conversion members ([rule 3.8.3](03-types.md#33-type-compatibility)).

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

### By-Reference Arguments

```silk
let text = "5"
var n: Int
if Int.TryParse(text, &n) {    // n is an 'out' argument
    Print(n)
}
```

### Rules for .NET Members

> **Rule 10.4.1:** The last parameter of a .NET method or constructor is a `vararg` parameter ([rule 4.18](04b-functions.md#vararg-parameters)) when C# declares it as `params T[]` or `params ReadOnlySpan<T>`. The type of each argument is `T`.
>
> - An array for such a parameter needs `*`, as in Silk: `Path.Combine(*parts)`. C# passes an array without a marker. In Silk, `String.Format("{0}", xs)` always formats `xs` as one value.
> - The method receives the array itself, as in C#, so a method with `params T[]` could change it.
> - For a `params ReadOnlySpan<T>`, `*` accepts an array, which is passed as a span over it, or a `ReadOnlySpan<T>` or `Span<T>` with exactly that `T`. For a `params T[]`, a span is converted first, with `ToArray()`.
> - When overloads are still tied after step 5 of [overload resolution](04b-functions.md#overload-resolution), those with a `params ReadOnlySpan<T>` win over those with a `params T[]`, because they need no array on the heap.
> - A `params` parameter of any other type, such as `params IEnumerable<T>`, is an ordinary parameter of that type. So is a `params` parameter of an indexer, because a subscript has no `vararg`.
> - A `params ReadOnlySpan<T>` parameter counts as a `ReadOnlySpan<T>`, not as an `Array<T>`, when parameter types are compared (rules 4.9.1 and 4.17.1). An override declares it as an ordinary parameter of that type, because a Silk `vararg` is an array in .NET (rule 10.5.1.1). For a call, the parameter stays `vararg` through the overriding type too, so it takes separate arguments, as in C#, and an existing span needs `*`.

> **Rule 10.4.2:** `ref` and `out` parameters of a .NET method take an argument marked with `&` ([rule 4.19.1](04b-functions.md#the-ref-parameter-modifier)). `in` and `ref readonly` parameters take an ordinary argument: a variable of exactly the parameter's type is passed by reference, and any other value through a temporary. Three kinds of variable go through a temporary too: a read-only field, because only a constructor of its type may take a reference to it, a `volatile` field, which the method would otherwise read as an ordinary one, and an element of an array of a reference type, because the array may be one of a more derived type, to whose elements .NET gives no reference.
>
> An argument has no mark that says whether it is meant for such a parameter or for one that takes the value. When overloads are still tied after step 5 of [overload resolution](04b-functions.md#overload-resolution), one that takes an argument by value wins over one that takes it through an `in` or `ref readonly` parameter, as in C#, unless another overload is more specific than it. With `F(in double)` and `F(double)`, `F(1.0)` calls the second. This holds for constructors and subscripts too, and for methods of unrelated interfaces (Rule 4.17.6). It comes before the choice between `params` types in rule 10.4.1. When each of two overloads takes by value an argument that the other does not, as `F(in int, int)` and `F(int, in int)` do, the call is ambiguous.

> **Rule 10.4.3:** A .NET member is not a candidate when its signature uses something Silk has no form for: a pointer, a function pointer, `__arglist`, an array with more than one dimension, or a required modifier or compiler feature that Silk does not know. Neither is a `static abstract` or `static virtual` member named through its interface, because .NET can call it only through a type parameter. When no other member fits, the error names the reason. A type with `required` members can be created only through a constructor marked `[SetsRequiredMembers]`.

> **Rule 10.4.4:** An omitted optional argument of a .NET method takes the default value in its metadata, or the zero value of its type when there is none. The value becomes part of the calling code. A parameter marked `[CallerMemberName]`, `[CallerLineNumber]`, `[CallerFilePath]` or `[CallerArgumentExpression]` receives what C# would pass. Where an `init(...)` calls a base constructor without a `: super(...)`, that is the default value, because the program does not write the call. `[CallerFilePath]` always gives the default value until V19.

> **Rule 10.4.5:** Using a .NET type or member marked `[Obsolete]` is a warning with the attribute's message, or an error when the attribute asks for one. Using one marked `[Experimental]` is a warning. The attributes do not affect which overload is chosen.

## 10.5 Exposing Silk to .NET

Silk types and functions marked `public` are accessible from C# and other .NET languages:

### Silk Code

```silk
namespace Com.Example

public class Calculator {
    func Add(a: Int, b: Int): Int = a + b
}

public func Greet(name: String): String = "Hello, $name!"
```

Only `public` declarations can be used from another assembly, and `protected` members of its classes in their subclasses (rule 4.5.6); without a modifier, a top-level declaration is `internal` (rule 4.5.1).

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
- such a literal converted implicitly to the parameter's numeric type, such as `'a'` for an `Int` parameter (97) or `1.5f` for a `Double` parameter;
- one of the literals above for a parameter of type `T?`, converted to `T`, such as `5` for an `Int?` parameter;
- `null`, for a parameter of nullable type.

Any other default, such as an operator expression, a call, a string template, a reference to an earlier parameter or the `1` of an `Any` parameter, is not visible to C#, and C# callers must pass that argument.

```silk
func Now(): String = "now"

public func Greet(name: String, greeting: String = "Hello", stamp: String = Now()): String =
    "$greeting, $name! ($stamp)"
```

```csharp
Program.Greet("World", stamp: "today");             // "Hello, World! (today)"
Program.Greet("World", "Hi", "today");              // "Hi, World! (today)"
```

C# writes the default into each of its calls, so a C# caller sees a changed literal default only when it is recompiled. Silk callers always evaluate the default at the time of the call (rule 4.16.3).

> **Rule 10.5.1:** A parameter with a literal default is optional to .NET callers, with the literal's value, converted to the parameter's type, as its default value. Any other parameter is required. So is one of a reference type other than `String`, such as `Any` or an interface, with or without `?`, whose literal default is not `null`: C# allows no other default value for it.

### Vararg Parameters

```silk
public func Sum(vararg numbers: Int): Int { ... }
public func Join(vararg parts: String, separator: String = " "): String { ... }
```

```csharp
Program.Sum(1, 2, 3);
Program.Join(["a", "b"], "-");      // vararg is not last, so C# passes an array
```

> **Rule 10.5.1.1:** A parameter `vararg name: T` is a `T[]` in .NET. It is a C# `params` parameter only when it is the last one, because C# has no other kind. Otherwise C# callers pass an array.

### Visibility Mapping

| Silk | .NET |
|------|------|
| `public` | `public` |
| `internal` | `internal` |
| `protected` | `protected` |
| `private`, on a member | `private` |
| `private`, at top level | `internal` |

> **Rule 10.5.2:** .NET has no file visibility, so a `private` top-level declaration is `internal` in .NET. The Silk compiler still rejects its use from another file.

### Constructors

> **Rule 10.5.3:** A type whose primary constructor has a default for every parameter also has a public constructor without parameters in .NET, which applies the defaults, unless the type declares such a constructor itself. `default(S)` in C# still gives a struct with every value zero.

### Properties

Silk properties, those of a struct's primary constructor included, become .NET properties:

```silk
public class Person(let Name: String, var Age: Int)
```

```csharp
// C# usage
var p = new Person("Alice", 30);
string name = p.Name;  // Property getter
p.Age = 31;            // Property setter
```

A struct works the same way. Its backing fields are private, so C# reads and assigns `c.Count` through the accessors:

```silk
public struct Counter(var Count: Int)
```

```csharp
var c = new Counter(0);
c.Count = 5;           // Property setter
int n = c.Count;       // Property getter
```

C# cannot change a struct inside a property (`pair.A.Count = 5` is error CS1612). It has to assign the whole property: `pair.A = new Counter(5)`.

### Implementing .NET Types

> **Rule 10.5.4:** A type cannot implement or extend a .NET interface, or extend an abstract .NET class, that requires a member Silk cannot declare. The error names the member and the reason. A member with a default body, or one that the .NET base class of the type or another interface implements, is not required. Such a member is required all the same where a public member of the base class implements it ([rule 4.10.3](04a-inheritance.md#interface-implementation)), but .NET would run another one: a member that this one hides or that hides it, or the default body, because this one is not virtual or because the base class has the interface and leaves the member to it. It is also required where the member of the base class may be null and that of the interface may not, where their arrays differ in whether an element may be null, or where rule 4.10.3 does not let the variable of a `ref` or `out` parameter, or the setter of an indexer, implement that of the interface. The same goes where .NET would run a method of the base class that has a `ref` parameter instead of an `out` one, or a method for an accessor ([rule 4.10.7](04a-inheritance.md#methods-named-like-accessors)), or the reverse of either. An interface that requires a `protected` or `internal` member or accessor cannot be implemented either, although a public member of a C# class implements a `protected` one. The type must still override a member with several default bodies (Rule 4.11), so it cannot inherit those either when Silk cannot declare the member. No member can override a .NET member that Silk cannot declare, for the same reasons.
>
> Silk cannot declare these members yet:
>
> - an event, an indexer, a generic method, and a `static abstract` or `static virtual` member
> - a property with an `init` accessor, and a member that returns a `ref` or has a `ref`, `out`, `in` or `params` parameter
> - a member with a generic, delegate or `ref struct` type in its signature, or with something there that Silk has no form for ([rule 10.4.3](#rules-for-net-members))
> - a member that a generic type declares
>
> The type `Array<T>` cannot be written yet either, so no program can declare a member that needs it written, such as one with an array parameter or a computed property of an array type. Declaring one is an error that says that a generic type is not yet supported, and a type that must implement one, such as a class that extends `System.IO.Stream`, gets the error for a member that is not implemented. A method that only returns an array can leave its type to be inferred.
>
> No class can extend a C# record that is `abstract`, because it requires a method that only another C# record can have. The error speaks of the record instead of the method, whose name no program can write. A record that is not `abstract` can be extended like any other class.
>
> A C# interface can give a member of an interface that it extends a body, or take its body away, by declaring it explicitly (`string IBase.F() => "";`). Rules 4.10.4 and 4.11 apply as if it were an override in Silk.
>
> - **Alone.** The member stays one of the types that have the interface, unlike one that a Silk interface implements explicitly.
> - **Beside another member.** Another interface of the type can have a member with the same name and parameters, such as the one that hides the first in C# (`new int Id`), or a property where the first is a method. The body then settles the conflict, as an explicit implementation in an interface does ([rule 4.10.6](04a-inheritance.md#explicit-implementation)): the first member is not one of the type and is used through its interface, also when the type implements the other explicitly. The same goes for a value whose type is a C# interface that has both members, itself or from the interfaces that it extends, and for a subscript on it, where the members are indexers with the same parameters. A member of the type that fits the first still implements it, also without listing the interface again. A subclass keeps what is a member of its base class, so there the conflict remains.
> - **A match for .NET.** A member of a class or struct that does not implement the first leaves the body as it is. It is an error if .NET would take it, or its getter, for the first all the same, or would if it were an `override`, for a type that Silk cannot declare yet. That is so for `string` beside `string?`, and for a property without the setter that the first has.
> - **An interface of the .NET base class.** A class that does not list the interface keeps the body ([rule 4.10.3](04a-inheritance.md#interface-implementation)), except directly below an `abstract` class, when no class implements the first member. As in C#, .NET then runs a member of the class instead that is virtual in .NET and has the same name, parameters and type.

```silk
class Resource(let Name: String) : System.IDisposable {
    override func Dispose() { Print("$Name closed") }
}

class MyError(message: String, let Code: Int) : System.Exception(message) {
    override var Message: String
        get() = "${super.Message} ($Code)"
}
```

### Top-Level Functions and Properties

> **Rule 10.5.5:** Top-level functions and properties are static members of the class `Program` in the file's namespace. `Program` is `public` when it has a `public` member, and otherwise not public.

## 10.6 Nullability Interop

### Reading .NET Nullability Annotations

C# records nullable reference types as `[NullableContext]` and `[Nullable]` metadata on otherwise unchanged signatures. Silk reads that metadata:

| .NET declaration | Silk type |
|------------------|-----------|
| `string?` in nullable-enabled code | `String?` |
| `string` in nullable-enabled code | `String` |
| `string` in code without annotations | `String?` |
| `int?` (`System.Nullable<int>`) | `Int?` |

```silk
// C# (nullable enabled): string? GetNickname()
let nickname: String? = person.GetNickname()

// C# (nullable enabled): string GetName()
let name: String = person.GetName()

// C# (without annotations): string GetValue()
let value = person.GetValue()  // String?
```

> **Rule 10.1:** A .NET reference type's nullability comes from its `[Nullable]`/`[NullableContext]` metadata. A type about which the metadata says nothing may be null ([rule 7.16](07-null-safety.md#75-net-values-without-annotations)).

> **Rule 10.1.1:** Flow attributes on .NET members refine what rule 10.1 reads. They change the types below when the type is a reference type after type arguments are filled in. A value type stays as it is, and a type parameter of a Silk declaration follows rule 8.4.2.1:
>
> - `[AllowNull]` and `[DisallowNull]` make a by-value parameter, the setter of a property, or a field that is assigned, take `T?` or `T`.
> - `[MaybeNull]` and `[NotNull]` make a return value, the getter of a property, or a field that is read, `T?` or `T`.
> - `[AllowNull]` makes a field that is read `T?` as well, unless it has `[NotNull]`: a setter can replace the null that it takes, but a field keeps it.
> - An `out` parameter marked `[MaybeNull]` or `[MaybeNullWhen(b)]` has type `T?`.
> - So a property or field can give a `T` and take a `T?`, or the reverse. In `a.P += b`, the value that is read has the first type, and the result must convert to the second. A property that several interfaces of a type declare takes null only if each of them does. On `super`, only the one that runs counts.
> - A property that a Silk type declares has one type, also when it overrides or implements such a .NET property: that of the getter. The null that the .NET property takes can still get into it.
>
> A call of a method or constructor also narrows an argument to which smart casts apply ([rule 7.12](07-null-safety.md#smart-cast-limitations)), including a `let` local passed for an `out` parameter:
>
> - `[NotNullWhen(b)]` narrows it to its non-null type where the call returned `b`.
> - `[MaybeNullWhen(b)]` on an `out` parameter narrows it the same way where the call returned the opposite of `b`, unless the type of the parameter may be null without the attribute: after a `[MaybeNullWhen(false)] out string?`, or a `string` without annotations, it may be null for either result.
> - `[NotNull]` narrows it the same way after the call.
>
> Where the call says so about the value of a safe call, the arguments of that safe call have run ([rule 6.7.1](06-statements.md#var-declarations-mutable-binding)). A call that is itself a safe call, as in `m?.TryGet(...) ?? false`, says only what holds for any result.
>
> The attributes of the member that is called count, also where an override runs. A member declared in Silk has none.
>
> A call written `.Name(...)`, without its type ([rule 5.5.13](05-expressions.md#members-of-the-expected-type)), says nothing about its arguments while it is part of an argument of a call or a subscript, also inside a block or a comparison there. After `One(.Create(s), 1)`, `s` is not narrowed. After `One(Check.Create(s), 1)` or `let c: Check = .Create(s)`, it is.
>
> `[DoesNotReturn]` is covered by rule 10.8.1. Other flow attributes have no effect.

```silk
// TextWriter: [AllowNull] public virtual string NewLine { get; set; }
Console.Out.NewLine = null          // OK: the default of the platform
Print(Console.Out.NewLine.Length)   // OK: it is never null

let v: Version?
if Version.TryParse("1.2", &v) {
    Print(v.Major)  // v is Version here
}
```

### Nullability of Array Elements

> **Rule 10.1.4:** Rule 10.1 also applies to the elements of an array: a C# `string?[]` is an `Array<String?>`, and a `string[]` without annotations an `Array<String?>?`. As an argument of a .NET method, constructor or indexer, an `Array<T>` also converts to `Array<T?>`, and so do the arrays in an array of arrays. A value that is assigned to a .NET property, field or indexer converts in the same way, because a setter is a .NET method that takes the value. In the choice of an overload, arrays that differ only in this way count as one type, as in C#, so an `Array<T>` also matches `Array<T?>` exactly (Rule 4.17.2). An `Array<T?>` does not convert to `Array<T>`. Everywhere else, such as in an assignment to a variable, an array element or a member declared in Silk (also in a library), or in a call of a Silk function, the element types match exactly, as [rule 8.5](08-generics.md#85-variance) says.

The conversion exists because .NET methods that only read an array usually take one that may hold nulls. .NET code that stores a null in the array breaks the promise of `Array<T>`, and Silk does not check for this.

```silk
// C# (nullable enabled): static int CountNulls(string?[] values)
let words = "a b".Split(' ')          // Array<String>
Tools.CountNulls(words)               // OK: an argument of a .NET method

// C# (nullable enabled): string?[] GetParts()
var parts = tools.GetParts()          // Array<String?>
// parts = words                      // Error: 'parts' is a variable, so the element types must match

// C# (nullable enabled): static int CountAll(string[] values)
// Tools.CountAll(parts)              // Error: an element of 'parts' may be null

// C# (without annotations): class Report { public string[] Lines { get; set; } }
let report = Report()
report.Lines = "a,b".Split(',')       // OK: a .NET property of type Array<String?>?
Print(report.Lines?.Length)           // 2
```

### Emitting Nullability

Silk emits the same nullable metadata as C#, so C# callers see Silk's nullability:

```silk
public func Process(name: String, nickname: String?, count: Int?): String?
```

```csharp
// As seen from C#
string? Process(string name, string? nickname, int? count)
```

- `String` and `String?` both compile to `string`. The difference is recorded in `[Nullable]` metadata.
- `Int?` compiles to the separate type `System.Nullable<int>`, as in C#.

> **Rule 10.1.2:** Silk does not check at run time that .NET callers respect these annotations. A library that needs the check writes it.

See [.NET Runtime Semantics §10.4](../dotnet-runtime-semantics.md#104-nullability-metadata) for the encoding.

### Nullability of By-Reference Arguments

> **Rule 10.1.3:** The type of an `out` or `ref` argument matches the parameter's type, including nullability. So a `String?` variable is passed for an `out string` without annotations. For a .NET field that gives one type and takes another (rule 10.1.1), one of the two matches the parameter's type, and no null gets into a field that takes a `T`, nor from one that gives a `T?` into a `ref` parameter of type `T`.

## 10.7 Async/Await

> **Future Feature:** Async/await support is planned but not yet specified. This section is a placeholder.

Silk will provide seamless interoperability with .NET's `Task<T>` and `async`/`await` patterns. The exact syntax and semantics are to be determined.

## 10.8 Exception Handling

### Catching .NET Exceptions

```silk
import System.IO.IOException

try {
    RiskyOperation()
} catch e: FormatException {
    Print("Format error: ${e.Message}")
} catch e: IOException {
    Print("IO error: ${e.Message}")
} catch e: Exception {
    Print("Unknown error: ${e.Message}")
}
```

### Throwing Exceptions

```silk
func Validate(input: String) {
    if input.Length == 0 {
        throw ArgumentException("Input cannot be empty", "input")
    }
}
```

### Exception Hierarchy

Silk uses the .NET exception hierarchy:
- `System.Exception` - base class
- `System.SystemException` - system exceptions
- `System.ApplicationException` - application exceptions

Silk defines no exception types and no aliases for them.

### Methods That Never Return

> **Rule 10.8.1:** A .NET method that returns `void` and is marked `[DoesNotReturn]`, such as `Environment.Exit`, returns `Nothing` in Silk. A Silk function that returns `Nothing` is emitted the same way, so C# sees that it never returns. The attribute has no effect on a .NET method that returns a value.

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

> **Rule 10.11.3:** Other .NET constraints:
>
> - `notnull` is the bound `Any`, in both directions: a `MutableMap<K, V>` needs a `K` that is never null.
> - `struct`, `unmanaged`, `new()` and `allows ref struct` have no Silk syntax. The compiler checks them on every use of a .NET generic. A type parameter of a Silk declaration never satisfies `struct`, `unmanaged` or `new()`.
> - A ref struct such as `Span<T>` can be a type argument only where the .NET declaration says `allows ref struct`, and never for a Silk declaration.

### Variance

.NET variance annotations are respected:

```silk
import System.Collections.Generic.IEnumerable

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

> **Rule 10.12.1:** `T()` creates the zero value of a .NET struct `T` that declares no constructor without parameters. This does not apply to Silk's primitive types, nor to a struct from a Silk assembly.

> **Rule 10.12.2:** A .NET enum type has the members declared in it, used as `DayOfWeek.Monday`. It does not convert implicitly to or from an integer type; `Convert.ToInt32(day)` converts it. A `when` expression over a .NET enum needs `else`, because an enum value may hold a number that no member names.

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

### Handle Null from .NET Code Without Annotations

```silk
// C# without annotations: static string NetMethod()
func Result(): String = NetMethod() ?? ""  // Declare the type once, in a function around it
```

### Use Extension Functions for .NET APIs

```silk
// Wrap .NET APIs with Silk-style extensions
func StringBuilder.Append(value: Any): StringBuilder {
    self.Append(value)
    return self
}
```
