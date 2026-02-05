# Milestone 13: Lambdas & Higher-Order Functions

**Duration**: Weeks 25-26
**Status**: Not Started
**Dependencies**: M12 (Generics)

## Objectives

1. Implement lambda expressions
2. Add function types
3. Support higher-order functions
4. Implement closures

## Tasks

### Week 25: Lambdas & Function Types

- [ ] Parse lambda syntax
  - [ ] `{ x -> x + 1 }` - with parameter
  - [ ] `{ it + 1 }` - implicit `it`
  - [ ] `{ x, y -> x + y }` - multiple params
  - [ ] `{ -> doSomething() }` - no params explicit
  - [ ] Trailing lambda syntax

- [ ] Implement function types
  - [ ] `(A) -> B` - single param
  - [ ] `(A, B) -> C` - multiple params
  - [ ] `() -> T` - no params
  - [ ] `(T) -> Unit` - no return
  - [ ] Nullable function: `((A) -> B)?`

- [ ] Bind lambda expressions
  - [ ] Infer parameter types from context
  - [ ] Bind lambda body
  - [ ] Determine return type

- [ ] Implement `it` implicit parameter
  - [ ] Single-parameter lambda can use `it`
  - [ ] Error if `it` used with multiple params
  - [ ] `it` type inferred from context

- [ ] Higher-order function calls
  - [ ] Pass lambda as argument
  - [ ] Trailing lambda syntax
  - [ ] Return function from function

### Week 26: Closures & Advanced

- [ ] Implement closure analysis
  - [ ] Track captured variables
  - [ ] val capture: by value
  - [ ] var capture: by reference
  - [ ] `this` capture in lambdas

- [ ] Generate closure classes
  - [ ] Capture fields
  - [ ] Invoke method
  - [ ] Constructor with captured values

- [ ] Optimize simple cases
  - [ ] Non-capturing lambda: singleton
  - [ ] Simple capture: inline if possible

- [ ] Implement function references
  - [ ] `::functionName` - top-level
  - [ ] `instance::method` - bound
  - [ ] `Type::method` - unbound
  - [ ] `::ClassName` - constructor

- [ ] Trailing lambda special cases
  - [ ] Last param is function → can trail
  - [ ] Only param → parens optional
  - [ ] SAM conversion (single abstract method)

- [ ] Update IL emitter
  - [ ] Emit delegate types or Func/Action
  - [ ] Emit closure classes
  - [ ] Emit lambda invoke

## Supported Syntax (This Milestone)

```kotlin
// Basic lambda
val add: (Int, Int) -> Int = { a, b -> a + b }
val square: (Int) -> Int = { x -> x * x }
val greet: () -> String = { "Hello!" }

// Implicit 'it' parameter
val double: (Int) -> Int = { it * 2 }
val isEven: (Int) -> Boolean = { it % 2 == 0 }

// Type inference
val numbers = listOf(1, 2, 3, 4, 5)
val doubled = numbers.map { it * 2 }
val filtered = numbers.filter { it > 2 }

// Higher-order functions
fun <T, R> transform(value: T, fn: (T) -> R): R = fn(value)

fun operate(a: Int, b: Int, op: (Int, Int) -> Int): Int = op(a, b)

fun main() {
    println(transform(5) { it * 2 })         // 10
    println(operate(3, 4) { x, y -> x + y }) // 7
}

// Returning functions
fun multiplier(factor: Int): (Int) -> Int {
    return { it * factor }
}

fun main() {
    val triple = multiplier(3)
    println(triple(5))  // 15
}

// Closure capturing
fun counter(): () -> Int {
    var count = 0
    return {
        count += 1
        count
    }
}

fun main() {
    val next = counter()
    println(next())  // 1
    println(next())  // 2
    println(next())  // 3
}

// Trailing lambda syntax
fun main() {
    // Trailing lambda
    numbers.forEach { println(it) }

    // Multiple lambdas: only last can trail
    numbers.fold(0) { acc, x -> acc + x }

    // Parens optional if only param is lambda
    run { println("Hello") }
}

// Function references
fun isPositive(n: Int): Boolean = n > 0

fun main() {
    // Function reference
    val filtered = numbers.filter(::isPositive)

    // Constructor reference
    val strings = numbers.map(::String)

    // Bound reference
    val str = "hello"
    val upper = str::uppercase
    println(upper())  // HELLO

    // Unbound reference
    val lengths = listOf("a", "bb", "ccc").map(String::length)
}

// Lambdas with receiver (for stdlib)
fun StringBuilder.buildString(block: StringBuilder.() -> Unit): String {
    block()
    return toString()
}

fun main() {
    val result = StringBuilder().buildString {
        append("Hello, ")
        append("World!")
    }
    println(result)  // "Hello, World!"
}

// SAM conversion (if target is interface with single abstract method)
interface Runnable {
    fun run()
}

fun execute(r: Runnable) { r.run() }

fun main() {
    execute { println("Running!") }  // Lambda converted to Runnable
}
```

