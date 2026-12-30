# Chapter 4a: Inheritance and Interfaces

A class has at most one base class and any number of interfaces, as in C#. A struct can only implement interfaces. [Chapter 4](04-declarations.md) is about classes and structs themselves.

## 4a.1 Class Inheritance

```silk
open class Animal(let Name: String) {
    open func Speak(): String = "..."
}

class Dog(name: String) : Animal(name) {
    override func Speak(): String = "Woof!"
}
```

Classes and members are final unless they are marked `open`. In C#, only members are. A class that others can extend is a promise: they may depend on how it works inside. `open` makes that promise visible. Adding it later breaks nobody, but removing it breaks every class that extends this one. An `override` can be overridden again, unless it is marked `final` too.

An `abstract` class can't be created. It can leave out members, and every subclass that isn't `abstract` has to supply them. An abstract class can always be extended:

```silk
abstract class Shape {
    abstract func Area(): Double
    func Describe(): String = "Area: ${Area()}"
}

class Circle(let Radius: Double) : Shape() {
    override func Area(): Double = Math.PI * Radius * Radius
}
```

A .NET class can be extended unless it is `sealed` or `static`, or has something that a Silk class can't supply, such as an `internal` abstract member.

### Calling the Base Constructor

A class with a primary constructor calls the base constructor in its header, as `Dog` does. In a class that has only `init(...)` constructors, each of them calls it:

```silk
class Cat : Animal {
    let Lives: Int

    init(name: String, lives: Int) : super(name) {
        Lives = lives
    }
}
```

`: super(...)` can be left out when the base constructor needs no arguments.

The properties of the primary constructor are assigned first, before the base class is constructed. After it come the initializers and `init` blocks of the class, and last the body of an `init(...)`. These can read what the base class has set up. They can't assign its `let` properties, but the `init` blocks and bodies can assign those that C# declares with `init`, as in a C# subclass.

In C#, initializers run before the base class, so they can't read what it has set up.

A base class that calls an open member while it is constructed runs the override of a class whose own initializers have not run yet. The override then sees zero or `null` in those properties. Such a call is a warning:

```silk
open class Page {
    init { Print(Title()) }                        // WARNING: runs the override too early
    open func Title(): String = "Page"
}

class Report : Page() {
    let Year: Int = 2026
    override func Title(): String = "Report $Year" // prints "Report 0"
}
```

### Overriding Members

`override` is required, both for a member of a base class and, unlike in C#, for one of an interface. Hiding an inherited member is an error, so there is no `new` as in C#. A member that the class can't use, such as a `private` one, doesn't count.

An override has the same parameter types and the same visibility as what it overrides. It can return a more specific type:

```silk
open class Node { open func Clone(): Node = Node() }
class Leaf : Node() { override func Clone(): Leaf = Leaf() }
```

`F(String)` and `F(String?)` are one method, because .NET can't tell them apart. An override can return a `Node` where the base class returns a `Node?`, and take a `String?` where that takes a `String`, but not the reverse.

An override declares no default values. It has those of the member that it overrides, so a call uses the same ones whatever the static type of the object is. In C#, an override can declare others. An override can rename its parameters, and a named argument uses the names that the static type has.

Properties are overridden like methods. A stored property can override a computed one and the reverse, and, unlike in C#, an override can add a setter. A stored override has a field of its own.

Every class can override `ToString`, `GetHashCode` and `Equals`. One that overrides `Equals` must override `GetHashCode` too.

## 4a.2 Interfaces

### Interface Members

```silk
interface Named {
    let Name: String                       // needs a getter
    var Nick: String                       // needs a getter and a setter
    func Greeting(): String = "Hi, $Name"  // a default
}
```

An interface has methods and properties, with or without a body, but no state, constructors or nested types. Its members are `public`. One with a body can be `private`, and then only the interface uses it.

An interface can extend others and override their defaults. An override without a body makes the member abstract again.

### Interface Implementation

```silk
class User(override let Name: String, override var Nick: String) : Named

let user = User("Ann", "A.")
user.Greeting()    // "Hi, Ann"
```

