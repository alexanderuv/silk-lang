# Chapter 3: Types

Silk's types are those of .NET, mostly under names that are familiar from Kotlin and Swift. [Section 10.3](10-interoperability.md#103-type-mappings) lists which is which. This chapter explains where they behave differently than in C# or Kotlin, and where Silk had to choose between the two.

Null has a chapter of its own ([7](07-null-safety.md)), and so do generic types ([8](08-generics.md)).

## 3.1 Type Hierarchy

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

`Any` is .NET's `object` and the root of all types that can't be null. `Any?` is the root of all types. [`Nothing`](#39-unit-and-nothing) is a subtype of every type.

### Any

Every value has the members of `Any`:

| Member | Gives |
|--------|-------|
| `Equals(obj: Any?): Bool` | whether two values are equal |
| `GetHashCode(): Int` | the hash code for collections |
| `ToString(): String` | a text, but not always the [text form](#38-conversion-to-string) |
| `GetType(): System.Type` | the type at run time |

.NET allows a `ToString()` that returns null. In Silk the result is a `String` all the same, and a call that gets null throws `NullReferenceException`.

Silk leaves out `MemberwiseClone()`, which is rarely needed, and finalizers, which modern .NET discourages.

### Boxing

A number, a struct or another value type becomes an `Any` or an interface without a mark in the code, as in C#. The value is then boxed: copied into a new object. This can be slow in code that runs very often.

```silk
func Show(value: Any) { Print(value) }

Show("hello")    // passes a reference
Show(42)         // boxes the number
```

### AnyObject

Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)). `AnyObject` is the root of the reference types. The name comes from Swift, but it covers every reference type of .NET and not only classes: also interfaces, `String`, arrays, collections and function types. No value is ever boxed to become one.

```silk
let a: AnyObject = "hello"
let b: AnyObject = 42       // ERROR: Int is a value type
let c: Any = 42             // boxed
```

An interface counts as a reference type, as in .NET, although the object behind it can be a boxed struct. `is AnyObject` looks at the object, so it is false for such a struct.

## 3.2 Primitive Types

### Integer Types

| Size | Signed | Unsigned |
|------|--------|----------|
| 8 bits | `Int8` | `UInt8` or `Byte` |
| 16 bits | `Int16` | `UInt16` |
| 32 bits | `Int32` or `Int` | `UInt32` |
| 64 bits | `Int64` or `Long` | `UInt64` |
| that of a pointer | `NInt` | `NUInt` |

`Byte` is unsigned as in C#, not signed as in Kotlin.

