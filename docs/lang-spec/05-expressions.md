# Chapter 5: Expressions

This chapter specifies all expression forms in Silk. Expressions produce values and have types.

## 5.1 Literals

### Numeric Literals

```silk
42              // Int
42L             // Long
3.14            // Double
3.14f           // Float
0xFF            // Int (hexadecimal)
0b1010          // Int (binary)
1_000_000       // Int with separators
```

> **Rule 5.1:** Integer literals without suffix are `Int` if the value fits, otherwise `Long`. A literal above `Long.MaxValue` is a compile-time error; there are no unsigned literal suffixes. Hexadecimal and binary literals denote their magnitude, so `0xFFFFFFFF` is the `Long` 4294967295. Where the context expects another integer type, an unsuffixed literal adopts it if the value fits ([rule 3.1.1](03-types.md#integer-types)).

> **Rule 5.2:** Floating-point literals without suffix are `Double`.

### Bool Literals

```silk
true
false
```

### Character Literals

```silk
'a'
'\n'
'\u0041'
```

### String Literals

```silk
"Hello, World!"
"Line 1\nLine 2"
"""
    Raw string
    with preserved
    formatting
"""
```

### String Templates

```silk
let name = "Alice"
"Hello, $name!"              // Simple interpolation
"Length: ${name.Length}"     // Expression interpolation
```

> **Rule 5.3:** `$identifier` evaluates the identifier and converts to string.

> **Rule 5.4:** `${expression}` evaluates the expression and converts to string.

Each value is converted with its type's text form ([3.8](03-types.md#38-conversion-to-string)), so `"${true}"` is `true`. Templates work in raw strings too, and may nest: `"${"inner $x"}"`. Interpolating an expression of type `Unit` is a compile-time error.

### String Concatenation

`+` with a `String` on the left accepts a value of any type on the right and appends its text form, as in Kotlin:

```silk
"n=" + 5          // "n=5"
"ok=" + true      // "ok=true"
"a" + 1 + 2       // "a12" (left to right)
5 + "x"           // Error: no operator '+' for Int and String
```

> **Rule 5.4.1:** `String + value` is concatenation for a value of any type. A non-`String` left operand with a `String` right operand is not concatenation and is a compile-time error.

### Null Literal

```silk
null
```

> **Rule 5.5:** `null` has type `Nothing?`, which is a subtype of all nullable types.

## 5.2 Name Expressions

### Simple Identifiers

```silk
x           // Variable reference
myFunction  // Function reference
MyClass     // Class/Struct reference
```

### Self Expression

```silk
self            // Current receiver
self@Outer      // Labeled self (enclosing class)
```

### Super Expression

```silk
super.Method()           // Call superclass method
super<Interface>.Method() // Call specific superclass (diamond)
```

## 5.3 Operators

Operators are listed by precedence, from highest to lowest.

### Postfix Operators (Precedence 16)

| Operator | Name | Description |
|----------|------|-------------|
| `a++` | Postfix increment | Returns value, then increments |
| `a--` | Postfix decrement | Returns value, then decrements |
| `a!!` | Not-null assertion | Throws if null, returns non-null |

```silk
var x = 5
let y = x++    // y = 5, x = 6

let s: String? = null
s!!            // Throws NullReferenceException
```

### Member Access (Precedence 16)

| Operator | Name | Description |
|----------|------|-------------|
| `a.b` | Member access | Access member `b` of `a` |
| `a?.b` | Safe call | Access `b` if `a` is not null, else null |
| `\T.b` | KeyPath | Reference to member `b` of type `T` |

```silk
person.Name           // Access property
person?.Name          // Safe access (returns null if person is null)
\Person.Name          // KeyPath to property
```

> **Rule 5.5.8:** Any keyword is a valid member name after `.` or `?.`, including in a key path, and needs no backticks: `token.class`. `Type.init` refers to a constructor and `Type.self` to the type itself.

### Function Call (Precedence 16)

```silk
function(arg1, arg2)              // Positional arguments
function(name: value)             // Named argument
function(arg1, name: value)       // Mixed
function { lambda }               // Trailing lambda
function(arg) { lambda }          // Argument + trailing lambda
```

### Index Access (Precedence 16)

```silk
array[index]                      // Get element
array[index] = value              // Set element
map[key]                          // Get value
matrix[row, col]                  // Multiple indices
```

### Prefix Unary Operators (Precedence 14)

| Operator | Name | Description |
|----------|------|-------------|
| `+a` | Unary plus | Identity (rarely used) |
| `-a` | Unary minus | Negation |
| `!a` | Logical not | Bool negation |
| `++a` | Prefix increment | Increments, then returns value |
| `--a` | Prefix decrement | Decrements, then returns value |

```silk
let x = 5
let y = ++x    // x = 6, y = 6

let flag = true
!flag          // false
```

### Type Operators (Precedence 13)

| Operator | Name | Description |
|----------|------|-------------|
| `a as T` | Unsafe cast | Cast to type, throws on failure |
| `a as? T` | Safe cast | Cast to type, returns null on failure |

```silk
let str = value as String       // May throw ClassCastException
let str = value as? String      // Returns null if not String
```

### Multiplicative Operators (Precedence 12)

| Operator | Name | Overload |
|----------|------|----------|
| `a * b` | Multiplication | `operator func *(other: T): R` |
| `a / b` | Division | `operator func /(other: T): R` |
| `a % b` | Remainder | `operator func %(other: T): R` |

### Additive Operators (Precedence 11)

| Operator | Name | Overload |
|----------|------|----------|
| `a + b` | Addition | `operator func +(other: T): R` |
| `a - b` | Subtraction | `operator func -(other: T): R` |

#### Arithmetic Semantics

Both operands of an arithmetic operator must have the same numeric type, after the conversions in [3.3](03-types.md#33-type-compatibility). An operator applied to operand types it is not defined for is a compile-time error.

> **Rule 5.5.1:** Integer addition, subtraction and multiplication are unchecked: a result that does not fit its type wraps around (two's complement), as in Kotlin and C#. `2147483647 + 1` is `-2147483648`.

> **Rule 5.5.2:** Integer division truncates toward zero, and dividing by zero throws `System.DivideByZeroException` at run time. As in C#, dividing the minimum value of `Int` or `Long` by `-1`, or taking its remainder by `-1`, throws `System.OverflowException` because the quotient does not fit; it does not wrap.

> **Rule 5.5.3:** `%` is the remainder of truncating division, so its result has the sign of the left operand: `-5 % 3` is `-2`.

> **Rule 5.5.3.1:** `Float` and `Double` arithmetic follows IEEE 754: dividing by zero produces an infinity or `NaN` rather than throwing, and every comparison with `NaN` is `false` except `!=`. A floating-point literal without a suffix is a `Double`, and narrowing it to `Float` is an error (write `3.14f`).

```silk
Print(7 / 2)      // 3
Print(-7 / 2)     // -3
Print(-5 % 3)     // -2
```

### Range Operators (Precedence 10)

| Operator | Name | Description |
|----------|------|-------------|
| `a...b` | Inclusive range | Creates range from a to b inclusive |
| `a..<b` | Exclusive range | Creates range from a to b exclusive |

```silk
1...5     // 1, 2, 3, 4, 5
1..<5     // 1, 2, 3, 4
0...n-1   // 0...(n-1): ranges bind looser than + and -
```

> **Rule 5.5.7:** Range operators bind looser than additive and multiplicative operators and tighter than `in`, comparison and `?:`, as in Kotlin and Swift. They are left-associative.

### Infix Operators (Precedence 8-9)

| Operator | Name | Description |
|----------|------|-------------|
| `a in b` | Containment | `b.Contains(a)` |
| `a !in b` | Non-containment | `!b.Contains(a)` |
| `a is T` | Type check | True if a is of type T |
| `a !is T` | Negated type check | True if a is not of type T |

User-defined infix functions can also be used at this precedence level.

```silk
5 in 1...10     // true
"x" in list     // list.Contains("x")
value is String // Type check
```

### Comparison Operators (Precedence 7)

| Operator | Name | Translation |
|----------|------|-------------|
| `a < b` | Less than | `a.CompareTo(b) < 0` |
| `a > b` | Greater than | `a.CompareTo(b) > 0` |
| `a <= b` | Less or equal | `a.CompareTo(b) <= 0` |
| `a >= b` | Greater or equal | `a.CompareTo(b) >= 0` |

### Equality Operators (Precedence 6)

| Operator | Name | Description |
|----------|------|-------------|
| `a == b` | Structural equality | `a?.Equals(b) ?: (b === null)` |
| `a != b` | Structural inequality | `!(a == b)` |
| `a === b` | Referential equality | Same object instance |
| `a !== b` | Referential inequality | Different object instances |

```silk
let a = [1, 2, 3]
let b = [1, 2, 3]
a == b     // true (same contents)
a === b    // false (different instances)
```

> **Rule 5.5.4:** Both operands of `==` and `!=` must have the same type (after the numeric conversions in [3.3](03-types.md#33-type-compatibility)). Comparing values of unrelated types, such as `1 == "1"`, is a compile-time error rather than `false`. Collections follow rule 5.5.5.1.

> **Rule 5.5.5:** `String` equality compares contents, not references.

> **Rule 5.5.5.1:** `==` on two collections ([3.10](03-types.md#310-collection-types)) or arrays compares contents: lists and arrays are equal when they have equal elements in the same order, sets when they have the same elements, and maps when they have the same keys with equal values. The type of one operand must be the same as the other's or a subtype of it, so a `MutableList<Int>` or an `Array<Int>` can be compared with a `List<Int>`. List elements and map values are compared by `==` on the wider operand's element or value type, so a `List<List<Int>>` compares contents at both levels. Set elements and map keys are matched by the left collection's own lookup, which normally uses `Equals`. A `null` collection equals only `null`. Where the static type is `Any`, `AnyObject` or a type parameter, `==` calls `Equals`, and .NET's collections inherit an `Equals` that compares references. So two lists held as `Any` or `AnyObject` are equal only if they are the same object, and the same goes for a list inside a `List<Any>`. `===` tests whether two collections are the same object.

> **Rule 5.5.6:** `===` and `!==` apply only to operands whose types are subtypes of `AnyObject?` ([3.1](03-types.md#anyobject)), other than `String` and `String?`. Using them on any other type, such as `Int`, a struct or `Any`, is a compile-time error. Two values held as `AnyObject` can always be compared, but for strings the result depends on whether .NET shares the object, and a struct converted to an interface twice gives two objects. (In the definition of `==` above, `b === null` only means that `b` is null, for any type.)

### Logical Conjunction (Precedence 5)

| Operator | Name | Description |
|----------|------|-------------|
| `a && b` | Logical AND | Short-circuit evaluation |

> **Rule 5.6:** `&&` evaluates `b` only if `a` is true.

### Logical Disjunction (Precedence 4)

| Operator | Name | Description |
|----------|------|-------------|
| `a \|\| b` | Logical OR | Short-circuit evaluation |

> **Rule 5.7:** `||` evaluates `b` only if `a` is false.

### Elvis Operator (Precedence 3)

| Operator | Name | Description |
|----------|------|-------------|
| `a ?: b` | Elvis | Returns `a` if not null, else `b` |

```silk
let name = nullableName ?: "Unknown"
let value = GetValue() ?: throw IllegalStateException()
```

### Ternary Operator (Precedence 2)

| Operator | Name | Description |
|----------|------|-------------|
| `c ? a : b` | Ternary | `a` if `c` is true, else `b` |

See [Ternary Expression](#ternary-expression) below.

### Assignment Operators (Precedence 1)

| Operator | Description |
|----------|-------------|
| `a = b` | Assignment |
| `a += b` | Add-assign: `a = a + b` or `operator func +=(other: T)` |
| `a -= b` | Subtract-assign: `a = a - b` or `operator func -=(other: T)` |
| `a *= b` | Multiply-assign: `a = a * b` or `operator func *=(other: T)` |
| `a /= b` | Divide-assign: `a = a / b` or `operator func /=(other: T)` |
| `a %= b` | Remainder-assign: `a = a % b` or `operator func %=(other: T)` |

## 5.4 Conditional Expressions

### If Expression

`if` is an expression that returns a value:

```silk
let max = if a > b { a } else { b }

let description = if x < 0 {
    "negative"
} else if x == 0 {
    "zero"
} else {
    "positive"
}
```

> **Rule 5.8:** When `if` is used as an expression, both branches are required. An `if` without `else` is allowed where a value is not needed (such as the body of a `Unit` function, `func Log(x: Int) = if x > 0 { Print(x) }`), and is an error if its then branch produces a value.

> **Rule 5.9:** The type of an `if` expression is the common supertype of both branches.

> **Rule 5.9.1:** A branch's value is the value of the last expression in its block. A block that ends in a declaration, an assignment or a loop has no value (`Unit`), and using it next to a branch that has one is an error.

> **Rule 5.9.2:** Under *explicit over implicit*, the common type is the type of one branch that every other branch converts to implicitly ([3.3](03-types.md#33-type-compatibility)): `Int` and `Long` give `Long`, an unsuffixed literal adapts to the other branch's type, and `Int` and `String` are an error (there is no `Any` fallback yet). The literals of a nested conditional adapt the same way, and a nested conditional whose branches with a value all end in unsuffixed literals yields to a branch that does not, as a literal does: in `if a { b } else if c { 1 } else { 2 }` with `b: UInt8`, the literals are `UInt8`, and literals that no other branch settles keep their own type (`Int` if they fit). A branch of type `Nothing`, such as `else { return -1 }`, fits any type. When the expected type is known (`let b: UInt8 = if c { 1 } else { 2 }`, or the parameter an argument fills), the conditional takes it and its literals are that type, even when its branches have no common type of their own (`let y: Double = if c { a } else { b }` with `a: Int16` and `b: UInt16`). Each branch is then converted to the expected type, and a branch that does not convert is an error at that branch, not an incompatibility between branches: `let y: Double = if c { a } else { "s" }` reports that `String` cannot be converted to `Double` at `"s"`.

### Ternary Expression

The ternary chooses between two values inline. It is the only inline conditional: `if` always takes braces, so a decision that fits on one line is written as a ternary.

```silk
func Factorial(n: Int): Int = n <= 1 ? 1 : n * Factorial(n - 1)

let label = count == 1 ? "item" : "items"
let sign = x > 0 ? "positive" : x < 0 ? "negative" : "zero"
```

> **Rule 5.9.3:** `c ? a : b` evaluates `c`, which must be a `Bool`, and then only the selected branch: `a` if `c` is true, otherwise `b`.

> **Rule 5.9.4:** The type of a ternary follows the rules for the branches of an `if` expression (rules 5.9.1 and 5.9.2): `Int` and `Long` give `Long`, an unsuffixed literal adapts to the other branch, a branch of type `Nothing` fits any type, and `Int` and `String` are an error.

> **Rule 5.9.5:** The ternary binds looser than every other operator except assignment, including `||` and `?:`, and is right-associative: `a ? b : c ? d : e` is `a ? b : (c ? d : e)`. A ternary may break its line before or after `?` and before or after `:`; no statement starts with `?` or `:`, so a line starting with either continues the ternary.

> **Rule 5.9.6:** `?.`, `?:` and `?[` are single tokens, formed by maximal munch ([1.6](01-lexical-structure.md#16-operators-and-punctuation)). In an expression, a lone `?` token always starts a ternary, however it is spaced: `a?b:c`, `a ?b : c` and `a ? b : c` are the same ternary, while `a?:b` is Elvis and `a?.b` a safe call. Separated characters are separate tokens, so `a ? : b` is a ternary missing its first branch and `c ? [1] : [2]` is a ternary, not a safe index.

> **Rule 5.9.7:** The nullable `?` touches its type: it follows the type with no whitespace or comment between them, as in `String?` and `x as Int?`. This holds in every type, including the type after `as`, `as?` and `is`, where a `?` with whitespace before it is not part of the type and starts a ternary on the whole expression: `x as Int ? a : b` and `x is Int ? -1 : 2` are ternaries, and `(x as Int) ? a : b` means the same as the first. A `?` touching the type and followed by `.`, `:` or `[` is still read as `?.`, `?:` or `?[` (rule 5.9.6): `x as Int?: 0` is `(x as Int) ?: 0` and `x as Int?.ToString()` is `(x as Int)?.ToString()`. Only in the receiver of a function type is a `?.` token the nullable marker followed by `.`, as in `String?.() -> Int`.

### When Expression

Pattern matching expression:

```silk
// With subject
when x {
    1 -> "one"
    2 -> "two"
    3, 4 -> "few"
    in 5...10 -> "several"
    is String -> "string of length ${x.Length}"
    else -> "many"
}

// Without subject
when {
    x < 0 -> "negative"
    x == 0 -> "zero"
    else -> "positive"
}
```

#### When Conditions

| Form | Meaning |
|------|---------|
| `value` | Equals the subject |
| `v1, v2, v3` | Equals any listed value |
| `in range` | Subject is in range |
| `!in range` | Subject is not in range |
| `is Type` | Subject is of type |
| `!is Type` | Subject is not of type |
| `else` | Default case |

> **Rule 5.10:** When used as an expression, `when` must be exhaustive (cover all cases or have `else`).

> **Rule 5.10.1:** Entries are tested in order and the first match wins: later conditions are not evaluated. An entry with several conditions (`c1, c2 -> ...`) matches if any of them holds, testing them left to right.

> **Rule 5.10.2:** `else` must be the last entry, so there is at most one.

> **Rule 5.10.3:** Without a subject, each condition is a `Bool` expression, and `in`/`is` conditions are errors. Such a `when` can never be proven exhaustive, so as an expression it always needs `else`. (Write a `Unit` function that may do nothing with a block body and a `when` statement.)

> **Rule 5.10.4:** An entry's body is a block or a single statement, such as an expression or an assignment, and ends at the end of its line; entries on one line are separated by `;`. A body that is not an expression (an assignment, a declaration, a loop) has no value. As an expression, the bodies unify like the branches of an `if` expression (rule 5.9.2), including bodies of type `Nothing`.

> **Rule 5.10.5:** With a subject (`when x { ... }`), the subject is evaluated exactly once, before any condition. A value condition matches when the subject equals it by the rules of `==` (rule 5.5.4): `String` subjects compare contents, exact widenings apply (an `Int` subject matches `5L`), and a value whose type can't be compared with the subject is an error. `in range` and `!in range` test whether the subject lies in an integer range written in place (`in 4..<10`); the bounds are compared in the subject's type when they convert to it, with literals adapting, and otherwise in the range's type if the subject widens to it. `is` and `!is` are not yet supported.

> **Rule 5.10.6:** A `when` on a `Bool` subject whose value conditions include both `true` and `false` is exhaustive without `else`, both as an expression and for flow analysis: it satisfies a non-`Unit` return and assigns a variable that every entry assigns. A subject of any other type needs `else` to be exhaustive. Comparing a `Bool` subject with `true` or `false` a second time is a warning, since that entry can never match.

> **Rule 5.11:** For sealed classes, `when` is exhaustive when all subclasses are covered.

## 5.5 Jump Expressions

### Return Expression

```silk
return             // Return Unit from enclosing function
return value       // Return value from enclosing function
return@label       // Return from labeled function
return@label value // Return value from labeled function
```

> **Rule 5.12:** `return` without a value returns `Unit`.

> **Rule 5.13:** The type of a `return` expression is `Nothing`.

### Break and Continue

```silk
break              // Exit innermost loop
break@label        // Exit labeled loop
continue           // Skip to next iteration
continue@label     // Skip in labeled loop
```

```silk
outer@ for i in 1...10 {
    for j in 1...10 {
        if condition { break@outer }
    }
}
```

### Throw Expression

```silk
throw IllegalArgumentException("Invalid value")
```

> **Rule 5.14:** The type of a `throw` expression is `Nothing`.

## 5.6 Function Calls and Lambdas

### Lambda Expressions

```silk
{ x: Int -> x * 2 }            // Explicit parameter
{ x, y -> x + y }                // Multiple parameters
{ it * 2 }                       // Implicit 'it' parameter
{ -> Print("Hello") }          // No parameters (explicit)
{ Print("Hello") }             // No parameters (implicit)
```

> **Rule 5.15:** Single-parameter lambdas can use implicit `it` parameter.

> **Rule 5.16:** Lambda return type is inferred from the last expression.

### Trailing Lambda Syntax

```silk
list.Map { it * 2 }
list.Filter { it > 0 }
list.Fold(0) { acc, x -> acc + x }
```

> **Rule 5.17:** If the last parameter is a function type, the lambda can be placed outside parentheses.

> **Rule 5.18:** If the only argument is a lambda, parentheses can be omitted.

### KeyPath References

```silk
\topLevelFunction           // Function reference
\String.Length              // Member reference
\Type.init                  // Constructor reference
```

## 5.7 Object Creation

```silk
let person = Person("Alice", 30)
let list = MutableList<String>()
```

> **Rule 5.19:** Object creation uses constructor call syntax (no `new` keyword).

## 5.8 Try Expression

```silk
let result = try {
    ParseInt(input)
} catch (e: NumberFormatException) {
    0
}
```

> **Rule 5.20:** `try` is an expression; its type is the common supertype of the try block and catch blocks.

## 5.9 Stack Allocation

Explicit stack allocation for arrays and single values:

```silk
// Stack-allocated array
let buffer = stackalloc[100] Int

// Stack-allocated single struct
let big = stackalloc LargeStruct(...)
```

> **Rule 5.21:** `stackalloc` expressions create stack-allocated memory that is automatically freed when the scope exits.

## 5.9 Expression Type Rules Summary

| Expression | Type |
|------------|------|
| Numeric literal | Int, Long, Double, Float |
| String literal | String |
| Bool literal | Bool |
| `null` | Nothing? |
| `if c { a } else { b }` | Common supertype of a, b |
| `c ? a : b` | Common supertype of a, b |
| `when { ... }` | Common supertype of all branches |
| `a ?: b` | Common supertype of non-null a, b |
| `throw e` | Nothing |
| `return` | Nothing |
| `{ ... }` | Function type |
