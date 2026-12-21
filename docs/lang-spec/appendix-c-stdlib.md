# Appendix C: Standard Library

This appendix documents core functions and types provided by Silk's standard library.

## Conventions

Functions that do not specify a return type return `Unit` by default. In this appendix, `: Unit` is shown explicitly for clarity.

## Console I/O

### Print

Outputs values to standard output.

```silk
func Print(vararg items: Any, separator: String = " ", terminator: String = "\n"): Unit
```

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `items` | `vararg Any` | (required) | Values to print |
| `separator` | `String` | `" "` | String inserted between items |
| `terminator` | `String` | `"\n"` | String appended after all items |

#### Examples

```silk
Print("Hello, World!")
// Output: Hello, World!\n

Print("a", "b", "c")
// Output: a b c\n

Print("a", "b", "c", separator: "-")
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
let name = ReadLine() ?: "Anonymous"
Print("Hello, $name!")
```

## Assertions

### Assert

Throws `AssertionError` if the condition is false.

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

Throws `IllegalArgumentException` if the condition is false. Use for validating function arguments.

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

Throws `IllegalStateException` if the condition is false. Use for validating object state.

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

Creates and throws an `IllegalStateException` with the given message.

```silk
func Error(message: String): Nothing
```

#### Examples

```silk
let result = map[key] ?: Error("Key not found: $key")
```

> **Open (V14):** this example needs `map[key]` to return `null` for a missing key, as in Kotlin. The .NET indexer throws `KeyNotFoundException` instead. Which one Silk uses is not decided yet.

### TODO

Throws `NotImplementedError`. Useful as a placeholder during development.

```silk
func TODO(reason: String = "Not implemented"): Nothing
```

#### Examples

```silk
func FutureFeature() {
    TODO("Implement in v2.0")
}
```

## Type Conversion

### ToString

All types inherit `ToString()` from `Any`:

```silk
42.ToString()           // "42"
true.ToString()         // "true"
3.14.ToString()         // "3.14"
```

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

#### Examples

```silk
let n = Int.Parse("42")            // 42
let m = Int.TryParse("abc")        // null
let d = Double.Parse("3.14")         // 3.14
```

## Math Functions

Basic math functions are available in the `Math` object:

```silk
Math.Abs(x: Int): Int
Math.Abs(x: Double): Double

Math.Min(a: Int, b: Int): Int
Math.Max(a: Int, b: Int): Int

Math.Min(a: Double, b: Double): Double
Math.Max(a: Double, b: Double): Double

Math.Pow(base: Double, exponent: Double): Double
Math.Sqrt(x: Double): Double

Math.Floor(x: Double): Double
Math.Ceiling(x: Double): Double
Math.Round(x: Double): Double

Math.Sin(x: Double): Double
Math.Cos(x: Double): Double
Math.Tan(x: Double): Double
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
| `Assert` | `System.Diagnostics.Debug.Assert` |
| `Math.*` | `System.Math.*` |
| `Int.Parse` | `int.Parse` |
| `Int.TryParse` | `int.TryParse` (wrapped) |
