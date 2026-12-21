# Chapter 4: Declarations

This chapter specifies classes, structs, interfaces, functions, properties, and other declarations.

## 4.1 Namespaces and Imports

### Namespace Declaration

A namespace declaration specifies the namespace for all declarations in the file:

```silk
namespace com.example.myapp
```

> **Rule 4.1:** Namespace declarations must appear first in the file (after comments).

> **Rule 4.2:** If omitted, declarations are placed in the root (unnamed) namespace.

### Import Declarations

Imports make external declarations available:

```silk
import System.Collections.Generic.List      // Single type
import System.Collections.Generic.List as GList  // Type with alias
import System.Text.StringBuilder as SB      // Alias for convenience
```

> **Rule 4.3:** The `as` clause provides an alias for the imported type. Namespace-level wildcard imports are not supported.

## 4.2 Structs

Structs are value types with automatic value equality, GetHashCode, ToString, Copy, and destructuring support. See [.NET Runtime Semantics](../dotnet-runtime-semantics.md) for design rationale.

### Struct Declaration

```silk
struct Point(let X: Int, let Y: Int)

struct Counter(var Count: Int) {
    mutating func Increment() {
        Count += 1
    }

    func Get(): Int = Count
}
```

Primary constructor parameters with `let` or `var` become fields:
- `let` fields are immutable (maps to `initonly` in IL)
- `var` fields are mutable

### local struct (Stack-Only)

`local struct` creates a stack-only type that cannot escape to the heap:

```silk
local struct Slice<T>(ptr: Ptr<T>, len: Int)
```

