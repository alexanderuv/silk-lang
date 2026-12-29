# Chapter 4: Declarations

This chapter is about files, structs, classes and properties. [Chapter 4a](04a-inheritance.md) is about inheritance and interfaces, and [chapter 4b](04b-functions.md) about functions and extensions. Declarations have the syntax of Kotlin and mostly work as in C#. The chapters explain the differences.

## 4.1 Namespaces and Imports

```silk
namespace Example.MyApp                     // for the whole file

import System.Text                          // the types declared directly in the namespace
import System.Text.StringBuilder            // one type
import System.Text.StringBuilder as Text    // one type, only under another name
```

The namespace comes first, then the imports. An import names a type or a namespace in full. There is no `.*` form, and a namespace has no alias. The types of `System` need no import.

### Type Name Lookup

A type name means the first of these that exists: a type of the program or of the file's own namespace, a type imported by its name, a built-in type, a type of an imported namespace, and a type of `System`. So importing a whole namespace never changes what `Int` or `List` means.

Unlike in C#, the namespaces around the file's own are not searched. A type is written with its simple or its full name, and nothing in between.

No top-level type can be named `Program`: that is the .NET class that holds the top-level functions and properties.

### Separating Declarations

Declarations and members end at a line break or a `;`, like [statements](06-statements.md#67-statement-termination). The header of a declaration goes on over line breaks until its body opens, so `:`, `,`, `=` or `{` can start a line.

## 4.2 Structs

A struct is a value type: assigning or passing it makes a copy. Silk has no `record`, because every struct already is one. Use a class for inheritance, recursion and shared state.

Properties and constructors work as in a [class](#43-classes). A struct can't contain other types.

### The `mutating` Keyword

A method or setter that changes its struct is marked `mutating`. C# has it the other way around, and marks the methods that change nothing. Because of the mark, the compiler knows which calls change a struct. It refuses them where the change would be lost:

```silk
struct Counter(var Count: Int) {
    mutating func Increment() { Count += 1 }
}

var counter = Counter(0)
counter.Increment()  // counter.Count is 1

let fixed = counter
fixed.Increment()    // ERROR: 'fixed' is declared with 'let'
```

A struct can change in a `var`, in an array element, and in a property that can be assigned. It can't change in a `let`, in a parameter or as the result of a call. In a [`ref` parameter](04b-functions.md#the-ref-parameter-modifier), once Silk has them, it can.

`mutating` is only for structs. For a class it would promise something that the compiler can't check, because .NET doesn't record which methods of a class change an object. To show that a function doesn't change a collection, use a [read-only type](03-types.md#310-collection-types) such as `List<Int>`, not `MutableList<Int>`. Generic types are not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)).

### Replacing a Whole Struct

A `mutating` member can assign `self`, as in `self = Counter(0)`. That replaces every property, also those declared with `let`.

### Structs Inside Properties and Subscripts

A property returns a copy of the struct that it holds. Where the property can be assigned, Silk changes that copy and stores it back through the setter. C# reports an error for the assignment, and loses the change of the method call:

```silk
class Box(var Item: Counter)

let box = Box(Counter(0))
box.Item.Count = 5      // box.Item is now Counter(5)
box.Item.Increment()    // box.Item is now Counter(6)
```

This works at every step of a longer path. The setter runs once, after the new value and the arguments have been computed, and not at all if they throw. Code in the body of a struct changes its stored properties in place.

Not built yet ([V15](https://github.com/alexanderuv/silk-lang/issues/16)): the same through a subscript, such as `list[0].Count = 5`.

A struct in a nullable value can't be changed there. Change a copy in a `var`, and assign it back.

### Methods That May Change a Struct

A .NET struct marks methods that change nothing with `readonly`, but many older ones lack the mark. Silk can't tell what an unmarked method does, so it always allows the call. On a struct that can't change, and on the value of a property, the method runs on a copy, as in C#, and a change is lost. To keep it, call the method on a copy in a `var`, and assign that back.

### Structs and Interfaces

A `mutating` method can implement a member of an interface. Converting the struct to the interface copies it into an object, and calls through the interface change that object:

```silk
interface Steps {
    func Step()
    func Twice() { Step(); Step() }
}

struct Walker(var N: Int) : Steps {
    override mutating func Step() { N += 1 }
}

var walker = Walker(0)
walker.Step()             // walker.N is 1
let steps: Steps = walker
steps.Twice()             // changes the object; walker.N is still 1
walker.Twice()            // ERROR: 'Twice' would change a copy
```

Called on the struct itself, a default member such as `Twice` runs on a copy, so the call is an error if it may change the struct. The compiler doesn't follow a default that casts `self` to another interface, and such a change is lost.

### Generated Members

Equality, a hash code, a text form and `Copy` come with every struct:

```silk
struct Point(let X: Int, let Y: Int)

Point(1, 2) == Point(1, 2)    // true
Point(1, 2).Copy(Y: 5)        // Point(1, 5)
```

Two values are equal when all their stored properties are, including those in the body. Here a `NaN` equals a `NaN`, as in a C# `record`.

`Copy` has a parameter for each `let` and `var` of the primary constructor. It copies everything else as it is, and runs no constructor and no setter.

A struct can override `Equals`, `GetHashCode` and `ToString`, and Silk then uses the override everywhere, also for `==`. One that overrides `Equals` must override `GetHashCode` too, because equal values need equal hash codes.

Not built yet: a property with an array type ([V10](https://github.com/alexanderuv/silk-lang/issues/11)), and [destructuring](06-statements.md#62-variable-declarations) ([V15](https://github.com/alexanderuv/silk-lang/issues/16)).

### Recursion, Zero Values and `readonly`

.NET can create a struct without running a constructor, with zero in every field as in a new array. A `String` property can then be null although its type has no `?`, and using it throws a `NullReferenceException`.

A struct can't contain itself, directly or through other structs or a `?`. One without `mutating` members is a `readonly struct` in .NET without saying so. The setter of a stored `var` counts as `mutating`.

### local struct (Stack-Only)

Not built yet ([V18](https://github.com/alexanderuv/silk-lang/issues/19)). A `local struct` is a `ref struct` of C#. It lives only on the stack, so it can hold a span, but can't become an `Any` or be stored in an object:

```silk
local struct Tokenizer(let Input: ReadOnlySpan<Char>, var Position: Int)
```

## 4.3 Classes

### Visibility Modifiers

| Modifier | Visible |
|----------|---------|
| `public` | everywhere; the default for members |
| `internal` | in the assembly; the default at the top level |
| `protected` | in the class, its subclasses and the types nested in them |
| `private` | in the file, or for a member in its type and the types nested in it |

The top level starts at the most restrictive sensible visibility, as the [language principles](../language-principles.md) ask. A declaration can't show a type that is less visible than itself. A `public` function can't return an `internal` class, for example.

A member that the code can't use takes no part in a call. The call finds the next one further out, such as one of a base class. As in C#, a subclass uses `protected` members only on objects of its own class.

`const` properties are not built yet ([V17](https://github.com/alexanderuv/silk-lang/issues/18)).

### Primary Constructor

```silk
class Person(
    let Name: String,        // a property that can't be assigned
    var Age: Int = 0,        // a property that can
    email: String = ""       // only a parameter
)
```

A parameter without `let` or `var` is not a member. It exists only while the object is created, so methods can't use it. In C# they can.

### Initializer Blocks and Additional Constructors

```silk
class Person(let Name: String) {
    let UpperName: String

    init { UpperName = Name.ToUpper() }        // runs for every Person

    init(first: String, last: String)          // another constructor
        : self("$first $last") { }
}
```

Where there is a primary constructor, every other one must call it with `: self(...)`, directly or through another one. So the primary constructor always runs. It is always `public`. To hide how objects are created, leave it out and declare a `private init(...)`.

### Construction Order

First the properties of the primary constructor are assigned. Then the property initializers and `init` blocks run together, in source order. The body of an `init(...)` comes last. [Chapter 4a](04a-inheritance.md#calling-the-base-constructor) says when the base class is constructed.

Every stored property must be assigned by then, `var` as well as `let`. Until all of them are, code can only assign them and read those that are assigned, and not use `self` in any other way. So a class can't call its own methods on an object that isn't finished, as it can in C#. Only a [base class](04a-inheritance.md#calling-the-base-constructor) can still do that:

```silk
class Page(let Title: String) {
    let Slug: String

    init {
        Show()                   // ERROR: 'Slug' is not assigned yet
        Slug = Title.ToLower()
        Show()
    }

    func Show() { Print("$Title ($Slug)") }
}
```

There are no finalizers. A class that owns a resource implements `IDisposable`.

### Nested Types

A type in a class is a member of the class: `Outer.Inner` outside, `Inner` inside. As in C#, its objects don't belong to an object of the outer class, so give them one if they need it.

Subclasses inherit nested types. Interfaces can't declare any. The header of a class is outside its body, and needs the full `Outer.Inner`.

## 4.4 Properties

```silk
class Temperature(var Celsius: Double) {
    var Fahrenheit: Double                      // computed
        get() = Celsius * 1.8 + 32
        set(value) { Celsius = (value - 32) / 1.8 }

    var Label: String = "outside"               // stored, with a setter of its own
        set(value) { field = value.Trim() }
}
```

A property is stored if it has no accessors of its own or one of them uses `field`, its backing field. A computed property is a `var`, also without a setter, because its value can change.

An initializer stores its value without running the setter. So does the first assignment during construction, unless the property has a setter of its own. Such a property therefore needs an initializer.

A setter can be less visible than its property, as with `private set`. The getter can't. In a struct, a setter that changes the struct is marked `mutating`.

### Top-Level Properties

```silk
let Greeting = Build()    // WARNING: 'Build' reads 'Name' before it is initialized
let Name = "Ann"

func Build(): String = "Hi " + Name
```

A top-level property has an initializer or is computed. The initializers of a file run once, in source order, before `Main` and before anything else at its top level is used. An initializer can't name a stored property that is declared after it, as it can in C#. If a function that it calls reads one, it sees zero or `null`, and the compiler warns.

### Delegated Properties

Not built yet ([V16](https://github.com/alexanderuv/silk-lang/issues/17)). `by` hands the accessors of a property to another object, as in `let Config: String by lazy { Load() }`. After a base type or a property's type, `by` always means delegation.

## 4.5 Objects

Not built yet ([V12](https://github.com/alexanderuv/silk-lang/issues/13)). An `object` is a class with a single instance, which is created when it is first used:

```silk
object Logger {
    func Log(message: String) { Print(message) }    // called as Logger.Log("started")
}
```

It can have a base class and interfaces, but no subclasses.

## 4.6 Subscripts

Not built yet ([V15](https://github.com/alexanderuv/silk-lang/issues/16)). A type can be indexed with `[...]` if it declares a subscript, which is an indexer in C#. It has accessors like a property and can be overloaded like a method:

```silk
subscript(row: Int, col: Int) -> Int {
    get() = data[row * Cols + col]
}
```

Whether `->` or `:` stands before the type is still to be settled.
