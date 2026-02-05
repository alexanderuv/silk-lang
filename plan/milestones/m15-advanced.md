# Milestone 15: Advanced Features

**Duration**: Weeks 29-30
**Status**: Not Started
**Dependencies**: M14 (Lambdas & Higher-Order Functions)

## Objectives

1. Implement destructuring declarations
2. Add operator overloading

## Tasks

### Week 29-30: Destructuring & Operators

- [ ] Implement destructuring declarations
  - [ ] Parse `(a, b) = pair` (destructuring pattern in for/assignment)
  - [ ] Call `ComponentN()` methods
  - [ ] Works with data classes
  - [ ] Works in for loops

- [ ] Implement operator overloading
  - [ ] Parse `operator` modifier
  - [ ] Map operators to method names
  - [ ] Validate operator signatures
  - [ ] Emit as regular methods

- [ ] Arithmetic operators
  - [ ] `+`, `-`, `*`, `/`, `%`
  - [ ] Unary `+`, `-`
  - [ ] `++`, `--`

- [ ] Comparison operators
  - [ ] Implement `IComparable<T>.CompareTo` for `<`, `>`, `<=`, `>=`
  - [ ] Must return Int

- [ ] Equality operators
  - [ ] Override `Equals(other: Any?)` for `==`, `!=`
  - [ ] Reference equality (`===`, `!==`) not overloadable

- [ ] Index operators (subscript)
  - [ ] `subscript` with getter (a[i])
  - [ ] `subscript` with setter (a[i] = v)

- [ ] Invoke operator
  - [ ] `operator func()()` (a())
  - [ ] Allows objects to be called like functions

- [ ] Augmented assignment
  - [ ] `operator func+=`, `operator func-=`, etc.
  - [ ] Prefer `+=` if available, else use `+` and assign

- [ ] Range operators
  - [ ] `operator func...` (inclusive range)
  - [ ] `operator func..<` (exclusive range)

- [ ] Contains operator
  - [ ] `a in b` maps to `b.Contains(a)` (like .NET `ICollection<T>.Contains`)

## Supported Syntax (This Milestone)

```silk
// Destructuring
struct Point(let X: Int, let Y: Int)

func Main() {
    let point = Point(10, 20)
    let x: Int
    let y: Int
    (x, y) = point  // Calls Component1(), Component2()
    Print("x=$x, y=$y")

    // In for loop
    let points = [Point(1, 2), Point(3, 4)]
    for (x, y) in points {
        Print("$x, $y")
    }

    // With maps - use Dictionary constructor
    let map = Dictionary<String, Int>()
    map["a"] = 1
    map["b"] = 2
    for (key, value) in map {
        Print("$key -> $value")
    }
}

// Operator overloading
struct Vector(let X: Double, let Y: Double) {
    operator func +(other: Vector): Vector = Vector(X + other.X, Y + other.Y)
    operator func -(other: Vector): Vector = Vector(X - other.X, Y - other.Y)
    operator func *(scalar: Double): Vector = Vector(X * scalar, Y * scalar)
    operator func -(): Vector = Vector(-X, -Y)  // unary minus
}

func Main() {
    let v1 = Vector(1.0, 2.0)
    let v2 = Vector(3.0, 4.0)

    Print(v1 + v2)       // Vector(4.0, 6.0)
    Print(v1 * 2.0)      // Vector(2.0, 4.0)
    Print(-v1)           // Vector(-1.0, -2.0)
}

// Index operators (subscript)
class Matrix(let Rows: Int, let Cols: Int) {
    private var data = Array(Rows) { DoubleArray(Cols) }

    subscript(row: Int, col: Int) -> Double {
        get { data[row][col] }
        set(value) { data[row][col] = value }
    }
}

func Main() {
    let m = Matrix(3, 3)
    m[0, 0] = 1.0
    Print(m[0, 0])  // 1.0
}

// Invoke operator
class Greeter(let Greeting: String) {
    operator func ()(name: String): String = "$Greeting, $name!"
}

func Main() {
    let greet = Greeter("Hello")
    Print(greet("World"))  // "Hello, World!"
}

// Comparison via IComparable
class Version(let Major: Int, let Minor: Int) : IComparable<Version> {
    override func CompareTo(other: Version): Int {
        return when {
            Major != other.Major -> Major - other.Major
            else -> Minor - other.Minor
        }
    }
}

func Main() {
    let v1 = Version(1, 0)
    let v2 = Version(2, 0)
    Print(v1 < v2)  // true
}

// Contains operator (in)
class NumberRange(let Start: Int, let End: Int) {
    func Contains(value: Int): Bool = value >= Start && value <= End
}

func Main() {
    let range = NumberRange(1, 10)
    Print(5 in range)   // true
    Print(15 in range)  // false
}
```

## Operator Declaration Syntax

| Expression | Declaration |
|------------|-------------|
| `a + b` | `operator func +(other: T): R` |
| `a - b` | `operator func -(other: T): R` |
| `a * b` | `operator func *(other: T): R` |
| `a / b` | `operator func /(other: T): R` |
| `a % b` | `operator func %(other: T): R` |
| `+a` | `operator func +(): R` |
| `-a` | `operator func -(): R` |
| `++a`, `a++` | `operator func ++(): T` |
| `--a`, `a--` | `operator func --(): T` |
| `a[i]` | `subscript(i: I) -> R { get }` |
| `a[i] = v` | `subscript(i: I) -> R { get set }` |
| `a()` | `operator func ()(): R` |
| `a(x)` | `operator func ()(x: T): R` |
| `a...b` | `operator func ...(other: T): R` |
| `a..<b` | `operator func ..<(other: T): R` |
| `a in b` | `func Contains(element: T): Bool` |
| `a < b` | `IComparable<T>.CompareTo(other: T): Int` |
| `a == b` | `Equals(other: Any?): Boolean` |
| `a += b` | `operator func +=(other: T)` |
| destructuring | `operator func Component1(): T`, etc. |

## Acceptance Criteria

- [ ] Destructuring calls ComponentN methods
- [ ] All operators can be overloaded
- [ ] Operators map to correct methods

## Test Plan

```csharp
[Fact]
public void Destructuring_Struct()
{
    var source = @"
        struct Point(let X: Int, let Y: Int)
        func Main() {
            let x: Int
            let y: Int
            (x, y) = Point(1, 2)
            Print(""$x,$y"")
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("1,2\n", output);
}

[Fact]
public void Operator_Plus_Overloaded()
{
    var source = @"
        struct Vec(let X: Int, let Y: Int) {
            operator func +(o: Vec): Vec = Vec(X + o.X, Y + o.Y)
        }
        func Main() { Print(Vec(1, 2) + Vec(3, 4)) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Vec(X=4, Y=6)\n", output);
}
```

## Error Messages

```
error[E0112]: Binary operator '+' requires 'operator' modifier
  --> src/main.silk:3:5
   |
 3 |     func +(other: Vec) = ...
   |     ^^^^
   |
   = help: add 'operator' modifier: operator func +(other: Vec)

error[E0113]: Operator '+' has wrong signature
  --> src/main.silk:3:5
   |
 3 |     operator func +(other: Vec): String = ...
   |                                  ^^^^^^
   |
   = note: binary '+' should return a type compatible with the operands
```

## Deliverables

1. Destructuring declarations
2. Full operator overloading support

## Notes

- Destructuring: works with any `ComponentN()` methods
- Operators: standard .NET operator methods for interop
