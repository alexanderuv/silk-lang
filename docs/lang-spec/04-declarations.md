# Chapter 4: Declarations

This chapter specifies classes, structs, interfaces, functions, properties, and other declarations.

## 4.1 Namespaces and Imports

### Namespace Declaration

A namespace declaration specifies the namespace for all declarations in the file:

```silk
namespace Example.MyApp
```

> **Rule 4.1:** Namespace declarations must appear first in the file (after comments).

> **Rule 4.2:** If omitted, declarations are placed in the root (unnamed) namespace.

> **Rule 4.2.1:** The namespace is emitted exactly as written. The class `Program`, which holds the top-level functions and properties, is in it.

### Import Declarations

Imports make external declarations available:

```silk
import System.Text                                // Every type in the namespace
import System.Collections.Generic.LinkedList      // Single type
import System.Text.StringBuilder as SB            // Type with an alias
import System.Text as T                           // error: a namespace cannot have an alias
```

> **Rule 4.3:** An import names a type or a namespace by its full name.
>
> - Importing a type makes its simple name available in the file, for every number of type parameters it is declared with. A nested type is imported through the type that contains it: `import System.Environment.SpecialFolder`.
> - Importing a namespace makes the types declared directly in it available, but not those of its nested namespaces.
>
> When a name is both, the import names the type. A name that is neither is an error, and so is a member of a type, such as `System.Math.Max`. There is no `.*` form.

> **Rule 4.3.1:** `as` gives an imported type another name. The type's own simple name is then not available through that import. A namespace cannot have an alias.

> **Rule 4.3.2:** The types declared directly in the namespace `System` are available in every file without an import.

### Type Name Lookup

> **Rule 4.3.3:** A simple type name is looked up in levels. The first level that has it, with the right number of type parameters, decides:
>
> 1. types declared in the program, and types in the file's own namespace
> 2. types imported by name or alias
> 3. Silk's built-in types
> 4. types of imported namespaces
> 5. types of `System` (Rule 4.3.2)
>
> The namespaces that enclose the file's namespace are not searched, and neither is the root namespace, so a file with a namespace imports a type of the root one by its name. Two imports that give one name to two different types are an error at the second one, and so is an import whose name is also that of a type declared in the program. When two imported namespaces have a type of the same name, only a use of the name is an error. Importing the same type or namespace twice is allowed.

> **Rule 4.3.4:** A type can always be written with its full name, such as `System.Text.StringBuilder`. A partial name such as `Text.StringBuilder` is not resolved through an import.

