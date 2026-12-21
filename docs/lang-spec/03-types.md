# Chapter 3: Types

This chapter defines Silk's type system, including value types (structs), reference types (classes), function types, and type inference.

## 3.1 Type Hierarchy

Silk has a unified type hierarchy with `Any` as the root:

```
                Any
               /   \
    value types     AnyObject
  (Int, structs)       |
              \     reference types
               \   (String, classes)
                \   /
               Nothing
```

### Any

`Any` is the root of the non-nullable type hierarchy. All non-nullable types are subtypes of `Any`.

```silk
func PrintAnything(value: Any) {
    Print(value.ToString())
}

PrintAnything(42)        // Int
PrintAnything("hello")   // String
PrintAnything(MyClass()) // Any class
```

`Any` provides three members available on all types:

| Method | Description |
|--------|-------------|
| `Equals(other: Any?): Bool` | Instance equality |
| `GetHashCode(): Int` | Hash code for collections |
| `ToString(): String` | String representation |

#### Runtime Representation

At runtime, `Any` maps to `System.Object`. However, `Any` presents a restricted interface—only the three methods above are exposed. The following `System.Object` members are intentionally excluded from `Any`:

| Excluded Member | Reason |
|-----------------|--------|
| `MemberwiseClone()` | Protected; shallow copy rarely needed |
| `Finalize()` | Protected; discouraged in modern .NET |
| `ReferenceEquals()` | Available as stdlib function, not a method on `Any` |

Note: `GetType()` is available for runtime type inspection.

#### Boxing of Value Types

Value types (`Int`, `Bool`, `Double`, structs, etc.) are subtypes of `Any` in Silk's type system. When a value type is assigned to `Any`, implicit boxing occurs:

```silk
let x: Int = 42        // Stored as unboxed System.Int32
let y: Any = 42        // Boxed to System.Object
let z: Any = x         // Boxing occurs here

func Process(value: Any) { ... }
Process(42)            // Int is boxed when passed
```

> **Rule 3.1:** When a value type is used where `Any` is expected, the value is implicitly boxed. This has performance implications for hot paths.

### AnyObject

`AnyObject` is the root of the reference types. The name comes from Swift, but Silk's covers every .NET reference type, not only classes. Classes, interfaces, `String`, arrays, collections and function types are subtypes of `AnyObject`. Numbers, `Bool`, `Char`, structs and other value types are not.

```silk
let a: AnyObject = "hello"    // OK
let b: AnyObject = [1, 2, 3]  // OK: a list is an object, whatever its elements are
let c: AnyObject = 42         // error: Int is a value type
let d: Any = 42               // OK: boxed
```

> **Rule 3.14:** `AnyObject` is a subtype of `Any` and has the same members. A value type is never a subtype of `AnyObject`, even when it implements an interface; this is an exception to rule 3.3. A value is never boxed to become an `AnyObject`.

> **Rule 3.14.1:** An interface type is a subtype of `AnyObject`, as it is a reference type in .NET, even though a value of that type may be a boxed struct. The same holds for `System.ValueType` and `System.Enum`.

> **Rule 3.14.2:** A type parameter is a subtype of `AnyObject` only when one of its bounds is `AnyObject`, a class other than `System.ValueType` and `System.Enum`, or another type parameter that has such a class as a bound, directly or through further type parameters. This is also an exception to rule 3.3. An interface bound does not count, and neither does a type parameter that is only bound by `AnyObject`, because a struct can satisfy both. When the bound is nullable, such as `AnyObject?`, the type parameter is a subtype of `AnyObject?` instead.

> **Rule 3.14.3:** `value is AnyObject`, `as` and `as?` look at the object, not at the static type: they succeed when it is not a boxed value type. So for a struct held as an interface, `is AnyObject` is `false`, although rule 3.14.1 lets the value convert.

> **Rule 3.14.4:** As a type argument, `AnyObject` is .NET's `object`. A test against a type parameter or a constructed type, such as `value is List<AnyObject>`, therefore cannot tell it from `Any`.

### Any?

`Any?` is the root of the entire type hierarchy, including nullable types. All types are subtypes of `Any?`.

### Nothing

`Nothing` is the *bottom type* with no instances. It is a subtype of all types.

`Nothing` is the return type of:
- Functions that never return normally (infinite loops)
- Functions that always throw exceptions
- The `throw` expression

