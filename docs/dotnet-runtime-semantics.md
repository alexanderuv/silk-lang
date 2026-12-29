# .NET Runtime Semantics

This document says which .NET construct stands for each Silk construct, and why that one. It is for people who work on the compiler or call Silk from C#, and it assumes that you know C#. The rules of the language are in the [specification](lang-spec/README.md). What the compiler emits in detail is in its code and tests.

## 1. Overview

The .NET types of the primitive types and the collections are in [section 10.3](lang-spec/10-interoperability.md#103-type-mappings) of the specification.

| Silk | .NET |
|------|------|
| `struct` | a struct with members like those of a C# `record struct`, and a `readonly struct` if nothing in it is `mutating`, which the setter of a stored `var` is |
| method or getter of a struct that isn't `mutating` | a `readonly` member |
| `class` | a class, `sealed` unless it is `open` or `abstract` |
| `interface` | an interface, whose members can have bodies |
| property | a property with a private backing field, in a struct too |
| top-level function or property | a static member of the class `Program` in the namespace of the file |
| parameter with a default value | an optional parameter if the default is a literal, and a second method, `F$default` |
| `String?`, or any other nullable reference type | the same type, with the nullable annotation of C# |
| `Int?`, or any other nullable value type | `Nullable<T>` |
| `Any` | `object` |
| `Unit` as a return type | `void` |
| `Nothing` as a return type | `void` with `[DoesNotReturn]` |

Not built yet:

| Silk | .NET | Issue |
|------|------|-------|
| `AnyObject` | `object`, or the constraint `class` | [V10](https://github.com/alexanderuv/silk-lang/issues/11) |
| the bounds `Numeric`, `Integer` and so on | `INumber<T>`, `IBinaryInteger<T>` and so on | [V10](https://github.com/alexanderuv/silk-lang/issues/11) |
| function type | `Func<>` or `Action<>` | [V11](https://github.com/alexanderuv/silk-lang/issues/12) |
| `object` | a sealed class with its one instance in a static field `Instance` | [V12](https://github.com/alexanderuv/silk-lang/issues/13) |
| extension function | an extension method | [V13](https://github.com/alexanderuv/silk-lang/issues/14) |
| `vararg` parameter | an array, and `params` if it is the last parameter | [V14](https://github.com/alexanderuv/silk-lang/issues/15) |
| `subscript` | an indexer | [V15](https://github.com/alexanderuv/silk-lang/issues/16) |
| `ref` parameter | a `ref` parameter | [V18](https://github.com/alexanderuv/silk-lang/issues/19) |
| `local struct` | a `ref struct` | [V18](https://github.com/alexanderuv/silk-lang/issues/19) |
| `stackalloc` | `stackalloc`, as a `Span<T>` | [V18](https://github.com/alexanderuv/silk-lang/issues/19) |

## 2. Structs

### Every Struct Is a Record

Silk has no `record` keyword. Every struct gets equality by value, a hash code, a text form and `Copy`, because what .NET gives a struct by itself boxes and can be slow. A type that needs identity, inheritance or recursion is a class, and gets none of this.

A .NET struct can't derive from a class, so a struct can't be a case of a `sealed class` (not built yet, [V12](https://github.com/alexanderuv/silk-lang/issues/13)).

The state is in properties, not in public fields, because serializers and data binding look for properties.

.NET can create a struct without running a constructor, for example as an element of a new array. So a `String` property of a struct can still hold null there. The generated members accept that.

### What May Change

For a struct, `let` and `var` decide whether the value can change:

```silk
struct Counter(var Count: Int) {
    mutating func Increment() { Count += 1 }
}

let a = Counter(0)
a.Increment()      // ERROR: 'a' is a 'let'
var b = Counter(0)
b.Increment()
```

This is sound, because a struct belongs to one variable. An object doesn't: other references could change it all the same. .NET doesn't say either which methods of a class change the object. So `mutating` is for structs only. On classes it would look like a guarantee that it can't give. A read-only type gives it instead, such as `List<T>`, which C# callers see as well.

There are no `mutating` parameters. For a class they couldn't be checked, and for a struct they would only change the copy in the function.

### The Mark for `mutating`

The `readonly` of C# is the opposite of `mutating`. So Silk marks every other member of a struct as `readonly`. C# callers then make no hidden copies, and another Silk program can see which members are `mutating`: those without the mark.

In a C# library a missing mark says nothing, because many libraries don't set it. So every assembly of Silk has the attribute `[assembly: AssemblyMetadata("Silk.MetadataVersion", "1")]`, and only there a missing mark means `mutating`.

### Structs from .NET

A method or getter without the `readonly` mark may change its struct or not. Silk always allows the call, and runs it on a copy where the struct may not change, as C# does. A setter without the mark counts as changing the struct.

Three alternatives were rejected:

- **An error for such calls** would also reject harmless ones, such as `SqlDateTime.ToString()`, because most methods aren't marked.
- **Storing the struct back** after every such call would run setters for calls that only read.
- **Files that list the methods that change something** would be needed for every library, and every other call would get a warning.

### Structs in Properties

```silk
class Box(var Item: Counter)

let box = Box(Counter(0))
box.Item.Count = 5       // an error in C#
box.Item.Increment()     // C# would lose the change
```

A getter returns a copy. Silk changes the copy and stores it back through the setter. It can do so after a method call because `mutating` says which calls change something.

You can notice this in two ways: the setter runs, and it overwrites what else changed the property since it was read. To keep that time short, the new value and the arguments are evaluated first. Only `+=` and the like read first, as they do for a local.

A call can take fields of .NET structs in properties with `&`. If two arguments start at the same property of the same object, they share one copy. Otherwise storing back the second would undo the first. Where the compiler can't tell whether two properties are the same one, such a call is not supported.

### Structs and Interfaces

A default member of an interface runs on a boxed copy of a struct, because .NET has no other way to call it. So a call that could change the struct is an error. Convert the struct to the interface first, which makes an object, and use that.

### Large Structs

A struct is passed by value, whatever its size. Silk doesn't turn large ones into `in` parameters by itself, for these reasons:

- The function would see changes that others make to the variable while it runs. With a copy it doesn't.
- C# callers would see the `in`. A struct that grows by a field could then break every assembly that passes it.
- No size is right. It depends on the platform, on type arguments, and on structs of other assemblies.
- An `in` parameter can't be used in a lambda or an `async` function.

If this is needed one day, it should be something that the program asks for, or be limited to functions that aren't public and structs that never change.

## 3. Default Values

Unlike in C#, a default value belongs to the function and not to its callers. Beside `F` there is a method `F$default`, which computes what the caller left out. So a default can use the parameters before it, and a changed default doesn't need its callers to be compiled again.

C# doesn't know this method. For C#, a literal default makes the parameter optional, and C# copies the value into the call. An override repeats the literal defaults of the method that it overrides. Any other default is invisible, and C# has to pass the argument:

```silk
public func Greet(name: String, greeting: String = "Hello", by: String = name): String = "$greeting, $name! ($by)"
```

```csharp
string Greet(string name, string greeting = "Hello", string by)    // as C# sees it
```

A literal other than `null` for a reference type such as `Any` is invisible too, because C# allows no such default. `String` is the exception.

Not built yet ([V17](https://github.com/alexanderuv/silk-lang/issues/18)): using `F$default` of another assembly. Until then, a call of a Silk library treats its defaults as C# does.

## 4. Classes and Interfaces

Overriding and implementing work as in C#, with these differences below the surface.

### The Order of Interfaces

A type lists its interfaces in the order of the source, each followed by those that it extends. The .NET standard asks for another order, but nothing in .NET needs it. Silk does: when several interfaces have the same member, the first one counts, also for a program that only has the library.

### Members That an Abstract Class Leaves Out

In C#, an abstract class has to declare an abstract member for everything in its interfaces that it doesn't implement. In Silk it doesn't, so the compiler adds these members. Otherwise C# code couldn't extend the class, and neither could a Silk program that can't see the interface.

```silk
public interface Shape { func Area(): Double }
public abstract class Figure : Shape
```

```csharp
class Square : Figure { public override double Area() => 4; }
```

### Methods That Only .NET Sees

.NET matches a class with an interface by the name and the exact signature of its methods. Silk allows more. The member can have a more specific type, for example, or come from a base class in which it isn't `open`. The compiler then adds a private method with the right signature, a bridge, which calls the member. It also adds one where .NET would run something else than Silk means.

An override in an interface is a special case. .NET has no such member, only another body for the member that is overridden. C# code sees that member and nothing else.

Another Silk assembly has to find out from the methods what the source said. So these names are a contract between assemblies, and no name in Silk can have a `$` in it:

| Method | Meaning |
|--------|---------|
| `F$super` | the body of an override in an interface, or of an explicit implementation, for code in other types to call |
| `I.F$bridge` | the type implements `F` of `I`, with the member that this calls |
| `I.F$left` | the type doesn't implement `F` itself, and this leads to what runs instead |
| `I.F$listed` | the same, in a class that lists `I` itself |
| `F$default` | the default values of `F` |
| `init$default` | the default values of a constructor |

### Internal Members

An `open` member that is `internal` gets the flag `strict`, as in C#. Another assembly doesn't see the member, and could otherwise override it by accident.

## 5. Null

`String?` and `Int?` look alike and aren't: the first is only a `string` with an annotation, the second is another type. So `T?` can't mean both for a type parameter `T`. In Silk it needs a `T` that is a reference type. In C# it may only mean "can be the default value", even for an `int`. Type parameters are not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)).

Silk reads and writes the same attributes as the C# compiler, so each language sees what the other says about null. Where a library says nothing, a reference can be null.

## 6. Equality and Text

For structs and objects, `==` calls `EqualityComparer<T>.Default`, where `T` is the wider type of the two operands. Collections and arrays will be the exception ([section 8](#8-collections)). The comparer handles null, uses `IEquatable<T>` where the type has it, and doesn't box a struct. A `==` operator that a .NET type defines isn't used. Numbers, enums and `String` are compared directly, so `NaN` doesn't equal itself.

The text of a value in a template or in `Print` doesn't depend on the language of the machine. For a .NET type that is what `IFormattable` gives with the invariant culture, and otherwise `ToString()`, which may use the language of the machine.

## 7. Special Types

**`Unit`** is `void` in .NET, which can't be the type of a parameter, a variable or a type argument. So `Unit` can't be either.

**`Nothing`** doesn't exist in .NET. The attribute `[DoesNotReturn]` tells the C# compiler, for its analysis of null, that a method doesn't return. Silk reads it on .NET methods too, such as `Environment.Exit`.

**`AnyObject`** is the root of the reference types, for which .NET has no type either. It is `object` with a marker, so that another Silk assembly can tell it from `Any`. Interfaces count as `AnyObject`, although an interface value can be a boxed struct. C# also allows an interface where a type parameter has to be a `class`, and common libraries rely on it, such as `AddSingleton<TService, TImplementation>`. Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)).

## 8. Collections

Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)). The collection types are names for .NET types and not types of their own. `List<T>` is `IReadOnlyList<T>`, and `MutableList<T>` is the class `List<T>`.

Classes of their own would have to wrap or copy every list that comes from .NET. A single list type that can only be changed through a `var` was rejected too. A .NET list is an object that others share, so a `let` can't keep it from changing.

The mutable types are the classes and not interfaces such as `IList<T>`, because in .NET 10 `IList<T>` doesn't extend `IReadOnlyList<T>`. A mutable list couldn't be passed as a read-only one. The price is that an `IList<T>` from a library has to be cast or copied to get a `MutableList<T>`.

`==` on collections and arrays compares contents, with code that the compiler adds to the assembly. .NET's own `Equals` compares references, and `==` would then say the same as `===`. A list as a key of a map is still found only by itself, because the map calls `Equals`.

## 9. Assemblies

The compiler reads types from the reference assemblies of the target, never from the .NET that it runs on. An assembly that referred to the internal assemblies of that .NET wouldn't fit another version.

The same source, references and output name always give the same bytes, so that a build can be reproduced.

.NET can throw objects that aren't exceptions. As in C#, they arrive in a `catch` wrapped in an exception.

## 10. Decisions About What Isn't Built

- **Subscripts** are emitted as the indexer that C# calls `Item`. Whether one that a program declares can return a reference is open ([V15](https://github.com/alexanderuv/silk-lang/issues/16)). The usual collections of .NET return values, so Silk stores a changed struct back through the setter, as for a property.
- **An `object`** is created when it is first used, and not earlier, which .NET would otherwise allow itself ([V12](https://github.com/alexanderuv/silk-lang/issues/13)).
- **Stack allocation** is always written out. Putting objects on the stack without being asked is left to .NET ([V18](https://github.com/alexanderuv/silk-lang/issues/19)).
- **Libraries for .NET Standard 2.1** can't use what needs a newer runtime, such as the numeric bounds and overrides with a more specific type ([V17](https://github.com/alexanderuv/silk-lang/issues/18)).
