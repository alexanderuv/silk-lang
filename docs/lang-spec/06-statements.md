# Chapter 6: Statements

This chapter specifies statements, which perform actions and control program flow.

## 6.1 Expression Statements

Any expression can be used as a statement:

```silk
Print("Hello")           // Function call
x++                        // Increment
CreateUser()               // Side-effecting call
```

> **Rule 6.1:** Expression statements evaluate the expression and discard the result (unless it is `Unit`).

## 6.2 Variable Declarations

### Let Declarations (Immutable Binding)

```silk
let x = 42                 // Type inferred
let y: String = "hello"    // Type explicit
let z: Int               // Deferred initialization
z = Compute()              // Must initialize before use
```

> **Rule 6.2:** `let` bindings cannot be reassigned after initialization.

> **Rule 6.3:** `let` bindings must be initialized before first use.

> **Rule 6.3.1:** A `let` declared without an initializer may be assigned with `=` exactly once on every path: assigning it where it may already have been assigned, such as a second time, after an `if` that assigned it on one branch, or inside a loop that could run again, is an error. Compound assignment and `++`/`--` are always errors on a `let`.

> **Rule 6.4:** For classes, including .NET classes, `let` only prevents reassignment. Any method can be called, and any property with a setter assigned, through a `let` binding, because the binding holds a reference and other references can change the same object.

### Var Declarations (Mutable Binding)

```silk
var count = 0              // Type inferred
var name: String = ""      // Type explicit
var result: Int          // Uninitialized
```

> **Rule 6.5:** `var` bindings can be reassigned.

> **Rule 6.6:** A local that holds a struct must be `var` to call its `mutating` methods, assign its `var` fields, or use a setter that changes it. Rules 4.4 to 4.4.3 give the details and cover structs held elsewhere.

> **Rule 6.7:** `var` bindings must be initialized before first read.

> **Rule 6.7.1 (definite assignment):** A local may be read only where it is assigned on every path that reaches the read. An assignment on both branches of an `if`/`else` counts; one only in a loop body that might run zero times does not, nor does one in the right operand of `&&` or `||`. A path that ends in `return`, `break` or `continue` does not reach later code, so it need not assign.

### Destructuring Declarations

```silk
let (x, y) = point                    // Destructure struct
let (name, age) = person              // Multiple values
let (key, value) = mapEntry           // Map entry
var (a, b) = pair                     // Mutable destructuring
```

> **Rule 6.8:** Destructuring calls `Component1()`, `Component2()`, etc. on the right-hand side.

```silk
struct Point(let X: Int, let Y: Int)
let point = Point(10, 20)
let (x, y) = point    // x = point.Component1(), y = point.Component2()
```

Destructuring in for loops:

```silk
for (key, value) in map {
    Print("$key -> $value")
}
```

Use underscore to skip components:

```silk
let (_, y) = point    // Ignore x
```

## 6.3 Assignments

### Simple Assignment

```silk
x = 42
object.Property = value
array[index] = element
```

### Compound Assignment

```silk
x += 5      // x = x + 5 (or operator func +=)
x -= 3      // x = x - 3
x *= 2      // x = x * 2
x /= 4      // x = x / 4
x %= 3      // x = x % 3
```

> **Rule 6.9:** Compound assignment prefers `+=` operator over `+` + assignment if both exist.

> **Rule 6.9.1:** An assignment is a statement, not an expression: it produces no value and cannot appear inside another expression.

> **Rule 6.9.2:** The target of an assignment must be assignable: a `var` local (or, in later chapters, a mutable property or element). Assigning to a `let` local or to a function parameter that is not `ref` is a compile-time error. The assigned value must convert implicitly to the target's type.

> **Rule 6.9.3:** For `x op= e`, the result of `x op e` must convert implicitly to the type of `x`.

### Increment and Decrement

```silk
x++         // Post-increment
++x         // Pre-increment
x--         // Post-decrement
--x         // Pre-decrement
```

`++` and `--` apply to numeric `var` locals and can be used as statements or inside expressions. The prefix forms yield the new value and the postfix forms the old one:

```silk
var i = 0
let a = i++   // a = 0, i = 1
let b = ++i   // b = 2, i = 2
```

> **Rule 6.9.4:** `++` and `--` keep the variable's type and wrap around on overflow, even for 8- and 16-bit integers. This differs from `x += 1`, whose result type follows the arithmetic rules ([5.3](05-expressions.md#53-operators)).

## 6.4 Control Flow Statements

### If Statement

When used as a statement (not expression):

