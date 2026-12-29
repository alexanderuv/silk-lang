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

Every value has these four members of `Any`:

| Method | Description |
|--------|-------------|
| `Equals(obj: Any?): Bool` | Instance equality |
| `GetHashCode(): Int` | Hash code for collections |
| `ToString(): String` | String representation |
| `GetType(): System.Type` | The value's runtime type |

These members have these signatures on every type, whatever annotation a .NET type gives them. A direct call of `ToString()` that returns null throws `NullReferenceException`. Text conversion (`Print`, templates and `+`) does not throw; it prints nothing ([3.8](#38-conversion-to-string)).

#### Runtime Representation

At runtime, `Any` maps to `System.Object`. Its static methods `Equals(objA: Any?, objB: Any?): Bool` and `ReferenceEquals(objA: Any?, objB: Any?): Bool` are used through `Any` or a type derived from it ([rule 5.5.11](05-expressions.md#member-access-precedence-16)), as in `Any.ReferenceEquals(a, b)`, and, inside a type, by name alone ([rule 4.17.7](04b-functions.md#members-and-base-classes)). To compare references, prefer `===`. The following `System.Object` members are intentionally excluded from `Any`:

| Excluded Member | Reason |
|-----------------|--------|
| `MemberwiseClone()` | Protected; shallow copy rarely needed |
| `Finalize()` | Protected; discouraged in modern .NET |

A class or struct still inherits these two, so it cannot declare a member that hides one ([rule 4.9.4](04a-inheritance.md#overriding-members)).

#### Boxing of Value Types

Value types (`Int`, `Bool`, `Double`, structs, etc.) are subtypes of `Any` in Silk's type system. When a value type is assigned to `Any` or to an interface type, implicit boxing occurs:

```silk
let x: Int = 42        // Stored as unboxed System.Int32
let y: Any = 42        // Boxed to System.Object
let z: Any = x         // Boxing occurs here

func Process(value: Any) { ... }
Process(42)            // Int is boxed when passed
```

> **Rule 3.1:** When a value type is used where `Any` or an interface type is expected, the value is implicitly boxed: it is copied into a new object. This has performance implications for hot paths.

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

`Nothing` is the type of:
- `throw`, `return`, `break` and `continue`
- A call of a function that never returns, because it always throws, loops forever or ends the program

```silk
func Fail(message: String): Nothing {
    throw ArgumentException(message)
}

// Nothing is a subtype of any type, so this is valid:
let x: Int = if condition { 42 } else { Fail("error") }
```

### Unit

`Unit` represents the absence of a meaningful value, like `void` in C#. It is the result type of a function that returns nothing. It cannot be the type of a parameter (rule 4.16), a local variable (rule 6.2.1) or a property (rule 4.22.9), nor a type argument (rule 8.3.3).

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

> **Rule 3.1.3:** Signed and unsigned integers never mix, whatever their width: `Int + UInt32`, `Byte + Int` and `Int8 + UInt8` are compile-time errors, and one operand must be converted explicitly. In `n += u`, with an `n` of type `Int` and a `u` of type `UInt32`, that is the right one, because a target cannot be converted; for a narrow target, rule 3.1.5 applies too. An unsuffixed integer literal is a constant rather than a signed value, so `b + 1` and `b * 1000` are fine for a `Byte` `b`.

> **Rule 3.1.4:** Integer addition, subtraction and multiplication wrap around on overflow for every width (rule 5.5.1); division of the minimum value by `-1` throws (rule 5.5.2). Division, remainder and comparison of unsigned integers use unsigned semantics.

> **Rule 3.1.5:** `++` and `--` on a narrow integer keep its type and wrap around, while `x += 1` is an error because its result is an `Int` (Kotlin's rule):

```silk
var b: Byte = 255
b++                      // b is 0
b += 1                   // Error: Int does not convert implicitly to UInt8
b = (b + 1).ToUInt8()    // OK
```

> **Rule 3.1.6:** `NInt` and `NUInt` have no literals, and no implicit conversions to or from other numeric types. They convert through .NET's own members: `NInt(5)` and `size.ToInt64()`.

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

> **Rule 3.1.7:** A `Char` can be compared with an `Int` or a `Long`. The `Char` converts to the integer's type, so its code unit is compared, as in C#. Comparing it with a value of any other numeric type is a compile-time error, because `Char` does not convert to that type (section [3.3](#33-type-compatibility)).
>
> - In `==`, `!=`, `<`, `<=`, `>` and `>=`, the `Char` can be on either side.
> - In a value condition of a `when` ([rule 5.10.5](05-expressions.md#when-conditions)), the `Char` can be the subject or the value.
> - In a range condition, only the subject can be a `Char`. The bounds of a range must be integers ([rule 6.16.2](06-statements.md#for-loop)), so `in 'a'...'z'` is an error.

```silk
let c = 'c'
c == 99                  // true
c < 98                   // false
c + 1                    // Error: Char has no arithmetic
```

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

> **Rule 3.4.1:** `Nothing` has no values, so an expression of type `Nothing` never completes normally. It converts implicitly to every type, which lets `return`, `break`, `continue` and `throw` stand in for a value (`let n = if ok { 1 } else { return }`). It is an error to use one where a value is needed but no type is known: as the operand of an operator other than the right side of `??`, a template part, the argument of `Print`, or the initializer of an unannotated local or property. `Nothing` can be written only as the return type of a function. Anywhere else, such as the type of a variable, parameter or property, a type argument, the result of a function type, or `Nothing?`, it is an error.

> **Rule 3.4.2:** A function that returns `Nothing` must never complete: every path ends in a `throw`, in a loop that never exits, or in a call of another function that returns `Nothing`. An expression-bodied function whose body has type `Nothing`, such as `func Fail(m: String) = throw ArgumentException(m)`, is inferred to return `Nothing`. A member that returns `Nothing` can override or implement only a member that returns `Nothing`, and only such a member can override or implement it.

> **Rule 3.5:** All non-nullable types are subtypes of `Any`.

> **Rule 3.6:** `T` is a subtype of `T?` (non-nullable to nullable widening).

> **Rule 3.7:** `T?` is NOT a subtype of `T` (nullable to non-nullable requires explicit handling).

> **Rule 3.7.1:** `Unit?` and `Nothing?` cannot be written as types.

> **Rule 3.7.2:** Making a nullable type nullable again changes nothing: `(T?)?` is `T?`. `T??` is not a type, because `??` is an operator. For a value type, .NET's `Nullable<T>` is the same type as `T?`.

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

These are the only implicit numeric conversions (along with their transitive combinations, except that `Char` converts only to `Int32` and `Int64`). Everything else needs an explicit conversion (rule 3.8.3) and is a compile-time error when written implicitly:

- any narrowing, such as `Int64 → Int32` or `Double → Float`;
- `Int64`/`UInt64` → `Float`/`Double`, and `Int32`/`UInt32` → `Float`, which can round;
- any signed ↔ unsigned conversion, even a widening one such as `UInt8 → Int16` (rule 3.1.3);
- any conversion between `Char` and a numeric type other than `Char → Int32`/`Int64`.

> **Rule 3.8:** Numeric conversion is implicit only when no precision is lost, as listed above. It applies to local initializers with a declared type, assignments and compound assignments, call arguments, return values, and binary operands.

> **Rule 3.8.1:** If `T` converts implicitly to `U`, then `T` and `T?` both convert implicitly to `U?`, and null converts to null. An unsuffixed literal adapts to `U?` as it does to `U` (rule 3.1.1).

```silk
let n: Int? = 5
let wide: Long? = n        // Int? → Long?; null stays null
let small: Byte? = 200     // the literal adopts UInt8
```

For a binary operator, the operands are converted as follows:

1. An unsuffixed integer literal adopts the other operand's numeric type when its value is represented exactly in it.
2. Signed and unsigned integers never mix (rule 3.1.3).
3. Two 8- or 16-bit integers are both promoted to `Int` (rule 3.1.2). An `Int` literal that did not fit the other operand's narrow type counts as narrow here.
4. Otherwise, if one operand's type converts implicitly to the other's, it is converted, and the operator applies to the wider type. A `Char` is converted only for a comparison (rule 3.1.7).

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

> **Rule 3.8.2:** Conversion operators that a .NET type defines (`op_Implicit`, `op_Explicit`) are never applied. Use a constructor or a conversion method, such as `Decimal(5)`.

### Explicit Numeric Conversions

> **Rule 3.8.3:** Every numeric type (`Int8` to `UInt64`, `Float` and `Double`) has these members, which convert the value explicitly: `ToInt8()`, `ToInt16()`, `ToInt()`, `ToLong()`, `ToUInt8()`, `ToUInt16()`, `ToUInt32()`, `ToUInt64()`, `ToFloat()` and `ToDouble()`.
>
> - **Between integer types**, a value that does not fit keeps its low bits, as in C# and as integer arithmetic does (rule 5.5.1): `n.ToInt()` is `705032704` when `n` is `5000000000L`.
> - **From `Float` or `Double` to an integer type**, the fraction is dropped, so `(-2.9).ToInt()` is `-2`. A value that does not fit becomes the smallest or largest value of the target type, and `NaN` becomes `0`.
> - **To `Float` or `Double`**, the result is the nearest value of that type, and a `Double` too large for `Float` becomes an infinity.
> - **A numeric literal**, with or without a sign, whose value without its fraction does not fit the integer type is a compile-time error: `300.ToUInt8()`.
>
> To get an exception instead, use `System.Convert`, such as `Convert.ToInt32(n)`, which also rounds instead of dropping the fraction. The compiler supplies these members: they are not part of the .NET type, so C# does not see them and they cannot be used through `Any`.
>
> The result of an operation is converted in parentheses, `(d * n).ToInt()`, and that of a compound assignment is written out: `i = (i * 1.5).ToInt()` instead of `i *= 1.5`.

```silk
let total: Long = 5000000000L
let ratio = total.ToDouble() / 3.0
let count: Int = (2.9).ToInt()       // 2
let small: Byte = 200.ToUInt8()      // 200
```

`Char` has no such members. Convert it with `System.Convert`: `Convert.ToChar(65)`, `Convert.ToUInt16('A')`.

## 3.4 Nullable Types

A type `T` is made nullable by appending `?`. Not possible are `Unit` and `Nothing` (rule 3.7.1), and a type parameter that is not known to be a reference type ([rule 8.4.2](08-generics.md#84-type-parameter-constraints)).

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
functionType = [ receiverType "." ] "(" [ parameterTypes ] ")" "->" type ;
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

A function can also depend on its own type without such a call, and the error then has no note. That happens where the type of an interface member decides which members a class has ([rule 4.10.3](04a-inheritance.md#interface-implementation)):

- Members of its .NET base class hide each other, and the one that hides the others is not a `public` instance member, or the interface member has default values.
- An abstract class of another Silk assembly leaves a member of the same name to its subclasses, for an interface that the program cannot use.

A default interface member then needs an annotation if its body uses a member of that name on a value of the class, directly or through other functions, and no class of the program declares or overrides that member.

While the type of a function is being inferred, the compiler may not know yet whether another method has the default values of an interface method ([rule 4.9.3](04a-inheritance.md#overriding-members)). That depends on their types, and on those of the methods that they override, where a type implements the interface method explicitly, on `super`, and in an abstract class. A call that leaves out an argument is then chosen as if the method had the default values:

```silk
interface Named { func Id(n: Int = 1): String; func Name(n: Int = 1): String }
interface Fixed : Named { override func Named.Id(n: Int) = "fixed"; override func Named.Name(n: Int) = "fixed" }
open class Plain { func Name() = "plain" }
open class Base : Plain() {
    func Id(n: Int) = Tag().Label()              // The type of Id is inferred from Label, and so from the call of Name
    func Name(n: Int) = Boxed(n)                 // Returns Any, so it does not implement Named.Name
}
class Tag : Base(), Fixed { func Label() = "${Name()}" }  // Error: no argument for parameter 'n' of 'Base.Name'
func Boxed(n: Int): Any = n
```

With `func Name(n: Int): Any = Boxed(n)`, the call means `Plain.Name()`. This is a known limit. If the method turns out not to have the default values, the call can be reported as missing an argument or as ambiguous, or it can mean another overload than it does with written types. To avoid that, write the return types of the overloads, and also those of the methods that they override and of the interface method if they are inferred.

> **Rule 3.11:** Block-bodied functions require explicit return type annotations unless they return `Unit`.

> **Rule 3.11.1:** A function whose return type is neither `Unit` nor `Nothing` (rule 3.4.2) must not be able to reach the end of its body: every path ends in a `return`, in another expression of type `Nothing` such as `throw`, or in a loop that never exits, such as `while true` without a `break`. Only the literal `true` makes a loop condition constant.

> **Rule 3.11.2:** An expression-bodied function without a return type annotation infers its type from its body, so that body cannot contain `return`. A body of type `Nothing`, such as a `throw`, makes the function return `Nothing` (rule 3.4.2).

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

Throws an exception if the cast fails (rule 3.15.1):

```silk
let str: String = value as String  // May throw
```

### Rules for Type Tests and Casts

> **Rule 3.15:** `is`, `as` and `as?` test the type of the object that a value refers to. They never convert a value to another type, apart from boxing and unboxing. A cast between two different numeric types is therefore an error, even where an implicit conversion exists; use a conversion such as `ToInt()` (rule 3.8.3). For an `n` of type `Int?`, `n!!.ToLong()` throws for null, as `n as Long` would, and `n?.ToLong()` is a `Long?`.

> **Rule 3.15.1:** `x is T` is false for null, and `x is T?` is true. `x as T` succeeds exactly when `x is T` is true: a boxed enum is not its underlying integer type, nor the reverse. Otherwise it throws `System.NullReferenceException` when `x` is null, and `System.InvalidCastException` when it is not. `x as T?` lets null through. `x as? T` and `x as? T?` both have type `T?`. For a type parameter, rule 8.10 says what happens to null.

For an `x` of type `Any?`:

| `x` | `x is String` | `x is String?` | `x as String` | `x as String?` | `x as? String` |
|-----|---------------|----------------|---------------|----------------|----------------|
| `"a"` | `true` | `true` | `"a"` | `"a"` | `"a"` |
| `null` | `false` | `true` | `NullReferenceException` | `null` | `null` |
| `42` | `false` | `false` | `InvalidCastException` | `InvalidCastException` | `null` |

> **Rule 3.15.2:** A test or cast, `as?` included, that can never succeed is an error. The types are compared without their `?`. This is so:
>
> - between two classes of which neither extends the other;
> - between an interface and a struct, a primitive type or a class that cannot be extended, when that type does not implement the interface;
> - between a value type and any other type that is not a supertype of it.
>
> Types that are or contain a type parameter count here only when no type argument could make the test succeed: `value is Int` is allowed for a `value: T`, and `box is Box<Int>` for a `box: Box<T>`. Two function types, or two array types, count only when .NET could not convert one to the other: a `() -> Any` may hold a `() -> String`.
>
> An `is` or `!is` test that always has the same result for another reason is a warning, and so is an `is` condition of a `when` whose type an earlier `is` condition covers. `x as T` is allowed without a warning when `x` already has type `T` or a subtype. The operand is evaluated in every case. `T` must be a type that has values: `Unit`, `Nothing` and a static .NET class such as `System.Math` are errors.

> **Rule 3.15.3:** Every name that a `.` joins to the type after `is`, `!is`, `as` or `as?` is part of that type: `a as Dog.Name` is a cast to the type `Name` nested in `Dog`. Write `(a as Dog).Name` to read a member of the result. A type in parentheses ends with them, so `a as (Dog).Name` reads the member too. An operator that binds tighter than `is` cannot follow the type of an `is` or `!is`, so `a is T + b`, `a is T ?? b` and `a is T in r` are syntax errors. `(a is T) in r` tests the result.

## 3.8 Conversion to String

Every value has exactly one text form. It is used everywhere a value becomes text: `Print`, string templates (`"$x"`, `"${expr}"`), `String + value` concatenation, and an operand of `??` that becomes text beside a `String` ([rule 7.6.1](07-null-safety.md#null-coalescing-operator-)), so they always agree.

| Type | Text form | Example |
|------|-----------|---------|
| `String` | The string itself | `Hi` |
| `Bool` | The keyword `true` or `false` | `true` |
| Integer types | Decimal digits, with a leading `-` when negative | `-42` |
| `Float`, `Double` | The shortest text that reads back as the same value, with `.` as the decimal point; `NaN`, `Infinity`, `-Infinity` | `3.75`, `6`, `1E+20` |
| `Char` | The character itself | `A` |
| `null` | The keyword `null` | `null` |
| `Any`, `AnyObject`, an interface or a type parameter | The text form of the value it holds | `true` |
| Silk struct that does not implement `System.IFormattable` | Its name, then each stored property as `Name=value` (rule 3.12.2) | `Point(X=1, Y=2)` |
| .NET enum | The member's name | `Monday` |
| Any other type that implements `System.IFormattable` | Its default format in the invariant culture | `01/15/2024 00:00:00` |
| Any other type | The result of `ToString()`, or nothing when that is null | |

```silk
let ok = true
Print(ok)            // true
Print("ok=$ok")      // ok=true
```

A class that does not override `ToString()` has its full .NET name as its text, such as `My.App.Person`.

> **Rule 3.12:** A value's text form does not depend on the machine's locale or culture settings. Calling `ToString()` yourself follows .NET, which may use the current culture.

> **Rule 3.12.1:** The text form of a nullable value is `null` when it is null, and otherwise the text form of the value it holds.

> **Rule 3.12.2:** A struct's text form is what its `ToString` returns, unless it implements `System.IFormattable`. It then has the text form that the table gives such types, as a class does, also when it overrides `ToString`. The generated `ToString` gives the struct's name without its namespace, then each stored property in the order of [rule 4.4.5](04-declarations.md#42-structs), separated by `, `, in parentheses. A property's value is the one that reading the property gives, in its own text form, and a null is `null`. A struct named `Empty` without stored properties is `Empty()`.

```silk
struct User(let Name: String, let Nick: String?, let Active: Bool)

Print(User("Ann", null, true))    // User(Name=Ann, Nick=null, Active=true)
```

> **Rule 3.12.3:** A conditional (`if`, `when`, a ternary or `try`) passed to `Print` takes the common type of its branches ([rule 5.9.2](05-expressions.md#if-expression)), as it does in a template or with `+`. With `f: Float` and `d: Double`, `Print(c ? f : d)` and `Print("${c ? f : d}")` both print `f` as a `Double`. Unlike the other two, `Print` also accepts branches without a common type, and prints the selected one as its own type: `Print(c ? 1 : "a")` prints `1` or `a`. The same holds for a conditional that is a branch of another: `Print(c ? "a" : e ? f : d)` prints `f` as a `Double`, and `Print(c ? f : e ? d : "a")` prints the selected value as its own type. When a branch is a conditional without a common type, the outer conditional has none either: with `n: Int`, `Print(c ? d : e ? f : n)` prints `f` as a `Float`, although `f` and `n` both convert to `Double`. The operands of `a ?? b` count as branches in the same way: with `age: Int?`, `Print(age ?? "unknown")` prints the number or `unknown`, also where the `??` is a branch of a conditional or has one on its right. In a template or with `+`, as anywhere else, the number of `age ?? "unknown"` becomes text before the value is used ([rule 7.6.1](07-null-safety.md#null-coalescing-operator-)), so `Print("${age ?? "unknown"}")` prints the same.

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
| `Long` | `Int` | No (narrowing; use `ToInt()`) |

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

func Total(items: List<Int>): Int { ... }       // cannot change the list
func Fill(items: MutableList<Int>) { ... }      // may change the list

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

> **Rule 3.13.6:** Operations that a collection's .NET type lacks, such as `Contains` on a `List` (used by `in`), `ToArray`, `Map` and `Filter`, are extension functions in the standard library.

> **Rule 3.13.7:** `Array<T>(length, value)` creates an array in which every element is `value`, which is evaluated once. `T` can be inferred from `value`. A negative length throws `System.OverflowException`. An array cannot be created without a value for its elements.

```silk
let zeros = Array<Int>(3, 0)      // 0, 0, 0
let names = Array(2, "")          // Array<String>
```