**Literals.** An integer literal takes the type that is expected where it stands, if its value fits. Otherwise it is an `Int`, or a `Long` when it is too large for that ([5.1](05-expressions.md#numeric-literals)).

```silk
let b: Byte = 255     // OK
let n: Int8 = 128     // ERROR: 128 doesn't fit
let i: Int = 5L       // ERROR: 5L is always a Long
```

**Small integers.** Arithmetic on 8 and 16 bits gives an `Int`, as in Kotlin and C#, so nothing is cut off silently. Only `++` and `--` keep the type ([6.3](06-statements.md#compound-assignment)).

```silk
let b: Byte = 200
let sum = b + b                      // the Int 400
let next: Byte = (b + 1).ToUInt8()   // 201
```

**Signed and unsigned** integers never mix, not even where every value would fit. The sum of a `Byte` and an `Int` is an error until one of them is converted. A literal is neither signed nor unsigned, so `b * 1000` is fine.

**`NInt` and `NUInt`** are for calls of native code. They have no literals and convert only through members of .NET, as in `NInt(5)` and `size.ToInt64()`. Of the operators, only `==` and `!=` are built yet ([V18](https://github.com/alexanderuv/silk-lang/issues/19)).

### Character Type

A `Char` is a UTF-16 code unit and not a number, so `'a' + 1` is an error. It does convert to `Int` and `Long`, so it can be compared with them: `'c' == 99` is true. `System.Convert` has the other conversions, such as `Convert.ToChar(65)`.

The bounds of a range must be integers, so there is no `'a'...'z'`. Write `c >= 'a' && c <= 'z'`.

## 3.3 Type Compatibility

A value fits wherever a supertype of its type is expected, and a `T` fits where a `T?` is. Beyond that, only numbers and `Char` convert implicitly, and only when that is exact: the new type has every value of the old one.

```
Int8  → Int16  → Int32  → Int64       Char → Int32, Int64
UInt8 → UInt16 → UInt32 → UInt64
Int8, Int16, UInt8, UInt16 → Float → Double
Int32, UInt32 → Double
```

So a `Long` doesn't convert to a `Double`, nor an `Int` to a `Float`, because large values would be rounded. C# allows both. The two operands of an operator get the wider of their types, and there must be one:

```silk
let i = 10
let l: Long = i
let d = i + 0.5             // Double
let f = 0.5f * 2            // Float, because the literal adapts
let rounded: Float = i      // ERROR: use i.ToFloat()
let unclear = l + d         // ERROR: neither converts to the other
```

A nullable number converts in the same way, so an `Int?` fits where a `Long?` is expected, and null stays null.

Conversion operators that a .NET type defines are never applied, neither implicitly nor by a cast. For a `Decimal`, write `Decimal(5)` and not `5`.

### Explicit Numeric Conversions

Every numeric type except `NInt` and `NUInt` has a member for each conversion: `ToInt()`, `ToLong()`, `ToInt8()`, `ToInt16()`, `ToUInt8()`, `ToUInt16()`, `ToUInt32()`, `ToUInt64()`, `ToFloat()` and `ToDouble()`. They never throw:

| Conversion | Result | Example |
|------------|--------|---------|
| between integers | what doesn't fit keeps its low bits, as in C# | an `Int` of `300` gives the `UInt8` `44` |
| floating point to integer | the fraction is dropped; what doesn't fit becomes the smallest or largest value, and `NaN` becomes 0 | `(-2.9).ToInt()` is `-2` |
| to floating point | the nearest value; a `Double` that is too large for `Float` becomes infinite | `16777217.ToFloat()` is `16777216` |

A literal that doesn't fit is an error, as in `300.ToUInt8()`. For an exception at run time, use `System.Convert`, as in `Convert.ToInt32(n)`. It rounds instead of dropping the fraction.

These members come from the compiler and not from .NET, so C# doesn't see them, and an `Any` doesn't have them.

## 3.4 Nullable Types

A type allows `null` only with a `?`, as in `String?` and `Int?`. [Chapter 7](07-null-safety.md) says how to work with such values, and [section 8.4](08-generics.md#reference-type-constraint) which type parameters can have a `?`.

## 3.5 Function Types

Not built yet ([V11](https://github.com/alexanderuv/silk-lang/issues/12)). A function type lists the parameters and the result:

```silk
let add: (Int, Int) -> Int = { a, b -> a + b }
let show: (String) -> Unit = { Print(it) }
let length: String.() -> Int = { self.Length }      // called as "hello".length()
```

They are .NET's delegate types `Func` and `Action` ([10.3](10-interoperability.md#function-type-mappings)).

## 3.6 Type Inference

A type can be left out where it is obvious: from the value of a variable or property, and from the body of a function that is a single expression. A function with a block has to name its return type, unless it returns nothing. A variable without a value needs a type too.

```silk
let port = 8080                               // Int
func Greet(name: String) = "Hello, $name"     // String
func Log(text: String) = Print(text)          // Unit
func Answer(): Int { return 42 }
```

Recursion needs a declared return type, because a type can't be inferred from itself. When functions call each other in a circle, one declared type is enough:

```silk
func IsEven(n: Int): Bool = n == 0 || IsOdd(n - 1)    // without ': Bool', both are errors
func IsOdd(n: Int) = n != 0 && IsEven(n - 1)
```

Not built yet: the parameters of a lambda get their types from the place where it is used ([V11](https://github.com/alexanderuv/silk-lang/issues/12)). Type arguments come from the arguments of a call or from the expected type ([8.3](08-generics.md#83-type-argument-inference), [V10](https://github.com/alexanderuv/silk-lang/issues/11)).

```silk
[1, 2, 3].Map { it * 2 }                  // 'it' is an Int
let names: List<String> = EmptyList()     // EmptyList<String>()
```

## 3.7 Type Checking and Casting

```silk
if value is String {
    Print(value.Length)
}
let text = value as String          // throws if it is something else
let maybe = value as? String        // null if it is something else
```

[Smart casts](07-null-safety.md#73-smart-casts) use what a test has shown. All three operators look at the object that the value refers to, and never convert it. So a boxed `Int` is not a `Long`, and a boxed enum is not an integer. For an `x` of type `Any?`:

| `x` | `x is String` | `x as String` | `x as? String` |
|-----|---------------|---------------|----------------|
| `"a"` | `true` | `"a"` | `"a"` |
| `null` | `false` | `NullReferenceException` | `null` |
| `42` | `false` | `InvalidCastException` | `null` |

`String?` also accepts null: `x is String?` is then true, and `x as String?` gives null.

A test or cast that can never succeed is an error, and so is a cast from one number type to another. A test that always succeeds is only a warning, and a cast that always succeeds is fine.

```silk
let n = 5
n as Long            // ERROR: use n.ToLong()
Dog() is Cat         // ERROR: neither class extends the other
Dog() is Animal      // warning: always true
```

## 3.8 Conversion to String

A value has one text form, wherever it becomes text: in `Print`, in a template, after `String +`, and beside a `String` in `??` ([7.2](07-null-safety.md#null-coalescing-operator-)). It is the same on every machine and doesn't depend on the culture.

| Type | Text form | Example |
|------|-----------|---------|
| `String`, `Char` | the text itself | `Hi` |
| `Bool`, `null` | the keyword | `true` |
| integers | decimal digits | `-42` |
| `Float`, `Double` | the shortest text that reads back as the same value | `3.75`, `6`, `1E+20` |
| struct declared in Silk | its name and properties | `Point(X=1, Y=2)` |
| .NET enum | the name of the member | `Monday` |
| other type with formats (`IFormattable`) | its default format in .NET's invariant culture | `01/15/2024 00:00:00` |
| anything else | what `ToString()` returns, which is the full name of a class that doesn't override it | `My.App.Person` |

A struct can override `ToString()` to have another text. An `Any` or an interface has the text form of the value it holds.

Calling `ToString()` yourself follows .NET instead. It may use the current culture, and `true.ToString()` is `True`.

A conditional first gets the common type of its branches ([5.4](05-expressions.md#if-expression)). With a `Float` `f` and a `Double` `d`, `Print(c ? f : d)` therefore prints `f` as a `Double`, as a template does. Only `Print` also takes branches without a common type, as in `Print(c ? 1 : "none")`.

## 3.9 Unit and Nothing

`Unit` is the result type of a function that returns nothing, and can be left out. It is .NET's `void`, so unlike Kotlin's `Unit`, it can't be the type of a variable, parameter or property, nor a type argument.

`Nothing` is the type of code that never gives a value, because it leaves instead: `throw`, `return`, `break`, `continue`, and calls of functions that never return. As a subtype of every type, it fits where a value is expected:

```silk
func Fail(message: String): Nothing {
    throw ArgumentException(message)
}

let port: Int = if text != "" { Int.Parse(text) } else { Fail("no port") }
```

It can only be written as the return type of a function, which then must never reach its end. If a method returns `Nothing`, so do its overrides.

## 3.10 Collection Types

Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11), and [V14](https://github.com/alexanderuv/silk-lang/issues/15) for the literals). Only arrays that .NET returns can be used already.

Each kind of collection has a read-only type and a mutable one:

| Read-only | Mutable |
|-----------|---------|
| `List<T>` | `MutableList<T>` |
| `Set<T>` | `MutableSet<T>` |
| `Map<K, V>` | `MutableMap<K, V>` |

These are names for .NET's own collections, not new classes ([10.3](10-interoperability.md#collection-mappings)). A mutable collection fits where a read-only one is expected, but not the other way round.

```silk
func Total(items: List<Int>): Int { … }       // can't change the list
func Fill(items: MutableList<Int>) { … }      // may change it

let xs = [1, 2, 3]                            // List<Int>
let ys: MutableList<Int> = [1, 2, 3]
ys.Add(4)
Total(ys)
Fill(xs)                                      // ERROR: xs is read-only
```

The type says whether code can change a collection, and not `let`, which only protects the variable. Read-only doesn't mean frozen, because other code may hold the same collection as a mutable one. `System.Collections.Immutable` has collections that never change.

A `List<String>` is also a `List<Any>`. A `List<Int>` is not, because each element would have to be boxed. Sets, maps and mutable lists never convert like this, as in .NET.

An `Array<T>` is a `List<T>`, but not a `MutableList<T>`, because its length is fixed. A new one needs a value for its elements: `Array<Int>(3, 0)` holds three zeros.
