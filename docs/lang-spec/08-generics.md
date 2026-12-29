# Chapter 8: Generics

Not built yet: everything in this chapter waits for [V10](https://github.com/alexanderuv/silk-lang/issues/11). Until then, a program can't declare or use generic types and functions.

Generics are those of .NET, so most of this chapter works as in C#. Silk differs in how it writes and names constraints, in what it says about null, and in when it infers a type argument.

## 8.1 Generic Declarations

```silk
class Box<T>(let Value: T) {
    func With<R>(other: R): Box<R> = Box(other)
}

interface Source<T> {
    func Next(): T
}

func Identity<T>(value: T): T = value

let number = Box(42)             // Box<Int>
let text = number.With("a")      // Box<String>
```

As in C#, `Box` and `Box<T>` can both exist, and a class can implement both `IEquatable<Int>` and `IEquatable<String>`.

A type inside a generic type can use the type parameters around it. It is a different type for each `T`:

```silk
class Outer<T>(let Value: T) {
    class Inner(let Item: T)
}

let a = Outer<Int>.Inner(1)
let b = Outer.Inner("x")         // Outer<String>.Inner
```

A type parameter can't have the name of one around it. In C#, that is only a warning.

A generic function can call itself with an ever larger type, such as `Box<T>`, because that works at run time. Base types can't grow like this: `class C<T> : B<C<C<T>>>` is an error.

## 8.2 Type Parameter Syntax

What a type argument must fulfil is a bound. Bounds stand after a `:` and are joined by `&`, or stand in a `where` clause. Both forms mean the same and can be mixed:

```silk
func Finish<T : IComparable<T> & IDisposable>(value: T) { … }

class Pool<T> where T : IComparable<T>, T : IDisposable { … }
```

A bound is a class, an interface or another type parameter, or one of the names in [section 8.4](#84-type-parameter-constraints). Only one can be a class.

## 8.3 Type Argument Inference

A call writes all of its type arguments or none of them. Those that it leaves out come from its arguments. Several arguments for one `T` get a common type, as the branches of an `if` do ([5.4](05-expressions.md#if-expression)). If they have none, the call is an error:

```silk
func Pick<T>(a: T, b: T): T = a

Pick(1, 2L)           // T is Long
Pick(1, "a")          // ERROR: Int and String have no common type
Pick<Any>(1, "a")
```

C# infers only in calls of functions, and only from the arguments. In Silk, a constructor call infers too, and the expected type decides where the arguments say nothing. It also decides where a type has to match exactly, as in a `Box<T>`:

```silk
func EmptyList<T>(): List<T> = MutableList<T>()

let names: List<String> = EmptyList()    // T is String
let box: Box<Long> = Box(1)              // T is Long
let n = 1
let wide: Double = Identity(n)           // T is Int, and the result is converted
```

Bounds are checked afterwards and never help to infer.

`Unit` and `Nothing` can't be type arguments, because .NET has no type for them. So a function that takes a callback without a result declares it as `(T) -> Unit`. An `(T) -> R` doesn't cover that case, because `R` can't be `Unit`.

## 8.4 Type Parameter Constraints

### Upper Bound Constraints

A value of type `T` has the members of all bounds of `T`:

```silk
func Max<T : IComparable<T>>(a: T, b: T): T = if a.CompareTo(b) > 0 { a } else { b }
```

Without a bound, `T` can be any type, also a nullable one. Its values may then be null although their type has no `?`, and need a check like any other value that may be null ([chapter 7](07-null-safety.md)):

```silk
func Describe<T>(value: T): String {
    if value == null { return "nothing" }
    return value.ToString()                // an error without the check
}
```

### Non-Nullable Constraint

`<T : Any>` allows only types without a `?`, like `notnull` in C#. The values are then never null:

```silk
func Name<T : Any>(value: T): String = value.GetType().Name
```

### Reference Type Constraint

`<T : AnyObject>` allows only reference types, like C#'s `where T : class`, and `<T : AnyObject?>` also their nullable forms. Then `===` works on the values, and `T?` can be written:

```silk
class Cache<T : AnyObject> {
    var Last: T? = null

    func IsLast(value: T): Bool = value === Last
}

let sessions = Cache<Session>()
let counts = Cache<Int>()        // ERROR: Int is a value type
```

`T?` needs `AnyObject` or a class as a bound, because .NET represents `String?` and `Int?` differently, and one piece of code can't mean both. An interface is not enough, since a struct can implement it. Without such a bound, an expression that would have the type `T?` is an error too, such as `x as? T`.

C# allows `T?` for every `T`. For a value type it then means the type itself, unless `T` has the bound `struct`. Silk reads the signatures of .NET in the same way.

### Numeric Constraints

`Numeric`, `Integer`, `FloatingPoint`, `Signed` and `Unsigned` stand for .NET's interfaces for numbers, such as `INumber<T>`. They make operators work on a `T`:

```silk
func Twice<T : Numeric>(value: T): T = value * (T.One + T.One)

Twice(4)      // 8
Twice(1.5)    // 3.0, a Double
```

These names can only be bounds. Unlike elsewhere, small integers keep their type: a `Byte` plus a `Byte` is a `Byte` here. A literal doesn't become a `T`, so write `T.One` or `T.CreateChecked(2)`.

### Constraints of Overrides

An override repeats the bounds of the method that it overrides, and so does the implementation of an interface method. In C#, an `override` inherits them.

### Exception Types as Type Parameters

A type parameter with an exception class as its bound can be caught and thrown:

```silk
func Attempt<E : Exception>(action: () -> Unit): Bool =
    try { action(); true } catch e: E { false }
```

## 8.5 Variance

A `Box<Dog>` is not a `Box<Animal>`, even if a `Dog` is an `Animal`. An interface can allow such a conversion with `out` and `in`, as in C#.

### Covariance (out)

An `out` parameter is only given out by the interface, never taken in:

```silk
interface Producer<out T> { func Produce(): T }

func Show(source: Producer<Animal>) { Print(source.Produce().Name) }

Show(dogs)       // 'dogs' is a Producer<Dog>
```

### Contravariance (in)

An `in` parameter is only taken in. What takes any `Animal` also takes a `Dog`:

```silk
interface Consumer<in T> { func Consume(item: T) }

func Feed(target: Consumer<Dog>) { target.Consume(Dog("Rex")) }

Feed(shelter)    // 'shelter' is a Consumer<Animal>
```

### Limits of Variance

- **Only interfaces have it,** because .NET supports it only on them and on delegates. To convert a class like this, let it implement an interface with `out`.
- **Only reference types vary.** A `Producer<Int>` is not a `Producer<Any>`, because each `Int` would have to be boxed.
- **It is declared, never added at a use.** `MutableList<out Any>` is an error, because .NET has no type for it. Take a read-only `List<Any>` instead, or add a type parameter:

```silk
func CopyTo<T>(from: List<T>, to: MutableList<T>) { … }
```

## 8.6 .NET Generics at Runtime

As in C#, type arguments exist at run time. So `value is List<Int>`, `value is T`, `value as T` and `T.self` work everywhere.

The `?` of a reference type doesn't exist at run time. So `value is List<String>` is also true for a `List<String?>`.

Unlike in C#, type arguments can be left out after `is` and `as` if the type of the value determines them:

```silk
func Report(result: Result<Int>) {
    if result is Result.Success { Print(result.Value + 1) }    // a Result<Int>.Success
}
```
