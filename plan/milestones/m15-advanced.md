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
  - [ ] Parse `val (a, b) = pair`
  - [ ] Call `componentN()` methods
  - [ ] Works with data classes
  - [ ] Works in for loops

- [ ] Implement operator overloading
  - [ ] Parse `operator` modifier
  - [ ] Map operators to method names
  - [ ] Validate operator signatures
  - [ ] Emit as regular methods

- [ ] Arithmetic operators
  - [ ] `plus` (+), `minus` (-), `times` (*), `div` (/), `rem` (%)
  - [ ] `unaryPlus` (+a), `unaryMinus` (-a)
  - [ ] `inc` (++), `dec` (--)

- [ ] Comparison operators
  - [ ] `compareTo` (<, >, <=, >=)
  - [ ] Must return Int

- [ ] Equality operators
  - [ ] `equals` (==, !=)
  - [ ] Reference equality (===, !==) not overloadable

- [ ] Index operators
  - [ ] `get` (a[i])
  - [ ] `set` (a[i] = v)

- [ ] Invoke operator
  - [ ] `invoke` (a())
  - [ ] Allows objects to be called like functions

- [ ] Augmented assignment
  - [ ] `plusAssign` (+=), etc.
  - [ ] Prefer `plusAssign` if available

- [ ] Range operators
  - [ ] `rangeTo` (..)
  - [ ] `rangeUntil` (..<)

- [ ] Contains operator
  - [ ] `contains` (in, !in)

## Supported Syntax (This Milestone)

```silk
// Destructuring
struct Point(let x: Int, let y: Int)

func Main() {
    let point = Point(10, 20)
    let (x, y) = point  // Calls Component1(), Component2()
    Print("x=$x, y=$y")

    // In for loop
    let points = [Point(1, 2), Point(3, 4)]
    for (x, y) in points {
        Print("$x, $y")
    }

    // With maps
    let map = ["a": 1, "b": 2]
    for (key, value) in map {
        Print("$key -> $value")
    }
}

// Operator overloading
struct Vector(let x: Double, let y: Double) {
    operator func +(other: Vector) = Vector(x + other.x, y + other.y)
    operator func -(other: Vector) = Vector(x - other.x, y - other.y)
    operator func *(scalar: Double) = Vector(x * scalar, y * scalar)
    operator func -() = Vector(-x, -y)
}

func Main() {
    let v1 = Vector(1.0, 2.0)
    let v2 = Vector(3.0, 4.0)

    Print(v1 + v2)       // Vector(4.0, 6.0)
    Print(v1 * 2.0)      // Vector(2.0, 4.0)
    Print(-v1)           // Vector(-1.0, -2.0)
}

// Index operators
class Matrix(let rows: Int, let cols: Int) {
    private var data = Array(rows) { DoubleArray(cols) }

    operator func this[row: Int, col: Int]: Double {
        get() = data[row][col]
        set(value) { data[row][col] = value }
    }
}

fun main() {
    val m = Matrix(3, 3)
    m[0, 0] = 1.0
    println(m[0, 0])  // 1.0
}

// Invoke operator
class Greeter(val greeting: String) {
    operator fun invoke(name: String): String = "$greeting, $name!"
}

fun main() {
    val greet = Greeter("Hello")
    println(greet("World"))  // "Hello, World!"
}

// Comparison via compareTo
class Version(val major: Int, val minor: Int) : Comparable<Version> {
    override operator fun compareTo(other: Version): Int {
        return when {
            major != other.major -> major - other.major
            else -> minor - other.minor
        }
    }
}

fun main() {
    val v1 = Version(1, 0)
    val v2 = Version(2, 0)
    println(v1 < v2)  // true
}

// Contains operator
class NumberRange(val start: Int, val end: Int) {
    operator fun contains(value: Int): Boolean = value in start..end
}

fun main() {
    val range = NumberRange(1, 10)
    println(5 in range)   // true
    println(15 in range)  // false
}
```

## Operator to Method Mapping

| Operator | Method Name | Signature |
|----------|-------------|-----------|
| `a + b` | `a.plus(b)` | `operator fun plus(other: T): R` |
| `a - b` | `a.minus(b)` | `operator fun minus(other: T): R` |
| `a * b` | `a.times(b)` | `operator fun times(other: T): R` |
| `a / b` | `a.div(b)` | `operator fun div(other: T): R` |
| `a % b` | `a.rem(b)` | `operator fun rem(other: T): R` |
| `+a` | `a.unaryPlus()` | `operator fun unaryPlus(): R` |
| `-a` | `a.unaryMinus()` | `operator fun unaryMinus(): R` |
| `++a` | `a.inc()` | `operator fun inc(): T` |
| `--a` | `a.dec()` | `operator fun dec(): T` |
| `a[i]` | `a.get(i)` | `operator fun get(index: I): R` |
| `a[i] = v` | `a.set(i, v)` | `operator fun set(index: I, value: V)` |
| `a()` | `a.invoke()` | `operator fun invoke(): R` |
| `a(x)` | `a.invoke(x)` | `operator fun invoke(x: T): R` |
| `a..b` | `a.rangeTo(b)` | `operator fun rangeTo(that: T): R` |
| `a in b` | `b.contains(a)` | `operator fun contains(element: T): Boolean` |
| `a < b` | `a.compareTo(b) < 0` | `operator fun compareTo(other: T): Int` |
| `a += b` | `a.plusAssign(b)` | `operator fun plusAssign(other: T)` |

## Acceptance Criteria

- [ ] Destructuring calls componentN methods
- [ ] All operators can be overloaded
- [ ] Operators map to correct methods

## Test Plan

```csharp
[Fact]
public void Destructuring_DataClass()
{
    var source = @"
        data class Point(val x: Int, val y: Int)
        fun main() {
            val (x, y) = Point(1, 2)
            println(""$x,$y"")
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("1,2\n", output);
}

[Fact]
public void Operator_Plus_Overloaded()
{
    var source = @"
        data class Vec(val x: Int, val y: Int) {
            operator fun plus(o: Vec) = Vec(x + o.x, y + o.y)
        }
        fun main() { println(Vec(1, 2) + Vec(3, 4)) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Vec(x=4, y=6)\n", output);
}
```

## Error Messages

```
error[E0112]: Operator 'plus' must be marked 'operator'
  --> src/main.silk:3:5
   |
 3 |     fun plus(other: Vec) = ...
   |     ^^^
   |
   = help: add 'operator' modifier: operator fun plus(...)
```

## Deliverables

1. Destructuring declarations
2. Full operator overloading support

## Notes

- Destructuring: works with any ComponentN() methods
- Operators: standard .NET operator methods for interop
