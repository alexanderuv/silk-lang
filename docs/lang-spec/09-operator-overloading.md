# Chapter 9: Operator Overloading

This chapter specifies how operators can be overloaded using C#-style operator syntax.

## 9.1 Operator Modifier

To overload an operator, declare a function with the `operator` modifier and the operator symbol:

```silk
struct Vector(let X: Double, let Y: Double) {
    operator func+(other: Vector) = Vector(X + other.X, Y + other.Y)
}

let v1 = Vector(1.0, 2.0)
let v2 = Vector(3.0, 4.0)
let v3 = v1 + v2  // Vector(4.0, 6.0)
```

> **Rule 9.1:** Operator functions must be marked with the `operator` modifier.

> **Rule 9.2:** Operator functions can be member functions or extension functions.

## 9.2 Unary Operators

### Unary Prefix Operators

| Expression | Declaration |
|------------|-------------|
| `+a` | `operator func+(): R` |
| `-a` | `operator func-(): R` |
| `!a` | `operator func!(): Bool` |

```silk
struct Point(let X: Int, let Y: Int) {
    operator func-() = Point(-X, -Y)
}

let p = Point(1, 2)
let negated = -p  // Point(-1, -2)
```

### Increment and Decrement

| Expression | Declaration |
|------------|-------------|
| `a++`, `++a` | `operator func++(): T` |
| `a--`, `--a` | `operator func--(): T` |

```silk
struct Counter(let Value: Int) {
    operator func++() = Counter(Value + 1)
    operator func--() = Counter(Value - 1)
}

var c = Counter(0)
c++  // c = Counter(1)
++c  // c = Counter(2)
```

> **Rule 9.3:** `++` and `--` must return a value of the receiver type.

> **Rule 9.4:** The compiler handles the assignment; the operator just computes the new value.

**Postfix vs Prefix:**
- Postfix (`a++`): Returns old value, then assigns `a = a++`
- Prefix (`++a`): Assigns `a = ++a`, then returns new value

## 9.3 Binary Operators

### Arithmetic Operators

| Expression | Declaration |
|------------|-------------|
| `a + b` | `operator func+(other: T): R` |
| `a - b` | `operator func-(other: T): R` |
| `a * b` | `operator func*(other: T): R` |
| `a / b` | `operator func/(other: T): R` |
| `a % b` | `operator func%(other: T): R` |

```silk
struct Money(let Cents: Int) {
    operator func+(other: Money) = Money(Cents + other.Cents)
    operator func-(other: Money) = Money(Cents - other.Cents)
    operator func*(factor: Int) = Money(Cents * factor)
    operator func/(divisor: Int) = Money(Cents / divisor)
}

let price = Money(1000)
let tax = Money(80)
let total = price + tax        // Money(1080)
let discounted = total / 2     // Money(540)
```

### Range Operators

| Expression | Declaration |
|------------|-------------|
| `a...b` | `operator func...(other: T): R` |
| `a..<b` | `operator func..<(other: T): R` |

```silk
struct Date(let Days: Int) : IComparable<Date> {
    operator func...(other: Date) = DateRange(self, other)
    override func CompareTo(other: Date): Int = Days.CompareTo(other.Days)
}

let start = Date(1)
let end = Date(10)
for date in start...end { }
```

### In Operator (Containment)

The `in` operator is implemented via `Contains`:

| Expression | Maps to |
|------------|---------|
| `a in b` | `b.Contains(a)` |
| `a !in b` | `!b.Contains(a)` |

```silk
class NumberRange(let Start: Int, let End: Int) {
    func Contains(value: Int): Bool = value in Start...End
}

let range = NumberRange(1, 10)
5 in range     // true
15 in range    // false
```

> **Rule 9.5:** `Contains` must return `Bool`.

## 9.4 Indexed Access Operators

Indexed access is defined using the `subscript` keyword (see Chapter 4.9 for full details):

```silk
class Matrix(let Rows: Int, let Cols: Int) {
    private let Data = Array<Double>(Rows * Cols, 0.0)

    subscript(row: Int, col: Int) -> Double {
        get() = Data[row * Cols + col]
        set(value) { Data[row * Cols + col] = value }
    }
}

let m = Matrix(3, 3)
m[0, 0] = 1.0
let value = m[0, 0]  // 1.0
```

For read-only subscripts, use single-expression form:

```silk
class ReadOnlyList<T>(private let Items: List<T>) {
    subscript(index: Int) -> T = Items[index]
}
```

## 9.5 Invoke Operator

The invoke operator allows objects to be called like functions:

| Expression | Declaration |
|------------|-------------|
| `a()` | `operator func()(): R` |
| `a(x)` | `operator func()(x: T): R` |
| `a(x, y)` | `operator func()(x: T, y: U): R` |

```silk
class Greeter(let Greeting: String) {
    operator func Invoke(name: String): String = "$Greeting, $name!"
}

let greet = Greeter("Hello")
greet("World")  // "Hello, World!"
```

## 9.6 Comparison Operators

### Comparison via IComparable

Comparison operators map to `IComparable<T>.CompareTo`:

| Expression | Maps to |
|------------|---------|
| `a < b` | `a.CompareTo(b) < 0` |
| `a > b` | `a.CompareTo(b) > 0` |
| `a <= b` | `a.CompareTo(b) <= 0` |
| `a >= b` | `a.CompareTo(b) >= 0` |

```silk
class Version(let Major: Int, let Minor: Int) : IComparable<Version> {
    override func CompareTo(other: Version?): Int {
        if other == null { return 1 }
        return when {
            Major != other.Major -> Major - other.Major
            else -> Minor - other.Minor
        }
    }
}

let v1 = Version(1, 0)
let v2 = Version(2, 0)
v1 < v2   // true
v1 >= v2  // false
```