Defaults are members of the class. In C# they can be called only through the interface. A default still comes last: a method of the class or its base classes that fits the call is chosen first.

An inherited member can implement an interface member without a new declaration, also one of a .NET class. Whatever implements an interface member is `public`, or explicit as below.

An `abstract` class can leave members of its interfaces to its subclasses, as if it had declared them `abstract override`. The subclasses implement them with `override`, and don't have to list the interface again. If the declarations that the class inherits don't agree on a member, it must declare or implement the member itself:

```silk
interface Shape { func Scale(by: Int) }
interface Image { func Scale(factor: Int) }

abstract class Icon : Shape, Image {
    abstract override func Scale(by: Int)    // ERROR without this line
}
```

Static members of a .NET interface are not inherited, as in C#: write `I.F()`, not `C.F()`.

A Silk method that takes no null never implements a member that does. This also holds when it overrides a C# method `F(string x)` that implements an `F(string? x)`, which C# only warns about. The class then has to implement the interface member itself. For the parameters of two C# methods, Silk is as lenient as C#. It is stricter about what they return: a C# method that may return null doesn't implement one that never does.

Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)): when two interfaces differ only in that one member returns an `Int` and the other an `Any`, as `IEnumerator<Int>` and `IEnumerator` do, a class declares only the `Int` one.

### Explicit Implementation

As in C#, a member can be implemented for one interface only. It is then no member of the type, and is used through the interface:

```silk
interface Reader { func Next(): String }
interface Counter { func Next(): Int }

class Lines : Reader, Counter {
    var Count: Int = 0

    override func Reader.Next(): String = "line $Count"
    override func Counter.Next(): Int { Count++; return Count }
}

let lines = Lines()
(lines as Counter).Next()    // 1
(lines as Reader).Next()     // "line 1"
lines.Next()                 // ERROR: not a member of 'Lines'
```

This settles every conflict between interfaces whose members no single member can implement. Subclasses inherit the implementation and can't override it. One that lists the interface again can implement the member again. An interface can also give a member of another one a default in this way.

### Methods Named like Accessors

In .NET, the getter of a property `Next` is a method `get_Next`. An accessor and a method of that name never implement each other in Silk, although .NET would match them and run the wrong one. Where that could happen, the compiler reports an error, and an explicit implementation solves it:

```silk
interface Source { func get_Next(): Int = 0 }
interface Queue { let Next: Int }

class Jobs : Source, Queue {
    override let Next: Int = 1                  // ERROR without the next line
    override func Source.get_Next(): Int = 2
}
```

### Diamond Problem Resolution

A member of the base class wins over any default. Among defaults, one that overrides another wins. If two are left, the type has to override the member, and can call them with `super<T>`:

```silk
interface A { func Test(): String = "A" }
interface B { func Test(): String = "B" }

class C : A, B {
    override func Test(): String = super<A>.Test() + super<B>.Test()
}
```

## 4a.3 Sealed Classes

Not built yet ([V12](https://github.com/alexanderuv/silk-lang/issues/13)). All subclasses of a `sealed` class are in its file. So a `when` that covers each of them needs no `else`:

```silk
sealed class Result<T> {
    class Success(let Value: T) : Result<T>()
    class Error(let Message: String) : Result<T>()
}

func Show(result: Result<String>): String = when result {
    is Result.Success -> "Got: ${result.Value}"
    is Result.Error -> "Error: ${result.Message}"
}
```

A struct can't be a case of a sealed class, because a .NET value type has no base class of its own choice.

### Enum Classes

Not built yet ([V12](https://github.com/alexanderuv/silk-lang/issues/13)). Unlike in C#, the entries of an enum can have data and members:

```silk
enum class Color(let Rgb: Int) {
    Red(0xFF0000),
    Green(0x00FF00);

    func Hex(): String = "#" + Rgb.ToString("x6")
}

Color.Red.Name       // "Red"
Color.Red.Ordinal    // 0
```

The issue lists what is open: the exact syntax, whether an enum is a .NET class or a value type, and how far it follows the enums of C#.
