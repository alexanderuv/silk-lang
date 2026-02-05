# Milestone 14: Lambdas & Higher-Order Functions

**Duration**: Weeks 27-28
**Status**: Not Started
**Dependencies**: M13 (Generics)

## Objectives

1. Implement lambda expressions
2. Add function types
3. Support higher-order functions
4. Implement closures

## Tasks

### Week 27: Lambdas & Function Types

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

### Week 28: Closures & Advanced

- [ ] Implement closure analysis
  - [ ] Track captured variables
  - [ ] let capture: by letue
  - [ ] var capture: by reference
  - [ ] `this` capture in lambdas

- [ ] Generate closure classes
  - [ ] Capture fields
  - [ ] Invoke method
  - [ ] Constructor with captured letues

- [ ] Optimize simple cases
  - [ ] Non-capturing lambda: singleton
  - [ ] Simple capture: inline if possible

- [ ] Implement function references
  - [ ] **NOTE**: Add `::` syntax to grammar (silk.ebnf) first
  - [ ] `::FunctionName` - top-level
  - [ ] `instance::Method` - bound
  - [ ] `Type::Method` - unbound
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
let add: (Int, Int) -> Int = { a, b -> a + b }
let square: (Int) -> Int = { x -> x * x }
let greet: () -> String = { "Hello!" }

// Implicit 'it' parameter
let double: (Int) -> Int = { it * 2 }
let isEven: (Int) -> Boolean = { it % 2 == 0 }

// Type inference
let numbers = [1, 2, 3, 4, 5]
let doubled = numbers.Map { it * 2 }
let filtered = numbers.Filter { it > 2 }

// Higher-order functions
func <T, R> Transform(letue: T, fn: (T) -> R): R = fn(letue)

func Operate(a: Int, b: Int, op: (Int, Int) -> Int): Int = op(a, b)

func Main() {
    Print(Transform(5) { it * 2 })         // 10
    Print(Operate(3, 4) { x, y -> x + y }) // 7
}

// Returning functions
func Multiplier(factor: Int): (Int) -> Int {
    return { it * factor }
}

func Main() {
    let triple = Multiplier(3)
    Print(triple(5))  // 15
}

// Closure capturing
func Counter(): () -> Int {
    var count = 0
    return {
        count += 1
        count
    }
}

func Main() {
    let next = Counter()
    Print(next())  // 1
    Print(next())  // 2
    Print(next())  // 3
}

// Trailing lambda syntax
func Main() {
    // Trailing lambda
    numbers.ForEach { Print(it) }

    // Multiple lambdas: only last can trail
    numbers.Fold(0) { acc, x -> acc + x }

    // Parens optional if only param is lambda
    Run { Print("Hello") }
}

// Function references
// NOTE: The :: syntax for function references is not yet in the grammar (silk.ebnf).
// This syntax needs to be added to the grammar before implementation.
func IsPositive(n: Int): Boolean = n > 0

func Main() {
    // Function reference (syntax TBD - :: not in grammar)
    let filtered = numbers.Filter(::IsPositive)

    // Constructor reference (syntax TBD - :: not in grammar)
    let strings = numbers.Map(::String)

    // Bound reference (syntax TBD - :: not in grammar)
    let str = "hello"
    let upper = str::Uppercase
    Print(upper())  // HELLO

    // Unbound reference (syntax TBD - :: not in grammar)
    let lengths = ["a", "bb", "ccc"].Map(String::Length)
}

// Lambdas with receiver (for stdlib)
func StringBuilder.BuildString(block: StringBuilder.() -> Unit): String {
    block()
    return ToString()
}

func Main() {
    let result = StringBuilder().BuildString {
        Append("Hello, ")
        Append("World!")
    }
    Print(result)  // "Hello, World!"
}

// SAM conversion (if target is interface with single abstract method)
interface Runnable {
    func Run()
}

func Execute(r: Runnable) { r.Run() }

func Main() {
    Execute { Print("Running!") }  // Lambda converted to Runnable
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
// ::IsPositive
ldftn bool Program::IsPositive(int32)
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
        func Main() {
            let add = { a: Int, b: Int -> a + b }
            Print(add(2, 3))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("5\n", output);
}

[Fact]
public void Lambda_ImplicitIt()
{
    var source = @"
        func Main() {
            let double = { it: Int -> it * 2 }  // explicit for test
            Print([1, 2, 3].Map { it * 2 })
        }
    ";
    var output = CompileAndRun(source);
    Assert.Contains("[2, 4, 6]", output);
}

[Fact]
public void Closure_CapturesVariable()
{
    var source = @"
        func MakeCounter(): () -> Int {
            var count = 0
            return { count += 1; count }
        }
        func Main() {
            let counter = MakeCounter()
            Print(counter())
            Print(counter())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("1\n2\n", output);
}

[Fact]
public void FunctionReference_TopLevel()
{
    // NOTE: :: syntax for function references not yet in grammar
    var source = @"
        func IsEven(n: Int) = n % 2 == 0
        func Main() {
            let evens = [1, 2, 3, 4].Filter(::IsEven)
            Print(evens)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Contains("[2, 4]", output);
}

[Fact]
public void TrailingLambda_Syntax()
{
    var source = @"
        func Repeat(times: Int, action: () -> Unit) {
            for (i in 1...times) action()
        }
        func Main() {
            Repeat(3) { print(""x"") }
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
 2 |     let f = { a, b -> it + 1 }
   |                       ^^
   |
   = help: use explicit parameter names: { a, b -> a + b }

error[E0101]: Type mismatch: expected (Int) -> String, found (Int) -> Int
  --> src/main.silk:3:15
   |
 3 |     let f: (Int) -> String = { it * 2 }
   |                              ^^^^^^^^^

error[E0102]: Cannot infer type for lambda parameter 'x'
  --> src/main.silk:2:15
   |
 2 |     let f = { x -> x + 1 }
   |               ^
   |
   = help: add explicit type: { x: Int -> x + 1 }
```

## Deliverables

1. Lambda expression support
2. Function types `(A) -> B`
3. Implicit `it` parameter
4. Higher-order functions
5. Closure capturing (let and var)
6. Function references (::)
7. Trailing lambda syntax

## Notes

- Use `System.Func`/`System.Action` for .NET interop
- Capture analysis: let = copy, var = box in closure class
- Consider lambda inlining optimization (M14)
- SAM conversion: treat interface as function type