```silk
func Fail(message: String): Nothing {
    throw IllegalArgumentException(message)
}

// Nothing is a subtype of any type, so this is valid:
let x: Int = if condition { 42 } else { Fail("error") }
```

### Unit

`Unit` represents the absence of a meaningful value. It is similar to `void` in other languages but is a real type with a single value.

```silk
func PrintHello(): Unit {
    Print("Hello")
}

// Equivalent (Unit return is implicit):
func PrintHello() {
    Print("Hello")
}
```

## 3.2 Primitive Types

Silk's primitive types map directly to .NET primitive types:

| Silk Type | .NET Type | Size | Description |
|-----------|-----------|------|-------------|
| `Int8` | `System.SByte` | 8 bits | Signed integer -128 to 127 |
| `Int16` | `System.Int16` | 16 bits | Signed integer |
| `Int32` | `System.Int32` | 32 bits | Signed integer |
| `Int64` | `System.Int64` | 64 bits | Signed integer |
| `UInt8` | `System.Byte` | 8 bits | Unsigned integer 0-255 |
| `UInt16` | `System.UInt16` | 16 bits | Unsigned integer |
| `UInt32` | `System.UInt32` | 32 bits | Unsigned integer |
| `UInt64` | `System.UInt64` | 64 bits | Unsigned integer |
| `NInt` | `System.IntPtr` | Platform | Platform-sized signed integer |
| `NUInt` | `System.UIntPtr` | Platform | Platform-sized unsigned integer |
| `Float` | `System.Single` | 32 bits | IEEE 754 floating-point |
| `Double` | `System.Double` | 64 bits | IEEE 754 floating-point |
| `Bool` | `System.Boolean` | 1 bit | `true` or `false` |
| `Char` | `System.Char` | 16 bits | Unicode character |

### Type Aliases

For convenience, Silk provides short aliases for common types:

| Alias | Canonical Type |
|-------|----------------|
| `Int` | `Int32` |
| `Long` | `Int64` |
| `Byte` | `UInt8` |

### Numeric Types

#### Integer Types

```silk
let int8: Int8 = 127
let int16: Int16 = 32767
let int32: Int32 = 2147483647
let int64: Int64 = 9223372036854775807L

let uint8: UInt8 = 255
let uint16: UInt16 = 65535
let uint32: UInt32 = 4294967295
let uint64: UInt64 = UInt64.MaxValue   // above Long.MaxValue: not writable as a literal

// Hex and binary literals (using aliases)
let hex: Int = 0xFF
let binary: Int = 0b1010
```

An integer literal without a suffix is `Int` if its value fits and `Long` otherwise; the `L` suffix makes it `Long` (rule 5.1). There are no unsigned suffixes, and a literal above `Long.MaxValue` is a compile-time error. Unary `-` applied to a literal is folded into it, so `-2147483648` is an `Int` and `-9223372036854775808` is `Long.MinValue`.

> **Rule 3.1.1:** An integer literal without a suffix adopts the integer type its context expects (a declared local type, a parameter type, a return type, or the other operand of an operator) when its value fits that type. If it does not fit a declared type, it is a compile-time error.

```silk
let b: Byte = 255        // OK: 255 fits in UInt8
let s: Int16 = -5        // OK
let u: UInt32 = 42       // OK
let n: Int8 = 128        // Error: out of range for Int8
let l: Int = 5L          // Error: 5L is a Long
```

> **Rule 3.1.2:** Arithmetic on 8- and 16-bit integers (`Int8`, `UInt8`, `Int16`, `UInt16`) is performed in `Int` and produces an `Int`, as in Kotlin and C#. Nothing is truncated silently.

```silk
let b: Byte = 200
let c = b + b            // c is an Int holding 400
```

> **Rule 3.1.3:** Signed and unsigned integers never mix, whatever their width: `Int + UInt32`, `Byte + Int` and `Int8 + UInt8` are compile-time errors, and one operand must be converted explicitly. An unsuffixed integer literal is a constant rather than a signed value, so `b + 1` and `b * 1000` are fine for a `Byte` `b`.

> **Rule 3.1.4:** Integer addition, subtraction and multiplication wrap around on overflow for every width (rule 5.5.1); division of the minimum value by `-1` throws (rule 5.5.2). Division, remainder and comparison of unsigned integers use unsigned semantics.

