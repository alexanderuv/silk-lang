# Chapter 6: Statements

This chapter specifies statements, which perform actions and control program flow.

## 6.1 Expression Statements

Any expression can be used as a statement:

```silk
Print("Hello")           // Function call
x++                        // Increment
CreateUser()               // Side-effecting call
```

> **Rule 6.1:** Expression statements evaluate the expression and discard the result (unless it is `Unit`). A `null` that is discarded is an error, because nothing gives it a type ([rule 5.5](05-expressions.md#null-literal)): one that is a statement, a branch of an `if` or `when` statement, or all that a conditional gives, as in `c ? null : null`.

## 6.2 Variable Declarations

### Let Declarations (Immutable Binding)

```silk
let x = 42                 // Type inferred
let y: String = "hello"    // Type explicit
let z: Int               // Deferred initialization
z = Compute()              // Must initialize before use
```

> **Rule 6.2:** `let` bindings cannot be reassigned after initialization.

> **Rule 6.2.1:** A local variable, `let` or `var`, cannot have type `Unit`.

> **Rule 6.3:** `let` bindings must be initialized before first use.

> **Rule 6.3.1:** A `let` declared without an initializer may be assigned with `=` exactly once on every path: assigning it where it may already have been assigned, such as a second time, after an `if` that assigned it on one branch, or inside a loop that could run again, is an error. An assignment in code that a literal condition skips counts as well, so `if false { n = 1 }; n = 2` is an error. Compound assignment and `++`/`--` are always errors on a `let`.

> **Rule 6.4:** For classes, including .NET classes, `let` only prevents reassignment. Any method can be called, and any property with a setter assigned, through a `let` binding, because the binding holds a reference and other references can change the same object.

> **Rule 6.4.1:** Rule 6.4 also applies to a value of an interface type or of type `Any`. Converting a struct to such a type copies it into a new object. Variables assigned from that value refer to the same object, and later changes to the original struct do not affect it. Casting back to the struct copies it out again. A test does not: after `c is Counter`, converting `c` to an interface or `Any` still gives the same object ([rule 7.12.2](07-null-safety.md#smart-cast-rules)).

### Var Declarations (Mutable Binding)

```silk
var count = 0              // Type inferred
var name: String = ""      // Type explicit
var result: Int          // Uninitialized
```

> **Rule 6.5:** `var` bindings can be reassigned.

> **Rule 6.6:** A local that holds a struct must be `var` to call its `mutating` methods or to assign its properties or fields, except through a setter that does not change the struct. Rules [4.4 to 4.4.3](04-declarations.md#the-mutating-keyword) give the details and cover structs held elsewhere.

> **Rule 6.7:** `var` bindings must be initialized before first read.

> **Rule 6.7.1 (definite assignment):** A local may be read only where it is assigned on every path that reaches the read.
>
> - An assignment on both branches of an `if`/`else` counts. One only in a loop body that might run zero times does not, nor does one in the right operand of `&&`, `||` or `??`, or in the arguments or the assigned value of a safe call, except as the next four points say.
> - A branch that depends on a condition, such as one of an `if` or a ternary, the body of a loop or the right operand of `&&` or `||`, is reached only on the paths where the condition has the value that leads there. So `if a && b` runs with what `b` assigns, and the code for `a || b` being false too. This also goes through `!`, parentheses, `as Bool`, a conditional as the condition, and `==` or `!=` with `true` or `false`. The literals `true` and `false` never have the other value: after `if true { n = 1 }`, `n` is assigned. In the same way, `null` is never a value that is not null: only the path where `c` is true gets past `(c ? a?.F(x) : null)!!`.
> - Where the value of a safe call is known not to be null, its arguments have run, and what they assign is assigned. These forms say so, and no others:
>     - the rest of the chain, as in `a?.F(x)?.G(y)`
>     - `a?.F(x)!!`, `a?.F(x) as T`, and `a?.F(x) ?? e` with `e` of type `Nothing`, for the code after them
>     - an argument, other than `null` itself, cast or not, that a .NET method or constructor says is not null, for the code after the call or where it returned the `Bool` that says so ([rule 10.1.1](10-interoperability.md#reading-net-nullability-annotations)): `!String.IsNullOrEmpty(a?.F(x))`
>     - `a?.F(x) != null` and `a?.F(x) is T` where they are true, `a?.F(x) is T?` where it is false, and the same tests in an entry of a `when` over the value
>     - `a?.F(x) == v`, also as an entry of a `when` over `a?.F(x)`, where it is true and `v` is a literal other than `null` or of a value type without `?`. A string with an [interpolation](01-lexical-structure.md#string-interpolation) is no literal. In a `when` over `v`, the entry `a?.F(x)` counts only if `v` is of a value type without `?`.
>     - `a?.F(x) ?? c` as a condition: where it is true, either the value was not null or `c` was true. So it was not null where `a?.F(x) ?? false` is true, or `a?.F(x) ?? true` false.
> - In each of these, `!=` and `!is` say the opposite of `==` and `is`, and `===` and `!==` the same as `==` and `!=`, each in either order. The value may also be that of `a?.F(x) as T?`, `a?.F(x) as? T`, `a?.F(x) ?? b` or a conditional. After `(a?.F(x) ?? b)!!`, the value was that of `a?.F(x)` or of `b`, so what `x` assigns is assigned if `b` assigns it too. Anything else does not count, such as storing the value in a variable and testing that, or `(a?.F(x) ?? 0) == 1`, where the compiler would have to compare the values.
> - A safe call on a receiver that is never null always runs, whether that is known by the type of the receiver or by a smart cast. What its arguments assign is assigned after it, also where the value of the call is not tested. If its member is of a value type without `?`, the value is never null either, so the right operand of `there?.Count ?? n` is not reached.
> - A call assigns every local passed to an `out` parameter ([rule 4.19.2](04-declarations.md#the-ref-parameter-modifier)).
> - Assigning a property or field of a local, or calling a method on it, needs the local to be assigned first. Assigning its properties or fields does not assign it.
> - A path that ends in an expression of type `Nothing`, such as `return`, `break`, `continue` or `throw`, does not reach later code, so it need not assign.

```silk
func Parse(s: String?): Int {
    let n: Int
    if s != null && Int.TryParse(s, &n) {
        return n    // both operands were true, so the call has run
    }
    return -1       // 'n' may be unassigned here
}

func ParseOrZero(s: String?): Int {
    let n: Int
    if s == null || !Int.TryParse(s, &n) {
        return 0    // reading 'n' in this branch would be an error
    }
    return n        // both operands were false
}
```

> **Rule 6.7.2:** Assignments in a `try` count as follows. The same rules apply to the properties that construction code assigns (rule 4.6.3).
>
> - At the start of a `catch` or `finally` block, only variables assigned before the `try` are assigned.
> - After the `try`, a variable is assigned if every `try` and `catch` block that can complete assigned it, or if the `finally` block did.
> - For rule 6.3.1, a variable assigned anywhere in the `try` block may already have been assigned in every `catch` block. One assigned anywhere in the `try` block or a `catch` block may already have been assigned in the `finally` block and after the `try`.
> - A `return`, `break` or `continue` that leaves the `try` first runs the `finally` block, so what that block assigns is assigned where the jump arrives. In a constructor, a `return` in the `try` need not come after the assignment of a property that the `finally` block assigns.

```silk
let port: Int
try {
    port = Int.Parse(text)
} catch {
    port = 80        // ERROR: the 'try' block may already have assigned 'port'
}
```

A `try` expression assigns once: `let port = try { Int.Parse(text) } catch { 80 }`.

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
person.Name = value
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

> **Rule 6.9.2:** The target of an assignment must be assignable. These are assignable:
>
> - a `var` local, or a `let` local that has not been assigned yet (rule 6.3.1)
> - a `ref` parameter
> - a field that is not read-only and belongs to a type, to a class object or to a struct that may change ([rule 4.4](04-declarations.md#the-mutating-keyword))
> - a property or subscript whose setter can be used there, and in construction code also a `let` property (rule 4.6.3)
> - an array element
> - `self` in a `mutating` member of a struct (rule 4.4.4)
>
> Assigning to any other `let` local or to a function parameter that is not `ref` is a compile-time error. The assigned value must convert implicitly to the target's type.

> **Rule 6.9.3:** For `x op= e`, the result of `x op e` must convert implicitly to the type of `x`.

> **Rule 6.9.3.1:** `a?.B = v` and `a?[i] = v`, and their compound forms, assign only if `a` is not null. `a` is evaluated once and first; when it is null, `i` and `v` are not evaluated. `v` must convert to the type of `B`. `++` and `--` cannot be applied to a safe call; write `a?.B += 1`. Where `B` is an `Int8`, `Int16`, `UInt8` or `UInt16`, whose sum with `1` is an `Int`, or where the value is used, check `a` for null first.

### Increment and Decrement

```silk
x++         // Post-increment
++x         // Pre-increment
x--         // Post-decrement
--x         // Pre-decrement
```

`++` and `--` apply to any numeric target that can be read and assigned (rule 6.9.5), and can be used as statements or inside expressions. The prefix forms yield the new value and the postfix forms the old one:

```silk
var i = 0
let a = i++   // a = 0, i = 1
let b = ++i   // b = 2, i = 2
```

> **Rule 6.9.4:** `++` and `--` keep the variable's type and wrap around on overflow, even for 8- and 16-bit integers. This differs from `x += 1`, whose result type follows the arithmetic rules ([5.3](05-expressions.md#53-operators)).

> **Rule 6.9.5:** `x op= e`, `++` and `--` work on every target of rule 6.9.2 that can also be read, except `self`. The object and the subscript arguments are evaluated once; then the target is read, `e` is evaluated, the operator is applied, and the result is assigned. A plain assignment evaluates the object and the subscript arguments, then the value, and then assigns. A getter and a setter each run once. The value of `++` or `--` is the value read (postfix) or the value stored (prefix); the target is not read again.

```silk
Find().Count += Next()   // Find, the getter of Count, Next, the setter of Count
Find().Count = Next()    // Find, Next, the setter of Count
```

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
    input = ReadLine() ?? ""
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

> **Rule 6.16.4:** Until the standard library provides a `Range` type, ranges are not values: they may appear only as the iterable of `for` and in `in`/`!in` conditions of `when`.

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
        if condition {
            break@outer
        }
        if otherCondition {
            continue@outer
        }
    }
}
```

> **Rule 6.19:** Labels are identifiers followed by `@`.

> **Rule 6.20:** `break@label` and `continue@label` target the labeled loop.

> **Rule 6.20.1:** A jump must be inside a loop body, and a label must name an enclosing loop; anything else is an error. A loop may not reuse the label of a loop that encloses it (sibling loops may share one). A loop's condition and a `for` loop's bounds are outside its body, so a jump there targets an enclosing loop.

> **Rule 6.20.2:** `continue` goes to the loop's next test: the condition of `while` and `do-while` (so a `do-while` may still stop), or the end test of a `for`, whose variable then advances as usual.

> **Rule 6.20.3:** `break` and `continue` have type `Nothing`, so they may be a branch of an `if` or `when` expression: `let half = if i % 2 == 0 { i / 2 } else { continue }`. Code after them is unreachable, and a `while true` loop that contains a `break` for it can complete.

> **Rule 6.20.4:** `return@label` has a meaning only inside a lambda. Anywhere else it is an error.

## 6.5 Exception Handling

### Try-Catch-Finally

```silk
import System.IO.IOException

try {
    RiskyOperation()
} catch e: IOException {
    HandleIO(e)
} catch e: Exception {
    HandleGeneral(e)
} finally {
    Cleanup()
}
```

> **Rule 6.21:** `catch` blocks are checked in order; the first matching type handles the exception.

> **Rule 6.21.1:** The header of a `catch` is `catch name: Type`, without parentheses. The name is required when a type is given; not using the variable is not reported.

> **Rule 6.21.2:** A `try` has at least one `catch` block or a `finally` block. `catch` blocks come before `finally`, and there is at most one `finally`.

> **Rule 6.21.3:** `catch { }` catches every exception, like `catch e: Exception { }` without the variable.

> **Rule 6.21.4:** The type of a `catch` is `System.Exception` or a class derived from it. Any other type is an error, including an interface, `Any`, `AnyObject`, a value type and a nullable type such as `Exception?`.

A type parameter can also be the type of a `catch` when its bound is such a class ([rule 8.4.5](08-generics.md#exception-types-as-type-parameters)).

> **Rule 6.21.5:** The variable of a `catch` is immutable and visible only in that `catch` block. It takes no `let` or `var`. The block may declare a variable that shadows it.

> **Rule 6.21.6:** A `catch` whose type is the same as, or derived from, the type of an earlier `catch` of the same `try` can never run and is reported as a warning. So is every `catch` after `catch { }`.

> **Rule 6.22:** The `finally` block runs whenever control leaves the `try` and `catch` blocks: when they complete, when an exception passes through, and on `return`, `break` and `continue`. Nested `finally` blocks run from the inside out.

> **Rule 6.22.1:** The value of a `try` expression, and of a `return` inside it, is computed before the `finally` block runs, so assigning a variable in the `finally` block does not change it.

```silk
func F(): Int {
    var x = 1
    try {
        return x    // returns 1
    } finally {
        x = 2
    }
}
```

> **Rule 6.22.2:** The `catch` blocks of a `try` handle only exceptions from its `try` block, not from each other or from its `finally` block. An exception thrown in the `finally` block replaces a pending exception or `return`.

> **Rule 6.22.3:** `return`, and `break` or `continue` for a loop outside the block, cannot be used in a `finally` block. A `break` or `continue` for a loop inside the block is allowed, and so is `throw`.

> **Rule 6.22.4:** An exception that no `catch` handles ends the program: .NET writes it to standard error, and the exit code is not 0. Whether `finally` blocks run in that case, or when a call such as `Environment.Exit` ends the process, is not guaranteed.

> **Rule 6.22.5:** The code after a `try` is reachable if its `try` block or one of its `catch` blocks can complete, and its `finally` block, if any, can complete. Every `catch` block counts as reachable, even when nothing in the `try` block throws.

### Throw Statement

```silk
throw ArgumentException("Invalid input: $value")
```

> **Rule 6.23:** The operand of `throw` must convert implicitly to `System.Exception`. So `throw null`, a nullable exception and a value held as `Any` are errors. An operand of type `Nothing`, as in `throw return 5`, is an error too, because it never gives an exception.

> **Rule 6.23.1:** `throw` without an operand throws again the exception that the innermost `catch` around it caught: the same object, with its original stack trace. It works in a `catch` with or without a variable, also from a `try` block nested in it, and wherever another `throw` does. Outside a `catch`, and in a `finally` block nested in one, it is an error. `throw e` with the variable of a `catch` is a `throw` like any other: it throws the same object, and the stack trace starts there, as in C#.

A `catch` has no conditions. Test inside the block, and throw what it does not handle again:

```silk
import System.IO.IOException

try {
    Save()
} catch e: IOException {
    if !CanRetry(e) {
        throw    // keeps the original stack trace
    }
    Retry()
}
```

### Try as Expression

```silk
let result = try {
    Int.Parse(input)
} catch e: FormatException {
    -1
} finally {
    Print("Parsing complete")
}
```

The value and the type of a `try` are defined in [5.8](05-expressions.md#58-try-expression).

## 6.6 Blocks and Scope

### Blocks

A block is a sequence of statements enclosed in braces. It is the body of a function or another construct, such as an `if`:

```silk
if isReady {
    let x = 1
    let y = 2
    Print(x + y)
}
```

A block is no statement of its own: where a statement starts with `{`, that is a [lambda expression](05-expressions.md#lambda-expressions).

> **Rule 6.24:** Variables declared in a block are scoped to that block. A parameter and the variables declared directly in the body share one scope, so `func F(n: Int) { let n = 2 }` is an error, as in C#. So is a variable declared directly in an `init { }` block with the name of a parameter of the primary constructor, unless that parameter is a property (`let` or `var`).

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

> **Rule 6.26:** Variables in inner scopes can shadow outer variables. A variable in a nested block can also shadow a parameter.

```silk
let x = 1
func Example() {
    let x = 2    // Shadows outer x
    Print(x)   // Prints 2
}
```

> **Rule 6.26.1:** Types and values are named in separate namespaces. A type position, such as an annotation, names a type; an expression names a value: a variable, parameter, property, function or constructor, and before a dot also a type or a namespace (rule 6.26.3). A name can mean a type and a value at once, so a function named `Int` is not a duplicate of the type `Int`, and a variable, parameter or property can have the name of a type, also of its own type. A value hides a type of its name only before a dot (rule 6.26.3), never in a type position. Within the value namespace, a call looks at each level for a candidate it can call, and passes over a variable or parameter that cannot be called ([Levelled Lookup](04-declarations.md#levelled-lookup)).

```silk
func Int(tens: Int, ones: Int): Int = tens * 10 + ones   // a function beside the type Int

func Main() {
    let String = 2                  // a value named String
    let text: String = "two"        // still names the type String
    Print("$text ${Int(4, 2)}")     // Prints two 42

    let Random = 4                  // a value that cannot be called
    let s: Random = Random()        // the type Random, and a call of its constructor
}
```

> **Rule 6.26.2:** In a call `Name(...)`, the constructors of the type `Name` are candidates together with the functions of that name ([rule 4.17.5](04-declarations.md#levelled-lookup)). The constructors sit at the level where rule 4.3.3 finds the type; the program's top-level functions sit at its level 1 and the built-in functions at its level 3. A type declared in the program is therefore at the level of its top-level functions, so a function with the parameter types of a constructor is a duplicate (rule 4.17.1).

> **Rule 6.26.3:** Before a dot, a name can mean a variable, parameter or property, a type, or a namespace. A value and a type are found as in C#: the closest declaration of the name wins. A type or namespace name used anywhere else in an expression is an error, because it is not a value.
>
> - **A value that has the name of its own type** means both, and the member after the dot decides. A static member or a nested type is found through the type, and an instance member through the value, which is read only then. A call takes the overloads of both kinds as candidates. The type of a value of type `T?`, where `T` is a reference type, is `T` here. It does not matter by which of its names the type is known: `Int32` is the type of a value of type `Int`.
> - **A value of any other type** hides a type or namespace of its name. A member that its type does not have is an error, also when the hidden type or namespace has it. The full name still leads to a hidden type that is in a namespace, unless a value hides the first part of that name too.
> - **A property of the top level** is further out than a type nested in a class around the code, which hides it before a dot. Every other value is closer than every type of its name.
> - **Where no value is meant**, the name is that of a type, and the first part of a namespace when there is no such type or the type has no member of the given name.

```silk
class Meeting(var DayOfWeek: System.DayOfWeek) {
    func IsMonday(): Bool = DayOfWeek == DayOfWeek.Monday    // the property, then the type
    func Text(): String = DayOfWeek.ToString()               // the property
    func Move() { DayOfWeek = DayOfWeek.Friday }             // assigns the property a member of the type
}
```

```silk
let Random = 4
Random.Shared.Next()          // ERROR: Int has no member Shared, and Random is a value here
System.Random.Shared.Next()   // the type, by its full name
let r = Random                // 4
let m = Math                  // ERROR: a type is not a value
```

### Unreachable Code

```silk
func Main() {
    return
    Print("never")   // ERROR: Unreachable code
}

func Fail(): Nothing {
    throw Exception("failed")
}

func Check() {
    if Fail() {
        Print("never")   // ERROR: Unreachable code
    }
    Print("neither")     // not reported again
}
```

> **Rule 6.28:** A statement that no path can reach, because every path before it ends in an expression of type `Nothing` (`return`, `break`, `continue`, `throw`, or a call of a function that returns `Nothing`) or in a loop that never exits, is an error. Only the first unreachable statement of a block is reported. It is reported only in code that has no other error of these checks either ([rule 6.29](#code-with-errors)). A function declared to return `Nothing` is taken at its word where it is called, also if its own body has an error. A block that only runs after a condition, subject or range that never ends, such as the body of `if Fail() { }`, counts as part of the block around it: its first statement is reported, and what follows for the same reason is not. The same holds for the code that creates an object, in the order in which it runs ([rule 4.7.3](04-declarations.md#calling-the-base-constructor)): when no call of the base constructor ends, the first property initializer or statement of an `init` block is reported, and the body of each constructor only if there is none. An `init` block that can be entered has a first unreachable statement of its own, and so has the code after it. Smart casts ([rule 7.12.1](07-null-safety.md#smart-cast-rules)) work in unreachable code as in any other, starting with what is proved before the jump or loop that makes it unreachable.

### Code with Errors

Some errors are about the paths through the code: a missing `return` value, a variable or property that is not assigned or is assigned twice, a use of `self` before the object is complete, and unreachable code.

```silk
func Size(text: String): Int {
    let n: Int
    Prnt(text)     // ERROR: The function 'Prnt' does not exist
    return n       // 'n' is not assigned, which is reported once 'Prnt' is corrected
}
```

> **Rule 6.29:** The paths through code are checked only when the compiler understands all of that code: it has no other error, and it uses nothing whose type is unknown because of an error elsewhere. A function that calls `func Fail(message: Strng): Nothing` waits until that declaration is corrected. This holds for each function, method, accessor, default value and initializer by itself, so an error in one does not silence the checks in another. The code that creates an object counts as one: the property initializers, `init` blocks and constructors of its type, with the header of the type and the declarations of its properties. Broken text that belongs to no declaration, such as a `}` too many after a function and what follows it on the way to the next declaration, counts for all the code around it: in a type for the code of that type, and otherwise for the whole file.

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

let name = user?.Nickname
    ?? "Unknown"

let sum = 1 +
    2 +
    3
```

> **Rule 6.27:** A newline terminates a statement unless the statement is clearly incomplete, or the next line starts with `.`, `?.`, `??`, the `?` or `:` of a ternary ([rule 5.9.5](05-expressions.md#ternary-expression)), or with `else`, `catch` or `finally`, which continue the `if` or `try` before them. A line that starts with a range operator (`...` or `..<`) or an assignment operator (`=`, `+=` and the rest) continues nothing. `return` and `throw` are complete without a value, so a newline ends them too, except inside `(` or `[`. An `else` followed by `->` starts an entry of the enclosing `when` instead, and so does a line that starts with `.Name` and leads to a `->` after the body of an entry ([rule 5.10.4](05-expressions.md#when-conditions)). The header of a declaration also continues on the next line, `by` included, until its body opens or the declaration is complete ([rule 4.3.7](04-declarations.md#separating-declarations)).

## 6.8 Type Rules for Control Flow

| Statement | Type |
|-----------|------|
| Variable declaration | Unit |
| Assignment | Unit |
| `if` (statement) | Unit |
| `when` (statement) | Unit |
| `try` (statement) | Unit |
| `while` | Unit |
| `do-while` | Unit |
| `for` | Unit |
| `break` | Nothing |
| `continue` | Nothing |
| `throw` | Nothing |
| `return` | Nothing |
