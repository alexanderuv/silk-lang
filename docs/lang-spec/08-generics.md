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

func SingletonMap<K, V>(key: K, value: V): Map<K, V> = [key: value]
```

## 8.2 Type Parameter Syntax

```ebnf
typeParameters = "<" typeParameter { "," typeParameter } ">" ;
typeParameter = [ varianceModifier ] IDENTIFIER [ ":" type ] ;
varianceModifier = "in" | "out" ;
```

```silk
class Container<T>                    // Simple type parameter
class Pair<A, B>                      // Multiple parameters
class Bounded<T : Number>             // Upper bound
interface Producer<out T>             // Covariant
interface Consumer<in T>              // Contravariant
```

## 8.3 Type Argument Inference

Silk infers type arguments from context when possible.

### From Argument Types

```silk
// List literals infer their element type from contents
let ints = [1, 2, 3]              // List<Int>
let strings = ["a", "b"]          // List<String>
let mixed = [1, "a"]              // List<Any>
```

### From Expected Type

```silk
func EmptyList<T>(): List<T>

let strings: List<String> = EmptyList()  // T inferred as String
```

### From Multiple Sources

```silk
func Combine<T>(a: T, b: T): List<T>

Combine(1, 2)           // T = Int
Combine("a", "b")       // T = String
Combine(1, "a")         // T = Any (common supertype)
```

### Explicit Type Arguments

When inference fails or a specific type is needed:

```silk
let list = EmptyList<String>()
let pair = Pair<Int, String>(1, "one")
```

## 8.4 Type Parameter Constraints

### Upper Bound Constraints

Constrain a type parameter to be a subtype of a specific type:

```silk
func Max<T : Comparable<T>>(a: T, b: T): T {
    return if a > b { a } else { b }
}

func Double<T : Number>(value: T): Double {
    return value.ToDouble() * 2
}
```

> **Rule 8.1:** `<T : Bound>` requires `T` to be a subtype of `Bound`.

> **Rule 8.2:** Without a constraint, the implicit upper bound is `Any?`.

### Multiple Constraints (Where Clause)

```silk
func Process<T>(value: T) where T : Comparable<T>, T : Serializable {
    // T must implement both interfaces
}

class MyClass<T> where T : CharSequence, T : Comparable<T> {
    // ...
}
```

> **Rule 8.3:** Multiple constraints use `where` clause with comma-separated bounds.

### Non-Nullable Constraint

```silk
func RequireNonNull<T : Any>(value: T?): T {
    return value ?: throw IllegalArgumentException()
}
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

## 8.5 Variance

Variance determines how subtyping of generic types relates to subtyping of their type arguments.

### Invariance (Default)

By default, generic types are invariant:

```silk
class Box<T>(var Value: T)

let intBox: Box<Int> = Box(1)
// let anyBox: Box<Any> = intBox  // Error: Box<Int> is not Box<Any>
```

> **Rule 8.5:** For invariant `G<T>`, neither `G<A>` nor `G<B>` is a subtype of the other when `A != B`.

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

### Variance Position Rules

| Position | Covariant (`out`) | Contravariant (`in`) |
|----------|-------------------|----------------------|
| Return type | Allowed | Not allowed |
| `let` property | Allowed | Not allowed |
| Parameter type | Not allowed | Allowed |
| `var` property | Not allowed (both positions) | Not allowed |

## 8.6 Use-Site Variance (Type Projections)

When declaration-site variance isn't specified, use-site variance provides flexibility at usage:

### Out-Projection

```silk
func Copy(from: MutableList<out Any>, to: MutableList<in Any>) {
    for item in from {
        to.Add(item)
    }
}
```

`MutableList<out Any>` means:
- Can read as `Any`
- Cannot write (except `Nothing`)

### In-Projection

```silk
func Fill(list: MutableList<in String>, value: String) {
    for i in list.Indices {
        list[i] = value
    }
}
```

`MutableList<in String>` means:
- Can write `String` values
- Reading returns `Any?`

## 8.7 Generic Constraints Summary

| Syntax | Meaning |
|--------|---------|
| `<T>` | Unbounded (upper bound is `Any?`) |
| `<T : Any>` | Non-nullable |
| `<T : AnyObject>` | Non-nullable reference type |
| `<T : Type>` | Upper bound |
| `<T> where T : A, T : B` | Multiple bounds |
| `<out T>` | Covariant |
| `<in T>` | Contravariant |

## 8.8 .NET Generics Interoperability

Silk generics map directly to .NET generics:

```silk
// Silk
class Box<T>(let Value: T)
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

## 8.9 .NET Generics at Runtime

.NET preserves generic type information at runtime (unlike JVM's type erasure):

```silk
let list = [1, 2, 3]

// These work at runtime on .NET:
Print(list is List<Int>)    // Can check generic type
Print(list.GetType())         // Generic type info available
```

> **Rule 8.10:** Type arguments are available at runtime; no special syntax needed.