> **Rule 3.1.5:** `++` and `--` on a narrow integer keep its type and wrap around, while `x += 1` is an error because its result is an `Int` (Kotlin's rule):

```silk
var b: Byte = 255
b++                      // b is 0
b += 1                   // Error: Int does not convert implicitly to UInt8
```

#### Floating-Point Types

```silk
let float: Float = 3.14f
let double: Double = 3.14159265358979
let scientific: Double = 1.5e10
```

### Bool Type

```silk
let flag: Bool = true
let negative: Bool = false
```

### Character Type

```silk
let letter: Char = 'A'
let newline: Char = '\n'
let unicode: Char = '\u0041'
```

`Char` is a UTF-16 code unit. It supports comparison (by code unit) and equality, but it is not a numeric type: arithmetic such as `'a' + 1` is a compile-time error.

### String Type

`String` maps to `System.String` and is immutable:

```silk
let greeting: String = "Hello, World!"
let multiline: String = """
    Line 1
    Line 2
"""
```

## 3.3 Type Compatibility

### Subtyping Rules

> **Rule 3.2:** `T` is a subtype of `T` (reflexivity).

> **Rule 3.3:** If `T` is a subtype of `U` and `U` is a subtype of `V`, then `T` is a subtype of `V` (transitivity).

> **Rule 3.4:** `Nothing` is a subtype of all types.

> **Rule 3.4.1:** `Nothing` has no values, so an expression of type `Nothing` never completes normally. It converts implicitly to every type, which lets `return`, `break` and `continue` stand in for a value (`let n = if ok { 1 } else { return }`). It is an error to use one where a value is needed but no type is known: as the operand of an operator, a template part, the argument of `Print`, or the initializer of an unannotated local. The compiler does not yet accept `Nothing` in a type annotation.

> **Rule 3.5:** All non-nullable types are subtypes of `Any`.

> **Rule 3.6:** `T` is a subtype of `T?` (non-nullable to nullable widening).

> **Rule 3.7:** `T?` is NOT a subtype of `T` (nullable to non-nullable requires explicit handling).

### Numeric Promotion

A numeric value converts implicitly to another numeric type only when the conversion is exact, so every value of the source type is represented in the target:

```
Signed:     Int8 → Int16 → Int32 → Int64
                            ↑
                          Char
Unsigned:   UInt8 → UInt16 → UInt32 → UInt64

To floating point:
  Int8, Int16, UInt8, UInt16 → Float → Double
  Int32, UInt32              →         Double
```

These are the only implicit numeric conversions (along with their transitive combinations). Everything else needs an explicit conversion and is a compile-time error when written implicitly:

- any narrowing, such as `Int64 → Int32` or `Double → Float`;
- `Int64`/`UInt64` → `Float`/`Double`, and `Int32`/`UInt32` → `Float`, which can round;
- any signed ↔ unsigned conversion, even a widening one such as `UInt8 → Int16` (rule 3.1.3);
- any conversion between `Char` and a numeric type other than `Char → Int32`/`Int64`.

> **Rule 3.8:** Numeric conversion is implicit only when no precision is lost, as listed above. It applies to local initializers with a declared type, assignments and compound assignments, call arguments, return values, and binary operands.

For a binary operator, the operands are converted as follows:

1. An unsuffixed integer literal adopts the other operand's numeric type when its value is represented exactly in it.
2. Signed and unsigned integers never mix (rule 3.1.3).
3. Two 8- or 16-bit integers are both promoted to `Int` (rule 3.1.2). An `Int` literal that did not fit the other operand's narrow type counts as narrow here.
4. Otherwise, if one operand's type converts implicitly to the other's, it is converted, and the operator applies to the wider type.

If the types still differ, the expression is an error.

```silk
let i: Int = 10
let l: Long = i            // Int → Long
let d: Double = 3.14
let result: Double = i + d // Int converted to Double
let sum = i + l            // Long
let f = 0.5f * 2           // Float: the literal 2 adopts Float

let bad = l + d            // Error: Long and Double have no exact common type
let lossy: Float = i       // Error: Int → Float can round
```
## 3.4 Nullable Types

Any type `T` can be made nullable by appending `?`:

```silk
let name: String = "Alice"     // Non-nullable
let nickname: String? = null   // Nullable

// Non-nullable cannot be null:
// let error: String = null    // Compile error
```

See [Chapter 7](07-null-safety.md) for complete null safety rules.

## 3.5 Function Types

Function types represent functions as values:

```ebnf
functionType = [ receiverType "." ] "(" [ parameterTypes ] ")" "->" returnType ;
```

| Syntax | Description |
|--------|-------------|
| `() -> T` | No parameters, returns T |
| `(A) -> T` | One parameter of type A |
| `(A, B) -> T` | Two parameters |
| `A.() -> T` | Extension function type with receiver A |
| `((A) -> B)?` | Nullable function type |

### Function Type Examples

```silk
// Function that takes Int and returns String
let intToString: (Int) -> String = { it.ToString() }

// Function with multiple parameters
let add: (Int, Int) -> Int = { a, b -> a + b }

// Function returning Unit
let printer: (String) -> Unit = { Print(it) }

// Function with no parameters
let supplier: () -> Int = { 42 }

// Extension function type
let ExtFun: String.() -> Int = { self.Length }
"hello".ExtFun()  // 5
```

### .NET Mapping

Function types map to .NET delegate types:

| Silk Type | .NET Type |
|-----------|-----------|
| `() -> Unit` | `System.Action` |
| `() -> T` | `System.Func<T>` |
| `(T) -> Unit` | `System.Action<T>` |
| `(T) -> R` | `System.Func<T, R>` |
| `(T1, T2) -> R` | `System.Func<T1, T2, R>` |

## 3.6 Type Inference

Silk supports local type inference, allowing types to be omitted when they can be determined from context.

### Variable Type Inference

```silk
let x = 42           // Inferred as Int
let y = 3.14         // Inferred as Double
let z = "hello"      // Inferred as String
let list = [1, 2, 3] // Inferred as List<Int>
```

> **Rule 3.9:** Variable type is inferred from the initializer expression.

> **Rule 3.10:** Variables without initializers must have explicit type annotations.

```silk
let x: Int    // OK with explicit type, deferred initialization
x = 42        // Assigned before use
```

### Function Return Type Inference

Single-expression functions can infer their return type:

```silk
func Double(x: Int) = x * 2  // Return type inferred as Int

func Greet(name: String) = "Hello, $name"  // Inferred as String

func Log(message: String) = Print(message)  // Inferred as Unit
```

Callers see the inferred type wherever they appear in the file. A body that depends on its own return type, such as a recursive call, cannot be inferred:

```silk
func Countdown(n: Int) = Countdown(n - 1)        // Error: add a return type annotation
func Countdown(n: Int): Int = Countdown(n - 1)   // OK
```

The dependency can run through other functions. Every function in such a cycle is reported, whatever order the functions are declared in, and annotating any one of them breaks the cycle:

```silk
func IsEven(n: Int) = n == 0 || IsOdd(n - 1)     // Error: add a return type annotation
func IsOdd(n: Int) = n != 0 && IsEven(n - 1)     // Error: add a return type annotation
```

Each error has a note at the function's first call, in source order, to a function in the same cycle: here, `IsOdd(n - 1)` in `IsEven` and `IsEven(n - 1)` in `IsOdd`. When that call is in a default value, the error says that a default value depends on the return type.

> **Rule 3.11:** Block-bodied functions require explicit return type annotations unless they return `Unit`.

> **Rule 3.11.1:** A function whose return type is not `Unit` must not be able to reach the end of its body: every path ends in a `return` or in a loop that never exits, such as `while true` without a `break`. Only the literal `true` makes a loop condition constant.

> **Rule 3.11.2:** An expression-bodied function without a return type annotation infers its type from its body, so that body cannot contain `return`.

```silk
// Unit return is implicit:
func PrintHello() {
    Print("Hello")
}

// Non-Unit requires annotation:
func Calculate(): Int {
    return 42
}
```

### Lambda Type Inference

Lambda parameter types are inferred from context:

```silk
let numbers = [1, 2, 3]

// Parameter type inferred from List<Int>
numbers.Map { it * 2 }

// Explicit parameter type when needed
numbers.Map { x: Int -> x * 2 }
```

### Generic Type Argument Inference

Type arguments can be inferred from usage:

```silk
func Identity<T>(value: T): T = value

let x = Identity(42)        // T inferred as Int
let y = Identity("hello")   // T inferred as String

// From expected type
let list: List<String> = EmptyList()  // T inferred as String
```

## 3.7 Type Checking and Casting

### Type Checking with `is`

```silk
if value is String {
    // value is smart-cast to String here
    Print(value.Length)
}

if value !is String {
    return
}
// value is String here (smart cast)
```

### Safe Cast with `as?`

Returns `null` if the cast fails:

```silk
let str: String? = value as? String
```

### Unsafe Cast with `as`

Throws `ClassCastException` if the cast fails:

```silk
let str: String = value as String  // May throw
```

## 3.8 Conversion to String

Every value has exactly one text form. It is used everywhere a value becomes text: `Print`, string templates (`"$x"`, `"${expr}"`), and `String + value` concatenation, so all three always agree.

| Type | Text form | Example |
|------|-----------|---------|
| `String` | The string itself | `Hi` |
| `Bool` | The keyword `true` or `false` | `true` |
| Integer types | Decimal digits, with a leading `-` when negative | `-42` |
| `Float`, `Double` | The shortest text that reads back as the same value, with `.` as the decimal point; `NaN`, `Infinity`, `-Infinity` | `3.75`, `6`, `1E+20` |
| `Char` | The character itself | `A` |

```silk
let ok = true
Print(ok)            // true
Print("ok=$ok")      // ok=true
```

> **Rule 3.12:** A value's text form does not depend on the machine's locale or culture settings.

## 3.9 Type Compatibility Rules Summary

| From | To | Allowed |
|------|-----|---------|
| `T` | `T` | Yes |
| `T` | `T?` | Yes (widening) |
| `T?` | `T` | No (requires `!!` or null check) |
| `Subclass` | `Superclass` | Yes |
| `Nothing` | Any type | Yes |
| `Int` | `Long` | Yes (promotion) |
| `Int` | `Double` | Yes (promotion) |
| `Int` | `Float` | No (may round) |
| `Long` | `Double` | No (may round) |
| `Int` | `UInt32` | No (signed and unsigned never mix) |
| `Long` | `Int` | No (narrowing requires explicit cast) |

## 3.10 Collection Types

Each kind of collection has a read-only type and a mutable type:

| Read-only | Mutable |
|-----------|---------|
| `List<T>` | `MutableList<T>` |
| `Set<T>` | `MutableSet<T>` |
| `Map<K, V>` | `MutableMap<K, V>` |

```silk
let xs = [1, 2, 3]                       // List<Int>
let ys: MutableList<Int> = [1, 2, 3]
ys.Add(4)                                // OK
xs.Add(4)                                // error: List<Int> has no Add

func Total(items: List<Int>): Int        // cannot change the list
func Fill(items: MutableList<Int>)       // may change the list

Total(ys)                                // OK: a MutableList is a List
Fill(xs)                                 // error: a List is not a MutableList
```

These are Silk names for .NET types, not new collection classes ([10.3](10-interoperability.md#collection-mappings)).

> **Rule 3.13:** A read-only collection type has no member that changes the collection. Each mutable type is a subtype of its read-only type, and never the other way round.

> **Rule 3.13.1:** The type decides whether code can change a collection. `let` and `var` decide only whether the variable can be reassigned (rule 6.4).

> **Rule 3.13.2:** Read-only does not mean frozen: code that holds the same collection through its mutable type can still change it. For a collection that never changes, use one from `System.Collections.Immutable`.

> **Rule 3.13.3:** A list literal has type `List<T>`, and a map literal has type `Map<K, V>`. Where a `MutableList` or `MutableMap` is expected, or a .NET interface that its class implements but the read-only type does not extend, such as `IList<T>`, the literal creates the mutable collection. When a collection type is expected, its type arguments are the element types, and each element must convert to them: `let xs: List<Any> = [1, 2]` and `let ys: List<Long> = [1, 2]` are valid. Otherwise the element type is the common type of the elements ([8.3](08-generics.md#83-type-argument-inference)). An empty literal needs an expected type. Sets have no literal: write `MutableSet<Int>()`, or `MutableSet<Int>(items)` to copy a collection.

> **Rule 3.13.4:** `List` is covariant, within the limit of [rule 8.7](08-generics.md#covariance-out): a `List<String>` is a `List<Any>`. A `List<Int>` is not, because its elements would have to be boxed. The other collection types are invariant, as they are in .NET.

> **Rule 3.13.5:** An `Array<T>` is a `List<T>`, because .NET arrays implement `IReadOnlyList<T>`. It is not a `MutableList<T>`, because its length is fixed.

> **Rule 3.13.6:** Operations that a collection's .NET type lacks, such as `Contains` on a `List` (used by `in`), `Map` and `Filter`, are extension functions in the standard library.
