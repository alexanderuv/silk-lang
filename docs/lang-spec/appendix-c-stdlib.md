# Appendix C: Standard Library

The standard library of Silk is that of .NET. Silk only adds a few functions that programs need often. Only [`Print`](#print) with one value works already. The others are not built yet ([V14](https://github.com/alexanderuv/silk-lang/issues/15)).

## Console I/O

### Print

```silk
func Print(vararg items: Any?, separator: String = " ", terminator: String = "\n")

Print("Hello, World!")
Print("a", "b", separator: "-")       // a-b, not built yet
Print("Loading", terminator: "")      // stays on the line, not built yet
```

It writes each value as a [string template](03-types.md#38-conversion-to-string) does.

### ReadLine

```silk
func ReadLine(): String?              // null at the end of the input
```

Until it is built, `Console.ReadLine()` does the same.

## Assertions

```silk
func Require(condition: Bool, message: () -> String = { "Requirement failed" })
func Check(condition: Bool, message: () -> String = { "Check failed" })
func Assert(condition: Bool, message: () -> String = { "Assertion failed" })
```

`Require` is for the arguments of a function, and throws an `ArgumentException` if the condition is false. `Check` is for the state of an object. It throws an `InvalidOperationException`, and so does `Assert`. The message is a lambda, so it is only put together when the condition is false:

```silk
func Divide(a: Int, b: Int): Int {
    Require(b != 0) { "Cannot divide $a by zero" }
    return a / b
}
```

## Error Handling

```silk
func Error(message: String): Nothing                       // InvalidOperationException
func TODO(reason: String = "Not implemented"): Nothing     // NotImplementedException

let name = ReadLine() ?? Error("Expected a name")
```

Both always throw, so they fit where a value is expected.

## Resource Management

```silk
func T.Use<T : IDisposable, R>(block: (T) -> R): R
func T.Use<T : IDisposable>(block: (T) -> Unit)
```

`Use` runs the block, disposes the object, also when the block throws, and returns what the block returns. There are two because [`Unit` can't be a type argument](08-generics.md#83-type-argument-inference).

## Collections

```silk
func List<T>.ToArray<T>(): Array<T>
```

`ToArray` copies a list, for example to pass its elements to a [`vararg` parameter](04-declarations.md).

More operations on collections, such as `Filter`, and scope functions, such as `Let`, are planned. Their signatures are not decided.

## Type Conversion

`ToString()`, `Int.Parse`, `Double.Parse` and the like are those of .NET, and work already. They follow the culture of the machine, but `Print` and templates never do. On a German machine, `3.14.ToString()` is `3,14`, and `Print(3.14)` writes `3.14`.

[Section 3.3](03-types.md#33-type-compatibility) has the conversions between numbers, such as `ToInt()`.

### Parse Functions

`Int`, `Long`, `Double` and `Bool` get a `TryParse` that returns null for a wrong text:

```silk
func Int.TryParse(s: String): Int?

let port = Int.TryParse(text) ?? 80
```

.NET's own `Int.TryParse(text, &port)` works already.