> **Rule 4.3.6:** A literal has its built-in type even when the program declares a type of that name. A top-level type cannot be named `Program`, the .NET class that holds top-level functions and properties ([10.5](10-interoperability.md#105-exposing-silk-to-net)).

### Separating Declarations

> **Rule 4.3.5:** Imports come after the namespace declaration and before every other declaration. The namespace declaration and each import end at a newline or `;`. A line that starts with `.` continues the name before it, as in an expression (rule 6.27). `as` must be on the line where the name ends.

> **Rule 4.3.7:** Top-level declarations, and the members of a type, end at a newline or `;`, like statements. Two of them on one line need a `;` between them, as in `interface Shape { func Area(): Double; func Name(): String = "shape" }`. The last one may have a `;` too, but a `;` with no declaration or member before it is an error.
>
> A declaration's header continues over newlines until its body opens or the declaration is complete. So `:`, `,`, `where`, `by`, `=` and the `{` of the body may each start a line or end one.
>
> A `by` after a base type of a class or object, written without constructor arguments, or after a property's type is therefore always a delegation. A statement that starts with a variable named `by`, directly after a declaration that could take a delegation, needs a `;` before it or backticks: `` `by` = 2 ``.

```silk
class CountingSet<T>(let inner: Set<T>)
    : Set<T>
        by inner
    where T : AnyObject
{
    var Lookups: Int = 0
}
```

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

Primary constructor parameters with `let` or `var` become properties, as in a class ([4.3](#43-classes)):
- a `let` parameter becomes a read-only property
- a `var` parameter becomes a property that can be assigned when the struct may change (Rule 4.4)

A parameter without either is not a member (Rule 4.4.9). In .NET each of these properties has a private backing field ([10.5](10-interoperability.md#105-exposing-silk-to-net)).

### Struct Bodies

Properties, initializer blocks and additional constructors in the body of a struct work as in a class ([4.3](#43-classes) and [4.8](#48-properties)).

```silk
struct Money(let Cents: Long) {
    init {
        Require(Cents >= 0) { "Cents cannot be negative" }
    }

    init(euros: Long, cents: Long) : self(euros * 100 + cents) { }

    var Euros: Long
        get() = Cents / 100
}

Money(2, 50).Euros    // 2
```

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
> - a writable field of a class object, or of a .NET struct that may change
> - in the body of a struct, a `var` property that is used through its backing field (Rule 4.4.2.2), of a value that may change
> - a copy that is stored back (Rule 4.4.2)
> - the object that a smart-cast value holds, for the members that the value had before the test ([Rule 7.12.2](07-null-safety.md#smart-cast-rules))
>
> Parentheses around one of these places do not make a copy, but `(c) = d` is not an assignment (grammar). Inside a `mutating` member, an initializer block or a constructor, `self` may change too.
>
> Only on such a struct can code call a `mutating` method, assign a property or a writable field, or use a subscript setter. A setter that does not change the struct is the exception and can be used on any struct: a Silk setter that is not `mutating`, or a .NET setter where the setter or its struct is marked `readonly`.
>
> A `let` binding to an array or class object does not stop the structs inside it from changing (Rule 6.4). The struct inside a nullable value is not in such a place: `c?.Increment()`, `c!!.Count = 5` and `c.Count = 5` are errors for a `var c: Counter?`. Copy its value into a `var` with `!!`, change the copy, and assign it back: `var copy = c!!`, `copy.Count = 5`, `c = copy`.

> **Rule 4.4.1:** `mutating` applies only to struct members, including those in an [extension block](#471-extension-blocks) of a struct; on any other function, including an extension function, it is an error. Class and object methods are never marked, and there are no `mutating` parameters: a function changes the caller's struct through a [`ref` parameter](#the-ref-parameter-modifier). To promise that a function does not change a collection, give the parameter a [read-only type](03-types.md#310-collection-types):

```silk
func Total(items: List<Int>): Int                  // cannot call Add: the type has no such method
func Fill(items: MutableList<Int>, value: Int)     // may change the list
```

### Structs and Interfaces

> **Rule 4.4.1.1:** A `mutating` method or setter of a struct may implement an interface member. Called on the struct, it needs a struct that may change (Rule 4.4). Called through the interface, it changes the object that the interface value refers to (Rule 6.4.1).

```silk
interface Steps {
    func Step()
    func Twice() { Step(); Step() }
}

struct Counter(var N: Int) : Steps {
    override mutating func Step() { N += 1 }
}

var c = Counter(0)
c.Step()              // c.N is 1
let s: Steps = c      // copies c into an object
s.Step()              // changes that object; c.N is still 1
s.Twice()             // changes that object twice more
c.Twice()             // ERROR: Twice may call Step on a copy of c (Rule 4.4.1.2)
```

> **Rule 4.4.1.2:** A default interface member that is called on a struct runs on a copy of it. On a value that a test has narrowed from a reference type to a struct, it runs on the object that the value holds instead ([Rule 7.12.2](07-null-safety.md#smart-cast-rules)), and is no error. Otherwise, the call is an error when the default may call a `mutating` member of the struct, because the change would be lost. That is the case when the struct implements a member of one of these interfaces with a `mutating` member, explicitly (Rule 4.10.6) or not:
>
> - the interface of the default, and those that it extends
> - an interface of the struct with a default that overrides a member of the interfaces in this list and runs for the struct, and those that this interface extends
>
> Convert the struct to the interface first and use that value: `let s: Steps = c`.
>
> The default values of an interface method (Rule 4.9.3) are also computed on a copy, or on the object if the method runs on it. A call on a struct that omits an argument is an error when the default value does either of these. Pass the argument instead:
>
> - It uses a member on `self`, written or implied, that is or may reach a `mutating` implementation: the member is one, or it is a default whose call would be an error above.
> - It uses `self` in any other way than as the receiver of a member (as a value, in a cast, as an argument, in an `if` or in a local), and the struct has a `mutating` implementation of a member of any of its interfaces.
>
> A cast inside a default member, inside another function that such a member gives `self` to, or of an object that such a member returns, does not count: a change made to the copy through it, by another interface of the struct, is lost without an error.

```silk
interface Numbered {
    func Next(): Int
    func Show(n: Int = Next(), by: Int = 1)
}

struct Ticket(var N: Int) : Numbered {
    override mutating func Next(): Int { N += 1; return N }
    override func Show(n: Int, by: Int) { Print("$n $by") }
}

var t = Ticket(0)
t.Show(t.Next())      // t.N is 1; the default value of 'by' changes nothing
t.Show()              // ERROR: Next would change a copy of t (Rule 4.4.1.2)
```

### Structs Inside Properties and Subscripts

> **Rule 4.4.2:** A struct read from a property or a subscript is a copy, unless the property or subscript returns a reference as `Span<T>` does, or the property is used through its backing field (Rule 4.4.2.2). The copy may change when that property or subscript could itself be assigned there: its setter can be called, and Rule 4.4 allows using it. After the change, the copy is stored back through that setter:

```silk
class Box(var Item: Counter)
struct Pair(var A: Counter, let B: Counter)

let box = Box(Counter(0))
box.Item.Count = 5      // box.Item is now Counter(5)
box.Item.Increment()    // box.Item is now Counter(6)

var pair = Pair(Counter(0), Counter(0))
pair.A.Count = 5        // pair is now Pair(Counter(5), Counter(0))
pair.B.Count = 5        // ERROR: 'B' is a 'let' property
```

> The rule applies at each step. In `a.P.Q.Count = 5`, where `P` and `Q` are structs, the copy of `Q` is stored into the copy of `P`, which is stored into `a`. A class object ends the chain, because it is changed in place. Otherwise the change is an error, for example when the property has no setter, or only a C# `init` accessor that the code cannot use (Rule 4.7.3). A struct returned by a function call may not change, unless the call returns a reference.

> **Rule 4.4.2.1:** The object and any subscript arguments are evaluated once, then the right side of the assignment or the method's arguments, and only then is the copy read, changed and stored back. A compound assignment such as `box.Item.Count += f()` reads the copy before it evaluates the right side, as it reads the left side first for a local. A type's own `operator func +=` is a method call, so its argument is evaluated first. Each setter runs once.
>
> A method called on a variable, or on a struct inside one that is reached without a copy, runs on the variable itself, so it sees changes that evaluating its arguments made. On a struct read from a property or subscript, a method that is not `mutating` runs on a copy that was read before its arguments were evaluated.
>
> If the right side, an argument or the method throws, the setter does not run, and the property keeps its old value.

> **Rule 4.4.2.2:** Code in the body of a struct uses a stored property of that struct through its backing field, on `self` and on any other value of the struct, unless the property has a custom accessor. A struct in such a property is therefore read and changed in place, without a copy. A property that runs on the object of a smart-cast value ([Rule 7.12.2](07-null-safety.md#smart-cast-rules)) is used through its accessors in the body too, as without the test. Code outside the body, which includes extensions, and any use of a property with a custom accessor follow Rules 4.4.2, 4.4.2.1 and 4.4.3. A backing field is not a variable that `&` accepts, so `&` before a property is an error in the body too (Rule 4.19.1).

```silk
struct Pair(var A: Counter) {
    mutating func Bump(): Int { A.Count = 10; return 5 }
    mutating func Add() { A.Count += Bump() }    // changes A in place
}

var pair = Pair(Counter(1))
pair.Add()                    // pair.A.Count is 6
```

### Methods That May Change a Struct

> **Rule 4.4.3:** Silk cannot tell whether a .NET struct method or getter changes the struct when neither it nor the struct is marked `readonly`. It can always be called. It runs on the struct itself when the struct may change (Rule 4.4) and is not a copy, or part of a copy, that would need to be stored back. On a value that a test has narrowed to a struct, it runs on the struct in the object if the value had the method or getter before the test ([Rule 7.12.2](07-null-safety.md#smart-cast-rules)). Anywhere else, such as on a `let` local, a call result, or a property used from outside its struct (Rule 4.4.2.2), it runs on a temporary copy, as in C#. That copy is not stored back, so any change is lost. To keep the change, copy the struct into a `var`, call the method, and assign the `var` back.
>
> The same applies to a method called on a value whose type is a type parameter, since it may be a struct. A default interface member runs on a copy when the type argument is a struct that does not override it.

### Replacing a Whole Struct

> **Rule 4.4.4:** `self = value` replaces the whole struct, including its `let` properties. It is allowed only in a `mutating` member of a struct. `self` is not a target for compound assignment, `++` or `--`.

```silk
struct Range(let Start: Int, let End: Int) {
    mutating func Clear() { self = Range(0, 0) }
}
```

### Generated Members

> **Rule 4.4.5:** Every struct has a generated `Equals`, `GetHashCode`, `==` and `!=`. Two values of the same struct are equal when all their stored properties are equal: the `let` and `var` parameters of the primary constructor, then the properties in the body that have a backing field, in source order, explicit ones (Rule 4.10.6) included. A computed property does not count.
>
> The values in the backing fields are compared by `==`, with two exceptions: `Float` and `Double`, nullable or not, are compared by `Equals`, so that a `NaN` equals a `NaN`, and a type for which `==` is not defined is compared by `Equals`. A collection is therefore compared by contents (Rule 5.5.5.1), and the hash code is computed from its contents too. Equal values have equal hash codes.

```silk
struct Team(let Members: List<String>)

Team(["Ann"]) == Team(["Ann"])    // true: the lists have the same contents
```

> **Rule 4.4.6:** A struct may replace a generated member with `override func Equals(other: Any?): Bool`, `override func GetHashCode(): Int` or `override func ToString(): String`. The replacement is used everywhere, including by `==`, by the text form (except as [rule 3.12.2](03-types.md#38-conversion-to-string) says) and by structs that hold the value. It cannot be `mutating`, because it is also called on values that may not change. A struct that overrides `Equals` must also override `GetHashCode`.
>
> Declaring one of these members without `override` is an error, and so is a method with the name and parameter types of another generated member, such as `func Equals(other: S)` or `func Copy(...)`, or of `GetType()`. The generated `==` and `!=` count under their .NET names, `op_Equality` and `op_Inequality`.

> **Rule 4.4.7:** The members of a type have different names, except that methods may be overloaded (Rule 4.17.1). A member cannot have the name of its type. A property cannot be named `Equals`, `GetHashCode`, `ToString` or `GetType`, nor, in a struct, `Copy` or `Deconstruct`. This includes nested types and the properties of the primary constructor. A method cannot have the .NET name and parameters of a generated accessor, such as `get_Name()`.

> **Rule 4.4.8:** Every struct has a generated method `Copy`, with one parameter for each `let` or `var` parameter of the primary constructor, of the same name and type and in the same order. Each defaults to the current value of its property. `Copy` returns a copy of the struct in which the given properties have new values. It runs neither the constructor nor a setter. State declared in the struct's body is copied, but is not a parameter. `Copy` is as visible as the least visible of these parameters and their types.

```silk
let p = Point(1, 2)
let q = p.Copy(Y: 5)    // Point(1, 5); p is unchanged
```

### Constructing a Struct

These rules apply to classes as well.

> **Rule 4.4.9:** A primary constructor parameter without `let` or `var` is not a member. It is visible only in the default values of later parameters, in the initializers of properties in the body, in initializer blocks, and in base constructor arguments. There it hides a member of the same name. In property initializers and initializer blocks, the name of a parameter with `let` or `var` means the property; in the other places it means the parameter. The same holds for classes.

> **Rule 4.4.10:** A type with neither a primary constructor nor an `init(...)` constructor has a constructor without parameters.

### Recursion, Zero Values and `readonly`

> **Rule 4.4.11:** A struct cannot contain itself, whether directly, through a nullable, or through a stored property of another struct. Use a class for a recursive structure. The error is reported at the property of each struct on the cycle.

> **Rule 4.4.12:** .NET can create a struct, or the elements of an array, with every backing field zero and no constructor run. A property of a non-nullable reference type is then null. The generated members accept such a value. Elsewhere it can be read and passed on without a check, and using one of its members throws `NullReferenceException`.

> **Rule 4.5:** A struct without a `mutating` member is implicitly `readonly` (no defensive copies needed). The setter generated for a `var` property counts as a `mutating` member (Rule 4.22.2), so the stored properties of such a struct are `let`, or `var` with a custom setter that does not change the struct.

### local struct (Stack-Only)

`local struct` creates a stack-only type that cannot escape to the heap:

```silk
local struct Slice<T>(ptr: Ptr<T>, len: Int)
```

**Restrictions:**
- Cannot be boxed to `Any`
- Cannot be the type of a stored property in a class
- Cannot be the type of a stored property in a regular struct
- Cannot be captured in closures
- Cannot be used across `await` boundaries
- Can implement interfaces (following C# 13)

## 4.3 Classes

Classes are reference types allocated on the heap. Use for inheritance, recursive structures, and shared state.

### Class Declaration

```silk
class Person(let Name: String, var Age: Int) {
    // Class body
}
```

The rules for the names of members (Rule 4.4.7), for constructor parameters without `let` or `var` (Rule 4.4.9) and for a type without any constructor (Rule 4.4.10) are the same as for structs.

### Visibility Modifiers

| Modifier | Visibility |
|----------|------------|
| `public` | Visible everywhere (default for members) |
| `internal` | Visible in the same assembly (default for top-level declarations) |
| `protected` | Visible in the class, its subclasses and the types nested in them (Rule 4.5.6) |
| `private` | Visible in the file, or for a member in the declaring type (Rule 4.5.2) |

> **Rule 4.5.1:** Without a modifier, a top-level declaration is `internal`, and a member of any type, a constructor included, is `public`. A member is never visible in a place where its type is not.

> **Rule 4.5.2:** A `private` top-level declaration is visible in its file. A `private` member is visible in the whole declaration of the type that has it, the default values of its primary constructor and its nested types included, for every object of that type. The enclosing type does not see the `private` members of a nested one.

> **Rule 4.5.3:** A declaration cannot show a type that is less visible than the declaration itself, as the type of a parameter, a property, a return value, a type argument or a bound, as the base class of a class, or as an interface that an interface extends. This holds whether the type is written or inferred. A member's own visibility is limited by that of the types around it, so a `public` member of an `internal` class may show an `internal` type. Neither of `internal` and `protected` covers the other: in a `public` class, a `protected` member cannot show an `internal` type, and an `internal` member cannot show a `protected` nested type. A `protected` nested type is visible in every subclass, so a `protected` member of a subclass may show the one that it inherits.

```silk
class Row(let Text: String)               // internal

public func First(): Row = Row("a")       // ERROR: Row is less visible than First
func Last(): Row = Row("z")               // OK: both are internal
```

> **Rule 4.5.4:** `protected` applies only to members of a class. It is an error on a top-level declaration, and on a member of a struct, an interface or an object, which have no subclasses.

### Where Modifiers Apply

> **Rule 4.5.5:** A modifier that has no meaning on its declaration is an error, and so is a repeated one. A declaration has at most one of `public`, `internal`, `protected` and `private`. Modifiers may come in any order. An initializer block takes none, and a constructor parameter without `let` or `var` takes only `vararg`. Apart from visibility, the modifiers apply to:

| Modifier | Declarations |
|----------|--------------|
| `open`, `final`, `abstract` | Classes, and members of classes (Rule 4.8.1) |
| `override` | Methods, properties and subscripts of types |
| `sealed` | Classes and interfaces |
| `const` | Properties |
| `mutating` | Methods and setters of structs (Rules 4.4.1 and 4.22.2) |
| `operator`, `infix` | Functions and methods |

### Using Protected and Hidden Members

> **Rule 4.5.6:** A `protected` member can be used in the class that declares it, in its subclasses in any assembly, and in types nested in these. In a subclass `D` the receiver is `self`, `super`, or a value of type `D` or a subtype of it, not of the base type. Outside the class that declares it, a `protected` constructor can be called only to construct the base part of a subclass. A .NET `protected internal` member of another assembly is treated as `protected`, and a `private protected` one is not accessible.

> **Rule 4.5.7:** A declaration that is not visible at a call is not a candidate for it. The lookup passes over it to a visible one further out, such as a member of a base class, and the same holds for a property. When no visible candidate has the name but a hidden one does, the error says that it is not accessible.
>
> For example, a C# class can hide the `public` method `Play` of its base class `Tape` with a `protected new virtual` one. When a Silk class overrides `Play`, it overrides the `protected` one. So a call of `Play` on an object of the Silk class means `Tape.Play` where the `protected` one is not visible, as in C#, and it runs that method and not the override.

### Primary Constructor

The primary constructor is part of the class header:

```silk
class Person(let Name: String, var Age: Int)
```

Parameters with `let` or `var` become properties:

```silk
class Person(
    let Name: String,        // Read-only property
    var Age: Int,            // Mutable property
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

### Initializer Blocks and Additional Constructors

An initializer block, `init { ... }`, holds code that runs while an object is created:

```silk
class Person(let Name: String) {
    let UpperName: String

    init {
        Require(Name.Length > 0) { "Name cannot be empty" }
        UpperName = Name.ToUpper()
    }
}
```

`init(...)` declares an additional constructor. Its header can call another constructor of the type with `: self(...)`:

```silk
class Person {
    let Name: String
    let Age: Int

    init(name: String) : self(name: name, age: 0) { }

    init(name: String, age: Int) {
        self.Name = name
        self.Age = age
    }
}
```

> **Rule 4.6:** In a type with a primary constructor, every other constructor must delegate to another constructor of the type with `: self(...)` in its header, so that the primary constructor always runs. In a type without one, a constructor either delegates in the same way or initializes the object itself, and a class with a base class calls its constructor as Rule 4.7.2 says.
>
> The call runs before the body of the constructor, which is required even when it is empty. Its arguments cannot use `self` or its members, and constructors cannot delegate to each other in a cycle.
>
> Only the header of a constructor can call another constructor for the same object. `self.init(...)` and `super.init(...)` are errors everywhere, because they always mean a constructor. So is `super(...)` anywhere but directly after the `:` in the header of a constructor. A method named `init` is called on `self` with backticks: `` self.`init`(...) ``.

> **Rule 4.6.1:** `init { ... }` is an initializer block: code that runs as part of constructing the object. `init(...) { ... }`, also with empty parentheses, declares an additional constructor. A type may have any number of both.

### Construction Order

> **Rule 4.6.2:** Creating an object runs these steps in order:
>
> 1. evaluate the arguments and the omitted defaults (Rule 4.16.3)
> 2. assign the primary constructor's properties
> 3. run the property initializers and initializer blocks together, in source order
>
> In a type without a primary constructor, the initializers and blocks run at the start of each constructor that does not delegate, before its body, and in the constructor of Rule 4.4.10. They run once for each object. An exception thrown during construction reaches the caller unchanged, and the rest of the construction does not run.

Rule 4.7.3 adds where the constructor of a base class runs.

> **Rule 4.6.3:** Every property with a backing field must be assigned on every path by the end of construction, `var` as well as `let`. A `let` property is assigned exactly once, only by the construction code of its own object, and never in the body of a constructor with `: self(...)`, which leaves every property assigned.
>
> Until every property is assigned, construction code may only assign properties, and read properties without custom accessors that are already assigned. Changing an assigned `var` property, as in `Count += 1` or `Item.Count = 1`, counts as reading and assigning it. Any other use of `self`, such as calling a method, running a custom accessor, passing it or storing it, is an error. The rules for locals (6.3.1 and 6.7.1) decide what is assigned on a path.

```silk
class Page(let Title: String) {
    let Slug: String

    init {
        // Show()                // ERROR: 'Slug' is not assigned yet
        Slug = Title.ToLower()
        Show()                   // OK: every property is assigned
    }

    func Show() { Print("$Title ($Slug)") }
}
```

> **Rule 4.6.4:** An initializer block and a property initializer, also at the top level, cannot `return`, and neither can the arguments of a constructor call in a header: `self(...)` or `super(...)` in that of a constructor, or the base constructor in that of a class. A constructor may `return` without a value, where every property is assigned once the `finally` blocks around the `return` have run ([rule 6.7.2](06-statements.md#var-declarations-mutable-binding)).

> **Rule 4.6.5:** The primary constructor is `public`. To hide construction, declare `private init(...)` in the body of a class without a primary constructor.

Silk has no finalizers. A class that owns a resource implements `IDisposable`.

### Nested Types

A type can be declared inside a class:

```silk
class Outer(let Name: String) {
    class Inner(let Count: Int)

    func Make(): Inner = Inner(1)
}

let inner = Outer.Inner(2)
```

> **Rule 4.6.6:** A type declared in a class body is a member of that class: `Outer.Inner` outside it, `Inner` inside it. Its objects are independent of any `Outer` object, so its code reaches the instance members of `Outer` only through an object it is given. There are no inner classes. A struct body cannot declare types.
>
> In the body of a class, a simple type name means a nested type of that class, its own or inherited, before those of the classes around it, from the inside out, and only then the levels of Rule 4.3.3 apply. The header of the class is outside its body, so a nested type is written `Outer.Inner` there.
>
> An interface cannot declare a type (Rule 4.10.2), but as in C# it inherits the nested types of the .NET interfaces that it extends, directly or not. An interface `J` that extends a .NET interface `I` with a nested type `Inner` has `J.Inner`, and `Inner` alone in its body, before the types of the classes around `J` and the levels of Rule 4.3.3. A class or struct does not inherit the nested types of its interfaces: `C.Inner` is an error.

### Inheritance Modifiers

| Modifier | Meaning |
|----------|---------|
| `open` | The class can be extended, or the member overridden |
| `final` | The class cannot be extended, or the member not overridden again. This is the default, except for an `override` member (Rule 4.8) |
| `abstract` | The class cannot be created, or the member has no body and subclasses must supply it |
| `override` | Overrides a member of the base class, or implements a member of an interface |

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

> **Rule 4.7.1:** A class has at most one base class and any number of interfaces, listed in any order. A struct and an interface list only interfaces.
>
> - The base class must be one that can be extended: an `open` or `abstract` class, a `sealed` class in the same file (Rule 4.13), or a .NET class. A .NET class cannot be extended if it is `sealed` or `static`, if a subclass can call none of its constructors, if it has an abstract member that a subclass cannot access, such as an `internal` one, or if it is a C# record that is `abstract` ([rule 10.5.4](10-interoperability.md#implementing-net-types)).
> - `System.ValueType`, `System.Enum`, `System.Array`, `System.Delegate`, `System.MulticastDelegate`, delegate types, `Any` and `AnyObject` cannot be listed. Neither can a nullable type such as `Shape?`, nor a type in parentheses.
> - An interface is listed at most once, although it may also be inherited through other types. It has no constructor, so parentheses after it are an error.
> - A type cannot inherit from itself, directly or through other types. A class also depends on the classes that its base class is nested in, and none of these may lead back to it either. So a class that extends a class nested in it is an error, and so are `class A : B.X() { open class Y }` and `class B : A.Y() { open class X }` together.
> - The base class of a class, and the interfaces that an interface extends, must be at least as visible as the type that lists them (Rule 4.5.3).

### Calling the Base Constructor

> **Rule 4.7.2:** A class with a primary constructor, or without any constructor, calls the constructor of its base class in its header: `class Dog(name: String) : Animal(name)`. The parentheses are required. The arguments may use the parameters of the primary constructor and top-level declarations, but not `self` or an instance member.
>
> In a class that has only `init(...)` constructors, the base class is listed without parentheses, and each constructor calls the base constructor in its own header with `: super(...)`, unless it has `: self(...)`. The `: super(...)` may be left out when the base class has an accessible constructor that needs no arguments.
>
> The rules for overloads, named arguments and default values apply to both forms. `: super(...)` in a class with a primary constructor, or in a type that lists no base class, is an error. A struct never has a base class, so its constructors take `: self(...)` only.

```silk
class Cat : Animal {
    let Lives: Int

    init(name: String, lives: Int) : super(name) {
        Lives = lives
    }
}
```

> **Rule 4.7.3:** Creating an object of a class with a base class runs these steps in order:
>
> 1. evaluate the constructor's arguments and omitted defaults
> 2. assign the properties declared in its primary constructor
> 3. evaluate the arguments of the base constructor and run it by the same steps
> 4. run the class's own property initializers and `init` blocks in source order
> 5. run the body of the `init(...)` constructor, when that is the one being run
>
> Initializers and blocks can read the properties that a base class declares. Rule 4.6.3 still applies: `self` cannot be used in any other way until every property that the class declares is assigned. Reading a default property of an interface is such a use, because its getter can use the whole object. An inherited `let` property cannot be assigned.
>
> A C# `init` property that the class inherits from a .NET class can be assigned by the class's own `init` blocks and the bodies of its `init(...)` constructors, with or without `: self(...)`, as in C#. They name it alone, or on `self` or `super`, and may assign it more than once. The same holds for a C# subscript with an `init` accessor, on `self`. No other code can assign one, and it cannot be assigned through another object. One that comes from an interface cannot be assigned at all.
>
> The rules for any other .NET setter apply too: every property that the class declares must be assigned first (Rule 4.6.3), the accessor must be visible (Rule 4.5.6), and a struct in the property is changed in a copy (Rule 4.4.2). Nothing has to assign an `init` property, because the .NET class gives it its value.

```csharp
public class Settings { public int Size { get; init; } = 1; }
```

```silk
class Small : Settings() {
    init { Size = 7 }
    func Grow() {
        // Size = 8             // ERROR: only the code that creates the object can set it
    }
}
```

> **Rule 4.7.4:** During construction, a call of an open or abstract member runs the override of the class being created. That class's own properties outside its primary constructor are not assigned yet and read as zero or `null`. Reading or assigning such a property counts as a call, except for the first assignment of Rule 4.22.4. Such a call on `self` in a property initializer, an `init` block or an `init(...)` constructor of a class that can be extended is a warning, unless the member can no longer be overridden.

### Overriding Members

> **Rule 4.8:** A method or property is `final` by default; use `open` to allow overriding. An `override` member can be overridden again in an `open` or `abstract` class unless it is marked `final override`.

> **Rule 4.8.1:** A declaration has at most one of `open`, `final` and `abstract`. They apply to classes and to the methods, properties and subscripts of classes.
>
> - A property declared in a primary constructor can be `open` or `final`, but not `abstract`.
> - An `open` member needs a class that can be extended, and an `abstract` member an `abstract` class; an abstract class can always be extended.
> - An `open` or `abstract` member cannot be `private`.
> - `override` combines with `final` in a class and with `abstract` in an abstract class. `open override` is an error, because an override is already open (Rule 4.8).
> - None of the four applies to an `init`, an accessor, an interface, a struct, a top-level function or property, or a local declaration.
> - Members of structs, objects and interfaces take `override` only. An interface member without a body is abstract, and one with a body can be overridden, without a modifier.

> **Rule 4.9:** `override` is required on a member that overrides a member of the base class, or that implements or overrides a member of an interface, whether that type comes from Silk or .NET. It is an error on a member that does neither. An inherited member that implements an interface member needs no new declaration.

> **Rule 4.9.1:** An override has the same name and the same parameter types as the member it overrides, including nullability. A parameter of the override is `vararg` exactly when the overridden one is, except as [rule 10.4.1](10-interoperability.md#rules-for-net-members) says. Its return type, or the type of a property, is the same or a reference type that is a subtype of it; `T` is a subtype of `T?` when `T` is a reference type.
>
> - `Nothing` counts only as itself here (Rule 3.4.2).
> - When the overridden or the overriding property has a setter, the types are the same. The exception is an override with a setter in a class below one that is not `abstract` and has an interface: it need not have the type of a member of that interface which the overridden property already implements, unless its own class lists the interface again. It still runs for that member.
> - A reference type without annotations in a .NET member counts as one with `?` ([rule 7.16](07-null-safety.md#75-net-values-without-annotations)), so an override takes a `String?` for a `string` parameter and may return a `String`.
> - An omitted return type is inferred or `Unit` as for any function (Rules 3.11 and 4.15), not taken from the overridden member. Only an explicit implementation can take it from there (Rule 4.10.6).
>
> One member may override or implement several members if it fits each of them. When their types allow no such member, it is an error for a class or struct to inherit them together, except as Rule 4.10.5 allows. When one is a method and another a property of the same name, a class may inherit both, and Rule 4.10 says when it must implement them. A type can always implement one of them explicitly (Rule 4.10.6). It then does not inherit that one, and its other members need to fit only the rest.
>
> An interface may extend interfaces with any of these members. A call through it takes the methods that fit, and any other use the property. Of several methods with the same parameters, or of several properties, it takes the one whose type fits all the others. When none does, the use is an error, and converting the value to one of the extended interfaces says which member is meant. The same holds for a call that omits an argument when several of these methods declare default values. A property with a setter fits only properties of the same type, so an assignment does not choose the property that has the setter when the types differ. The property that is taken also has the accessors of all the others. .NET interfaces can declare a property without a getter, and when one property can only be read, another only assigned, and none has both accessors, both reading and assigning are errors.

```silk
open class Animal { open func Clone(): Animal = Animal() }
class Dog : Animal() { override func Clone(): Dog = Dog() }
```

> **Rule 4.9.2:** An override has the visibility of the member it overrides. The modifier may be left out; a different one is an error. A member that implements an interface member must be `public`, unless it does so explicitly (Rule 4.10.6). An override of a .NET `protected internal` member is `protected`.

> **Rule 4.9.3:** An override may name its parameters differently; a named argument uses the names that Rule 4.17.6 gives. An override cannot declare default values. It has those of the member it overrides, and a call that omits an argument uses them whatever the receiver's static type is. For a .NET member they are the constants in its metadata. When one member overrides or implements several members, or an inherited member implements an interface member, only one of these declarations may have default values. Those of a member of a .NET base class come before those of the interfaces that this class has, since C# declares them in both places. This does not apply to a class of a Silk library, which cannot declare them in both places. A member of a .NET class that a `public` one hides does not get those of an interface member that it implements, so a call on the class cannot omit the argument. Nor does a `public` member beside an explicit implementation in a .NET class, unless that one only calls it (Rule 4.10.6).

> **Rule 4.9.4:** A type cannot hide an inherited member. A method with the name and parameter types of an accessible inherited method must override it, and is an error when that method is not open. So is a property with the name of an accessible inherited property that it does not override, and a member with the name of an accessible inherited member of another kind. A method with other parameter types is an overload, or an error if only the `?` of a reference type differs (Rule 4.17.1). A nested type may have the name of an inherited nested type: `Animal.Builder` and `Dog.Builder` are separate types. Inherited members that are not accessible are ignored.

```silk
open class Rect(let W: Double, let H: Double)
class Square(let W: Double) : Rect(W, W)    // ERROR: W is already a property of Rect
class Tile(size: Double) : Rect(size, size) // OK: size is only a parameter
```

> **Rule 4.9.5:** An override of a property has at least the accessors of the property it overrides.
>
> - A property without a setter may be overridden by a `let`, a computed `var` or a `var` with a setter; a property with a setter only by one with a setter.
> - A stored property may override a computed one and the reverse, and an overriding stored property has its own backing field.
> - A setter that the override adds can be used only through the overriding type. An overriding setter has the visibility of the setter it overrides.
> - The setter of an `open` or `abstract` property cannot be `private`. Neither can one that an override adds, unless the override is `final` or its class cannot be extended.

> **Rule 4.9.6:** Every class may override `ToString()`, `GetHashCode()` and `Equals(other: Any?)` of `Any`, as every struct may (Rule 4.4.6). A class that overrides `Equals` must also override `GetHashCode` in the same class. The other members of .NET's `Object` cannot be overridden. To release resources, implement `System.IDisposable`.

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

let circle = Circle("unit")
circle.Draw()
circle.GetColor()    // "black": the inherited default
```

> **Rule 4.10:** A struct, and a class that is not `abstract`, must implement every abstract member of its interfaces, itself, explicitly (Rule 4.10.6) or through an inherited member. A generated member of a struct, such as `Copy`, counts as one that it declares. An accessor never implements a method, nor a method an accessor (Rule 4.10.7). An abstract class may leave them to its subclasses, and its own members can already call them. A subclass in another assembly implements them in the same way (Rule 4.10.3).

### Interface Members

> **Rule 4.10.1:** An abstract property, in an interface or marked `abstract` in a class, has a type annotation and neither an initializer nor an accessor body. `let` requires a getter, and `var` a getter and a setter. In a class, a `var` may be followed by a `set` with a visibility modifier and no body, such as `protected set`. A default property of an interface is a computed `var`, and every accessor it has must have a body.

```silk
interface Named {
    let Name: String                 // abstract, needs a getter
    var Nick: String                 // abstract, needs a getter and a setter
    var Label: String                // default
        get() = "<$Name>"
}
```

> **Rule 4.10.2:** An interface contains functions, properties and subscripts. It has no constructors, `init` blocks, property initializers, backing fields or nested types of its own (Rule 4.6.6), and cannot be created with a call. Its members are `public`. A function or computed property with a body may be `private`; only members of the same interface can use it. No other visibility modifier is allowed.

> **Rule 4.10.3:** A class or struct inherits the members of its interfaces, so a default member can be called on it directly, and inside it without a receiver. In a call (Rule 4.17.6), the members inherited from interfaces come after those of the class and its base classes. A member that implements an interface member counts as declared by its own class or struct. Default members of .NET interfaces are inherited too. A member that a class or struct implements only explicitly (Rule 4.10.6), also one of .NET, is not a member of it and conflicts with no other: convert the value to the interface to use it. All of this holds for the classes and structs of another Silk assembly as for those of the same program, and for a class that extends one of them. Such a type can also have an interface that the program cannot use, such as an `internal` one. The members that only this interface declares are not members of the type for the program. Its overrides of members of other interfaces still apply: they run, and a member that overrides them must fit their type. A use on the type has the type of the member that the program can use. A member of such an interface that an abstract class leaves to its subclasses (Rule 4.10) is an abstract member of the class. That is not possible for one with a type in its signature that is less visible than the class, or one that several such interfaces declare with types of which none fits them all. Nor is it for one that .NET could not tell from another member that runs a body which Silk cannot call, in the abstract class or in a subclass in its assembly: a body that a C# interface gives to a member of another interface, for example ([rule 4.10.7](#methods-named-like-accessors) says more about such members). Only a class in the assembly of the abstract class can implement such a member. A class or struct written in another language, such as C#, does not inherit the default members of its interfaces: convert the value to the interface to use one. If only a base class from such a language has an interface, a member of the class implements a member of that interface only when the class lists the interface too. [Rule 10.5.4](10-interoperability.md#implementing-net-types) has one exception, for a body in a C# interface. Nor is listing it needed if that base class extends an abstract class of a Silk assembly that leaves out a member of the interface: an `override` then implements this member, and the others of the interface stay as they are. The class may leave out what the base class implements, and keeps that implementation even where the base class has another public member of the same name, such as one that hides it. That one is unrelated to the interface member, and can implement one of another interface with another type. If an interface of the class overrides the member with a more specific type (Rule 4.10.4) which the implementation does not fit, the class must implement the member again, even if the other public member fits. `String` is more specific than `String?`, so the same goes for an implementation that may be null, also one that is explicit in C#. One that says it may be null, or that the C# compiler adds, and that only calls another member, may be null only if that one may. As in C#, a class or struct does not inherit the static members of its interfaces. They are used through the interface: `I.F()`, not `C.F()`. An interface does inherit those of the interfaces it extends, so an interface `J` that extends `I` has them too: `J.F()`, or `F()` inside `J`. So `J` cannot declare a member that would hide one of them (Rule 4.9.4). When a static member of a .NET interface hides a member that is not static, or a method or event hides a property (`new` in C#), an interface that extends the first does not have the hidden one. A class or struct does, unless the hidden one is static. The interface can override the hidden member only explicitly (Rule 4.10.6), and `super` still runs it. Those that are `static abstract` or `static virtual` are used only through a type parameter ([rule 10.4.3](10-interoperability.md#rules-for-net-members)).
>
> Several members of the .NET base class can have the name and parameters of an interface member, because one hides another (`new` in C#). If that class does not have the interface, they are considered from the closest base class out. Those that are not `public`, or are static, do not count. As in C#, the first one with exactly the type of the interface member implements it. If there is none, the first one with a more specific type does (Rule 4.9.1), which C# does not allow. So the member that implements the interface member can be another one than a call on the class uses. But if a class of Silk below that base class has a member with the name and parameters, such as an `override`, the closest one of Silk comes before all of these, also if it does not fit or is not `public` (Rule 4.11). Only a class whose base class from Silk already has the interface keeps the member that implements it there, unless the class implements it again.
>
> - If another interface of the class, one of Silk, overrides the interface member with a more specific type (Rule 4.10.4), one member implements both, and that type is the one to look for. But if a base class from Silk has the interface member already, the class keeps the member that implements it there. If that one does not fit the more specific type, the class must implement the interface member again.
> - It is an error if the first one with exactly the type may be null, unless the interface member, one of C#, may be null too. One without annotations may be null ([rule 7.16](07-null-safety.md#75-net-values-without-annotations)). A type argument of a generic base class counts for the members that have the type parameter: in a class that extends `Feed<string?>`, a `T First()` of `Feed<T>` may be null. It is also an error if that first one is a property that lacks an accessor which the interface needs. A `private` or `internal` accessor counts as missing, and so does a `protected` one, unless every accessor that the interface needs is `protected`. The property does not count then.
> - As the type of a property or what a method returns, arrays that differ in whether their elements may be null are different types ([rule 10.1.4](10-interoperability.md#nullability-of-array-elements)). So a C# `string?[] F()` does not implement a `string[] F()`, nor the reverse, although .NET takes both for the same.
> - A C# `string? P { get; set; }` and a C# `string P { get; set; }` do not implement each other, but where the interface property has only a setter, a `string?` property implements a `string` one and not the reverse, because the null that the interface takes would come back when the property of the class is read; the same goes for indexers.
> - As in C#, parameters agree only if they pass a variable in the same way: a C# `F(ref string x)` does not implement an `F(out string x)`, nor the reverse, although .NET takes both for the same. `in` and `ref readonly` count as one. If the type arguments of its base classes make several virtual methods of a class the same for .NET, such as an `F(ref T)` and an `F(out string)`, only the one that .NET runs counts, also for null.
> - The variable of an `out` parameter is compared like a value that is returned: a C# `F(out string? x)` does not implement an `F(out string x)`, but the reverse is fine. That of a `ref` parameter has the same type in both. In both, arrays that differ in whether their elements may be null are different types. The attributes of [rule 10.1.1](10-interoperability.md#reading-net-nullability-annotations) count, such as `[MaybeNullWhen]` on a parameter or `[AllowNull]` on a property. A member that Silk cannot use yet is not compared.
> - Whether any other parameter takes null does not count if both members are from another language: a C# `F(string x)` implements an `F(string? x)` of a C# interface, and an `F(string[] x)` an `F(string?[] x)`. C# only warns about that, so null that is passed through the interface can reach a method that does not expect it. If one of the two members is from Silk, Rule 4.9.1 holds, and neither implements the other. What the closest method with the parameters says counts there, also if it overrides or hides one that says something else. So two things end what C# allows, but only where null could reach a method that takes none:
>   - A class of Silk overrides the C# `F(string x)` with an `F(x: String)`. From then on the method does not implement `I.F(string? x)`, also where the C# class has `I` itself, and whether the class of Silk lists `I` or not. The class with the override, or the one further down that lists the interface, implements the member explicitly: `override func I.F(x: String?)`. The same goes for a property with a setter, and for an override that may return null where the interface member never does. There is no error where null does not reach the override: the C# class implements `I.F` explicitly or with another method, unless that one only calls the overridden method, and the class of Silk does not list `I` again. An interface of Silk that extends `I` lists it again too. There is also no error where the program cannot name `I`, such as an `internal` interface, because no class could then override the method. The C# library has to keep null from its own method there.
>   - An interface of Silk overrides `I.F` with an `F(x: String?)`, or explicitly. The C# method does not implement that. Its default runs, and without one the class must implement it. An explicit implementation of the C# class comes before the default, unless it only calls such a method. That is for parameters. If the C# class implements an `I.F` that is never null with a method that may return null, or with a property that may be null, the class must implement the member itself, also where the interface of Silk has a default. An explicit implementation of the C# class counts too, unless it says that it is never null. If a parameter already keeps the C# method from implementing `I.F`, an explicit default (`override func I.F`) still runs. With `override func F`, the class must implement the member itself.

> **Rule 4.10.4:** An interface may override a member of an interface it extends, with `override`. With a body it replaces the default, also for calls through the other interface. Without a body the member is abstract again.

```silk
interface Top { func Name(): String = "top" }
interface Left : Top { override func Name(): String = "left" }
```

> **Rule 4.10.5:** When a type implements two interface members with the same name and parameters, and the type of one converts to the type of the other by boxing, the type declares only the more specific one. The compiler implements the other by calling it. So a class that implements `IEnumerator<Int>` declares only its `Current: Int`, and `IEnumerator.Current` returns the same value as an `Any`. The same holds for a type parameter `T` and `Any`.

### Explicit Implementation

> **Rule 4.10.6:** `override func A.F()` implements the member `F` of the interface `A` explicitly, which means for `A` only, as in C#. A class, struct or interface can implement a method or a property in this way, also one of a .NET interface such as `IDisposable`.
>
> - **The interface.** It is one that the type lists, or one that a listed interface extends. An interface that only the base class has must be listed again. The name may be qualified, as in `Shapes.A.F` for a nested interface. The member is one that the interface declares itself, with the same parameter types.
> - **Use.** The member is not a member of the type. It has no visibility of its own and is used through the interface: `(c as A).F()`, and `(self as A).F()` inside the type. It runs when a default of the interface calls `F`, too. The type may have another member named `F`, of any kind, which is unrelated and needs no `override` for `A`.
> - **Form.** It is marked `override`, and has a body. A property has an initializer or accessors with bodies, and a setter exactly when the interface property has one. The return type fits as in Rule 4.9.1. In a struct, the member may be `mutating` (Rule 4.4.1.1), and in an interface it is a default. It has no visibility modifier and none of `open`, `final` and `abstract`, because only the interface gives access to it, and no default values (Rule 4.9.3). A property in a primary constructor cannot be one, because the parameter would have no name that a call can use.
> - **Omitted types.** With an expression body or an initializer, the type may be left out. It is then not inferred: it is the type of the member that the declaration names, and the value converts to it. So `override func A.F() = 1` returns an `Any` if `F` of `A` does. A block body without a return type returns `Unit` (Rule 4.15).
> - **What it replaces.** A type does not inherit a member that it implements explicitly. This settles every conflict between two interfaces (Rules 4.9.1 and 4.11): it is enough to implement the member of one of them explicitly, when the type declares or inherits a member that fits the other. When an interface overrides the member of another, a call through either runs the same member, so an explicit implementation for one of the two is for both, and a type can have only one.
> - **Subclasses.** They inherit the implementation through the interface and cannot override it. A subclass that lists the interface again, or one that extends it, may implement the member again, explicitly or with an `override` of the plain name, and that one then runs for its objects. An `override` that overrides or implements something else, and whose type does not fit the member of `A`, leaves the inherited implementation as it is. If its type is not written, or that of the member of `A` is not, the `override` implements the member again whenever the other types allow one member for all, and it is an error if its type then does not fit. A member of a base class in the same program that has no written type counts as allowing it, so write its type or that of the `override` if the two are unrelated to the member of `A`. A member and those that override it are only implemented again together, so the type has to fit all of them. A subclass that lists an interface whose override of the member the inherited implementation does not fit must implement it again. So must one that lists an interface which overrides members of several others together, when its base classes implement these members differently. A member without `override` that a base class inherits and that implements one of them counts as an implementation, too. An `abstract` class may leave this to its subclasses, which then list the interface again. This point is about implementations in Silk, also in another assembly. What a base class from another language has for its own interfaces does not count, unless it does not fit the type of an override (Rule 4.10.3), or a public member of that class also implements one of the joined members, for an interface that only classes of Silk list. The subclass itself can be the first of them. If that public member is not the one that the base class runs for its own interface, directly or through an explicit implementation that only calls it and does not box the result, the subclass must implement the joined member. It must also do so where that base class implements one of the joined members only explicitly and an interface has a default for them, explicit or not. In a reference assembly, such as those of .NET itself, methods have no code, so every explicit implementation counts as another one.
> - **In an interface.** `override func A.F()` in an interface `I` gives the types that list `I` a default for `F`, as `override func F()` does (Rule 4.10.4), but `F` is then not a member of `I` or of these types. They can still implement it.
>
> Without `override`, `func A.F()` in the body of a type is meant as an extension of `A` (Rule 4.20) and is an error. When `A` is an interface of the type, the error says that `override` is missing.

```silk
interface Reader {
    func Next(): String
    func Both(): String = Next() + Next()
}

interface Counter {
    func Next(): Int
    let Next2: Int
}

open class Lines : Reader, Counter {
    var Count: Int = 0

    override func Reader.Next(): String = "line ${(self as Counter).Next()}"
    override func Counter.Next(): Int { Count++; return Count }
    override let Counter.Next2: Int = 2
}

class Loud : Lines(), Reader {
    override func Next(): String = "LINE"
}

let lines = Lines()
(lines as Reader).Both()      // "line 1line 2"
(lines as Counter).Next2      // 2
lines.Next()                  // ERROR: Lines implements Reader.Next only for Reader
(Loud() as Reader).Next()     // "LINE"
(Loud() as Counter).Next()    // 1
```

### Methods Named like Accessors

> **Rule 4.10.7:** An accessor does not implement an interface method that has its .NET name, such as `get_X()` for the getter of `X`, and a method does not implement such an accessor. .NET matches the two by name and signature and would run the wrong one. So when a class or struct declares or inherits a `public` member of the one kind with the name, parameters and type of an interface member of the other kind, it is an error if nothing else implements the interface member, also when that has a default. As in C#, the class or struct can implement the interface member explicitly (Rule 4.10.6), and the two are then unrelated.
>
> - The error is at the member, or at the interface in the header if the member is inherited.
> - It makes no difference whether the member is `open`, nor whether the type lists the interface or inherits it from a base class of the program. A member of a type counts for all of its interfaces in Rule 4.9, too. For an interface that only a .NET base class has, it is an error only where .NET would run the wrong member: no class implements the interface member, and a class whose direct base class is `abstract` declares the other member, which is virtual in .NET.
> - An explicit implementation in a .NET base class counts only if the member is not virtual in .NET. A virtual one would take its place, and Silk cannot call it.
> - An interface member that Silk cannot declare ([rule 10.5.4](10-interoperability.md#implementing-net-types)) cannot be implemented explicitly either, so the member needs another name. This too is an error only for a member that is virtual in .NET.
> - A member that an abstract class leaves out (Rule 4.10) is no such member, whatever the visibility of the class is, so a default of the other kind runs beside it. It is an error only in a subclass in another assembly, and only if the default is a body that Silk cannot call: one that a C# interface gives to a member of another interface, or one of a member that Silk cannot declare. The same holds for a default of the same kind.

```silk
interface Reader { func get_Next(): Int = 0 }
interface Counter { let Next: Int }

class Lines : Reader, Counter {
    override let Next: Int = 1                  // ERROR without the next line
    override func Reader.get_Next(): Int = 2
}
```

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

> **Rule 4.11:** When a type inherits several members with the same name and parameter types, a member of its base class wins over interface members. If that member is not `public`, it cannot implement the interface member (Rule 4.9.2), so a class that is not `abstract` must implement the interface member explicitly, even one with a default. The same goes for the generated `Copy` of a struct. A member that the class cannot use, such as a `private` one, does not count. Which of several members of a .NET base class counts is in Rule 4.10.3, and an interface that only the .NET base class has keeps its default, with the exception in [rule 10.5.4](10-interoperability.md#implementing-net-types). Otherwise a default wins over the interface members it overrides, whatever path they are inherited through. If a default then remains together with another default or with an abstract member, the type must override the member, or implement it explicitly for one of the interfaces (Rule 4.10.6). An interface that extends the others must do so too.
>
> An explicit implementation in an interface counts as a default that overrides the member, but only for the interface of that member (Rule 4.10.6). So a member of the base class that does not fit the interface member, or is not `public`, is unrelated and causes no error: the type has it, and the explicit implementation runs through the interface. The same goes for the generated `Copy` of a struct. One that fits implements the interface member. It is still an error if a base class implements only some of the members that override one another (Rule 4.10.6), or if a member of a .NET base class has exactly the type but cannot implement the interface member (Rule 4.10.3).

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

> **Rule 4.12.1:** After `:`, an object declaration and an object literal list what a class may list (Rule 4.7.1): at most one base class and any number of interfaces. They have no constructor of their own, so the base class is always called with parentheses, and its arguments cannot use `self` or a member of the object. An abstract member that is inherited must be implemented. Nothing can extend an object.

## 4.6 Sealed Classes

Sealed classes restrict inheritance to known subclasses:

```silk
sealed class Result<T> {
    class Success(let Value: T) : Result<T>()
    class Error(let Message: String) : Result<T>()
    class Loading : Result<T>()
}

func Handle(result: Result<String>): String = when result {
    is Result.Success -> "Got: ${result.Value}"
    is Result.Error -> "Error: ${result.Message}"
    is Result.Loading -> "Loading..."
    // No else needed - exhaustive
}
```

The cases are nested types, so they can use the type parameters of the sealed class ([Rule 8.0.1](08-generics.md#81-generic-declarations)): `Success` holds a `T`, and `Result<String>.Success` a `String`. After `is`, the type arguments can be left out when the subject's type determines them (Rule 8.11).

> **Rule 4.13:** All subclasses of a sealed class must be declared in the same file.

> **Rule 4.13.1:** A struct cannot be a case of a sealed class. .NET value types cannot inherit from a class, so every case is a `class` or an `object`.

> **Rule 4.14:** `when` expressions on sealed class instances are exhaustive if all subclasses are covered.

### Enum Classes

```silk
enum class Color(let Rgb: Int) {
    Red(0xFF0000),
    Green(0x00FF00),
    Blue(0x0000FF);

    func Hex(): String = "#" + Rgb.ToString("x6")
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

> **Rule 4.15.2:** A function has a body unless it is `abstract` or declared in an interface.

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

> **Rule 4.15.1:** `Main` takes no parameters and no type parameters, and returns `Unit` or `Int`. An `Int` return value becomes the process exit code. When `Main` is overloaded, the overload without parameters and type parameters is the entry point and the others are ordinary functions.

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
> **Rule 4.16.2:** A call may omit the argument of any parameter that has a default; every parameter without a default still needs an argument, except a `vararg` one (Rule 4.18.2).
>
> **Rule 4.16.3:** Each call that omits an argument evaluates that parameter's default anew, after the passed arguments, in parameter order.
>
> **Rule 4.16.4:** A default value may refer only to the parameters declared before its own, and sees their values for the same call.
>
> In a method, a default value may also read `self` and its members, but never change them, even when the method is `mutating`. In a class, changing `self` means assigning one of its properties; calling a method is allowed. In a constructor, a default value cannot use `self`. No default value can use `super`.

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

> **Rule 4.17:** A named argument names a parameter of the called function; naming a parameter that does not exist is an error. Positional arguments fill parameters from the left, and named arguments may follow in any order. A positional argument may follow a named one only if every named argument before it is in its own position. Each parameter receives at most one argument, and a parameter without a default value must receive one; a `vararg` parameter receives any number (Rule 4.18.2). Arguments are evaluated once each, in the order they are written, whatever the order of the parameters they fill; the defaults of omitted parameters are evaluated after them (Rule 4.16.3).

### Overloads

Several functions, or several methods of a type, can share a name when their parameter types differ. Each is its own .NET method, and all of them have that name:

```silk
func Describe(value: Int): String = "one: $value"
func Describe(value: Int, unit: String): String = "two: $value $unit"
func Describe(count: Long): String = "count: $count"

Describe(2, "kg")      // Describe(value: Int, unit: String): the only one taking two arguments
Describe(count: 3)     // Describe(count: Long): the only one with a parameter named 'count'
Describe(value: 1)     // Describe(value: Int)

func Describe(other: Int): Int = 0   // ERROR: same parameter types as Describe(value: Int)
```

> **Rule 4.17.1:** Overloads must differ in their parameter types. A declaration whose parameter types match an earlier overload's is an error, even when its parameter names or return type differ. The primary constructor counts as one of a type's constructors.
>
> - Overloads that differ only in the nullability of a reference type, such as `F(s: String)` and `F(s: String?)`, have the same .NET signature and are an error. `F(n: Int)` and `F(n: Int?)` are different overloads.
> - The same error is given for a method beside one that its type inherits from a base class, or beside a default that it inherits from an interface, and in an interface for a method beside any that it inherits. Where one of the two belongs to an interface, a type can have both by implementing that one explicitly (Rule 4.10.6): `override func I.F(s: String?)`.
> - A type can also inherit two such methods, or override one of them beside the other. The two stay apart, because neither implements the other (Rule 4.9.1). With `class B : A(), I`, where `A` has an `F(s: String)` and `I` a default `F(s: String?)`, the default runs for `I`.
> - Type parameters of functions are compared by position, so `F<T>(x: T)` and `F<U>(x: U)` have the same parameter types. Different bounds, or a different number of type parameters, do not make an overload.
> - A `vararg` parameter of type `T` counts as an `Array<T>`, which is what it is in .NET. So `F(vararg x: Int)` and `F(x: Array<Int>)` have the same parameter types, and `F(x: Int)` is a different overload.

#### Overload Resolution

A call to an overloaded name chooses one overload in six steps:

1. **Arity, defaults and names.** Keep the overloads whose parameters the arguments fill, as Rule 4.17 matches them. The call passes no more arguments than the overload has parameters, unless one is `vararg`; it leaves out only `vararg` parameters and those that have a default; and every named argument names one of the overload's parameters.
2. **Argument types.** Of those, keep the overloads whose parameter types each argument converts to implicitly ([3.3](03-types.md#33-type-compatibility)): its own type, a numeric type it widens to (Rule 3.8), or a supertype such as a base class, an interface or `Any`. An unsuffixed integer literal also fits any integer type its value fits (Rule 3.1.1), and `Float` or `Double` when that type represents its value exactly. An expression of type `Nothing` fits any parameter (Rule 3.4.1), a conditional (`if`, `when`, a ternary or `try`) fits when each of its branches does, its literals then taking the parameter type (Rule 5.9.2), and an expression of type `Unit` fits no parameter (Rule 4.16). A conditional with a branch that does not convert to the parameter type does not fit that overload, even when its branches have no common type of their own. The operands of a `??` count as branches, and one becomes text for a `String` parameter only when no overload fits otherwise ([rule 7.6.1](07-null-safety.md#null-coalescing-operator-)). An argument marked with `&` fits only a `ref` or `out` parameter (Rule 4.19.3). Each argument for a `vararg` parameter is compared with the type `T` it is declared with, here and in step 3. A spread `*array` fits only a `vararg` parameter that Rule 4.18.3 allows it for, and its element type counts as the type of the argument.
3. **Most specific.** An argument matches a parameter exactly when its own type is the parameter's type. The own type of an unsuffixed integer literal is `Int` or `Long` (Rule 5.1), so a literal that adapts to another type does not match it exactly. One overload is more specific than another when, parameter by parameter, an argument that fits the other's parameter better also fits its own as well, and at least one argument fits its own better. An argument fits a parameter better when it matches that parameter's type exactly and not the other's: an exact match beats any conversion. The call chooses the overload that is more specific than every other one left. When an argument matches neither parameter exactly:
   - It fits better the parameter whose type converts implicitly to the other's and not the reverse: a `MemoryStream` prefers `Stream` to `Any`, a `UInt8` prefers `UInt32` to `UInt64`, an `Int16` prefers `Float` to `Double`, and `null` prefers `String?` to `Any?`.
   - When neither type converts to the other, an argument of an integer type fits an integer parameter better than a `Float` or `Double` one, so an `Int` prefers `Long` to `Double`. Each of the types may have a `?`, but an integer parameter with one does not win over a floating-point parameter without one, as in C#: `Show(Int?)` and `Show(Double)` are ambiguous.
   - A conditional whose branches have no common type of their own (`if c { a } else { b }` with `a: Int16` and `b: UInt16`) matches no parameter exactly, so with `Show(Float)` and `Show(Double)` it chooses `Show(Float)`.

   Between unrelated types there may be no such overload. The first of three can be more specific than the second, and the second than the third, but the first not than the third, or even the third than the first. When only one overload is left that none is more specific than, steps 4 and 5 and the rules for .NET overloads (Rule 4.17.2) compare it with those that it is not more specific than, and choose it or none. When there is no such overload either, they choose none.
4. **No `vararg`.** When several overloads are left that none is more specific than, those without a `vararg` parameter win, if there are any.
5. **Fewest defaults.** When several are still left, those that fill no parameter from a default win. The call chooses the only one of them. When several fill no parameter from a default, or all of them fill one, they are still tied.
6. **Nullable types.** A call that is ambiguous after all that is decided by steps 3 to 5 once more. This time an argument that fits neither of two parameters better also fits one of type `T?` better than one whose type is a supertype of `T`: a base class, an interface or `Any`. So a `Dog` prefers `Dog?` to `Animal`, and an `Int` prefers `Int?` to `Any`. `T?` does not convert to these types, because it may be null, but the argument is not null. Conversions between numbers do not count, so `Show(Int?)` and `Show(Double)` stay ambiguous for an `Int`, as in C#. If the call is still ambiguous, it is an error.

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

func Store(value: Long): String = "Long"
func Store(value: Double): String = "Double"

Store(n)         // Store(value: Long): an Int prefers an integer type

func Log(message: String, value: Any?): String = "one"
func Log(message: String, vararg values: Any?): String = "many"

Log("x", 1)      // "one": both fit equally well, and this one has no vararg
Log("x", 1, 2)   // "many"

open class Animal
class Dog : Animal()

func Feed(dog: Dog?): String = "Dog?"
func Feed(animal: Animal): String = "Animal"
func Walk(dog: Dog?, place: Any): String = "Dog?"
func Walk(animal: Animal, meters: Int): String = "Animal"

Feed(Dog())      // "Dog?": it is closer than Animal
Walk(Dog(), 5)   // "Animal": the second argument decides, so the call is not ambiguous

interface Swimmer
interface Diver : Swimmer
class Duck : Animal(), Diver, IDisposable {
    override func Dispose() { }
}

func Pair(a: Animal, b: Diver) { }
func Pair(a: Diver, b: Swimmer) { }
func Pair(a: Swimmer, b: IDisposable) { }

Pair(Duck(), Duck())    // ERROR: ambiguous; the first is more specific than the second, but not than the third
```

> **Rule 4.17.2:** A call chooses among overloads in order: by arity, defaults and argument names (Rule 4.17), then by argument types, where each argument must convert implicitly to its parameter's type, or, for an argument such as `.Monday`, that type must have the member ([rule 5.5.13](05-expressions.md#members-of-the-expected-type)), then by specificity, then in favor of the overloads without a `vararg` parameter, and last in favor of those that fill no parameter from a default. Between .NET overloads that are still tied, rules [10.4.2](10-interoperability.md#rules-for-net-members) and 10.4.1 can choose one. A call that is ambiguous after that is decided once more, with a `T?` that also counts as more specific than a supertype of `T`, conversions between numbers not included.
>
> Specificity is compared parameter by parameter: an exact match beats a conversion, then the parameter type that converts implicitly to the other and not the reverse wins, and then an integer type beats a floating-point type for an argument of an integer type, unless only the integer type has a `?`. For a smart-cast argument with several types, of two parameter types that do not convert to each other, the one that takes the earlier type in the order of [rule 7.12.2](07-null-safety.md#smart-cast-rules) wins. So `null` prefers `String?` to `Any?`.
>
> What a .NET member says about null decides whether an overload takes an argument, but not which one is more specific: a parameter of a reference type that the member declares counts as if it had a `?`, and matches an argument of its type exactly with or without one, also in an override of the member. As in C#, a call `F(1)` therefore prefers `F(int? n)` to `F(object n)`, and `F("a")` prefers `F(string? s)` to `F(object o)`.

> **Rule 4.17.3:** When no overload fits a call, the call is an error that lists every candidate, at its declaration or, for a built-in, at the call. An argument of type `Unit` in a call no overload fits is reported as having no value; when it is all that keeps an overload from fitting, that is the only error. Likewise, a conditional argument whose branches have no common type, in a call no overload fits, is reported as having incompatible branches, and that is the only error when it is all that keeps an overload from fitting. When several overloads fit, none is more specific than all the others, and neither steps 4 to 6 nor the rules for .NET overloads break the tie, the call is ambiguous, an error that lists the overloads still tied after them. When only one is left that none is more specific than, it is tied with those that it is not more specific than. When there is no such overload, those that are less specific than each other in a circle are tied.

> **Rule 4.17.4:** When exactly one overload fits a call by arity, defaults and names, but its argument types do not, the call is checked against that overload, and the error names the argument that does not convert.

#### Levelled Lookup

A name is looked up in levels. The program's top-level functions form an inner level, and the built-in functions (Appendix C) an outer one. Constructors take part under the name of their type, at the level where the type is found (Rule 6.26.2). Inside a type, its members form a level inside the top-level functions (Rule 4.17.7). A top-level function may share a built-in's name, even with the same parameter types. A local variable or parameter of the same name sits at a level of its own, inside all of these. It is a candidate there only when its value can be called and the call fits it, as a value of a function type can; otherwise it hides no function of the name.

A call takes the innermost level that has a candidate the call fits, by arity, defaults, names and argument types (steps 1 and 2 above), and chooses among that level's fitting candidates only, by steps 3 to 6 (Rule 4.17.2). An inner level therefore shadows an outer one only for the calls it has a fitting candidate for, and the overloads within one level are weighed together. The built-in `Print` fits an argument of any type except `Unit`.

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

#### Members and Base Classes

> **Rule 4.17.6:** The members of a type are looked up in levels too: the methods the receiver's type declares, then those of its base class, and so on up to `Any`. A call takes the first level that has a candidate it fits, as in Rule 4.17.5, so a fitting method of a derived type is chosen over a better match in its base class.
>
> - An `override` counts at the level that first declared the member. A .NET member hidden by one with the same parameter types in a more derived type (`new` in C#) stays a candidate at its own level, but a call leaves it out where the member that hides it fits, as in C#. With `Move(dx: Int16, dy: Int = 59)` in a base class and `new Move(dx: Int16, dy: Int)` in a derived one, `Move(dx)` calls the base method and `Move(dx, 1)` the derived one. This holds also when the member that hides it is static and it is not, or the reverse, when the program cannot use the member that hides it (Rule 10.4.3), and between interfaces that a third extends. Where only members that it hides accept the arguments, the call is an error about the member that hides them. Where another overload accepts them, the call takes that one, since neither a member that cannot be used (Rule 10.4.3) nor one of the other static kind (Rule 5.5.11) is a candidate. An `override` of a member that hides another takes the place of only the one that it overrides, so it hides the other as well, with its own parameter names, wherever the `override` is visible (Rule 4.5.7).
> - The methods of an interface come before those of the interfaces it extends, on a class or struct as on a value of the interface. A call leaves out a method of an interface when a method of an interface that extends it fits. Interfaces that do not extend each other rank equally.
> - A method that several interfaces declare with the same parameter types is one method, to which Rule 4.9.1 applies, unless it is static ([rule 5.5.11](05-expressions.md#member-access-precedence-16)). A call leaves it out only when it would leave out each of these declarations. Of the declarations with the most specific type, the call is one of the first listed that accepts it with its own parameter names and default values. If there is none, another declaration gives the names or the default values. The call then still has the most specific type, and is one of the declaration that has the default values, or else the names, if its type allows it, and otherwise of the first listed with that type. This holds for the interfaces of other assemblies too, also when both methods have a body. There, the order is that of the metadata, which is the order of the source for C# and for a Silk library. A `ref` and an `out` parameter are not the same.
> - C# has no such rule: it treats the declarations as separate overloads. A call that several of them fit is ambiguous there, and one that only one of them fits calls that one. Silk does the same where that one has the most specific type. It may also name another declaration where C# leaves out some of them, as the interfaces that another one extends. Which one matters only for an object that implements them differently.
> - The members of a class or struct and its base classes come before those of its interfaces (Rule 4.10.3). For an interface type, the methods of `Any` come last.
> - Named arguments use the parameter names of the most derived declaration in the receiver's static type. When several interfaces declare the method and none of these declarations is the most derived, the names of each of them work, but one call uses those of a single declaration. A call is ambiguous when the names of two declarations fit it and put an argument in different places, unless [rule 10.4.2](10-interoperability.md#rules-for-net-members) chooses one of them. Where Rule 4.9.1 finds no declaration whose type fits the others, or several have default values and the call omits an argument, a call that several declarations accept is ambiguous, and the names can say which one is meant.
> - The same levels apply to subscripts. A subscript that several interfaces declare is one subscript. When the types are the same, the first one that has the accessors of all the others is used. When there is none, as for one with only a getter and one with only a setter, the use is an error as in Rule 4.9.1. Constructors are not inherited.

```silk
open class Base {
    func M(text: String): String = "Base"
}

class Derived : Base() {
    func M(value: Any): String = "Derived"
}

Derived().M("hi")    // "Derived": its own M fits, so Base is not searched
```

```silk
interface Shape { func Scale(by: Int): String = "Shape" }
interface Solid : Shape { func Scale(by: Long): String = "Solid" }
class Cube : Solid

let solid: Solid = Cube()
solid.Scale(2)       // "Solid": it fits, so Shape is not searched
Cube().Scale(2)      // "Solid", as on the interface
```

```silk
interface Reader { func Open(path: String): Int }
interface Writer { func Open(file: String): Int }
interface Stream : Reader, Writer

func Use(stream: Stream) {
    stream.Open(path: "a")    // OK: one method, with the names of both declarations
    stream.Open(file: "a")    // OK
}
```

> **Rule 4.17.7:** Inside a type, its members form a level between the locals and parameters of the function and the top-level functions. In a type nested in another, the nested types of each type around it come next, and then the top level. `self.Name` names the member when a local or parameter has the same name. A name alone is looked up in the declared type of `self`, also where `self` is smart-cast ([rule 7.12](07-null-safety.md#smart-cast-rules)): where `self is Dog` is true, `self.Bark()` calls the method of `Dog`, and `Bark()` does not find it. Rules 4.17.1 to 4.17.5 apply to methods and constructors as they do to top-level functions. Two methods that differ only in `mutating` have the same parameter types, which is an error.

#### Generic Overloads

> **Rule 4.17.8:** A generic overload takes part in a call with its inferred type arguments (Rule 8.3.1). It does not fit when they cannot be inferred or break a bound. A call that writes type arguments considers only overloads with that many type parameters.
>
> When overloads are left after step 4 of [overload resolution](#overload-resolution) (Rule 4.17.2) whose parameter types are then the same, one that is not generic wins. Otherwise, the one whose declared parameter types are more specific wins: `List<T>` is more specific than `T`. A `vararg` parameter is compared by the type it is declared with, as in step 3. Only then does step 5 compare defaults.

```silk
func Show<T>(value: T): String = "any T"
func Show<T>(value: List<T>): String = "a list"
func Show(value: Int): String = "an Int"

let xs: List<String> = ["a"]
Show(1)        // "an Int": the overload that is not generic wins
Show(xs)       // "a list": List<T> is more specific than T
Show("a")      // "any T"

func Put<T>(value: T): String = "one"
func Put(vararg values: Int): String = "many"

Put(1)         // "one": the overload without a vararg wins before generics are compared
```

### Vararg Parameters

A `vararg` parameter takes any number of arguments, or none. Its declared type is the type of each argument, and the body sees a read-only list of them:

```silk
func Sum(vararg numbers: Int): Int {   // in the body, numbers is a List<Int>
    var total = 0
    for n in numbers { total += n }
    return total
}

Sum(1, 2, 3)           // 6
Sum()                  // 0: numbers is empty

let array = Array<Int>(3, 2)
Sum(*array)            // 6: '*' passes the elements of an array, without copying it
Sum(numbers: *array)   // 6
Sum(array)             // ERROR: an Array<Int> is not an Int
Sum(0, *array)         // ERROR: a spread is the only argument for its parameter
Sum(1, 2, numbers: 3)  // ERROR: numbers is filled both by position and by name

let xs = [1, 2, 3]
Sum(*xs)               // ERROR: a List<Int> is not an array
Sum(*xs.ToArray())     // 6: ToArray copies the list

func SumAndLog(vararg numbers: Int): Int {
    Print("adding")
    return Sum(*numbers.ToArray())   // numbers is a List<Int> here, so passing it on takes a copy
}
```

Parameters declared after it are passed by name, because every positional argument from its position on belongs to it:

```silk
func Join(vararg parts: String, separator: String = " "): String { ... }

Join("a", "b", separator: "-")   // "a-b"
Join("a", "b", "-")              // "a b -": "-" is a third part
Join("a", separator: "-", "b")   // ERROR: a positional argument cannot follow separator
```

> **Rule 4.18:** At most one parameter may be `vararg`. `vararg` goes before the parameter's name, and in a primary constructor after any other modifiers and before `let` or `var`. In a function's parameters, `ref` goes after the colon, before the type. A `vararg` parameter cannot be `ref` and cannot have a default value: without arguments it is empty. A parameter of a subscript, or of an `operator` or `infix` function, cannot be `vararg`.

> **Rule 4.18.1:** Inside the function, a parameter `vararg name: T` has type `List<T>`, and so has the property that `vararg let name: T` or `vararg var name: T` declares in a primary constructor. It is read-only, like every collection that does not ask to be mutable (Rule 3.13). In a struct's generated `Copy` (Rule 4.4.8), the parameter for that property is an ordinary one of type `List<T>`. In the type of a function reference, the parameter is an ordinary one of type `Array<T>`, which is its .NET type.

> **Rule 4.18.2:** Each argument for a `vararg` parameter of type `T` must convert implicitly to `T`. The parameter is filled either by position, with any number of arguments, or by name, with exactly one. Filling it both by position and by name in one call is an error. A spread fills it alone (Rule 4.18.3). The list holds the arguments in the order they are written.

> **Rule 4.18.3:** `*` before an argument spreads an array: the function receives that array as its list, and nothing is copied. A spread is the only argument for its parameter, and is an error for a parameter that is not `vararg`.
>
> - What follows the `*` must have type `Array<S>`, where `S` is `T` or a reference type that is a subtype of `T`, so that no element has to be converted. An `Array<String>` fits a `vararg Any?`. An `Array<Int>` does not, because its elements would have to be boxed. A nullable array is an error.
> - The one other type that `*` accepts is a span, for a .NET method that takes one (rule 10.4.1).
> - A list is converted first, so the call shows the copy: `Sum(*xs.ToArray())`. This includes a `vararg` parameter that is passed on to another function, because it is a `List<T>` in the body. To add arguments to an array, build the whole array first.
> - The function shares the array with the caller, as it does a list passed to a parameter of type `List<T>`. It cannot change the array through its parameter, but it sees changes made elsewhere (Rule 3.13.2).
> - Without `*`, an array is always a single argument. For `vararg items: Any?`, `F(array)` passes one item and `F(*array)` passes each element. The call therefore shows which one is meant, whatever the parameter's type.

> **Rule 4.19:** Every positional argument from the position of a `vararg` parameter on fills that parameter. A parameter declared after it can be filled only by name, or, when it is the last parameter and has a function type, by a trailing lambda ([rule 5.17](05-expressions.md#trailing-lambda-syntax)). It is never in its own position (Rule 4.17), so no positional argument may follow its argument.

### The ref Parameter Modifier

Pass by reference for explicit mutation:

```silk
func Increment(counter: ref Int) {
    counter += 1
}

var x = 5
Increment(&x)  // x is now 6
```

`&` before an argument passes the variable itself instead of its value. .NET `out` parameters use the same marker:

```silk
var n: Int
if Int.TryParse("5", &n) {
    Print(n)       // 5: the call assigned n
}
```

> **Rule 4.19.1:** `&` is written before an argument for a `ref` or `out` parameter. It is required there and is an error for any other parameter. What follows it must be a variable:
>
> - a local
> - a .NET field that is not read-only
> - an array element
> - a `ref` parameter of the current function
>
> A field or element of a struct must be one that may change (Rule 4.4). A property, `field` in an accessor, a subscript other than an array element, a loop variable, a parameter that is not `ref`, a call result and a literal are errors. The variable's type must be exactly the parameter's type: no conversion applies.

> **Rule 4.19.2:** For a `ref` parameter, a local must be a `var` and must be assigned before the call (Rule 6.7.1). For an `out` parameter, a local may be a `var`, assigned or not, whose old value is overwritten, or a `let` that has not been assigned, for which the call is its one assignment. A `let` that may already be assigned is an error. After the call, the local counts as assigned, whatever the call returns.

> **Rule 4.19.3:** The variable is found when the argument's turn comes: the object and the index are evaluated once, in the order the arguments are written (Rule 4.17). In overload resolution, an argument with `&` fits only a `ref` or `out` parameter of exactly its variable's type, and an argument without `&` fits only the other parameters.

[Rule 10.1.3](10-interoperability.md#106-nullability-interop) says how nullability takes part in matching the types.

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

### Extension Functions

Extension functions add methods to existing types using Kotlin-style syntax:

```silk
func String.AddExclamation(): String = self + "!"

"Hello".AddExclamation()  // "Hello!"

// Generic extension function
func List<T>.SecondOrNull<T : AnyObject>(): T? = Count >= 2 ? self[1] : null

// Extension on nullable type
func String?.OrEmpty(): String = self ?? ""
```

> **Rule 4.20:** Extension functions do not actually modify the extended class. An extension function is not marked `override`. In the body of a type, `override func A.F()` is no extension, but implements a member of the interface `A` (Rule 4.10.6).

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

class Person(let Name: String, let Age: Int)

// Add Serializable conformance
extension Person : Serializable {
    override func Serialize(): String = """{"name": "$Name", "age": $Age}"""
}

// Add IComparable conformance in a separate extension
extension Person : IComparable<Person> {
    override func CompareTo(other: Person?): Int = Name.CompareTo(other?.Name)
}
```

A member that implements an interface member needs `override` here too (Rule 4.9).

### Extension Blocks vs Extension Functions

| Feature | Extension Functions | Extension Blocks |
|---------|--------------------|--------------------|
| Syntax | `func Type.name()` | `extension Type { }` |
| Purpose | Add methods to external types | Organize code for your own types |
| Access | Public members only | Full access including private |
| Location | Anywhere | Same assembly as type |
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

> **Rule 4.21.2:** Extension blocks can only extend types defined in the same assembly.

> **Rule 4.21.3:** Extension blocks have full access to the extended type, including private members.

> **Rule 4.21.4:** Extension blocks can add interface conformance to types.

> **Rule 4.21.5:** Extension blocks cannot add stored properties or primary constructor parameters.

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
            Require(value > 0) { "Scale must be positive" }
            field = value
        }
}
```

> **Rule 4.22:** Inside a property accessor, `field` means the property's backing field, and no local or parameter can take that name. It is a variable: every accessor of a `var` property may assign it and change a struct in it in place, except that in a struct only a `mutating` setter may. For a `let` property it is read-only. Everywhere else `field` is an ordinary name; `self.field` is always a member.

### Computed Properties

Properties without backing fields must use `var` (not `let`) because their value is computed dynamically rather than being a constant:

```silk
var IsAdult: Bool
    get() = Age >= 18
```

> **Rule 4.22.1:** Computed properties must be declared with `var`, not `let`, since their value is not constant.

> **Rule 4.22.2:** A property setter that changes the struct it belongs to must be marked `mutating`, like a subscript setter (Rule 4.27). The setter generated for a `var` property without a custom `set` counts as `mutating`. A getter cannot be `mutating` (Rule 4.22.6), so a getter that changes the struct is an error.

```silk
struct Temperature(var Celsius: Double) {
    var Fahrenheit: Double
        get() = Celsius * 1.8 + 32
        mutating set(value) { Celsius = (value - 32) / 1.8 }
}
```

### Backing Fields and Generated Accessors

> **Rule 4.22.3:** A property has a backing field when one of its accessors uses `field`; a generated accessor uses it. A missing getter is generated. A missing setter is generated for a `var` whose getter is generated or uses `field`; a `var` with any other getter and no `set` is read-only. A `let` cannot have a `set`. An initializer on a property without a backing field is an error.

| Property | Backing field | Setter |
|---|---|---|
| `var A: Int = 0` | yes | generated |
| `var B: Int` with `get() = A * 2` | no | none: read-only |
| `var C: Int = 0` with `get() = field * 2` | yes | generated |
| `var D: Int` with `get() = A` and `set(v) { A = v }` | no | custom |
| `let E: Int = 1` with `get() = field + 1` | yes | none |

> **Rule 4.22.4:** A property's initializer stores its value directly in the backing field. So does an assignment in construction code to a property with a generated setter that is not yet assigned on every path, also when the property is `open`. Every other assignment runs the setter, in initializer blocks and constructors too. A property with a backing field and a custom `set` must therefore have an initializer. [Rule 6.7.1](06-statements.md#var-declarations-mutable-binding) says on which paths it is assigned:

```silk
open class Gauge(a: Bool, b: Bool) {
    open var Level: Int
    init {
        if a && (if b { Level = 1; true } else { false }) {
            Level = 2        // runs the setter: 'Level' is assigned on every path to here
        } else {
            Level = 3        // stores in the field: 'Level' may be unassigned
        }
    }
}
```

### Writing Accessors

> **Rule 4.22.5:** A setter with a body names its parameter, which has the property's type; writing the type is optional, and another type is an error. A setter returns `Unit`. `get` or `set` without parentheses and body is the generated accessor.

> **Rule 4.22.6:** A setter may have a visibility modifier, which must be less visible than the property's: any other one on a `public` property, and only `private` on an `internal` or a `protected` one. The getter always has the property's own. In a struct, `mutating` may stand on a setter (Rule 4.22.2). An accessor takes no other modifier.

```silk
class Account {
    var Balance: Int = 0
        private set              // read anywhere, assigned only inside Account

    func Pay(amount: Int) { Balance += amount }
}
```

> **Rule 4.22.8:** Accessors follow the property's type or initializer, on the same line or on the next ones, in either order, each at most once, and without braces around them.

### Property Types

> **Rule 4.22.9:** A property without an initializer must have a type annotation, whatever its accessors are. When the inferred type of a property depends on itself, directly or through other properties and functions, each of them is an error until one is annotated, as for functions ([3.6](03-types.md#36-type-inference)). A property cannot have type `Unit`.

### Top-Level Properties

```silk
let Version = "1.0"
var Calls: Int = 0

func Main() {
    Calls += 1
    Print("$Version $Calls")   // prints: 1.0 1
}
```

```silk
let Greeting = Build()   // warning: 'Build' reads 'Name' before it is initialized; declare 'Name' above 'Greeting'
let Name = "Ann"

func Build(): String = "Hi " + Name   // "Hi null" for Greeting
```

> **Rule 4.22.7:** `let` and `var` may be declared at the top level, with an initializer, accessors, or both. One with a backing field must have an initializer. Initializers run once, in source order, before `Main` and before any function or property at the top level of the file is used. An initializer cannot name its own property or a property with a backing field declared later in the file; a function that it calls reads such a property as zero or `null`. An initializer that uses a function which reads the initializer's own property or a later one like that, itself or through other code of the file, gets a warning at the use. Constructors, members of types and accessors count as functions here, each as it is declared, and only assigning the property is no read. When an initializer throws, .NET reports a `TypeInitializationException` that holds the exception. A top-level property cannot have the name of another top-level property or function, and a function cannot have the .NET name and parameters of one of its accessors, such as `get_Version()`.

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
class Dictionary<K : Any, V : AnyObject> {
    subscript(key: K) -> V? { ... }
    subscript(key: K, defaultValue: V) -> V { ... }
}

let dict = Dictionary<String, String>()
let value = dict["key"]                  // String?
let valueOrDefault = dict["key", "none"] // String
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
