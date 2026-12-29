# Chapter 4b: Functions

Functions are ordinary .NET methods. Methods and constructors follow the same rules.

## 4b.1 Function Declaration

```silk
func Greet(name: String): String {
    return "Hello, $name!"
}

func Twice(n: Int) = n * 2        // the type is inferred
func Log(text: String) { }        // returns Unit
```

A function with a block body has the return type that it declares, or `Unit`. One that returns `Unit` has nothing to return, so `return` can't have a value there, not even a call that returns nothing. Only a function with an expression body [infers its type](03-types.md#36-type-inference).

### Entry Point

A program starts at the top-level function `Main`. It has no parameters and returns `Unit` or `Int`. An `Int` is the exit code of the process.

### Parameters

A parameter has one name, which the body and the callers use. There are no separate labels for callers: a parameter of .NET has a single name too, so a label would differ from what C# sees.

A parameter can't have the type `Unit`.

### Default Parameters

```silk
func Range(start: Int, end: Int = start + 10): String = "$start..$end"

Range(5)        // "5..15"
Range(5, 6)     // "5..6"
```

Unlike in C#, a default can be any expression. It is computed anew for every call that omits the argument, after the arguments that are given. It can use the parameters before it. In a method it can also read `self`, but not change it.

### Named Arguments

```silk
func Format(value: Int, prefix: String = "", suffix: String = ""): String = prefix + value + suffix

Format(42, suffix: "px")            // "42px"
Format(suffix: "px", value: 42)     // the same
```

Named arguments can come in any order and skip parameters that have a default. As in C#, a positional argument can follow a named one only if that is in its own position. The arguments run in the order in which they are written.

## 4b.2 Overloads

Functions can share a name if their parameter types differ. Another return type or other parameter names are not enough, and neither is the `?` of a reference type, which is not part of a .NET signature.

### Overload Resolution

A call considers the overloads that its arguments fit, by number, names and types. Among them it chooses much as C# does:

1. The overload whose parameter types are closer to the arguments wins. The same type is closest, and `Stream` is closer than `Any`.
2. Then one that needs no default value wins.
3. If nothing decides, the call is ambiguous, which is an error. Silk never picks one by the order in the source.

Once there are [`vararg` parameters](#vararg-parameters), one without them wins before the defaults count.

```silk
func Show(value: Int): String = "Int"
func Show(value: Double): String = "Double"
func Show(value: Any): String = "Any"

Show(2)      // "Int"
Show(2.5)    // "Double"
Show("a")    // "Any"
```

### Levelled Lookup

A name is looked up from the inside out: first the members of the type, then the functions of the program, then the built-in ones. An inner level is only chosen if the call fits one of its functions. In C#, the innermost function hides the others even if it doesn't fit. In Silk, your own overload doesn't take them away:

```silk
func Print(value: Int) { Print("int: $value") }    // calls the built-in one

Print(1)         // "int: 1"
Print("text")    // "text"
```

A variable whose value can't be called hides no function of its name, as it would in C#. Values that can be called are not built yet ([V11](https://github.com/alexanderuv/silk-lang/issues/12)). `self.Name` means the member where a local has the same name.

### Members and Base Classes

Every class is a level as well. A method of the derived class that fits the call is chosen over a better match in the base class, as in C#:

```silk
open class Base {
    func M(text: String): String = "Base"
}

class Derived : Base() {
    func M(value: Any): String = "Derived"
}

Derived().M("hi")    // "Derived"
```

An override counts where the member was first declared. The members of interfaces come after those of the classes, and those of an interface before those of the ones it extends.

If several interfaces declare the same method, it is one method in Silk. A call can use the parameter names of each. In C#, such a call is ambiguous unless the names decide.

### Generic Overloads

Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)). Between overloads that fit equally well, one that isn't generic wins, and then the one whose parameters say more, such as `List<T>` over `T`.

## 4b.3 Special Parameters

### Vararg Parameters

Not built yet ([V14](https://github.com/alexanderuv/silk-lang/issues/15)). A `vararg` parameter takes any number of arguments. In the body it is a read-only `List`:

```silk
func Sum(vararg numbers: Int): Int {
    var total = 0
    for n in numbers { total += n }
    return total
}

Sum(1, 2, 3)             // 6
Sum(*array)              // passes the elements of an array
Sum(*list.ToArray())     // a list is copied, and the call shows it
```

`*` passes the array itself and copies nothing, so it takes only an array, and is the only argument for the parameter. Without `*`, an array is one argument. The call shows which is meant, also where the parameter takes `Any?`.

Parameters after a `vararg` one are passed by name.

Calling a .NET `params` method with separate arguments or `*` is not built yet either.

### The ref Parameter Modifier

A `ref` parameter is the caller's variable. The call shows with `&` that the variable can change. .NET's `ref` and `out` parameters are passed in the same way:

```silk
var n: Int
if Int.TryParse("5", &n) { Print(n) }

func Increment(counter: ref Int) { counter += 1 }    // not built yet
Increment(&n)
```

What follows `&` is a variable of exactly the parameter's type: a local, an array element or a .NET field. A property isn't one. For an `out` parameter it can be a `let` that has no value yet.

Declaring `ref` parameters in Silk is not built yet ([V18](https://github.com/alexanderuv/silk-lang/issues/19)).

## 4b.4 Local Functions

Not built yet ([V11](https://github.com/alexanderuv/silk-lang/issues/12)). A function can be declared inside another one, and can use and change the variables around it. Types can be declared inside a function, too.

```silk
func Counter(): () -> Int {
    var count = 0
    func Increment(): Int { count += 1; return count }
    return \Increment
}
```

## 4b.5 Extensions

Not built yet ([V13](https://github.com/alexanderuv/silk-lang/issues/14)).

### Extension Functions

A function or computed property can be added to an existing type from outside. As in C#, it is a static method and is chosen by the static type of the value, so it can't be overridden:

```silk
func String.Shout(): String = self.ToUpper() + "!"
func String?.OrEmpty(): String = self ?? ""

var String.LastChar: Char
    get() = self[Length - 1]

"hi".Shout()    // "HI!"
```

It can't use `private` members of the type, and an extension property can't be stored.

### Extension Blocks

An extension block is part of the type itself, like a partial class in C#. It spreads the members of a type over several places. It can use and declare `private` members, and can add an interface:

```silk
class Person(let Name: String)

extension Person : IComparable<Person> {
    override func CompareTo(other: Person?): Int = Name.CompareTo(other?.Name)
}
```

It can't add stored properties or constructor parameters. It extends types of the same assembly. Whether it can also extend others, such as `Int`, is [to be settled](https://github.com/alexanderuv/silk-lang/issues/14).
