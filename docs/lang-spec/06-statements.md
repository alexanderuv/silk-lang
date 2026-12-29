# Chapter 6: Statements

Statements in Silk mostly work as in C# and Kotlin. This chapter shows how they look, and explains the places where Silk had to choose between the two or does something else.

## 6.1 Expression Statements

Any expression can be a statement, and its value is then discarded. Only a `null` can't be discarded, because nothing gives it a type.

`if`, `when` and `try` are expressions as well as statements ([5.4](05-expressions.md#54-conditional-expressions), [5.8](05-expressions.md#58-try-expression)). As a statement, an `if` or `when` needs no `else`. Loops, declarations and assignments are only statements.

## 6.2 Variable Declarations

```silk
let name = "Ann"          // cannot be assigned again
var count = 0             // can be
let port: Int             // assigned later, once
port = ReadPort()
```

`let` protects the variable, not the object in it. Through a `let` you can call every method of a class object and assign its properties, because other references could change the same object anyway.

A struct is its own value, so changing one needs a `var` ([4.2](04-declarations.md#the-mutating-keyword)). Converting a struct to an interface or to `Any` copies it into an object. From then on it behaves like any other object, also in a `let`, and changing it leaves the original struct alone.

### Assigned Before Use

A local can only be read where every path has assigned it, so it never silently starts as 0 or `null`. A `let` without an initializer is assigned at most once on every path.

The compiler follows conditions, as C# does. Code that may be skipped, such as the right operand of `&&` or the arguments of a safe call, counts where the condition shows that it has run:

```silk
func Parse(s: String?): Int {
    let n: Int
    if s != null && Int.TryParse(s, &n) {
        return n    // both operands were true, so the call has run
    }
    return -1       // 'n' cannot be read here
}
```

The condition itself has to show it. Storing the result in a variable and testing that proves nothing.

An exception can leave a `try` block before or after any assignment in it. So the `catch` and `finally` blocks can't read what the `try` block assigns, and can't assign the same `let`. A `try` expression avoids the problem:

```silk
let port: Int
try {
    port = Int.Parse(text)
} catch {
    port = 80        // ERROR: the 'try' block may already have assigned 'port'
}

let safePort = try { Int.Parse(text) } catch { 80 }    // assigns once
```

The same rules hold for the properties of an object while it is created ([4.3](04-declarations.md#construction-order)).

### Destructuring Declarations

Not built yet ([V15](https://github.com/alexanderuv/silk-lang/issues/16)). A declaration or a `for` loop can take a value apart, and `_` skips a part:

```silk
let (x, y) = point
let (_, height) = size
for (key, value) in map { Print("$key -> $value") }
```

[Section 9.8](09-operator-overloading.md#98-destructuring-declarations) says how a type supports this.

## 6.3 Assignments

An assignment is a statement and has no value, as in Kotlin. `a = b = c` is an error, and so is an assignment inside a condition.

A parameter can't be assigned, so copy it into a `var` to change it. A [`ref` parameter](04-declarations.md#the-ref-parameter-modifier) can be, but is not built yet ([V18](https://github.com/alexanderuv/silk-lang/issues/19)).

An assignment through `?.` or `?[` happens only if there is an object. Otherwise the value isn't even computed:

```silk
person?.Age = AskAge()    // asks only if 'person' is not null
person?.Age += 1          // instead of person?.Age++, which is an error
```

### Compound Assignment

`x += e` means `x = x + e`, and Silk never narrows a number implicitly. For the small integer types that makes it an error, because their sum is an `Int`. `++` and `--` keep the type of the variable and wrap around, as in Kotlin:

```silk
var level: UInt8 = 255
level += 1    // ERROR: the sum is an Int
level++       // 0
```

Everything runs once and from left to right. `Find().Count += Next()` runs `Find`, the getter of `Count`, `Next`, and then the setter.

## 6.4 Control Flow Statements

```silk
if count != 0 {
    Print("some")
} else {
    Print("none")
}

while queue.Count > 0 { Handle(queue.Dequeue()) }

do {
    line = ReadLine()
} while line != null
```

A condition is always a `Bool`. Nothing converts to one, so `if count { }` is an error.

The condition of a `do-while` can't use variables that are declared in the body, as in C#. Kotlin allows it.

### For Loop

```silk
for i in 1...5 { Print(i) }          // 1, 2, 3, 4, 5
for i in 1..<5 { Print(i) }          // 1, 2, 3, 4
for i in 0...n - 1 { Print(i) }      // the bounds are expressions
for i: Long in 1...3 { Print(i) }    // counts in Long
```

The loop variable can't be assigned and takes no `let` or `var`.

A range counts up through integers. Its bounds are computed once, before the loop starts, and get a common type as the branches of an `if` do ([5.4](05-expressions.md#if-expression)). A range that ends before it starts is empty. One that ends at `Int.MaxValue` stops there and doesn't overflow.

Not built yet ([V14](https://github.com/alexanderuv/silk-lang/issues/15)): a `for` over a collection, or anything else with a `GetEnumerator()`, ranges as values, and tests such as `n in 1...5`. Until then, a range can only be written in a `for`, or in a `when` with a subject: `when n { in 1...5 -> … }`.

### Break, Continue and Labels

`break` and `continue` are for the innermost loop, or for the one whose label they name. A `when` is no loop, so a `break` in it leaves the loop around it.

```silk
rows@ for row in 1...10 {
    for column in 1...10 {
        if IsWall(row, column) { continue@rows }
        if IsExit(row, column) { break@rows }
    }
}
```

They have the type `Nothing`, as `return` and `throw` do, so they fit where a value is expected:

```silk
let half = if i % 2 == 0 { i / 2 } else { continue }
```

`return@label` leaves a lambda, and has no meaning anywhere else. Not built yet ([V11](https://github.com/alexanderuv/silk-lang/issues/12)).

## 6.5 Exception Handling

```silk
import System.IO.IOException

try {
    Save()
} catch e: IOException {
    Print(e.Message)
} catch {
    Print("something else")
} finally {
    Close()
}
```

Exceptions are those of .NET, and this works as in C#. The syntax is lighter: a `catch` has no parentheses, and one without a type catches everything. The first `catch` whose type fits handles the exception. The type is `Exception` or a class derived from it, and never nullable. Unlike in C#, the variable can't be assigned, and a `catch` that can never run is only a warning.

As in C#, `return`, `break` and `continue` can't leave a `finally` block. As in every .NET program, `finally` blocks may not run when nothing catches the exception and the program ends.

### Throw Statement

What is thrown must be an `Exception` that can't be null. In a `catch`, `throw` alone throws the caught exception again and keeps its stack trace. `throw e` starts a new trace, as in C#.

A `catch` has no conditions like the `when` of C#. Test inside the block, and throw again what it doesn't handle:

```silk
try {
    Save()
} catch e: IOException {
    if !CanRetry(e) {
        throw
    }
    Retry()
}
```

## 6.6 Blocks and Scope

A block always belongs to something, such as a function or an `if`. A `{` at the start of a statement begins a [lambda](05-expressions.md#lambda-expressions), which is not built yet ([V11](https://github.com/alexanderuv/silk-lang/issues/12)).

A variable is visible to the end of its block. A nested block can declare the same name again and hide the outer variable, as in Kotlin. The parameters of a function and the variables of its body share one scope, so those must differ, as in C#:

```silk
func Show(text: String) {
    let text = "a"         // ERROR: 'text' exists already
    if text.Length > 0 {
        let text = "b"     // hides the outer one in this block
    }
}
```

### Values and Types of One Name

A value and a type can have the same name, as in C#. The property `DateTime.DayOfWeek`, for example, has the type `DayOfWeek`. What such a name means depends on where it is:

- **Where a type is expected,** it is the type.
- **In a call,** it is something that can be called: a function or the constructor of the type.
- **Before a dot,** it is the value, which hides a type of its name. If the value has the name of its own type, it is both, and the member after the dot decides.

```silk
class Meeting(var DayOfWeek: System.DayOfWeek) {
    func IsMonday(): Bool = DayOfWeek == DayOfWeek.Monday    // the property, then the type
    func Text(): String = DayOfWeek.ToString()               // the property
}

let Random = 4
let r: Random = Random()      // the type, and its constructor
Random.Shared.Next()          // ERROR: 'Random' is an Int here
System.Random.Shared.Next()   // the full name still works
```

[Levelled lookup](04-declarations.md#levelled-lookup) says how a call chooses between functions of one name.

### Unreachable Code

Code that can never run is an error, not a warning:

```silk
func Fail(): Nothing { throw Exception("failed") }

func Main() {
    Fail()
    Print("never")   // ERROR: Unreachable code
}
```

This and the other errors about paths through the code, such as a missing `return` or a variable that isn't assigned, only appear once the function has no other error. Before that, the other mistake may be their cause: a misspelled `Fail` returns, as far as the compiler knows.

## 6.7 Statement Termination

A line break ends a statement, and `;` separates statements on one line. A statement goes on over a line break where it is clearly unfinished, or where the next line starts with a `.`, `?.` or `??`, the `?` or `:` of a ternary, or `else`, `catch` or `finally`:

```silk
let result = Compute()
    ?.Trim()
    ?? "none"

let sum = 1 +
    2
```

Any other operator goes at the end of the line. A `+ 2` on a line of its own is a new statement.

`return` and `throw` are complete without a value, so what they return or throw starts on the same line.
