# Chapter 8: Generics

This chapter specifies Silk's generic type system, including type parameters, constraints, and variance.

## 8.1 Generic Declarations

### Generic Classes

```silk
class Box<T>(let Value: T) {
    func Get(): T = Value
}

let intBox = Box(42)           // Box<Int>
let stringBox = Box("hello")   // Box<String>
```

### Generic Interfaces

```silk
interface Container<T> {
    func Add(item: T)
    func Get(index: Int): T
    func Size(): Int
}
```

### Generic Functions

```silk
func Identity<T>(value: T): T = value

func Transform<T, R>(value: T, transform: (T) -> R): R = transform(value)
```

### Multiple Type Parameters

```silk
class Pair<A, B>(let First: A, let Second: B)

func SingletonMap<K : Any, V>(key: K, value: V): Map<K, V> = [key: value]
```

### Nested Types

```silk
class Outer<T>(let Value: T) {
    class Inner(let Item: T)
}

let a = Outer<Int>.Inner(1)   // Outer<Int>.Inner
let b = Outer.Inner("x")      // Outer<String>.Inner
```

> **Rule 8.0.1:** A type declared inside a generic type can use the outer type's type parameters, and is a different type for each set of outer type arguments: `Outer<Int>.Inner`. In a call and after `is`, `!is`, `as` and `as?`, the outer type arguments may be left out when they can be inferred (rules 8.3.1 and 8.11).

### Generic Declaration Rules

> **Rule 8.0.2:** Types with the same name and a different number of type parameters are different types. A type name is looked up with the number of type arguments written after it (rule 4.3.3). A constructor call without type arguments, such as `Box(1)`, considers the constructors of all of them as overloads.