A class takes `other: Version?`, because .NET declares the parameter as `T?`. For a struct that is the type itself, as in `Date` above ([rule 8.4.2.1](08-generics.md#reference-type-constraint)).

> **Rule 9.6:** `CompareTo` must return `Int`.

> **Rule 9.7:** Implementing `IComparable<T>` automatically provides comparison operators.

### Equality Operators

Equality maps to `Equals`:

| Expression | Maps to |
|------------|---------|
| `a == b` | `a?.Equals(b) ?? (b === null)` |
| `a != b` | `!(a == b)` |

```silk
struct Point(let X: Int, let Y: Int) {
    override func Equals(other: Any?): Bool {
        if other !is Point { return false }
        return X == other.X && Y == other.Y
    }

    override func GetHashCode(): Int = 31 * X + Y
}
```

A type that overrides `Equals` must also override `GetHashCode` (rules [4.4.6](04-declarations.md#generated-members) and [4.9.6](04a-inheritance.md#overriding-members)). [Section 5.3](05-expressions.md#53-operators) says which operands `==` accepts and how it treats numbers, collections and .NET types.

> **Rule 9.8:** `==` calls `Equals`, handling null correctly. For collections that are not `null`, `==` compares contents instead ([rule 5.5.5.1](05-expressions.md)).

> **Rule 9.9:** `===` (referential equality) cannot be overloaded.

## 9.7 Augmented Assignment Operators

| Expression | Declaration |
|------------|-------------|
| `a += b` | `operator func+=(other: T)` |
| `a -= b` | `operator func-=(other: T)` |
| `a *= b` | `operator func*=(other: T)` |
| `a /= b` | `operator func/=(other: T)` |
| `a %= b` | `operator func%=(other: T)` |

```silk
class Counter(var Value: Int) {
    operator func+=(amount: Int) {
        Value += amount
    }
}

var c = Counter(0)
c += 5  // c.Value is now 5
```

> **Rule 9.10:** If `+=` exists and returns `Unit`, it is preferred over `+` + assignment.

> **Rule 9.11:** If both `+=` and `+` are applicable and `+=` doesn't return `Unit`, it's an error.

For immutable types, provide `+` and let the compiler generate the assignment:

```silk
struct ImmutablePoint(let X: Int, let Y: Int) {
    operator func+(other: ImmutablePoint) = ImmutablePoint(X + other.X, Y + other.Y)
}

var p = ImmutablePoint(1, 2)
p += ImmutablePoint(3, 4)  // p = p + ImmutablePoint(3, 4)
```

## 9.8 Destructuring Declarations

Destructuring uses `ComponentN` functions:

| Declaration | Translates to |
|-------------|---------------|
| `let(a, b) = obj` | `let a = obj.Component1(); let b = obj.Component2()` |
| `let(a, b, c) = obj` | `let a = obj.Component1(); let b = obj.Component2(); let c = obj.Component3()` |

```silk
class Person(let Name: String, let Age: Int) {
    operator func Component1() = Name
    operator func Component2() = Age
}

let person = Person("Alice", 30)
let(name, age) = person  // name = "Alice", age = 30
```

Structs automatically generate `ComponentN` functions:

```silk
struct Point(let X: Int, let Y: Int)
// Automatically has Component1() and Component2()

let(x, y) = Point(1, 2)
```

Destructuring in for loops:

```silk
for (key, value) in map {
    Print("$key = $value")
}
```

## 9.9 Operator Function Summary

| Operator | Declaration |
|----------|-------------|
| `+a` | `operator func+(): R` |
| `-a` | `operator func-(): R` |
| `!a` | `operator func!(): Bool` |
| `a++`, `++a` | `operator func++(): T` |
| `a--`, `--a` | `operator func--(): T` |
| `a + b` | `operator func+(other: T): R` |
| `a - b` | `operator func-(other: T): R` |
| `a * b` | `operator func*(other: T): R` |
| `a / b` | `operator func/(other: T): R` |
| `a % b` | `operator func%(other: T): R` |
| `a...b` | `operator func...(other: T): R` |
| `a..<b` | `operator func..<(other: T): R` |
| `a in b` | `b.Contains(a): Bool` |
| `a[i]` | `subscript(i: I) -> R { get() }` |
| `a[i] = v` | `subscript(i: I) -> R { set(v) }` |
| `a()` | `operator func()(): R` |
| `a(x)` | `operator func()(x: T): R` |
| `a < b` | `IComparable<T>.CompareTo(other: T?): Int` |
| `a == b` | `Equals(other: Any?): Bool` |
| `a += b` | `operator func+=(other: T)` |
| destructuring | `operator func Component1(): T` |

## 9.10 .NET Interoperability

Silk operators compile to .NET operator methods:

| Silk Operator | .NET Method |
|---------------|-------------|
| `+` (binary) | `op_Addition` |
| `-` (binary) | `op_Subtraction` |
| `*` | `op_Multiply` |
| `/` | `op_Division` |
| `%` | `op_Modulus` |
| `-` (unary) | `op_UnaryNegation` |
| `+` (unary) | `op_UnaryPlus` |
| `!` | `op_LogicalNot` |
| `++` | `op_Increment` |
| `--` | `op_Decrement` |
| `==` | `op_Equality` + `Equals` |
| `!=` | `op_Inequality` |
| `<` | `op_LessThan` |
| `>` | `op_GreaterThan` |
| `<=` | `op_LessThanOrEqual` |
| `>=` | `op_GreaterThanOrEqual` |
| `subscript` | indexer |

This allows Silk types with operators to be used naturally from C# and other .NET languages.