## Function Type Representation

| Silk Type | .NET Type |
|-----------|-----------|
| `() -> Unit` | `System.Action` |
| `() -> T` | `System.Func<T>` |
| `(T) -> Unit` | `System.Action<T>` |
| `(T) -> R` | `System.Func<T, R>` |
| `(T1, T2) -> R` | `System.Func<T1, T2, R>` |
| ... up to 16 params | `System.Func<...>` |

## IL Emission

### Simple Lambda (No Capture)
```il
// { x -> x + 1 }
.class nested private sealed auto ansi '<>c'
    extends [System.Runtime]System.Object
{
    .field public static class '<>c' '<>9'
    .field public static class [System.Runtime]System.Func`2<int32, int32> '<>9__0_0'

    .method private static int32 '<Main>b__0_0'(int32 x)
    {
        ldarg.0
        ldc.i4.1
        add
        ret
    }
}
```

### Closure (Capturing Variable)
```il
// Capturing 'factor' from outer scope
.class nested private sealed auto ansi '<>c__DisplayClass0_0'
    extends [System.Runtime]System.Object
{
    .field public int32 factor

    .method assembly instance int32 '<Main>b__0'(int32 'it')
    {
        ldarg.1
        ldarg.0
        ldfld int32 '<>c__DisplayClass0_0'::factor
        mul
        ret
    }
}
```

### Function Reference
```il
// ::isPositive
ldftn bool Program::isPositive(int32)
newobj instance void [System.Runtime]System.Func`2<int32, bool>::.ctor(object, native int)
```

## Acceptance Criteria

- [ ] Lambda expressions compile and execute
- [ ] Implicit `it` parameter works
- [ ] Function types work as parameters/returns
- [ ] Trailing lambda syntax works
- [ ] Closures capture variables correctly
- [ ] var capture reflects mutations
- [ ] Function references work
- [ ] SAM conversion for interfaces

## Test Plan

```csharp
[Fact]
public void Lambda_BasicExecution()
{
    var source = @"
        fun main() {
            val add = { a: Int, b: Int -> a + b }
            println(add(2, 3))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("5\n", output);
}

[Fact]
public void Lambda_ImplicitIt()
{
    var source = @"
        fun main() {
            val double = { it: Int -> it * 2 }  // explicit for test
            println(listOf(1, 2, 3).map { it * 2 })
        }
    ";
    var output = CompileAndRun(source);
    Assert.Contains("[2, 4, 6]", output);
}

[Fact]
public void Closure_CapturesVariable()
{
    var source = @"
        fun makeCounter(): () -> Int {
            var count = 0
            return { count += 1; count }
        }
        fun main() {
            val counter = makeCounter()
            println(counter())
            println(counter())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("1\n2\n", output);
}

[Fact]
public void FunctionReference_TopLevel()
{
    var source = @"
        fun isEven(n: Int) = n % 2 == 0
        fun main() {
            val evens = listOf(1, 2, 3, 4).filter(::isEven)
            println(evens)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Contains("[2, 4]", output);
}

[Fact]
public void TrailingLambda_Syntax()
{
    var source = @"
        fun repeat(times: Int, action: () -> Unit) {
            for (i in 1..times) action()
        }
        fun main() {
            repeat(3) { print(""x"") }
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("xxx", output);
}
```

## Error Messages

```
error[E0100]: Cannot use 'it' in lambda with multiple parameters
  --> src/main.silk:2:20
   |
 2 |     val f = { a, b -> it + 1 }
   |                       ^^
   |
   = help: use explicit parameter names: { a, b -> a + b }

error[E0101]: Type mismatch: expected (Int) -> String, found (Int) -> Int
  --> src/main.silk:3:15
   |
 3 |     val f: (Int) -> String = { it * 2 }
   |                              ^^^^^^^^^

error[E0102]: Cannot infer type for lambda parameter 'x'
  --> src/main.silk:2:15
   |
 2 |     val f = { x -> x + 1 }
   |               ^
   |
   = help: add explicit type: { x: Int -> x + 1 }
```

## Deliverables

1. Lambda expression support
2. Function types `(A) -> B`
3. Implicit `it` parameter
4. Higher-order functions
5. Closure capturing (val and var)
6. Function references (::)
7. Trailing lambda syntax

## Notes

- Use `System.Func`/`System.Action` for .NET interop
- Capture analysis: val = copy, var = box in closure class
- Consider lambda inlining optimization (M14)
- SAM conversion: treat interface as function type