**Restrictions:**
- Cannot be boxed to `Any`
- Cannot be a field in a class
- Cannot be a field in a regular struct
- Cannot be captured in closures
- Cannot be used across `await` boundaries
- Can implement interfaces (following C# 13)

### The `mutating` Keyword

Methods that modify struct state must be marked `mutating`:

```silk
struct Counter(var Count: Int) {
    mutating func Increment() {
        Count += 1
    }

    func Get(): Int = Count  // Non-mutating, can be called on 'let' binding
}

let c1 = Counter(0)
c1.Increment()  // ERROR: cannot call mutating method on 'let' binding
c1.Get()        // OK

var c2 = Counter(0)
c2.Increment()  // OK: 'var' binding allows mutating calls
```

> **Rule 4.4:** A struct may change when it is held in one of these places:
>
> - a `var` local or a `ref` parameter
> - a writable array or `Span<T>` element, or another writable reference
> - a writable field of a class object
> - a `var` field of a struct that may change
> - a copy that is stored back (Rule 4.4.2)
>
> Inside a `mutating` member or an initializer, `self` may change too. Only on such a struct can code call a `mutating` method, assign a `var` field, or use a property or subscript setter. A setter that does not change the struct is the exception and can be used on any struct: a Silk setter that is not `mutating`, or a .NET setter where the setter or its struct is marked `readonly`. A `let` binding to an array or class object does not stop the structs inside it from changing (Rule 6.4).

> **Rule 4.4.1:** `mutating` applies only to struct members, including those in an [extension block](#471-extension-blocks) of a struct; on any other function, including an extension function, it is an error. Class and object methods are never marked, and there are no `mutating` parameters: a function changes the caller's struct through a [`ref` parameter](#the-ref-parameter-modifier). To promise that a function does not change a collection, give the parameter a [read-only type](03-types.md#310-collection-types):

```silk
func Total(items: List<Int>): Int                  // cannot call Add: the type has no such method
func Fill(items: MutableList<Int>, value: Int)     // may change the list
```

> **Rule 4.4.2:** A struct read from a property or a subscript is a copy, unless the property or subscript returns a reference as `Span<T>` does. The copy may change when that property or subscript could itself be assigned there: its setter can be called, and Rule 4.4 allows using it. After the change, the copy is stored back through that setter:

```silk
class Box(var Item: Counter)

let box = Box(Counter(0))
box.Item.Count = 5      // box.Item is now Counter(5)
box.Item.Increment()    // box.Item is now Counter(6)
```

> The rule applies at each step. In `a.P.Q.Count = 5`, where `P` and `Q` are structs, the copy of `Q` is stored into the copy of `P`, which is stored into `a`. A class object ends the chain, because it is changed in place. Otherwise the change is an error, for example when the property has no setter, or only a C# `init` accessor. A struct returned by a function call may not change, unless the call returns a reference.

> **Rule 4.4.2.1:** The object and any subscript arguments are evaluated once, then the right side of the assignment or the method's arguments, and only then is the copy read, changed and stored back. A compound assignment such as `box.Item.Count += f()` reads the copy before it evaluates the right side, as it reads the left side first for a local. A type's own `operator func +=` is a method call, so its argument is evaluated first. Each setter runs once.

> **Rule 4.4.3:** Silk cannot tell whether a .NET struct method or getter changes the struct when neither it nor the struct is marked `readonly`. It can always be called. It runs on the struct itself when the struct may change (Rule 4.4) and is not a copy, or part of a copy, that would need to be stored back. Anywhere else, such as on a `let` local, a property or a call result, it runs on a temporary copy, as in C#. That copy is not stored back, so any change is lost. To keep the change, copy the struct into a `var`, call the method, and assign the `var` back.

> **Rule 4.5:** Structs with only `let` fields are implicitly `readonly` (no defensive copies needed).

## 4.3 Classes

Classes are reference types allocated on the heap. Use for inheritance, recursive structures, and shared state.

### Class Declaration

```silk
class Person(let Name: String, var Age: Int) {
    // Class body
}
```

### Visibility Modifiers

| Modifier | Visibility |
|----------|------------|
| `public` | Visible everywhere (default for class members) |
| `internal` | Visible within the same module (default for top-level) |
| `protected` | Visible in class and subclasses |
| `private` | Visible only in the declaring scope |

### Inheritance Modifiers

| Modifier | Meaning |
|----------|---------|
| `open` | Can be extended or overridden |
| `final` | Cannot be extended or overridden (default) |
| `abstract` | Must be implemented in subclasses |
| `override` | Overrides a base class member |

### Primary Constructor

The primary constructor is part of the class header:

```silk
class Person(let Name: String, var Age: Int)
```

Parameters with `let` or `var` become properties:

```silk
class Person(
    let Name: String,        // Read-only property
    var Age: Int,          // Mutable property
    email: String            // Constructor parameter only (not a property)
)
```

Default parameter values:

```silk
class Person(
    let Name: String,
    var Age: Int = 0,
    let Country: String = "Unknown"
)
```

### Initializers

Initializers (named `init`) provide additional construction logic:

```silk
class Person(let Name: String) {
    let UpperName: String

    init() {
        require(Name.IsNotEmpty()) { "Name cannot be empty" }
        UpperName = Name.ToUpper()
    }
}
```

Additional initializers can take parameters:

```silk
class Person {
    let Name: String
    let Age: Int

    init(name: String) {
        self.init(name: name, age: 0)
    }

    init(name: String, age: Int) {
        self.Name = name
        self.Age = age
    }
}
```

> **Rule 4.6:** Initializers must delegate to another initializer via `self.init(...)` or to a superclass via `super.init(...)`.

### Deinitializers

Deinitializers run when an object is garbage collected:

```silk
class Resource {
    deinit {
        Cleanup()
    }
}
```

### Class Inheritance

```silk
open class Animal(let Name: String) {
    open func Speak(): String = "..."
}

class Dog(name: String) : Animal(name) {
    override func Speak(): String = "Woof!"
}
```

> **Rule 4.7:** Classes are `final` by default; use `open` to allow inheritance.

> **Rule 4.8:** Methods are `final` by default; use `open` to allow overriding.

> **Rule 4.9:** `override` modifier is required when overriding base members.

## 4.4 Interfaces

Interfaces define contracts with optional default implementations:

```silk
interface Drawable {
    func Draw()                          // Abstract method

    func GetColor(): String = "black"    // Default implementation
}

interface Named {
    let Name: String                    // Abstract property
}
```

### Interface Implementation

```silk
class Circle(override let Name: String) : Drawable, Named {
    override func Draw() {
        Print("Drawing circle: $Name")
    }
}
```

> **Rule 4.10:** All abstract members of implemented interfaces must be implemented (or inherited).

### Diamond Problem Resolution

When multiple interfaces provide default implementations for the same method:

```silk
interface A {
    func Test(): String = "A"
}

interface B {
    func Test(): String = "B"
}

class C : A, B {
    override func Test(): String = super<A>.Test() + super<B>.Test()
}
```

> **Rule 4.11:** Explicit override is required when inheriting conflicting default implementations.

## 4.5 Objects

### Object Declarations (Singletons)

```silk
object Logger {
    private let logs: MutableList<String> = []

    func Log(message: String) {
        logs.Add(message)
        Print(message)
    }
}

// Usage
Logger.Log("Application started")
```

> **Rule 4.12:** Object declarations create a single instance, initialized lazily on first access.


## 4.6 Sealed Classes

Sealed classes restrict inheritance to known subclasses:

```silk
sealed class Result<out T> {
    class Success<T>(let Value: T) : Result<T>()
    class Error(let Message: String) : Result<Nothing>()
    object Loading : Result<Nothing>()
}

func Handle(result: Result<String>): String = when result {
    is Result.Success -> "Got: ${result.Value}"
    is Result.Error -> "Error: ${result.Message}"
    Result.Loading -> "Loading..."
    // No else needed - exhaustive
}
```

> **Rule 4.13:** All subclasses of a sealed class must be declared in the same file.

> **Rule 4.13.1:** A struct cannot be a case of a sealed class. .NET value types cannot inherit from a class, so every case is a `class` or an `object`.

> **Rule 4.14:** `when` expressions on sealed class instances are exhaustive if all subclasses are covered.

### Enum Classes

```silk
enum class Color(let Rgb: Int) {
    Red(0xFF0000),
    Green(0x00FF00),
    Blue(0x0000FF);

    func Hex(): String = "#${Rgb.ToString(16).PadLeft(6, '0')}"
}

let color = Color.Red
Print(color.Name)      // Red
Print(color.Ordinal)   // 0
Print(color.Hex())     // #ff0000
```

## 4.7 Functions

### Function Declaration

```silk
func Greet(name: String): String {
    return "Hello, $name!"
}

// Single-expression form
func Greet(name: String): String = "Hello, $name!"

// Return type inference (single-expression)
func Greet(name: String) = "Hello, $name!"

// Unit return (implicit)
func Log(message: String) {
    Print(message)
}
```

> **Rule 4.15:** Block-bodied functions without an explicit return type return `Unit`. Single-expression functions without one infer it from the expression (see [3.6](03-types.md#36-type-inference)).

### Entry Point

A program starts at its top-level `Main` function:

```silk
func Main() {
    Print("Hello")
}

// Returning Int sets the process exit code
func Main(): Int {
    return 0
}
```

> **Rule 4.15.1:** `Main` takes no parameters and returns `Unit` or `Int`. An `Int` return value becomes the process exit code. When `Main` is overloaded, the overload without parameters is the entry point and the others are ordinary functions.

### Parameters

A parameter is written `name: Type`. An argument is passed by position, or by the parameter's name:

```silk
func Send(recipient: String, message: String) {
    Print("Sending '$message' to $recipient")
}

Send("Alice", "Hello")                       // Positional
Send(recipient: "Alice", message: "Hello")   // Named by the parameter names
```

> **Rule 4.16:** A parameter is `name: Type`, wherever parameters appear: functions, `init`, primary constructors and subscripts. There are no external parameter labels; writing `label name: Type` or `_ name: Type` is a syntax error. A named argument uses the parameter name. A parameter cannot have type `Unit`; an argument passed for such a parameter is not checked against it.

### Default Parameters

A parameter may declare a default value after `=`. A call may then omit the parameter's argument, and the parameter takes its default:

```silk
func Greet(name: String, greeting: String = "Hello"): String {
    return "$greeting, $name!"
}

Greet("Alice")                       // "Hello, Alice!"
Greet("Bob", greeting: "Hi")         // "Hi, Bob!"
```

A default is an expression, checked against the parameter's type as an initializer is: it must convert to that type implicitly. It is part of the declaration, not of the body, so it cannot `return`.

Defaults are evaluated on every call that omits their argument, never once and shared. A call first evaluates the arguments it passes, in source order, and then the defaults of the parameters it omits, from left to right:

```silk
func Tag(text: String): String {
    Print("eval $text")
    return text
}

func Show(a: String, b: String = Tag("b"), c: String = Tag("c")): String = "$a $b $c"

Show(Tag("a"))      // prints "eval a", "eval b", "eval c"
Show(Tag("x"), "y") // prints "eval x", "eval c"
```

A default may refer to the parameters declared before it. It sees their values for this call, whether passed by the caller or taken from their own defaults. Referring to the parameter itself or to a later one is an error:

```silk
func Box(width: Int, height: Int = width): Int = width * height

func Range(start: Int, end: Int = start + 10, step: Int = (end - start) / 5): String = "$start..$end by $step"

Box(3)              // 9: 'height' takes the value of 'width'
Range(0)            // "0..10 by 2": 'step' uses the default of 'end'
Range(0, 20)        // "0..20 by 4"

func Bad(width: Int = height, height: Int) { }   // error: 'height' is declared after 'width'
```

> **Rule 4.16.1:** A default value must convert implicitly to the parameter's type.
>
> **Rule 4.16.2:** A call may omit the argument of any parameter that has a default; every parameter without a default still needs an argument.
>
> **Rule 4.16.3:** Each call that omits an argument evaluates that parameter's default anew, after the passed arguments, in parameter order.
>
> **Rule 4.16.4:** A default value may refer only to the parameters declared before its own, and sees their values for the same call.

### Named Arguments

```silk
func Format(
    value: Int,
    prefix: String = "",
    suffix: String = "",
    pad: Int = 0
): String = prefix + value.ToString().PadLeft(pad, '0') + suffix

Format(42, suffix: "px", pad: 4)  // "0042px"
Format(42, pad: 4)                // "0042": 'prefix' and 'suffix' take their defaults
Format(pad: 4, value: 42)         // "0042": named arguments skip defaults in any order

func Move(x: Int, y: Int) { }

Move(y: 2, x: 1) // OK: named arguments may come in any order
Move(x: 1, 2)    // OK: 'x' is named in its own position, so '2' fills 'y'
Move(y: 2, 1)    // ERROR: a positional argument cannot follow a named argument that is not in its own position
```

Arguments run in the order they are written, not in parameter order:

```silk
func Tag(text: String): String {
    Print("eval $text")
    return text
}

func Pair(first: String, second: String): String = "$first $second"

Pair(second: Tag("b"), first: Tag("a"))   // prints "eval b", then "eval a"; returns "a b"
```

> **Rule 4.17:** A named argument names a parameter of the called function; naming a parameter that does not exist is an error. Positional arguments fill parameters from the left, and named arguments may follow in any order. A positional argument may follow a named one only if every named argument before it is in its own position. Each parameter receives at most one argument, and a parameter without a default value must receive one. Arguments are evaluated once each, in the order they are written, whatever the order of the parameters they fill; the defaults of omitted parameters are evaluated after them (rule 4.16.3).

### Overloads

Several top-level functions can share a name when their parameter types differ. Each is its own .NET method, and all of them have that name:

```silk
func Describe(value: Int): String = "one: $value"
func Describe(value: Int, unit: String): String = "two: $value $unit"
func Describe(count: Long): String = "count: $count"

Describe(2, "kg")      // Describe(value: Int, unit: String): the only one taking two arguments
Describe(count: 3)     // Describe(count: Long): the only one with a parameter named 'count'
Describe(value: 1)     // Describe(value: Int)

func Describe(other: Int): Int = 0   // ERROR: same parameter types as Describe(value: Int)
```

> **Rule 4.17.1:** Overloads must differ in their parameter types. A declaration whose parameter types match an earlier overload's is an error, even when its parameter names or return type differ.

#### Overload Resolution

A call to an overloaded name chooses one overload in four steps:

1. **Arity, defaults and names.** Keep the overloads whose parameters the arguments fill, as Rule 4.17 matches them. The call passes no more arguments than the overload has parameters, it leaves out only parameters that have a default, and every named argument names one of the overload's parameters.
2. **Argument types.** Of those, keep the overloads whose parameter types each argument converts to implicitly (Rule 3.8): its own type, or a type it widens to. An unsuffixed integer literal also fits any integer type its value fits (Rule 3.1.1), and `Float` or `Double` when that type represents its value exactly. An expression of type `Nothing` fits any parameter (Rule 3.4.1), a conditional (`if`, `when` or a ternary) fits when each of its branches does, its literals then taking the parameter type (Rule 5.9.2), and an expression of type `Unit` fits no parameter (Rule 4.16). A conditional with a branch that does not convert to the parameter type does not fit that overload, even when its branches have no common type of their own.
3. **Most specific.** An argument matches a parameter exactly when its own type is the parameter's type. The own type of an unsuffixed integer literal is `Int` or `Long` (Rule 5.1), so a literal that adapts to another type does not match it exactly. One overload is more specific than another when, parameter by parameter, an argument that fits the other's parameter better also fits its own as well, and at least one argument fits its own better. An argument fits a parameter better when it matches that parameter's type exactly and not the other's: an exact match beats a widening. A conditional whose branches have no common type of their own (`if c { a } else { b }` with `a: Int16` and `b: UInt16`) matches no parameter exactly; it fits better the parameter whose type converts implicitly to the other's, so with `Show(Float)` and `Show(Double)` it chooses `Show(Float)`. The call chooses the overload that is more specific than every other one left.
4. **Fewest defaults.** When several overloads are left that none is more specific than, those that fill no parameter from a default win. The call chooses the only one of them, or, when several fill no parameter from a default or all of them fill one, it is ambiguous.

```silk
func Describe(value: Int): String = "Int $value"
func Describe(value: Double): String = "Double $value"

Describe(2)      // Describe(value: Int): 2 is an Int, which matches exactly
Describe(2.5)    // Describe(value: Double): a Double does not convert to Int

func Add(a: Int, b: Long): Long = a + b
func Add(a: Long, b: Int): Long = a + b

let n: Int = 1
Add(n, n)        // ERROR: ambiguous; each overload matches one argument exactly and widens the other
Add(n, 2L)       // Add(a: Int, b: Long): only it accepts a Long second argument

func Pad(width: Int): String = "$width"
func Pad(width: Int, fill: Int = 0): String = "$width $fill"
func Pad(width: Int, label: String = ""): String = "$width $label"

Pad(3)           // Pad(width: Int): the others fill a parameter from a default
Pad(3, 4)        // Pad(width: Int, fill: Int)
```

> **Rule 4.17.2:** A call chooses among overloads in order: by arity, defaults and argument names (Rule 4.17), then by argument types, where each argument must convert implicitly to its parameter's type, then by specificity, where an exact match beats a widening parameter by parameter and a conditional without a type of its own prefers the parameter type that converts to the other, and last in favor of the overloads that fill no parameter from a default.

> **Rule 4.17.3:** When no overload fits a call, the call is an error that lists every candidate, at its declaration or, for a built-in, at the call. An argument of type `Unit` in a call no overload fits is reported as having no value; when it is all that keeps an overload from fitting, that is the only error. Likewise, a conditional argument whose branches have no common type, in a call no overload fits, is reported as having incompatible branches, and that is the only error when it is all that keeps an overload from fitting. When several overloads fit, none is more specific than all the others, and the tie is not broken by defaults, the call is ambiguous, an error that lists the tied overloads: those that fill no parameter from a default when there are any, otherwise every overload no other is more specific than.

> **Rule 4.17.4:** When exactly one overload fits a call by arity, defaults and names, but its argument types do not, the call is checked against that overload, and the error names the argument that does not convert.

#### Levelled Lookup

A name is looked up in levels. The program's top-level functions form an inner level, and the built-in functions (Appendix C) an outer one. A top-level function may share a built-in's name, even with the same parameter types. A local variable or parameter of the same name sits at a level of its own, inside the top-level functions. It is a candidate there only when its value can be called and the call fits it, as a value of a function type can; otherwise it hides no function of the name.

A call takes the innermost level that has a candidate the call fits, by arity, defaults, names and argument types (steps 1 and 2 above), and chooses among that level's fitting candidates only, by specificity and then defaults (Rule 4.17.2). An inner level therefore shadows an outer one only for the calls it has a fitting candidate for, and the overloads within one level are weighed together. The built-in `Print` takes a single value for now, without the `vararg`, `separator` and `terminator` parameters of Appendix C, and fits an argument of any type except `Unit`.

```silk
func Print(value: Int) {
    Print("int: $value")   // the built-in Print: no top-level Print takes a String
}

Print(1)         // the top-level Print(value: Int); prints "int: 1"
Print("text")    // the built-in Print; prints "text"
Print(2.5)       // the built-in Print: a Double does not convert to Int

func Main() {
    let Print = 3
    Print("hi")  // the built-in Print: an Int cannot be called, so the variable hides nothing
}
```

> **Rule 4.17.5:** A call chooses among the candidates of the innermost level that has one it fits by arity, defaults, names and argument types, and ignores the outer levels. When that level's fitting candidates are ambiguous, the call is ambiguous, whatever an outer level holds. When no level has a fitting candidate, Rules 4.17.3 and 4.17.4 apply to the candidates of every level together. A local variable or parameter that shares the name is a candidate at its own level only when the call fits it, so one whose value cannot be called hides no function. A call of a name that no function has, only a variable or parameter whose value cannot be called, is an error.

### Vararg Parameters

```silk
func Sum(vararg numbers: Int): Int {
    var total = 0
    for n in numbers { total += n }
    return total
}

Sum(1, 2, 3)           // 6
Sum(1, 2, 3, 4, 5)     // 15

let array = [1, 2, 3]
Sum(*array)            // Spread operator
Sum(0, *array, 4)      // Mixed
```

> **Rule 4.18:** At most one parameter may be `vararg`. `vararg` goes before the parameter's name, and in a primary constructor after any other modifiers and before `let` or `var`. In a function's parameters, `ref` goes after the colon, before the type.

> **Rule 4.19:** `vararg` parameters are typically last; if not, subsequent arguments must be named.

### Extension Functions

Extension functions add methods to existing types using Kotlin-style syntax:

```silk
func String.AddExclamation(): String = self + "!"

"Hello".AddExclamation()  // "Hello!"

// Generic extension function
func List<T>.SecondOrNull<T>(): T? = Count >= 2 ? self[1] : null

// Extension on nullable type
func String?.OrEmpty(): String = self ?: ""
```

> **Rule 4.20:** Extension functions do not actually modify the extended class.

> **Rule 4.21:** Extensions are resolved statically based on declared type, not runtime type.

### Extension Properties

Extension properties add computed properties to existing types:

```silk
var String.WordCount: Int
    get() = self.Split(" ").Filter { it.IsNotEmpty() }.Count

var String.LastChar: Char
    get() = self[Length - 1]

"hello world".WordCount  // 2
"hello".LastChar         // 'o'
```

> **Rule 4.21.1:** Extension properties cannot have backing fields; they must be computed.

## 4.7.1 Extension Blocks

Extension blocks partition a type's implementation across multiple locations, similar to C#'s partial classes or Swift's extensions. Unlike extension functions which add methods to external types, extension blocks organize code for types you control.

### Basic Extension Block

```silk
// Primary definition
class Person(let Name: String, let Email: String)

// Extend with additional functionality
extension Person {
    func Greet(): String = "Hello, I'm $Name"

    func SendEmail(message: String) {
        Mailer.Send(to: Email, body: message)
    }
}

// Another extension, perhaps in another file
extension Person {
    var Initials: String
        get() = Name.Split(" ").Map { it[0] }.JoinToString("")
}
```

### Conformance Extensions

Extension blocks can add interface conformance:

```silk
interface Serializable {
    func Serialize(): String
}

interface Comparable<T> {
    func CompareTo(other: T): Int
}

class Person(let Name: String, let Age: Int)

// Add Serializable conformance
extension Person : Serializable {
    func Serialize(): String = """{"name": "$Name", "age": $Age}"""
}

// Add Comparable conformance in a separate extension
extension Person : Comparable<Person> {
    func CompareTo(other: Person): Int = Name.CompareTo(other.Name)
}
```

### Extension Blocks vs Extension Functions

| Feature | Extension Functions | Extension Blocks |
|---------|--------------------|--------------------|
| Syntax | `func Type.name()` | `extension Type { }` |
| Purpose | Add methods to external types | Organize code for your own types |
| Access | Public members only | Full access including private |
| Location | Anywhere | Same module as type |
| Interface conformance | No | Yes |

```silk
// Extension function: adds to external type (e.g., from .NET)
func String.Shout(): String = self.ToUpper() + "!"

// Extension block: organizes your own type
class MyClass(let Value: Int)

extension MyClass {
    private func Helper(): Int = Value * 2  // Can access/add private members
    func Compute(): Int = Helper() + 1
}
```

> **Rule 4.21.2:** Extension blocks can only extend types defined in the same module.

> **Rule 4.21.3:** Extension blocks have full access to the extended type, including private members.

> **Rule 4.21.4:** Extension blocks can add interface conformance to types.

> **Rule 4.21.5:** Extension blocks cannot add stored properties or primary constructor parameters.

### Local Functions

Functions can be declared inside other functions:

```silk
func Outer() {
    func Inner(x: Int): Int = x * 2

    Print(Inner(5))  // 10
}
```

Local functions can access variables from the enclosing scope (closure):

```silk
func Counter(): () -> Int {
    var count = 0
    func Increment(): Int {
        count += 1
        return count
    }
    return \Increment
}
```

### The ref Parameter Modifier

Pass by reference for explicit mutation:

```silk
func Increment(counter: ref Int) {
    counter += 1
}

var x = 5
Increment(&x)  // x is now 6
```

The call-site marker for a `ref` argument (`&x` above) is not yet in the grammar.

## 4.8 Properties

### Property Declaration

```silk
class Person {
    let Name: String = "Unknown"      // Read-only
    var Age: Int = 0                // Mutable
}
```

### Custom Accessors

```silk
class Rectangle(let Width: Int, let Height: Int) {
    var Area: Int
        get() = Width * Height

    var Scale: Double = 1.0
        set(value) {
            require(value > 0) { "Scale must be positive" }
            field = value
        }
}
```

> **Rule 4.22:** `field` refers to the backing field in custom accessors.

### Computed Properties

Properties without backing fields must use `var` (not `let`) because their value is computed dynamically rather than being a constant:

```silk
var IsAdult: Bool
    get() = Age >= 18
```

> **Rule 4.22.1:** Computed properties must be declared with `var`, not `let`, since their value is not constant.

> **Rule 4.22.2:** A property setter that changes the struct it belongs to must be marked `mutating`, like a subscript setter (Rule 4.27). The setter generated for a `var` property without a custom `set` counts as `mutating`.

### Delegated Properties

```silk
let LazyValue: String by lazy {
    Print("Computing...")
    "Hello"
}

class User {
    var Name: String by Delegates.observable("") { _, old, new ->
        Print("Changed from $old to $new")
    }
}
```

## 4.9 Subscripts

Subscripts provide indexed access to types, similar to array bracket notation.

### Basic Subscript

```silk
class Matrix(let Rows: Int, let Cols: Int) {
    private var Data = Array<Int>(Rows * Cols, 0)

    subscript(row: Int, col: Int) -> Int {
        get() = Data[row * Cols + col]
        set(value) { Data[row * Cols + col] = value }
    }
}

let m = Matrix(3, 3)
m[0, 1] = 42         // set
let x = m[0, 1]      // get
```

### Read-Only Subscript

```silk
class ReadOnlyList<T>(private let Items: List<T>) {
    subscript(index: Int) -> T {
        get() = Items[index]
    }
}

// Single-expression shorthand
class ReadOnlyList<T>(private let Items: List<T>) {
    subscript(index: Int) -> T = Items[index]
}
```

### Multiple Subscripts

Types can define multiple subscripts with different parameter types:

```silk
class Dictionary<K, V> {
    subscript(key: K) -> V? { ... }
    subscript(key: K, defaultValue: V) -> V { ... }
}

let dict = Dictionary<String, Int>()
let val = dict["key"]                    // V?
let valOrDefault = dict["key", 0]        // V
```

> **Rule 4.25:** Subscripts must have at least one parameter.

> **Rule 4.26:** Subscripts can be overloaded by parameter types.

> **Rule 4.27:** Subscripts in structs that modify state must be marked `mutating` on the setter.

## 4.10 Abstract Classes

```silk
abstract class Shape {
    abstract func Area(): Double
    abstract func Perimeter(): Double

    func Describe(): String = "Area: ${Area()}, Perimeter: ${Perimeter()}"
}

class Circle(let Radius: Double) : Shape() {
    override func Area() = Math.PI * Radius * Radius
    override func Perimeter() = 2 * Math.PI * Radius
}
```

> **Rule 4.23:** Abstract classes cannot be instantiated directly.

> **Rule 4.24:** Abstract members must be overridden in non-abstract subclasses.