```silk
if condition {
    DoSomething()
}

if condition {
    DoSomething()
} else {
    DoSomethingElse()
}

if a {
    // ...
} else if b {
    // ...
} else {
    // ...
}
```

> **Rule 6.10:** If used as a statement, the `else` branch is optional.

> **Rule 6.10.1:** The condition of `if`, `while`, `do-while` and a subjectless `when` entry must be of type `Bool`. Nothing converts to `Bool` implicitly, so `if count { }` is an error; write `if count != 0 { }`.

### When Statement

```silk
when x {
    1 -> Print("one")
    2 -> Print("two")
    else -> Print("other")
}

when {
    x < 0 -> Print("negative")
    x == 0 -> Print("zero")
    else -> Print("positive")
}
```

> **Rule 6.11:** When used as a statement, `else` is optional (unless compiler can prove all cases aren't covered).

### While Loop

```silk
while condition {
    // body
}
```

```silk
var i = 0
while i < 10 {
    Print(i)
    i += 1
}
```

> **Rule 6.12:** The condition must be a `Bool` expression.

> **Rule 6.13:** While loop returns `Unit`.

### Do-While Loop

```silk
do {
    // body
} while condition
```

```silk
var input: String
do {
    input = ReadLine() ?: ""
    Process(input)
} while input.IsNotEmpty()
```

> **Rule 6.14:** The body executes at least once.

> **Rule 6.14.1:** The body is a block like any other, so the condition cannot see variables declared inside it. Declare the variable before the loop to test it in the condition.

### For Loop

For loops iterate over anything that provides an iterator:

```silk
for item in collection {
    Print(item)
}

for i in 1...10 {
    Print(i)
}

for (index, value) in list.WithIndex() {
    Print("$index: $value")
}
```

> **Rule 6.15:** The iterable must have a `GetEnumerator()` method returning an `IEnumerator<T>`.

> **Rule 6.16:** For loop returns `Unit`.

### Range Iterations

```silk
for i in 1...5 { }            // 1, 2, 3, 4, 5 (inclusive)
for i in 1..<5 { }            // 1, 2, 3, 4 (exclusive end)
for i in 0...n-1 { }          // bounds are full expressions
for i: Long in 1...3 { }      // explicit element type
```

> **Rule 6.16.1:** The loop variable is immutable and scoped to the loop: it is not visible after the loop or in the range's bounds, and assigning it is an error. It takes no keyword: `for let x in` and `for var x in` are errors. The body may declare a variable that shadows it.

> **Rule 6.16.2:** A range's bounds must be integers. The element type is the loop variable's annotated type, if any; otherwise the bounds unify as the branches of an `if` do (rule 5.9.2), whichever side each is on. A bound that is an unsuffixed literal, or a conditional of them, adapts to the other bound when it fits (`0...n` with `n: UInt8` iterates `UInt8`, and so does `(if c { 0 } else { 1 })...n`), and otherwise takes its own type, which the other bound converts to (`70000...s` and `s...70000` with `s: Int16` both iterate `Int`). Bounds whose types don't convert into one another, such as `Int` and `UInt32`, are an error.

> **Rule 6.16.3:** Both bounds are evaluated exactly once, lower first, before the first iteration. The loop visits the values in increasing order and never overflows: `for i in (Int.MaxValue - 2)...Int.MaxValue` runs three times. A range whose start is past its end (`5...1`, `3..<3`) is empty.

> **Rule 6.16.4:** Until the standard library provides a `Range` type, ranges are not values: they may appear only as the iterable of `for` and in `in`/`!in` conditions of `when`. Iterating anything other than a range (rule 6.15) and destructuring a loop element (`for (a, b) in`) are not yet supported.

### Break Statement

```silk
for i in 1...10 {
    if i == 5 { break }
    Print(i)
}
// Output: 1, 2, 3, 4
```

> **Rule 6.17:** `break` exits the innermost enclosing loop.

### Continue Statement

```silk
for i in 1...10 {
    if i % 2 == 0 { continue }
    Print(i)
}
// Output: 1, 3, 5, 7, 9
```

> **Rule 6.18:** `continue` skips to the next iteration of the innermost enclosing loop.

### Labeled Loops

```silk
outer@ for i in 1...10 {
    for j in 1...10 {
        if condition { break@outer }
        if otherCondition { continue@outer }
    }
}
```

> **Rule 6.19:** Labels are identifiers followed by `@`.

> **Rule 6.20:** `break@label` and `continue@label` target the labeled loop.

> **Rule 6.20.1:** A jump must be inside a loop body, and a label must name an enclosing loop; anything else is an error. A loop may not reuse the label of a loop that encloses it (sibling loops may share one). A loop's condition and a `for` loop's bounds are outside its body, so a jump there targets an enclosing loop.

> **Rule 6.20.2:** `continue` goes to the loop's next test: the condition of `while` and `do-while` (so a `do-while` may still stop), or the end test of a `for`, whose variable then advances as usual.

> **Rule 6.20.3:** `break` and `continue` have type `Nothing`, so they may be a branch of an `if` or `when` expression: `let half = if i % 2 == 0 { i / 2 } else { continue }`. Code after them is unreachable, and a `while true` loop that contains a `break` for it can complete.

> **Rule 6.20.4:** `return@label` is parsed, but is not yet supported: it only has a meaning inside lambdas.

## 6.5 Exception Handling

### Try-Catch-Finally

```silk
try {
    RiskyOperation()
} catch (e: SpecificException) {
    HandleSpecific(e)
} catch (e: Exception) {
    HandleGeneral(e)
} finally {
    Cleanup()
}
```

> **Rule 6.21:** `catch` blocks are checked in order; the first matching type handles the exception.

> **Rule 6.22:** The `finally` block always executes (whether or not an exception occurred).

### Throw Statement

```silk
throw IllegalArgumentException("Invalid input: $value")
```

> **Rule 6.23:** `throw` can throw any object that extends `System.Exception`.

### Try as Expression

```silk
let result = try {
    ParseInt(input)
} catch (e: NumberFormatException) {
    -1
} finally {
    Print("Parsing complete")
}
```

## 6.6 Blocks and Scope

### Block Statements

A block is a sequence of statements enclosed in braces:

```silk
{
    let x = 1
    let y = 2
    Print(x + y)
}
```

> **Rule 6.24:** Variables declared in a block are scoped to that block.

### Scope Rules

```silk
let x = 1                    // Outer scope

func Example() {
    let y = 2                // Function scope

    if true {
        let z = 3            // Block scope
        Print(x + y + z)     // All visible
    }

    // z is not visible here
}
```

> **Rule 6.25:** Inner scopes can access variables from enclosing scopes.

> **Rule 6.26:** Variables in inner scopes can shadow outer variables.

```silk
let x = 1
func Example() {
    let x = 2    // Shadows outer x
    Print(x)   // Prints 2
}
```

> **Rule 6.26.1:** Types and values are named in separate namespaces. A type position, such as an annotation, names a type; an expression names a value: a variable, parameter or function. A name can mean a type and a value at once, so a function named `Int` is not a duplicate of the type `Int`. A value never hides a type of the same name, and a type never hides a value. Within the value namespace, a call looks at each level for a candidate it can call, and passes over a variable or parameter that cannot be called ([Levelled Lookup](04-declarations.md#levelled-lookup)).

```silk
func Int(tens: Int, ones: Int): Int = tens * 10 + ones   // a function beside the type Int

func Main() {
    let String = 2                  // a value named String
    let text: String = "two"        // still names the type String
    Print("$text ${Int(4, 2)}")     // Prints two 42
}
```

### Unreachable Code

```silk
func Main() {
    return
    Print("never")   // warning: Unreachable code
}
```

> **Rule 6.28:** A statement that no path can reach, because every path before it ends in `return`, `break`, `continue` or a loop that never exits, is reported as a warning, not an error. Only the first unreachable statement of a block is reported.

## 6.7 Statement Termination

Silk uses newlines as implicit statement terminators in most contexts:

```silk
let x = 1
let y = 2
Print(x + y)
```

Semicolons are optional but can be used to separate statements on the same line:

```silk
let x = 1; let y = 2; Print(x + y)
```

Statements can span multiple lines when the continuation is unambiguous:

```silk
let result = ComputeValue()
    .Transform()
    .Finalize()

let sum = 1 +
    2 +
    3
```

> **Rule 6.27:** A newline terminates a statement unless the statement is clearly incomplete, or the next line starts with the `?` or `:` of a ternary ([rule 5.9.5](05-expressions.md#ternary-expression)).

## 6.8 Type Rules for Control Flow

| Statement | Type |
|-----------|------|
| Variable declaration | Unit |
| Assignment | Unit |
| `if` (statement) | Unit |
| `when` (statement) | Unit |
| `while` | Unit |
| `do-while` | Unit |
| `for` | Unit |
| `break` | Nothing |
| `continue` | Nothing |
| `throw` | Nothing |
| `return` | Nothing |
