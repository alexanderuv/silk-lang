# Chapter 5: Expressions

Expressions in Silk mostly work as in C#. This chapter shows the syntax, and explains where Silk does something else than C#. [Appendix A](appendix-a-precedence.md) has the precedence of all operators.

## 5.1 Literals

[Section 1.7](01-lexical-structure.md#17-literals) says how literals are written. An integer literal without a suffix takes the integer type that is expected of it, if it fits. Otherwise it is an `Int`, or a `Long` if it is too large for one:

```silk
let small: UInt8 = 200      // a UInt8
let big = 3_000_000_000     // a Long
let mask = 0xFFFFFFFF       // the Long 4294967295, where C# has a uint
let ratio: Float = 3.14f    // without the 'f' an error, because a Double could lose digits
```

### String Templates

`"Hello, $name"` and `"${name.Length} letters"` insert a value. Unlike in C#, a value has the same text in every culture ([3.8](03-types.md#38-conversion-to-string)).

`$self` inserts the object. A `$name` ends with the name, so `"$self.Name"` is the object followed by `.Name`. Write `"${self.Name}"` for its property.

### String Concatenation

`+` appends the text of any value to a `String`. Unlike in C#, the `String` has to be on the left, and null becomes the text `null`:

```silk
"n=" + 5       // "n=5"
"a" + 1 + 2    // "a12"
5 + "x"        // ERROR
```

### Null Literal

`null` has no type of its own and takes the one that is expected of it. Where nothing gives it one, as in `let x = null`, it is an error.

## 5.2 Name Expressions

[Section 6.6](06-statements.md#66-blocks-and-scope) says what a name means when several things have it.

### Members of the Expected Type

Where the type is known, its name can be left out before a static member.

```silk
let day: DayOfWeek = .Monday
let version: Version = .Parse("1.2")
Plan(.Friday)                           // the type of the parameter
if day == .Monday { Rest() }            // the type of the other operand
when day { .Saturday, .Sunday -> Rest(); else -> Work() }
```

The member, or what the method returns, must have exactly the expected type. Where a `T?` is expected, that is `T`. Nothing is expected of the part before another dot, so `.Monday.ToString()` is an error. So is `let day = .Monday`, where nothing says which type is meant.

### Self Expression

`self` is the current object, like `this` in C#. `self@T` names the type whose object is meant. That will matter in an object literal, which has a `self` of its own but can use the one around it. Object literals are not built yet ([V12](https://github.com/alexanderuv/silk-lang/issues/13)). An object of a nested class doesn't know any object of the class around it, so there `self@Outer` is an error.

### Super Expression

`super.F()` calls the inherited implementation of `F`, and never an override of it. This is the one of the nearest base class that has it. Only if none has it, it is the default of an interface, which `base` in C# can't call. When several interfaces have a default, `super<T>` chooses one:

```silk
interface Walker { func Move(): String = "walks" }
interface Swimmer { func Move(): String = "swims" }

class Duck : Walker, Swimmer {
    override func Move(): String = "${super<Walker>.Move()} and ${super<Swimmer>.Move()}"
}
```

A struct or an interface can use `super` too, for the defaults of its interfaces. `super` alone is no value.

## 5.3 Operators

Unlike in C#, most operators take no operand that may be null: with `n: Int?`, `n + 1` is an error, and not null when `n` is. The exceptions are the operators that handle null, `==` and its relatives, type tests and casts, and the right side of a `String +`.

[Chapter 9](09-operator-overloading.md) says how a type defines its own operators. That is not built yet, and neither is the use of those that .NET types define ([V15](https://github.com/alexanderuv/silk-lang/issues/16)).

### Member Access (Precedence 16)

After a dot on the same line, even a keyword is a member name and needs no backticks: `token.class`. A keyword on the next line isn't, so an unfinished line such as `let n = s.` doesn't swallow the statement after it.

Static members are used through a type and all others through a value, as in C#. [Chapter 7](07-null-safety.md#72-null-safety-operators) has `?.`, `?[` and `!!`.

`T.self` is the `System.Type` object of the type `T`, like `typeof(T)` in C#. Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)).

### Function Call (Precedence 16)

[Chapter 4](04-declarations.md) covers named arguments, defaults, overloads and `&variable`.

Type arguments can be written in a call, and a `<` could also be a comparison. It starts type arguments only if it touches the name before it and the matching `>` touches a `(` or a `.`, or has a trailing lambda after it:

```silk
Max<Int>(a, b)                  // type arguments
EqualityComparer<Int>.Default   // type arguments
P(a < b, c > (d))               // two comparisons
```

Generic types and functions are not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)).

### Type Operators (Precedence 13)

`x as T` throws if `x` is no `T`, and `x as? T` is then null, like `as` in C# ([3.7](03-types.md#37-type-checking-and-casting)). Unlike a cast in C#, neither converts a number to another type of number. That takes a call that shows it, such as `n.ToLong()`.

### Arithmetic Operators (Precedence 11 and 12)

Integers work as in C# outside `checked`: they wrap around on overflow, division truncates, and dividing by zero throws `DivideByZeroException`. This also holds for constants, where C# reports an error: `2147483647 + 1` is `-2147483648`. Also unlike in C#, signed and unsigned integers don't mix, so an `Int` plus a `UInt32` is an error ([3.3](03-types.md#33-type-compatibility)).

### Range Operators (Precedence 10)

`1...5` includes its end, and `1..<5` does not. The bounds can be sums without parentheses, so `0...n - 1` is `0...(n - 1)`. [Section 6.4](06-statements.md#64-control-flow-statements) says where ranges work today.

### Null Coalescing Operator (Precedence 9)

`a ?? b` is `a`, or `b` if `a` is null. Unlike in C#, `b` can be any jump, not only a `throw`:

```silk
let size = (count ?? 0) + 1
let user = Find(id) ?? throw ArgumentException("no user")
```

Beside another binary operator, `??` needs parentheses, because a reader can't see which order holds. The error for leaving them out is not built yet ([#988](https://github.com/alexanderuv/silk-lang/issues/988)).

[Chapter 7](07-null-safety.md#null-coalescing-operator-) says which type it has.

### Infix Operators (Precedence 7 and 8)

`x is T` tests a type. `x in list` calls `list.Contains(x)`, and a function marked `infix` can be called as `a f b`. `!is` and `!in` negate. The bitwise operations are infix functions, and not operators as in C#.

Not built yet: `in` outside a `for` and a `when` with a subject ([V14](https://github.com/alexanderuv/silk-lang/issues/15)), and infix functions ([V15](https://github.com/alexanderuv/silk-lang/issues/16)).

### Comparison Operators (Precedence 6)

`<`, `>`, `<=` and `>=` compare numbers and characters, as in C#. For other types they are not built yet ([V15](https://github.com/alexanderuv/silk-lang/issues/16)).

### Equality Operators (Precedence 5)

`==` asks whether two values are equal, and `===` whether they are the same object, like `ReferenceEquals` in C#:

```silk
let a = Uri("https://silk.dev")
let b = Uri("https://silk.dev")
a == b      // true
a === b     // false
1 == "1"    // ERROR
```

Numbers and characters are compared by their value, after a conversion to a common type ([3.3](03-types.md#33-type-compatibility)). For all other types `==` calls `Equals`, and null equals only null. The type of one operand must be a subtype of the other's, so comparing unrelated types is an error. In C#, `==` uses the operator that a type declares. Without one, it compares the references of class objects, and is an error for structs.

Lists, sets, maps and arrays are compared by their contents, although their `Equals` in .NET compares references. Somebody who wants to know whether two lists are the same object has `===`. Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)):

```silk
let a = [1, 2]
let b = [1, 2]
a == b      // true
a === b     // false
```

`===` compares classes, interfaces, collections and arrays. It is an error for numbers, structs and `Any`. It is also an error for strings, because .NET may or may not use one object for two equal strings.

## 5.4 Conditional Expressions

### If Expression

An `if` whose value is used needs an `else`. The value of a block is its last expression:

```silk
let max = if a > b { a } else { b }
```

The branches need a common type, and it is that of a branch that all others convert to. Like C#, Silk doesn't look for a base class or an interface that they share, and doesn't fall back to `Any`, because explicit is better than implicit. If another type is meant, write it:

```silk
let n = if c { 1 } else { 2L }                    // a Long
let a = if c { Dog() } else { Cat() }             // ERROR
let b: Animal = if c { Dog() } else { Cat() }     // each branch converts to Animal
```

Where a type is written, each branch is converted to it alone. So in `let x: Any = c ? 1 : 2.0`, `x` can hold an `Int`, while C# makes both a `double` first.

Unlike in C#, a literal takes the type of the other branches if it fits, and a branch that may be null makes the type nullable: `c ? 1 : null` is an `Int?`. A branch that leaves, as with `return` or `throw`, fits any type. Only `Print` accepts branches without a common type.

The same rules hold for the ternary, `when` and `try`. After the last `}` the expression can go on, and what follows applies to all of it: `if c { 1 } else { 2 } + 5` is 6 or 7.

### Ternary Expression

`if` always takes braces, so a choice that fits on one line is written as a ternary:

```silk
func Factorial(n: Int): Int = n <= 1 ? 1 : n * Factorial(n - 1)

let sign = x > 0 ? "positive" : x < 0 ? "negative" : "zero"
```

Spaces matter in two places. A `?` that touches a type makes it nullable, and one that touches a dot is a safe call:

```silk
let text = x is Int ? "a number" : "something else"    // x is Int? would test for Int?
let day: DayOfWeek = c ? .Monday : .Friday             // c ?.Monday would be a safe call
```

### When Expression

`when` runs the first entry that matches and tests no later one. The body is a block or a single statement:

```silk
let text = when value {          // an Any?
    null -> "nothing"
    0, 1 -> "a bit"
    is String -> "text of length ${value.Length}"
    else -> "something else"
}

let size = when n {              // an Int
    in 0...9 -> "one digit"
    else -> "large"
}

let sign = when {
    n < 0 -> "negative"
    else -> "positive or zero"
}
```

A line that starts with a dot normally continues the line before it. Between the entries of a `when`, one with a `->` starts the next entry instead, so `.Tuesday -> 2` can follow `.Monday -> 1`.

#### When Conditions

With a subject, a condition is a value, a range or a type. The subject is evaluated once. A value is compared with `==`, so a value of an unrelated type is an error. Entries know what the ones before them have ruled out: after `null ->`, the subject is not null ([7.3](07-null-safety.md#73-smart-casts)).

Without a subject, each condition is a `Bool`.

When its value is used, a `when` must cover every case. The compiler can tell for a `Bool`, with `null` if it is a `Bool?`. Everything else needs an `else`, also a .NET enum. In C#, a `switch` expression that misses a case is only a warning. For a sealed class, covering all its subclasses will be enough. Not built yet ([V12](https://github.com/alexanderuv/silk-lang/issues/13)).

## 5.5 Jump Expressions

`return`, `throw`, `break` and `continue` have the type `Nothing`, because they never give a value. So they fit where a value of any type is expected. Chapter 6 covers [`break` and `continue`](06-statements.md#64-control-flow-statements) and [`throw`](06-statements.md#throw-statement).

## 5.6 Function Calls and Lambdas

Nothing in this section is built yet ([V11](https://github.com/alexanderuv/silk-lang/issues/12)).

### Lambda Expressions

The value of a lambda is its last expression, and a single parameter can be left out and is then called `it`:

```silk
{ x: Int -> x * 2 }
{ x, y -> x + y }
{ it * 2 }
```

### Trailing Lambda Syntax

A lambda for the last parameter can follow the parentheses, which can be left out if they are empty:

```silk
list.Filter { it > 0 }
list.Fold(0) { sum, x -> sum + x }
```

A `vararg` parameter takes no lambda that is written like this. In the condition of an `if`, `while` or `when`, and after the `in` of a `for`, a `{` starts the body. A trailing lambda there needs parentheses around the call.

### KeyPath References

A backslash refers to a member without using it. It also makes a function or a constructor a value:

```silk
\String.Length    // a property
\Increment        // a function
\Person.init      // a constructor
```

## 5.7 Object Creation

A constructor is called like a function, without `new`: `Person("Alice", 30)`.

## 5.8 Try Expression

The value of a `try` is that of its block, or of the `catch` block that handled an exception. A `finally` block gives none:

```silk
let port = try { Int.Parse(text) } catch e: FormatException { 80 }
```

[Section 6.5](06-statements.md#65-exception-handling) covers exceptions.

## 5.9 Stack Allocation

`stackalloc` creates an array or a single struct on the stack instead of the heap. Not built yet ([V18](https://github.com/alexanderuv/silk-lang/issues/19)):

```silk
let buffer = stackalloc[100] Int
let big = stackalloc LargeStruct(1, 2)
```
