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

> **Rule 5.3:** `$identifier` evaluates the identifier and converts to string. `$self` means `${self}`, as `$this` does in Kotlin, and is an error where there is no `self`. A `$` before any other hard keyword is text, as in `"$class"`. What follows the name is text too: `"$self.Name"` inserts the object and then `.Name`.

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

> **Rule 5.5:** `null` has type `Nothing?`, which is a subtype of all nullable types. It takes the nullable type its context gives it: a declared type, a parameter, a return type, another branch of a conditional, the other operand of `==`, `!=`, `===` or `!==`, or the target of `as T?`. Where nothing gives it a type, as in `let x = null`, `null.ToString()`, `null ?? 1` or `null == null`, or where its value is discarded ([rule 6.1](06-statements.md#61-expression-statements)), it is an error. `Print`, string templates and the right side of `String +` accept it.

## 5.2 Name Expressions

### Simple Identifiers

```silk
count             // A variable or parameter
Greet("Ann")      // A function or a constructor, in a call
Math.PI           // A type or a namespace, before a dot
```

Rules [6.26.1 to 6.26.3](06-statements.md#values-and-types-of-one-name) say what a name means.

### Members of the Expected Type

Where the type is known, its name can be left out before a static member:

```silk
let day: DayOfWeek = .Monday
let version: Version = .Parse("1.2")
Plan(.Friday)                           // The type of the parameter
day == .Monday                          // The type of the other operand
when day { .Saturday, .Sunday -> 0; else -> 8 }
```

> **Rule 5.5.13:** `.Name` is the static member `Name` of the expected type `T`, and `.Name(...)` a call of it: `T.Name` and `T.Name(...)`, where the type of the member, or of the call, is `T`. `Name` is a property, a field or a constant, and only a call reaches a method. A member of another type is an error, also when that type converts to `T`, and overloads of a method that return another type are not candidates. For an expected type `T?`, the member is one of `T`. `Type.init` and `Type.self` ([rule 5.5.8](#member-access-precedence-16)) are not reached this way.
>
> - **Where the type comes from.** It is the type of a declaration, of the target of an assignment, of the function for a `return`, or of the parameter that an argument fills. It is also the type of the other operand of `==` and `!=`, and that of the subject for the conditions of a `when`, the bounds of `in` and `!in` included. It reaches the branches of `if`, `when` and the ternary, and the operands of `??`, as an expected type does (rules [5.9.2](#if-expression) and [7.6](07-null-safety.md#null-coalescing-operator-)). The other branch of a conditional gives no type.
> - **Without a known type** it is an error that asks for the type: `let day = .Monday`. This includes the argument of `Print`, a value in a string template, and an operand of any other operator.
> - **Only one name follows the dot**, with its arguments if it is a method. In `.Monday.ToString()` nothing is expected of `.Monday`, so it is an error.
> - **Overloads.** An overload fits a leading-dot argument when its parameter type has the member, whether or not the arguments of that member fit it ([rule 4.17.2](04-declarations.md#overload-resolution)).

A `?` written against the dot is `?.` ([rule 5.9.6](#ternary-expression)), so a ternary needs a space there: `c ? .Monday : .Friday`.

### Self Expression

```silk
self            // Current receiver
self@Outer      // The self of an enclosing type, inside an object literal
```

### Super Expression

```silk
super.Method()            // The inherited implementation of Method
super<Interface>.Method() // The default of a listed interface
```

> **Rule 5.5.9:** `super.F()` calls the implementation of `F` that the type inherits, without dispatching to an override.
>
> - It looks in the base classes first, the nearest one first, and then at the defaults of all interfaces that the type has, without those that another one overrides. It chooses among overloads as any other call does ([rule 4.17.6](04-declarations.md#members-and-base-classes)), but an abstract interface method counts only when no default fits. When several defaults with the same parameters fit, or several default properties, it is an error that asks for `super<T>`.
> - If the default is in an interface that the code cannot see, it still runs, but the call has the type, the parameter names and the setter of the member that it overrides and that the code can see.
> - `super<T>` names the base class or an interface that the type itself lists. In a class, `super<I>` for an interface `I` cannot reach a member of `Any` yet, such as `super<I>.ToString()`. `super.ToString()` can.
> - Properties are read and assigned the same way. Omitted arguments take their default values. On plain `super`, a member of a base class has those of an interface method ([rule 4.9.3](04-declarations.md#overriding-members)) if it has them on the base class, or if it would implement the method in the type without the members that the type declares itself. So it has none from a method that the base class implements explicitly ([rule 4.10.6](04-declarations.md#explicit-implementation)) or that it does not fit, nor from one that only the type has and implements explicitly itself.
> - Calling an abstract member this way is an error.
> - In a struct and in an interface, only defaults of interfaces can be reached, and in a struct [rule 4.4.1.2](04-declarations.md#structs-and-interfaces) applies.
> - `super` is not a value: it is always followed by `.` and a member, and it is allowed only in the members of a class, object, struct or interface.

> **Rule 5.5.10:** `self@T` is the current object of the enclosing type `T`, and `super@T.F()` and `super<S>@T.F()` call a member that `T` inherits. `T` is the type whose member contains the expression, or a type around it whose object is available there, as in an object literal. An object of a nested class holds no object of the class around it (rule 4.6.6), so naming that class is an error.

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

> **Rule 5.5.8:** Any keyword is a valid member name after `.` or `?.` on the same line, including in a key path, and needs no backticks: `token.class`. A hard keyword on a later line than the operator is no member name without backticks, so that a line that is not finished, as `let n = s.`, leaves the next one whole. An identifier may be on a later line, except an `infix` or `extension` that starts a declaration there ([section 1.5](01-lexical-structure.md#soft-keywords)). `Type.init` refers to a constructor, while `self.init(...)` and `super.init(...)` are errors, because only the header of a constructor calls another one on the same object ([rule 4.6](04-declarations.md#initializer-blocks-and-additional-constructors)). `Type.self` is the type's `System.Type` object; it works for any type, including a constructed type (`Box<Int>.self`) and a type parameter (`T.self`). `?.` and `?[` need a value on their left, not the name of a type or namespace.

> **Rule 5.5.11:** A static member is used through its type, `Math.PI`, and an instance member through a value. A static member can also be used through a derived type, except one of an interface through a class or struct that implements it ([rule 4.10.3](04-declarations.md#interface-members)). When an interface inherits static properties, fields or constants of the same name from two interfaces that do not extend each other, a use of the name is ambiguous, which is an error. So is a use of a nested type through an interface that inherits another type, or a static property, field or constant, of the name like this ([rule 4.6.6](04-declarations.md#nested-types)), while a call means a method rather than the constructor of the type. So is a call that fits static methods of both with the same parameter types. Where a name can mean both kinds, as by name alone inside the interface, the member that is not static is used if the two come from interfaces that do not extend each other, and, in a call, if both fit. In a call, methods of the wrong kind are not candidates, but where the name before the dot means both a value and its type, both kinds are ([rule 6.26.3](06-statements.md#values-and-types-of-one-name)).

### Function Call (Precedence 16)

```silk
function(arg1, arg2)              // Positional arguments
function(name: value)             // Named argument
function(arg1, name: value)       // Mixed
function(arg1, &variable)         // Variable passed to a ref or out parameter (rule 4.19.1)
function(arg1, *array)            // Elements of an array passed to a vararg parameter (rule 4.18.3)
function<Int>(arg1)               // Explicit type arguments
function { lambda }               // Trailing lambda
function(arg) { lambda }          // Argument + trailing lambda
```

> **Rule 5.5.12:** In an expression, `<` starts type arguments when it touches the name before it, a complete list of types up to the matching `>` follows, and that `>` is touched by `(` or `.` or followed by a trailing lambda. Any other `<` is a comparison. In the condition of `if`, `while`, `for` or `when`, and in the expression after the `by` of a base type, a `{` outside parentheses and brackets starts the body and not a trailing lambda. In a type, `<` always starts type arguments, however it is spaced.

```silk
Max<Int>(a, b)                    // Type arguments
EqualityComparer<Int>.Default     // Type arguments
Apply<Int> { it }                 // Type arguments
a < b                             // Comparison
P(a < b, c > (d))                 // Two comparisons
```

### Index Access (Precedence 16)

```silk
array[index]                      // Get element
array[index] = value              // Set element
map[key]                          // Get value
list?[index]                      // Get element, or null if list is null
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
var x = 5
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
let text = value as String      // Throws if value is not a String
let maybe = value as? String    // Null if value is not a String
```

Neither operator converts a number to another numeric type ([rule 3.15](03-types.md#rules-for-type-tests-and-casts)). Use a conversion such as `n.ToLong()` ([rule 3.8.3](03-types.md#explicit-numeric-conversions)).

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

> **Rule 5.5.3.2:** Operators do not accept a nullable operand, except `==`, `!=`, `===`, `!==`, `??`, `!!`, `is`, `!is`, `as`, `as?`, and `String +` on its right side. A `String?` on the left of `+` is not a `String`. A `Bool?` is not a condition.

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

> **Rule 5.5.7:** Range operators bind looser than additive and multiplicative operators and tighter than `??`, `in` and comparison, as in Kotlin and Swift. They are left-associative.

### Null Coalescing Operator (Precedence 9)

| Operator | Name | Description |
|----------|------|-------------|
| `a ?? b` | Null coalescing | Returns `a` if not null, else `b` |

```silk
let name = nullableName ?? "Unknown"
let value = GetValue() ?? throw InvalidOperationException()

count ?? 0 > 5    // (count ?? 0) > 5
a ?? b ?? c       // a ?? (b ?? c)
```

> **Rule 5.5.7.1:** `??` binds looser than range operators and tighter than `in`, `is`, comparison, equality, `&&` and `||`, as in Kotlin. It is right-associative. A jump, such as `throw` or `return`, may be its right operand. Beside a range it applies to the whole range, so a bound with a default needs parentheses: `0...(n ?? 0)`, not `0...n ?? 0`.

[Chapter 7](07-null-safety.md#null-coalescing-operator-) gives its type and evaluation (rules 7.6 to 7.7).

### Infix Operators (Precedence 7-8)

| Operator | Name | Description |
|----------|------|-------------|
| `a in b` | Containment | `b.Contains(a)` |
| `a !in b` | Non-containment | `!b.Contains(a)` |
| `a f b` | Infix function call | Calls the user-defined `infix` function `f` |
| `a is T` | Type check | True if a is of type T |
| `a !is T` | Negated type check | True if a is not of type T |

`in`, `!in` and user-defined infix functions have precedence 8, and `is` and `!is` have 7, so `x in list is Bool` is `(x in list) is Bool`. Both levels are left-associative. An operator that binds tighter cannot follow the type of an `is` ([rule 3.15.3](03-types.md#37-type-checking-and-casting)).

```silk
5 in 1...10     // true
"x" in list     // list.Contains("x")
value is String // Type check
```

### Comparison Operators (Precedence 6)

| Operator | Name | Translation |
|----------|------|-------------|
| `a < b` | Less than | `a.CompareTo(b) < 0` |
| `a > b` | Greater than | `a.CompareTo(b) > 0` |
| `a <= b` | Less or equal | `a.CompareTo(b) <= 0` |
| `a >= b` | Greater or equal | `a.CompareTo(b) >= 0` |

> **Rule 5.5.3.3:** Two operands of different numeric types are compared after the numeric conversions in [3.3](03-types.md#33-type-compatibility). A `Char` next to an `Int` or a `Long` is compared by its code unit, for these operators as for `==` and `!=` ([rule 3.1.7](03-types.md#character-type)): `'c' < 98` is `false`.

### Equality Operators (Precedence 5)

| Operator | Name | Description |
|----------|------|-------------|
| `a == b` | Structural equality | `a?.Equals(b) ?? (b === null)` |
| `a != b` | Structural inequality | `!(a == b)` |
| `a === b` | Referential equality | Same object instance |
| `a !== b` | Referential inequality | Different object instances |

```silk
let a = [1, 2, 3]
let b = [1, 2, 3]
a == b     // true (same contents)
a === b    // false (different instances)
```

> **Rule 5.5.4:** Both operands of `==` and `!=` must have the same type (after the numeric conversions in [3.3](03-types.md#33-type-compatibility), which also let a `Char` equal an `Int` or a `Long`), or the type of one must be a subtype of the other's. Comparing values of unrelated types, such as `1 == "1"`, is a compile-time error rather than `false`.
>
> - `==` calls `Equals`, also on a .NET type; a `==` operator that a .NET type defines is not used. When the wider operand's type `C` implements `IEquatable<C>`, it calls that `Equals`, and otherwise `Equals(other: Any?)`. This is what .NET's `EqualityComparer<C>.Default` does. Two operands of type `Float` or `Double` are compared as rule 5.5.3.1 says, and collections as rule 5.5.5.1 says.
> - Either operand may be nullable: the types are then compared without their `?`. Null equals null and nothing else, and no `Equals` is called for it. So a value that equals one that can't be null is not null either ([rule 7.12.1](07-null-safety.md#smart-cast-rules)).
> - Any nullable value can be compared with the literal `null`, which never calls `Equals`.

> **Rule 5.5.4.1:** When the types of the operands differ, `==` calls the `Equals` of the left operand, so `a == b` and `b == a` can differ if two classes define equality differently. Two types of which neither is a subtype of the other are unrelated, also when one of them or both are interfaces; convert one operand to a common supertype to compare them.

> **Rule 5.5.5:** `String` equality compares contents, not references.

> **Rule 5.5.5.1:** `==` on two collections ([3.10](03-types.md#310-collection-types)) or arrays compares contents. It applies when the wider operand's type is `List`, `MutableList`, `Set`, `MutableSet`, `Map`, `MutableMap` or `Array`, nullable or not. The type of the other operand must be the same or a subtype of it, so a `MutableList<Int>` or an `Array<Int>` can be compared with a `List<Int>`, but not with each other.
>
> - Lists and arrays are equal when they have equal elements in the same order.
> - Sets are equal when they have the same number of elements and each element of the right set is in the left set, and maps when they have the same number of entries and each key of the right map is in the left map with an equal value. The left collection's own lookup, which normally uses `Equals`, matches set elements and map keys.
> - List elements and map values are compared as the properties of a struct are ([rule 4.4.5](04-declarations.md#generated-members)), using the wider operand's element or value type: by `==`, except that `Float` and `Double`, nullable or not, and types without `==` are compared by `Equals`. So a `List<List<Int>>` compares contents at both levels.
> - A collection equals itself, and its elements are then not compared. A `null` collection equals only `null`.
>
> Where the wider type is any other type, such as `Any`, `AnyObject`, a type parameter or `IEnumerable<T>`, `==` calls `Equals`, and .NET's collections inherit an `Equals` that compares references. So two lists held as `Any` or `AnyObject` are equal only if they are the same object, and the same goes for a list inside a `List<Any>`. `===` tests whether two collections are the same object.

> **Rule 5.5.6:** `===` and `!==` apply only to operands whose types are subtypes of `AnyObject?` ([3.1](03-types.md#anyobject)), other than `String` and `String?`. Using them on any other type, such as `Int`, a struct or `Any`, is a compile-time error. It is also an error when no object could have both types, as with two classes of which neither is a subclass of the other. Two values held as `AnyObject` can always be compared, but for strings the result depends on whether .NET shares the object, and a struct converted to an interface twice gives two objects. A value that a test has narrowed to a struct is still the object that it was before, and is compared as one of the types that it had ([rule 7.12.2](07-null-safety.md#smart-cast-rules)). (In the definition of `==` above, `b === null` only means that `b` is null, for any type.)

### Logical Conjunction (Precedence 4)

| Operator | Name | Description |
|----------|------|-------------|
| `a && b` | Logical AND | Short-circuit evaluation |

> **Rule 5.6:** `&&` evaluates `b` only if `a` is true.

### Logical Disjunction (Precedence 3)

| Operator | Name | Description |
|----------|------|-------------|
| `a \|\| b` | Logical OR | Short-circuit evaluation |

> **Rule 5.7:** `||` evaluates `b` only if `a` is false.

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

[Section 6.3](06-statements.md#63-assignments) says what can be assigned, and in which order the parts are evaluated.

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

> **Rule 5.9:** The type of an `if` expression is the common type of its branches (rule 5.9.2), or the expected type when it is known.

> **Rule 5.9.1:** A branch's value is the value of the last expression in its block. A block that ends in a declaration, an assignment or a loop has no value (`Unit`), and using it next to a branch that has one is an error.

> **Rule 5.9.2:** Under *explicit over implicit*, the common type is the type of one branch that every other branch converts to implicitly ([3.3](03-types.md#33-type-compatibility)): `Int` and `Long` give `Long`, and `Int` and `String` are an error (there is no fallback to `Any`). Two classes of which neither extends the other have no common type either, even when they share a base class or an interface: write the expected type, as in `let a: Animal = if c { Dog() } else { Cat() }`.
>
> - **Literals.** An unsuffixed literal adapts to the other branch's type, and the literals of a nested conditional adapt the same way. A nested conditional whose branches with a value all end in unsuffixed literals yields to a branch that does not, as a literal does: in `if a { b } else if c { 1 } else { 2 }` with `b: UInt8`, the literals are `UInt8`. Literals that no other branch settles keep their own type (`Int` if they fit).
> - **Jumps.** A branch of type `Nothing`, such as `else { return -1 }`, fits any type.
> - **Null.** When a branch is `null` or has a nullable type, the branches unify by their non-nullable types, and the result is nullable: `c ? 1 : null` is `Int?`, and `Int?` with `Long` is `Long?`. When every branch is `null`, the conditional needs an expected type.
> - **Smart casts.** When the types of the branches have no common type, the other types that smart-cast branches have are tried, the declared one included ([rule 7.12.2](07-null-safety.md#smart-cast-rules)). The common type is one that all branches convert to: of several, the one that derives from the others, or else the first in the order of that rule. With `a: Animal`, `a is Dog ? a : Cat()` is an `Animal`, and `a is Dog ? a : Dog()` is a `Dog`.
> - **Expected type.** When the expected type is known (`let b: UInt8 = if c { 1 } else { 2 }`, or the parameter an argument fills), the conditional takes it and its literals are that type, even when its branches have no common type of their own (`let y: Double = if c { a } else { b }` with `a: Int16` and `b: UInt16`). Each branch is then converted to the expected type, and a branch that does not convert is an error at that branch, not an incompatibility between branches: `let y: Double = if c { a } else { "s" }` reports that `String` cannot be converted to `Double` at `"s"`. The argument of `Print` has no expected type, although its parameter accepts every value ([rule 3.12.3](03-types.md#38-conversion-to-string)).
> - **Nested conditionals.** Without an expected type, a conditional that is a branch of another has its own common type, and a value that is boxed ([rule 3.1](03-types.md#31-type-hierarchy)) is boxed as that type: in `let v = c ? x : e ? f : d` with `x: Any`, `f: Float` and `d: Double`, `v` holds a `Double` when it does not hold `x`. Its branches must convert to the type of the outer conditional themselves: `c ? 1.5 : e ? 'a' : n` with `n: Int` is an error, because `Char` does not convert to `Double`.

### Ternary Expression

The ternary chooses between two values inline. It is the only inline conditional: `if` always takes braces, so a decision that fits on one line is written as a ternary.

```silk
func Factorial(n: Int): Int = n <= 1 ? 1 : n * Factorial(n - 1)

let label = count == 1 ? "item" : "items"
let sign = x > 0 ? "positive" : x < 0 ? "negative" : "zero"
```

> **Rule 5.9.3:** `c ? a : b` evaluates `c`, which must be a `Bool`, and then only the selected branch: `a` if `c` is true, otherwise `b`.

> **Rule 5.9.4:** The type of a ternary follows the rules for the branches of an `if` expression (rules 5.9.1 and 5.9.2): `Int` and `Long` give `Long`, an unsuffixed literal adapts to the other branch, a branch of type `Nothing` fits any type, and `Int` and `String` are an error.

> **Rule 5.9.5:** The ternary binds looser than every other operator except assignment, including `||`, and is right-associative: `a ? b : c ? d : e` is `a ? b : (c ? d : e)`. A ternary may break its line before or after `?` and before or after `:`; no statement starts with `?` or `:`, so a line starting with either continues the ternary.

> **Rule 5.9.6:** `?.`, `??` and `?[` are single tokens, formed by maximal munch ([1.6](01-lexical-structure.md#16-operators-and-punctuation)). In an expression, a lone `?` token always starts a ternary, however it is spaced: `a?b:c`, `a ?b : c` and `a ? b : c` are the same ternary, while `a??b` is null coalescing and `a?.b` a safe call. Separated characters are separate tokens, so `c ? [1] : [2]` is a ternary, not a safe index. There is no `?:` token: `a ?: b` and `a?:b` are both a ternary missing its first branch, which is a syntax error.

> **Rule 5.9.7:** The nullable `?` touches its type: it follows the type with no whitespace or comment between them, as in `String?` and `x as Int?`. This holds in every type, including the type after `as`, `as?` and `is`, where a `?` with whitespace before it is not part of the type and starts a ternary on the whole expression: `x as Int ? a : b` and `x is Int ? -1 : 2` are ternaries, and `(x as Int) ? a : b` means the same as the first. A `?` touching the type and followed by `.`, `?` or `[` is still read as `?.`, `??` or `?[` (rule 5.9.6): `x as Int?? 0` is `(x as Int) ?? 0` and `x as Int?.ToString()` is `(x as Int)?.ToString()`. A `:` after it changes nothing, so `c ? x as Int?: y` is a ternary whose first branch is `x as Int?`. A postfix operator after the type of `as` or `as?` applies to the result, as in `x as? Int!!`, which is `(x as? Int)!!`, except a `.` after a name, which continues the type (rule 3.15.3). Only in the receiver of a function type is a `?.` token the nullable marker followed by `.`, as in `String?.() -> Int`.

### When Expression

Pattern matching expression:

```silk
// With subject; x is an Any
when x {
    1 -> "one"
    2, 3 -> "a few"
    "none" -> "zero"
    is String -> "string of length ${x.Length}"
    else -> "many"
}

// With an Int subject
when n {
    0 -> "none"
    in 1...9 -> "one digit"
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

> **Rule 5.10.4:** An entry's body is a block or a single statement, such as an expression or an assignment, and ends at the end of its line; entries on one line are separated by `;`. After the body, a line that starts with `.Name` and leads to a `->` starts the next entry, and any other line that starts with `.` continues the body (rule 6.27). The line leads to a `->` that is on it, outside any brackets and type arguments, or that starts the next line; where it ends in a `,`, the line after it counts too. A condition goes on over such lines, since its own `->` is still due. A body that is not an expression (an assignment, a declaration, a loop) has no value. As an expression, the bodies unify like the branches of an `if` expression (rule 5.9.2), including bodies of type `Nothing`.

```silk
when day {
    .Monday -> 1
    .Tuesday -> 2       // Another entry, not 1.Tuesday
    else -> names
        .Length         // names.Length
}
```

> **Rule 5.10.5:** With a subject (`when x { ... }`), the subject is evaluated exactly once, before any condition.
>
> - A value condition matches when the subject equals it by the rules of `==` (rule 5.5.4): `String` subjects compare contents, exact widenings apply (an `Int` subject matches `5L`, and a `Char` subject matches `97`), and a value whose type can't be compared with the subject is an error. In the entry, a subject that equals a value that can't be null is not null either ([rule 7.12.1](07-null-safety.md#smart-cast-rules)).
> - `null` is a value condition for a nullable subject. In the entries after it the subject counts as non-null, whatever expression it is. For a subject that is never null, it is the warning of [rule 7.11.1](07-null-safety.md#null-operators-on-non-null-values).
> - The conditions see the subject as they would see a `let` local that holds it: it has the types that the conditions before prove for it when they are false ([rule 7.12.1](07-null-safety.md#smart-cast-rules)), so after `!is Int ->`, `in 1...5 ->` can test a subject of type `Any`.
> - `in range` and `!in range` test whether the subject lies in an integer range written in place (`in 4..<10`); the bounds are compared in the subject's type when they convert to it, with literals adapting, and otherwise in the range's type if the subject widens to it, as a `Char` does for `in 97...122`. A range condition needs a subject that is not nullable at that point.
> - `is T` and `!is T` test the subject as `x is T` and `x !is T` do ([3.7](03-types.md#37-type-checking-and-casting)).

> **Rule 5.10.6:** A `when` on a `Bool` subject whose value conditions include both `true` and `false` is exhaustive without `else`, both as an expression and for flow analysis: it satisfies a non-`Unit` return and assigns a variable that every entry assigns. A `Bool?` subject is exhaustive when `null` is covered too. A subject of any other type needs `else` to be exhaustive, except a sealed class (rule 5.11). Comparing a `Bool` subject with `true` or `false` a second time is a warning, since that entry can never match. Covering `null` a second time is the same warning, for a subject of any nullable type. An `is T?` or `!is T` condition covers `null` too.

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
        if condition {
            break@outer
        }
    }
}
```

### Throw Expression

```silk
throw ArgumentException("Invalid value")
```

> **Rule 5.14:** The type of a `throw` expression is `Nothing`.

Rules [6.23 and 6.23.1](06-statements.md#throw-statement) say what can be thrown, and what a `throw` alone means.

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

> **Rule 5.17:** If the last parameter is a function type, the lambda can be placed outside parentheses. A `vararg` parameter never takes a lambda written there.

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
    Int.Parse(input)
} catch e: FormatException {
    0
}
```

> **Rule 5.20:** `try` is an expression. Its value is the value of the `try` block, or of the `catch` block that handled an exception. Its type follows the rules for the branches of an `if` expression (rules 5.9.1 and 5.9.2), with the `try` block and each `catch` block as the branches. Wherever a rule speaks of a conditional, as rule 4.17.3 does, a `try` counts as one. A `finally` block gives no value: the value of its last expression is discarded.

> **Rule 5.20.1:** What follows the last block of a `try`, `if` or `when` expression on the same line applies to the whole expression, and so does a next line that continues it (rule 6.27): `try { a } catch { b }.Length` is the length of whichever value it gives, and `if c { 1 } else { 2 } + 5` adds 5 to either value.

[Section 6.5](06-statements.md#65-exception-handling) covers `catch`, `finally` and the exceptions themselves.

## 5.9 Stack Allocation

Explicit stack allocation for arrays and single values:

```silk
// Stack-allocated array
let buffer = stackalloc[100] Int

// Stack-allocated single struct
let big = stackalloc LargeStruct(...)
```

> **Rule 5.21:** `stackalloc` expressions create stack-allocated memory that is automatically freed when the scope exits.

## 5.10 Expression Type Rules Summary

| Expression | Type |
|------------|------|
| Numeric literal | Int, Long, Double, Float |
| String literal | String |
| Bool literal | Bool |
| `null` | Nothing? |
| `if c { a } else { b }` | Common type of the branches (rule 5.9.2) |
| `c ? a : b` | Common type of the branches (rule 5.9.2) |
| `when { ... }` | Common type of the branches (rule 5.9.2) |
| `try { a } catch { b }` | Common type of the blocks (rule 5.20) |
| `a ?? b` | Common type of non-null `a` and `b` (rule 7.6), or `String` or `String?` beside a `String` (rule 7.6.1) |
| `.Name`, `.Name(...)` | The expected type (rule 5.5.13) |
| `throw e`, `throw` | Nothing |
| `return` | Nothing |
| `{ ... }` | Function type |
