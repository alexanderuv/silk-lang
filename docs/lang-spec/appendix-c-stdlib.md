# Appendix C: Standard Library

This appendix documents core functions and types provided by Silk's standard library.

## Conventions

Functions that do not specify a return type return `Unit` by default. In this appendix, `: Unit` is shown explicitly for clarity.

## Console I/O

### Print

Outputs values to standard output.

```silk
func Print(vararg items: Any?, separator: String = " ", terminator: String = "\n"): Unit
```

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `items` | `vararg Any?` | (none) | Values to print. Without any, only the terminator is written |
| `separator` | `String` | `" "` | String inserted between items |
| `terminator` | `String` | `"\n"` | String appended after all items |

#### Examples

```silk
Print("Hello, World!")
// Output: Hello, World!\n

Print()
// Output: \n

Print("a", "b", "c")
// Output: a b c\n

Print("a", "b", "c", separator: "-")
// Output: a-b-c\n

let letters = ["a", "b", "c"]
Print(*letters.ToArray(), separator: "-")   // Each element is an item (rule 4.18.3)
// Output: a-b-c\n

Print("Loading", terminator: "")
Print(".", terminator: "")
Print(".", terminator: "")
Print(" Done!")
// Output: Loading.. Done!\n

Print(1, 2, 3, separator: ", ", terminator: ";\n")
// Output: 1, 2, 3;\n
```

### ReadLine

Reads a line of text from standard input.

```silk
func ReadLine(): String?
```

Returns `null` at end of input.

#### Examples

```silk
let name = ReadLine() ?? "Anonymous"
Print("Hello, $name!")
```

## Assertions

### Assert

Throws `InvalidOperationException` if the condition is false.

```silk
func Assert(condition: Bool, message: () -> String = { "Assertion failed" }): Unit
```

The message lambda is only evaluated if the assertion fails.

#### Examples

```silk
Assert(x > 0)
Assert(list.IsNotEmpty(), { "Expected non-empty list" })
```

### Require

Throws `ArgumentException` if the condition is false. Use for validating function arguments.

```silk
func Require(condition: Bool, message: () -> String = { "Requirement failed" }): Unit
```

#### Examples

```silk
func Divide(a: Int, b: Int): Int {
    Require(b != 0, { "Divisor cannot be zero" })
    return a / b
}
```

### Check

Throws `InvalidOperationException` if the condition is false. Use for validating object state.

```silk
func Check(condition: Bool, message: () -> String = { "Check failed" }): Unit
```

#### Examples

```silk
func Process() {
    Check(isInitialized, { "Must call Init() first" })
    // ...
}
```

## Error Handling

### Error

Creates and throws an `InvalidOperationException` with the given message.

```silk
func Error(message: String): Nothing
```

#### Examples

```silk
let name = ReadLine() ?? Error("Expected a name")
```

### TODO

Throws `NotImplementedException`. Useful as a placeholder during development.

```silk
func TODO(reason: String = "Not implemented"): Nothing
```

#### Examples

```silk
func FutureFeature() {
    TODO("Implement in v2.0")
}
```

## Resource Management

### Use

Calls `block` with the receiver and then disposes the receiver, also when `block` throws. Returns the result of `block`.

```silk
func T.Use<T : IDisposable, R>(block: (T) -> R): R
func T.Use<T : IDisposable>(block: (T) -> Unit): Unit
```

## Collections

### ToArray

Copies the elements of a list into a new array, for example to spread them into a `vararg` parameter ([rule 4.18.3](04-declarations.md#vararg-parameters)).

```silk
func List<T>.ToArray<T>(): Array<T>
```

#### Examples

```silk
let xs = [3, 1, 2]
let array = xs.ToArray()   // Array<Int> with the elements 3, 1, 2
array[0] = 5               // does not change xs
```

## Type Conversion

### ToString

All types inherit `ToString()` from `Any`:

```silk
42.ToString()           // "42"
true.ToString()         // "True", as in .NET; "${true}" is "true"
3.14.ToString()         // "3.14" in the invariant culture
```

### Numeric Conversions

Numeric types convert with `ToInt()`, `ToLong()`, `ToDouble()` and the other members of [rule 3.8.3](03-types.md#33-type-compatibility).

### Parse Functions

```silk
func Int.Parse(s: String): Int         // Throws on invalid input
func Int.TryParse(s: String): Int?     // Returns null on invalid input

func Long.Parse(s: String): Long
func Long.TryParse(s: String): Long?

func Double.Parse(s: String): Double
func Double.TryParse(s: String): Double?

func Bool.Parse(s: String): Bool   // "true" or "false"
func Bool.TryParse(s: String): Bool?
```

These `TryParse` functions stand beside .NET's own, which return a `Bool` and assign the result to a variable: `Int.TryParse(s, &n)` ([rule 10.4.2](10-interoperability.md#104-calling-net-code)).

#### Examples

```silk
let n = Int.Parse("42")            // 42
let m = Int.TryParse("abc")        // null
let d = Double.Parse("3.14")       // 3.14 in the invariant culture
```

## Math Functions

Basic math functions are the static methods of .NET's `System.Math`, which needs no import ([4.1](04-declarations.md#41-namespaces-and-imports)):

```silk
Math.Abs(value: Int): Int
Math.Abs(value: Double): Double

Math.Min(val1: Int, val2: Int): Int
Math.Max(val1: Int, val2: Int): Int

Math.Min(val1: Double, val2: Double): Double
Math.Max(val1: Double, val2: Double): Double

Math.Pow(x: Double, y: Double): Double
Math.Sqrt(d: Double): Double

Math.Floor(d: Double): Double
Math.Ceiling(a: Double): Double
Math.Round(a: Double): Double

Math.Sin(a: Double): Double
Math.Cos(d: Double): Double
Math.Tan(a: Double): Double
```

#### Examples

```silk
let absolute = Math.Abs(-5)          // 5
let larger = Math.Max(10, 20)        // 20
let root = Math.Sqrt(16.0)           // 4.0
```

## .NET Mapping

| Silk Function | .NET Equivalent |
|---------------|-----------------|
| `Print` | `Console.Write` / `Console.WriteLine` |
| `ReadLine` | `Console.ReadLine` |
| `Assert` | `throw new InvalidOperationException(...)` when the condition is false |
| `List<T>.ToArray` | `System.Linq.Enumerable.ToArray` |
| `Math.*` | `System.Math.*` |
| `Int.Parse` | `int.Parse` |
| `Int.TryParse` | `int.TryParse` (wrapped) |