> **Rule 8.0.3:** Type parameters are in scope in the whole declaration, including its bounds, base types and members. Two type parameters of one declaration, or of a declaration and one that encloses it, cannot have the same name. A type parameter hides a type of the same name declared outside. Like that of any other type, its name always means the type ([rule 6.26.1](06-statements.md#scope-rules)).

> **Rule 8.0.4:** A type may implement a generic interface several times with different type arguments. It is an error when some type arguments would make two of them the same, as in `class C<T> : I<T>, I<Int>`.

> **Rule 8.0.5:** A type's base types cannot contain the type itself with ever larger type arguments, as in `class C<T> : B<C<C<T>>>`. A struct cannot contain itself through a generic struct, as in `struct A<T>(let V: T)` with `struct B(let X: A<B>)`. A generic function may call itself with a larger type, since that works at run time.

## 8.2 Type Parameter Syntax

```ebnf
typeParameters = "<" typeParameter { "," typeParameter } ">" ;
typeParameter = [ varianceModifier ] IDENTIFIER [ ":" typeBound ] ;
typeBound = type { "&" type } ;
varianceModifier = "in" | "out" ;
typeConstraints = "where" typeConstraint { "," typeConstraint } ;
typeConstraint = IDENTIFIER ":" typeBound ;
```

```silk
class Container<T>                    // Simple type parameter
class Pair<A, B>                      // Multiple parameters
class Bounded<T : IDisposable>        // Upper bound
interface Producer<out T>             // Covariant
interface Consumer<in T>              // Contravariant
```

## 8.3 Type Argument Inference

> **Rule 8.3.1:** A call without type arguments, including a constructor call, infers each type parameter `T` in these steps. The first step that finds a type for `T` decides.
>
> 1. **Exact positions.** Where a parameter type, or the return type when the call has an expected type, must match exactly, `T` is the type found there. These are the type arguments of invariant type parameters, as in `MutableList<T>`, the elements of `Array<T>`, and `ref` and `out` parameters. Two different types are an error.
> 2. **Arguments.** Otherwise `T` is the common type (rule 5.9.2) of the arguments that supply a `T`. An unsuffixed literal adapts to the other arguments. If every such argument is an unsuffixed literal, the expected type decides when each literal converts to it.
> 3. **Consumers.** Otherwise `T` is the type found where a parameter only consumes `T`, as in `IComparer<T>`.
> 4. **Expected type.** Otherwise `T` is the type found in the expected type.
> 5. Otherwise the call is an error that names `T`.
>
> The arguments are then checked against the resulting parameter types, as in any call. These details apply to the steps:
>
> - An argument whose type derives from the parameter's class or implements its interface supplies the type arguments of that class or interface. A return type is matched with the expected type in the same way, so `let r: Result<String> = Result.Error("x")` infers `String`. If it implements the interface more than once, with different type arguments, `T` cannot be inferred.
> - An argument for a parameter of type `T?` supplies its type without the `?`.
> - An argument for a `vararg` parameter is matched with the type the parameter is declared with, and a spread (rule 4.18.3) supplies its element type in the same way.
> - The `?` of an expected type is ignored when the return type is a constructed type, such as `Box<T>`.
> - Bounds do not help to infer and are checked afterwards.

### From Argument Types

```silk
// List literals infer their element type from contents
let ints = [1, 2, 3]                   // List<Int>
let strings = ["a", "b"]               // List<String>
let mixed: List<Any> = [1, "a"]        // Int and String have no common type, so the type is needed
```

### From Expected Type

```silk
func EmptyList<T>(): List<T> = MutableList<T>()

let strings: List<String> = EmptyList()  // T inferred as String
let box: Box<Long> = Box(1)              // T is Long: Box<T> must match exactly
let n = 1
let wide: Double = Identity(n)           // T is Int; the result is then widened
```

### From Multiple Sources

```silk
func Combine<T>(a: T, b: T): List<T> = [a, b]

Combine(1, 2)           // T = Int
Combine("a", "b")       // T = String
Combine(1, "a")         // error: Int and String have no common type
Combine<Any>(1, "a")    // OK
```

### Explicit Type Arguments

When inference fails or a specific type is needed:

```silk
let list = EmptyList<String>()
let pair = Pair<Int, String>(1, "one")
```

> **Rule 8.3.2:** A call writes all of its type arguments or none of them.

> **Rule 8.3.3:** `Unit` and `Nothing` cannot be type arguments, because .NET has no type for them. An argument of type `Nothing` takes no part in inference. For a callback that gives no result, declare the parameter as `(T) -> Unit`, not as `(T) -> R`.

## 8.4 Type Parameter Constraints

### Upper Bound Constraints

Constrain a type parameter to be a subtype of a specific type:

```silk
func Max<T : IComparable<T>>(a: T, b: T): T {
    return if a.CompareTo(b) > 0 { a } else { b }
}
```

> **Rule 8.1:** `<T : Bound>` requires `T` to be a subtype of `Bound`.

> **Rule 8.1.1:** A value of type `T` has the members of all bounds of `T`, including those of bounds that are type parameters, and the members of `Any`. A member of the class bound hides a member of an interface bound with the same name and parameter types. Methods of several interface bounds are overloads of each other. Using a property, or a method with the same parameter types, that two unrelated interface bounds declare is an error; convert the value to one of them first.

> **Rule 8.2:** Without a constraint, the implicit upper bound is `Any?`.

> **Rule 8.2.1:** A value of a type parameter with a nullable bound may be null, although its type is written `T`:
>
> - It can be stored, passed on, compared with `==`, turned into text and tested against `null`.
> - Its members need `?.`, `!!` or a null check first, as for any nullable value. After such a check its members can be used; its type is still written `T`. These operators and tests do not give the warning of rule 7.11.1, and `a ?? b` with `a: T` and `b: T` has type `T`.
> - `null` does not convert to `T`.
>
> With a bound that is not nullable, such as `T : Any`, its members can be used directly.

```silk
func Describe<T>(value: T): String {
    // return value.ToString()    // error: value may be null
    if value == null { return "nothing" }
    return value.ToString()       // OK after the check
}
```

### Multiple Constraints

```silk
func Process<T>(value: T) where T : IComparable<T>, T : IDisposable {
    // T must implement both interfaces
}

func Finish<T : IComparable<T> & IDisposable>(value: T) {
    // The same bounds, written with '&'
}

class MyClass<T> where T : IFormattable, T : IComparable<T> {
    // ...
}
```

> **Rule 8.3:** Several bounds are written with `&`, or with commas in the one `where` clause a declaration may have. `<T : A & B>`, `where T : A & B` and `where T : A, T : B` mean the same, and bounds in both places add up. `T` must satisfy all of them, so `T` is nullable only when every bound is.

> **Rule 8.3.4:** A bound is a class, an interface, another type parameter, `Any`, `AnyObject` or a numeric constraint (rule 8.4.3), nullable or not. A bound may refer to any type parameter in the same list, including its own: `<T : IComparable<T>>`. These are errors:
>
> - more than one class among the bounds of a type parameter
> - a value type, `Unit`, `Nothing`, an array or a function type as a bound
> - the same bound twice
> - a type parameter that depends on itself, as in `<T : U, U : T>`
> - a `where` entry for a name that is not a type parameter of this declaration

### Non-Nullable Constraint

```silk
func Name<T : Any>(value: T): String = value.GetType().Name

Name("a")            // "String"
Name(null)           // error: null is not an Any
```

> **Rule 8.4:** `<T : Any>` constrains `T` to non-nullable types.

### Reference Type Constraint

```silk
class Cache<T : AnyObject> {
    private var last: T? = null

    func IsLast(value: T): Bool = value === last
}

let sessions = Cache<Session>()   // OK: Session is a class
let counts = Cache<Int>()         // error: Int is a value type
```

> **Rule 8.4.1:** `<T : AnyObject>` constrains `T` to non-nullable reference types, and `<T : AnyObject?>` also allows nullable ones. They are C#'s `where T : class` and `where T : class?`. Inside the declaration, `===` works on values of type `T`. When `T` is `String`, its result depends on whether .NET shares the object, as in rule 5.5.6.

> **Rule 8.4.2:** `T?` can be written for a type parameter `T` only when `T` is a subtype of `AnyObject` or `AnyObject?` (rule 3.14.2), because .NET represents `String?` and `Int?` differently. It is then a plain reference. An expression whose type would be `T?` for any other `T` is an error, such as `x as? T`, `box?.Value` with a property of type `T`, or `c ? value : null`.

> **Rule 8.4.2.1:** In a .NET signature, `T?` of an unconstrained `T` is read as in C#, by its type argument:
>
> - With a reference type it is nullable (`String?`).
> - With a value type it is the type itself (`Int`).
> - With a type parameter of a Silk declaration it is `T?` if that can be written, and otherwise `T`. In the last case, reading a result, a property or an `out` argument of that type needs a `T` with a nullable bound, whose values may be null anyway (rule 8.2.1). If the bound is not nullable, reading it is an error that suggests the bound `AnyObject`.

### Numeric Constraints

```silk
func Total<T : Numeric>(a: T, b: T, c: T): T = a + b + c

Total(1, 2, 3)          // 6
Total(1.5, 2.0, 3.0)    // 6.5
```

| Constraint | .NET interface |
|------------|----------------|
| `Numeric` | `INumber<T>` |
| `Integer` | `IBinaryInteger<T>` |
| `FloatingPoint` | `IFloatingPoint<T>` (includes `decimal`) |
| `Signed` | `ISignedNumber<T>` |
| `Unsigned` | `IUnsignedNumber<T>` |

> **Rule 8.4.3:** `Numeric`, `Integer`, `FloatingPoint`, `Signed` and `Unsigned` can be used only as bounds. `T : Numeric` means `T : INumber<T>`, and the others mean the interface in the table.
>
> - On values of such a `T`, the arithmetic, unary and comparison operators that the interface declares work and give a `T` or a `Bool`. Operands are never promoted, so `Byte + Byte` is a `Byte` here.
> - Static members of the interface are read through the parameter: `T.Zero`.
> - A literal does not convert to `T`; write `T.One` or `T.CreateChecked(2)`.
> - The conversions of the numeric types, such as `ToInt()`, are not members of `T`; write `Int.CreateChecked(value)`.
> - These constraints need .NET 7 or later and are an error in a library for .NET Standard 2.1.

### Constraints of Overrides

> **Rule 8.4.4:** A method that overrides or implements a generic method has the same number of type parameters, with the same bounds in any order. Their names may differ.

### Exception Types as Type Parameters

> **Rule 8.4.5:** A type parameter whose bound is `Exception` or a class derived from it can be the type of a `catch`, which then catches the exceptions of the actual type argument. A value of such a type can be thrown.

```silk
func Attempt<E : Exception>(action: () -> Unit): Bool = try {
    action()
    true
} catch e: E {
    false
}
```

## 8.5 Variance

Variance determines how subtyping of generic types relates to subtyping of their type arguments.

### Invariance (Default)

By default, generic types are invariant:

```silk
class Box<T>(var Value: T)

let intBox: Box<Int> = Box(1)
// let anyBox: Box<Any> = intBox  // Error: Box<Int> is not Box<Any>
```

> **Rule 8.5:** For invariant `G<T>`, neither `G<A>` nor `G<B>` is a subtype of the other when `A != B`. An array passed to a .NET member may still differ in the nullability of its elements ([rule 10.1.4](10-interoperability.md#nullability-of-array-elements)).

### Covariance (out)

Covariant type parameters can only appear in "out" (return) positions:

```silk
interface Producer<out T> {
    func Produce(): T
    // func Consume(item: T)  // Error: T in "in" position
}
```

With covariance:
- `Producer<Dog>` is a subtype of `Producer<Animal>` (if `Dog : Animal`)
- Values flow out, never in

```silk
open class Animal
class Dog : Animal()

class DogProducer : Producer<Dog> {
    override func Produce(): Dog = Dog()
}

func UseAnimal(p: Producer<Animal>) {
    let animal: Animal = p.Produce()
}

let dogProducer: Producer<Dog> = DogProducer()
UseAnimal(dogProducer)  // OK: Producer<Dog> is Producer<Animal>
```

> **Rule 8.5.1:** `in` and `out` may be written only on the type parameters of an interface, because .NET supports variance only on interfaces and delegates. On a class, struct, enum, function or extension they are an error. To use a class covariantly, let it implement a covariant interface.

> **Rule 8.6:** `out T` means T can only appear in return types (covariant positions).

> **Rule 8.7:** For covariant `G<out T>`, `G<A>` is a subtype of `G<B>` when `A` is a subtype of `B`, and `A` is `Any`, `Any?` or a reference type, nullable or not. .NET does not convert between type arguments that would need boxing, so a `Producer<Int>` is not a `Producer<Any>` ([rule 3.13.4](03-types.md#310-collection-types)).

### Contravariance (in)

Contravariant type parameters can only appear in "in" (parameter) positions:

```silk
interface Consumer<in T> {
    func Consume(item: T)
    // func Produce(): T  // Error: T in "out" position
}
```

With contravariance:
- `Consumer<Animal>` is a subtype of `Consumer<Dog>` (if `Dog : Animal`)
- Values flow in, never out

```silk
class AnyConsumer : Consumer<Any> {
    override func Consume(item: Any) {
        Print(item)
    }
}

func FeedDog(c: Consumer<Dog>) {
    c.Consume(Dog())
}

let anyConsumer: Consumer<Any> = AnyConsumer()
FeedDog(anyConsumer)  // OK: Consumer<Any> is Consumer<Dog>
```

> **Rule 8.8:** `in T` means T can only appear in parameter types (contravariant positions).

> **Rule 8.9:** For contravariant `G<in T>`, `G<A>` is a subtype of `G<B>` when `B` is a subtype of `A`, and `B` is `Any`, `Any?` or a reference type, nullable or not.

### No Variance at the Use Site

> **Rule 8.9.1:** Variance is declared on the interface, never at a use: `MutableList<out Any>` is an error, because .NET has no type for it. To read a list of any reference type, take a `List<Any>`. To copy between lists, add a type parameter.

```silk
func Copy<T>(from: List<T>, to: MutableList<T>) {
    var i = 0
    while i < from.Count {
        to.Add(from[i])
        i += 1
    }
}
```

### Variance Position Rules

| Position | Covariant (`out`) | Contravariant (`in`) |
|----------|-------------------|----------------------|
| Return type | Allowed | Not allowed |
| `let` property | Allowed | Not allowed |
| Parameter type | Not allowed | Allowed |
| `var` property | Not allowed (both positions) | Not allowed |

> **Rule 8.9.2:** Inside another generic type, a position keeps its direction through an `out` parameter, reverses through an `in` parameter, and must allow both directions through an invariant one. So in `interface I<out T>`, a method may return `List<T>` and take a `Consumer<T>`, but may not return a `MutableList<T>` or a `Consumer<T>`. A base interface counts as a return type. The bound of a method's type parameter counts as a parameter type. A `ref` or `out` parameter must allow both directions.

## 8.6 Generic Constraints Summary

| Syntax | Meaning |
|--------|---------|
| `<T>` | Unbounded (upper bound is `Any?`) |
| `<T : Any>` | Non-nullable |
| `<T : AnyObject>` | Non-nullable reference type |
| `<T : AnyObject?>` | Reference type, nullable or not |
| `<T : Type>` | Upper bound |
| `<T : Numeric>` | Number type (also `Integer`, `FloatingPoint`, `Signed`, `Unsigned`) |
| `<T : A & B>`, `<T> where T : A, T : B` | Multiple bounds |
| `<out T>` | Covariant (interfaces only) |
| `<in T>` | Contravariant (interfaces only) |

## 8.7 .NET Generics Interoperability

Silk generics map directly to .NET generics:

```silk
// Silk
public class Box<T>(let Value: T)
```

```csharp
// Equivalent C#
public class Box<T> {
    public T Value { get; }
    public Box(T value) { Value = value; }
}
```

### .NET Variance Mapping

| Silk | .NET IL |
|------|---------|
| `interface I<out T>` | Covariant: `+T` |
| `interface I<in T>` | Contravariant: `-T` |

### Using .NET Generic Types

```silk
import System.Collections.Generic.List
import System.Collections.Generic.Dictionary

let list = List<String>()
list.Add("hello")

let map = Dictionary<String, Int>()
map["one"] = 1
```

## 8.8 .NET Generics at Runtime

.NET preserves generic type information at runtime (unlike JVM's type erasure):

```silk
let value: Any = MutableList<Int>()

Print(value is List<Int>)       // true
Print(value is List<Long>)      // false
Print(value.GetType())          // The type at run time, with its type arguments
```

> **Rule 8.10:** Type arguments are available at run time without special syntax: `value is List<Int>`, `value is T`, `value as T` and `T.self` use the actual type argument.
>
> - `null is T` is `false` for every `T`.
> - `null as T` throws `NullReferenceException` when the bound of `T` is not nullable. When the bound is nullable, the result is null if the type argument is a reference type or a nullable value type, and `NullReferenceException` is thrown otherwise.
> - Whether a reference type is nullable is not part of a type at run time, so `value is List<String>` is also `true` for a `List<String?>`.
> - Tests on arrays follow .NET: an `Array<String>` held as `Any` passes `is Array<Any>`, although it does not convert to that type.

> **Rule 8.11:** After `is`, `!is`, `as` and `as?`, type arguments may be left out when the static type of the value determines all of them: for `r: Result<Int>`, `r is Result.Success` tests for `Result<Int>.Success`. Otherwise leaving them out is an error, so `value is Box` is an error for `value: Any`. Everywhere else in a type they must be written.
