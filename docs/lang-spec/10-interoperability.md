# Chapter 10: .NET Interoperability

Silk uses .NET libraries directly, and C# can use what is written in Silk. Neither side needs wrappers. Most of it works as in C#, so this chapter is about what looks different in Silk, or is stricter. Which .NET construct stands for each Silk construct is in the document on [runtime semantics](../dotnet-runtime-semantics.md).

## 10.1 Overview

.NET classes, structs, interfaces and enums can be used today, and so can their constructors, methods, properties, fields and indexers. C# can use the public functions and types of a Silk assembly.

These parts are not built yet:

| Not built yet | Issue |
|---------------|-------|
| generic types and methods, collections, writing `Array<T>` | [V10](https://github.com/alexanderuv/silk-lang/issues/11) |
| delegates and events | [V11](https://github.com/alexanderuv/silk-lang/issues/12) |
| extension methods, such as those of LINQ | [V13](https://github.com/alexanderuv/silk-lang/issues/14) |
| `params` | [V14](https://github.com/alexanderuv/silk-lang/issues/15) |
| operators that a .NET type defines, such as `+` of `Decimal` | [V15](https://github.com/alexanderuv/silk-lang/issues/16) |
| attributes, `async` and `await`, a library without a `Main` function | [V17](https://github.com/alexanderuv/silk-lang/issues/18) |
| `Span<T>` and other `ref struct` types, members that return a reference, arithmetic and `<` on `NInt` and `NUInt` | [V18](https://github.com/alexanderuv/silk-lang/issues/19) |
| projects, NuGet packages and references to other assemblies | [V19](https://github.com/alexanderuv/silk-lang/issues/20) |

## 10.2 Importing .NET Types

`import System.Text` brings in every type of the namespace, and `import System.Text.StringBuilder` one type. The types of `System`, such as `Math` and `Exception`, need no import. [Section 4.1](04-declarations.md#41-namespaces-and-imports) has the rest.

## 10.3 Type Mappings

### Primitive Type Mappings

| Silk | .NET | C# |
|------|------|----|
| `Int8` | `System.SByte` | `sbyte` |
| `Int16` | `System.Int16` | `short` |
| `Int32`, `Int` | `System.Int32` | `int` |
| `Int64`, `Long` | `System.Int64` | `long` |
| `UInt8`, `Byte` | `System.Byte` | `byte` |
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
| `Any` | `System.Object` | `object` |
| `AnyObject` (not built yet, [V10](https://github.com/alexanderuv/silk-lang/issues/11)) | `System.Object` | `object`, or the constraint `class` |
| `Unit`, as a return type | `System.Void` | `void` |
| `Nothing`, as a return type | `System.Void` | `void`, with `[DoesNotReturn]` |

These are the .NET types themselves, with all their members: `Int.MaxValue`, `"abc".Length`, `Int.Parse("42")`. The members do what they do in .NET. So `true.ToString()` is `True`, and `1.5.ToString()` depends on the current culture. [Silk's own text form](03-types.md#38-conversion-to-string), as in `"$x"`, is `true`, and `1.5` everywhere.

### Collection Mappings

Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)).

| Silk | .NET (`System.Collections.Generic`) |
|------|------|
| `List<T>` | `IReadOnlyList<T>` |
| `MutableList<T>` | `List<T>` |
| `Set<T>` | `IReadOnlySet<T>` |
| `MutableSet<T>` | `HashSet<T>` |
| `Map<K, V>` | `IReadOnlyDictionary<K, V>` |
| `MutableMap<K, V>` | `Dictionary<K, V>` |
| `Array<T>` | `T[]` |

A Silk collection is the .NET type under another name, so nothing is wrapped or copied between Silk and C#. Its members do what they do in .NET. [Section 3.10](03-types.md#310-collection-types) is about using them.

The other interfaces of .NET keep their names. An `IList<T>` is neither a `List<T>` nor a `MutableList<T>`, because .NET's `IList<T>` doesn't extend `IReadOnlyList<T>`. To get a `MutableList<T>` from one, cast it if the object is one, or copy it with `MutableList<T>(items)`.

In a file that imports `System.Collections.Generic.List`, `List` is .NET's class, which is Silk's `MutableList`.

### Function Type Mappings

Not built yet ([V11](https://github.com/alexanderuv/silk-lang/issues/12)). `(T) -> R` is a `Func<T, R>`, and `(T) -> Unit` is an `Action<T>`. .NET has these for up to 16 parameters.

## 10.4 Calling .NET Code

```silk
import System.Text

func Main() {
    let text = StringBuilder("Hello", 64)    // no 'new'
    text.Append(", ").Append("World")
    text[0] = 'J'
    text.Capacity = 100
    Print(text.ToString())                   // Jello, World
    Print(Math.Max(10, 20))
}
```

An argument can be named as the parameter is in .NET. Optional arguments can be left out, and the call then contains the default value, as in C#. Parameters such as `[CallerMemberName]` get what C# would pass. Only `[CallerFilePath]` gets its default value, until there are [projects](https://github.com/alexanderuv/silk-lang/issues/20).

### Rules for .NET Members

**`ref` and `out` parameters** take a variable marked with `&`. It shows that the call can change the variable. An `in` or `ref readonly` parameter can't change it, and takes an ordinary argument:

```silk
let n: Int
if Int.TryParse("5", &n) { Print(n) }

let total = 7L
Print(System.Threading.Interlocked.Read(total))    // an 'in' or 'ref readonly' parameter
```

**`params`** is not built yet ([V14](https://github.com/alexanderuv/silk-lang/issues/15)). Such a parameter takes separate arguments, or an array marked with `*`. Without `*`, an array is always one argument, so `String.Format("{0}", names)` always formats the array itself, already today. In C#, the type of the array decides: an array of strings is taken for the whole list of arguments.

**Conversion operators** that a C# type defines are never applied, neither implicit nor explicit ones. Use a constructor or a method: `Decimal(5)`.

**`[Obsolete]`** is a warning or an error, as the attribute asks. `[Experimental]` is only a warning, while C# makes it an error that has to be suppressed.

**`required` members** have to be set by the constructor, because Silk has no object initializers. If no constructor is marked `[SetsRequiredMembers]`, the type can't be created in Silk.

**Some signatures have no form in Silk:** pointers, function pointers and arrays with more than one dimension. A member with one of them can't be called, and the error says why.

## 10.5 Exposing Silk to .NET

```silk
namespace Com.Example

public class Person(let Name: String, var Age: Int)

public func Greet(person: Person, greeting: String = "Hello"): String =
    "$greeting, ${person.Name}!"
```

```csharp
using Com.Example;

var ann = new Person("Ann", 30);
ann.Age = 31;
string text = Program.Greet(ann);    // "Hello, Ann!"
```

For now, the Silk file also needs a `Main` function, because a library can't be compiled without one yet ([V17](https://github.com/alexanderuv/silk-lang/issues/18)).

### Top-Level Functions and Properties

These are static members of a class `Program` in the namespace of the file, because C# has none outside a type. `Program` is only `public` if one of them is.

### Visibility Mapping

`public`, `internal`, `protected` and `private` mean the same in .NET. Only a `private` declaration at the top level becomes `internal`, because .NET has no visibility for a file. The Silk compiler still keeps it private. Without a modifier it is `internal` too, so a library has to say what is `public`.

### Default Parameters

C# can leave out an argument if the default is a literal, such as `"Hello"`, `-1` or `null`. Any other default is invisible to C#, which has to pass the argument. So is a literal other than `null` for an `Any` or an interface, because C# allows no such default.

C# writes the default into its own code. A changed default reaches a C# caller only when that is compiled again.

### Vararg Parameters

Not built yet ([V14](https://github.com/alexanderuv/silk-lang/issues/15)). A `vararg` parameter is an array in .NET, and `params` in C# if it is the last parameter. In any other position C# has to pass an array, because it has no `params` there.

### Constructors

If every parameter of a primary constructor has a default, the type also gets a public constructor without parameters, unless it declares one. For a struct, `new S()` then applies the defaults, and `default(S)` still has zero in every property.

### Properties

A Silk property is a .NET property, never a field, in a struct as well. So C# can't change a struct inside a property: `pair.A.Count = 5` is an error there, though not in Silk. C# assigns the whole property: `pair.A = new Counter(5)`.

### Implementing .NET Types

Silk classes can extend .NET classes and implement .NET interfaces, and structs can implement interfaces:

```silk
class Resource(let Name: String) : IDisposable {
    override func Dispose() { Print("$Name closed") }
}

class MyError(message: String, let Code: Int) : Exception(message) {
    override var Message: String
        get() = "${super.Message} ($Code)"
}
```

This is only possible if Silk can declare every member that the type has to supply. The error names the member that it can't. Not built yet are members that need something from the [table above](#101-overview), and also:

- indexers ([V15](https://github.com/alexanderuv/silk-lang/issues/16)) and `static abstract` members ([V12](https://github.com/alexanderuv/silk-lang/issues/13))
- `ref`, `out` and `in` parameters ([V18](https://github.com/alexanderuv/silk-lang/issues/19))
- `init` setters, which no issue has yet

An interface with a `protected` or `internal` member that has no body can't be implemented at all. Neither can a class extend an `abstract` C# record, which requires a method that only another C# record can have.

## 10.6 Nullability Interop

### Reading .NET Nullability Annotations

Silk reads the annotations of C#. Using a value that may be null where none is expected is a warning in C#, and an error in Silk.

| C# | Silk |
|----|------|
| `string?` | `String?` |
| `string` | `String` |
| `string`, in code without annotations | `String?` |
| `int?` | `Int?` |

Where a library says nothing about null, Silk assumes it, so that a null can't show up later in a place that expects none. [Section 7.5](07-null-safety.md#75-net-values-without-annotations) says how to deal with such a value.

The attributes that say more than a `?` count too. A property can take a null that it never gives back, and a method can prove something about its arguments:

```silk
Console.Out.NewLine = null          // [AllowNull]: back to the default
Print(Console.Out.NewLine.Length)   // never null

let version: Version?
if Version.TryParse("1.2", &version) {
    Print(version.Major)            // [NotNullWhen(true)]: not null here
}
```

`[MemberNotNull]` and `[NotNullIfNotNull]` have no effect. So `Path.GetFileName("a/b.txt")` is a `String?`, though in C# it isn't null when the argument isn't.

### Nullability of Array Elements

The annotations inside an array count as well: a C# `string?[]` is an `Array<String?>`. It is another type than `Array<String>`, and neither converts to the other. There is one exception. An `Array<String>` can be passed or assigned to a .NET member that takes an `Array<String?>`:

```silk
let words = "a b".Split(' ')       // Array<String>
Tools.CountNulls(words)            // C#: static int CountNulls(string?[] values)
```

This is because .NET members usually only read such an array. One that stores a null in it breaks the promise of `Array<String>`, and Silk doesn't notice.

### Emitting Nullability

Silk writes the same annotations as C#, so C# sees `String` as `string` and `String?` as `string?`, and warns as it does for its own code.

Silk adds no checks at run time. A C# caller that ignores the warning can pass null for a `String`, as between two C# libraries. A library that needs the check writes it.

### Nullability of By-Reference Arguments

A variable passed with `&` has exactly the type of the parameter, including the `?`. An `out string` of a library without annotations therefore needs a `String?` variable.

## 10.7 Async/Await

Not built yet ([V17](https://github.com/alexanderuv/silk-lang/issues/18)). Silk will use .NET's `Task` with `async` and `await`. The details are not decided.

## 10.8 Exception Handling

Exceptions are those of .NET. Silk defines none of its own, and no other names for them. [Section 6.5](06-statements.md#65-exception-handling) is about `try` and `throw`.

### Methods That Never Return

A `void` method of .NET that is marked `[DoesNotReturn]`, such as `Environment.Exit`, returns `Nothing` in Silk. So code after it is unreachable. A Silk function that returns `Nothing` has the attribute in .NET.

## 10.9 Attributes

Not built yet ([V17](https://github.com/alexanderuv/silk-lang/issues/18)). An attribute is written with `@`, and a word before its name says what it belongs to, where that isn't clear:

```silk
@System.Obsolete("Use NewMethod instead")
func OldMethod() { }

class Person {
    @get:System.ComponentModel.Description("The full name")
    let Name: String = ""
}
```

## 10.10 Events

Not built yet. Subscribing works as in C#, with `+=` and `-=` ([V11](https://github.com/alexanderuv/silk-lang/issues/12)): `button.Click += { sender, args -> Print("clicked") }`. Declaring and implementing events comes with [V17](https://github.com/alexanderuv/silk-lang/issues/18).

## 10.11 Generics Interop

Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)). Generic types and their variance are those of .NET, as [section 8.7](08-generics.md#87-net-generics-interoperability) shows. The bounds of a type parameter correspond to the constraints of C#:

| Silk | C# |
|------|----|
| `T : IDisposable` | `where T : IDisposable` |
| `T : Any` | `where T : notnull` |
| `T : AnyObject` | `where T : class` |
| `T : AnyObject?` | `where T : class?` |

Silk can't express `struct`, `unmanaged`, `new()` and `allows ref struct`, but checks them where a .NET type or method has them.

## 10.12 Value Types

.NET structs work like those of C#. A struct that declares no constructor without parameters can still be created without arguments, and is then zero: `Guid() == Guid.Empty`.

An enum doesn't convert to a number, nor a number to an enum. Unlike in C#, a cast doesn't do it either. `Convert.ToInt32(day)` gives the number. Combining flags is not built yet ([V15](https://github.com/alexanderuv/silk-lang/issues/16)). Neither do `<` and `+` work on enums.

A `when` expression over a .NET enum needs an `else`, even if it lists every member, because the value can be a number that has no name.

## 10.13 Delegates

Not built yet ([V11](https://github.com/alexanderuv/silk-lang/issues/12)). To create a delegate of a .NET type, write the type before a lambda: `System.Comparison<Int> { a, b -> a.CompareTo(b) }`.

## 10.14 NuGet Packages

Not built yet ([V19](https://github.com/alexanderuv/silk-lang/issues/20)). A Silk project will be an MSBuild project, which refers to packages with `PackageReference` as in C#.
