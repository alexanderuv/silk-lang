# Milestone 7: Advanced Functions

**Duration**: Weeks 13-14
**Status**: Not Started
**Dependencies**: M6 (Control Flow)

## Objectives

1. Implement method overloading
2. Add default and labeled parameters
3. Support local functions
4. Implement vararg parameters

## Tasks

### Week 13: Overloading & Parameters

- [ ] Implement method overloading
  - [ ] Multiple functions with same name
  - [ ] Overload resolution by arity
  - [ ] Overload resolution by types
  - [ ] Ambiguity detection and errors

- [ ] Implement default parameter values
  - [ ] Parse default values in parameters
  - [ ] Bind default value expressions
  - [ ] Generate overloads or use `[Optional]`
  - [ ] Evaluate defaults at call site

- [ ] Implement labeled arguments
  - [ ] Parse `label: value` in call arguments
  - [ ] Match labeled args to parameters
  - [ ] Allow mixing positional and labeled
  - [ ] Reorder at call site during lowering

- [ ] Update overload resolution
  - [ ] Account for default parameters
  - [ ] Labeled argument specificity
  - [ ] Error on ambiguous calls

### Week 14: Local Functions & Varargs

- [ ] Implement local functions
  - [ ] Parse function inside function body
  - [ ] Create nested scope
  - [ ] Capture outer variables (closures)
  - [ ] Emit as private method or lambda

- [ ] Implement closure analysis
  - [ ] Track captured variables
  - [ ] Determine capture by value vs reference
  - [ ] Generate closure class if needed

- [ ] Implement single-expression functions
  - [ ] Parse `fun f() = expr` syntax
  - [ ] Infer return type from expression
  - [ ] Emit as regular function body

- [ ] Implement vararg parameters
  - [ ] Parse `vararg` modifier
  - [ ] Single vararg per function (last position)
  - [ ] Caller: pack arguments into array
  - [ ] Emit as `params` array in IL

- [ ] Implement spread operator
  - [ ] Parse `*array` in call arguments
  - [ ] Spread array into vararg parameter
  - [ ] Combine spread with regular args

## Supported Syntax (This Milestone)

```kotlin
// Method overloading
fun greet() {
    println("Hello!")
}

fun greet(name: String) {
    println("Hello, $name!")
}

fun greet(name: String, times: Int) {
    for (i in 1..times) {
        println("Hello, $name!")
    }
}

// Default parameters
fun createUser(
    name: String,
    age: Int = 0,
    email: String = ""
): User {
    return User(name, age, email)
}

// Labeled arguments
fun main() {
    createUser("Alice")
    createUser("Bob", age: 25)
    createUser(name: "Charlie", email: "c@test.com")
    createUser("Dave", email: "d@test.com", age: 30)
}

// Single-expression functions
fun double(x: Int) = x * 2
fun isEven(x: Int) = x % 2 == 0

// Local functions
fun processData(items: List<Int>): Int {
    fun isValid(item: Int): Boolean {
        return item > 0 && item < 100
    }

    var sum = 0
    for (item in items) {
        if (isValid(item)) {
            sum = sum + item
        }
    }
    return sum
}

// Local function with closure
fun counter(): () -> Int {
    var count = 0
    fun increment(): Int {
        count = count + 1
        return count
    }
    return ::increment  // function reference (future)
}

// Vararg parameters
fun sum(vararg numbers: Int): Int {
    var total = 0
    for (n in numbers) {
        total = total + n
    }
    return total
}

fun main() {
    println(sum(1, 2, 3))        // 6
    println(sum(1, 2, 3, 4, 5))  // 15

    val arr = intArrayOf(1, 2, 3)
    println(sum(*arr))           // spread operator
    println(sum(0, *arr, 4))     // mixed
}
```

## Overload Resolution Rules

1. **Arity match**: Filter by number of arguments (considering defaults)
2. **Type match**: Filter by argument type compatibility
3. **Specificity**: Prefer more specific types (Int over Any)
4. **Labeled args**: Labeled arguments must match parameter labels
5. **Ambiguity**: Error if multiple candidates remain

```kotlin
fun test(x: Int) { }
fun test(x: Int, y: Int) { }
fun test(x: Int, y: Int = 0) { }

test(1)       // Ambiguous between #1 and #3
test(1, 2)    // Ambiguous between #2 and #3
```

## IL Emission

### Default Parameters (Strategy 1: Overloads)
```csharp
// fun greet(name: String, greeting: String = "Hello")
// Generates:
void greet(string name) => greet(name, "Hello");
void greet(string name, string greeting) { ... }
```

### Default Parameters (Strategy 2: Optional)
```il
.method public static void greet(
    string name,
    [opt] string greeting) cil managed
{
    .param [2] = "Hello"
    // body
}
```

### Vararg
```il
// fun sum(vararg numbers: Int)
.method public static int32 sum(int32[] numbers) cil managed
{
    .param [1]
    .custom instance void [System.Runtime]System.ParamArrayAttribute::.ctor()
    // body iterates over array
}
```

## Acceptance Criteria

- [ ] Overloaded methods resolve correctly
- [ ] Default parameters work at call sites
- [ ] Labeled arguments allow any order
- [ ] Mixed positional/labeled arguments work
- [ ] Local functions can access outer scope
- [ ] Vararg accepts variable argument count
- [ ] Spread operator unpacks arrays

## Test Plan

```csharp
[Fact]
public void Overload_SelectsByArity()
{
    var source = @"
        fun test(): String = ""zero""
        fun test(x: Int): String = ""one""
        fun main() {
            println(test())
            println(test(1))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("zero\none\n", output);
}

[Fact]
public void DefaultParams_UsedWhenOmitted()
{
    var source = @"
        fun greet(name: String, greeting: String = ""Hello""): String =
            greeting + "", "" + name
        fun main() {
            println(greet(""World""))
            println(greet(""World"", ""Hi""))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Hello, World\nHi, World\n", output);
}

[Fact]
public void LabeledArgs_AllowReordering()
{
    var source = @"
        fun format(a: Int, b: Int, c: Int): String = ""$a-$b-$c""
        fun main() {
            println(format(c: 3, a: 1, b: 2))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("1-2-3\n", output);
}

[Fact]
public void LocalFunction_CapturesVariable()
{
    var source = @"
        fun main() {
            var counter = 0
            fun increment() { counter = counter + 1 }
            increment()
            increment()
            println(counter)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("2\n", output);
}

[Fact]
public void Vararg_AcceptsMultipleArgs()
{
    var source = @"
        fun sum(vararg nums: Int): Int {
            var total = 0
            for (n in nums) { total = total + n }
            return total
        }
        fun main() {
            println(sum(1, 2, 3, 4, 5))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("15\n", output);
}
```

## Error Messages

```
error[E0040]: Ambiguous overload for 'test'
  --> src/main.silk:8:5
   |
 8 |     test(1)
   |     ^^^^^^^
   |
   = note: candidates:
           fun test(x: Int)
           fun test(x: Int, y: Int = 0)
   = help: use labeled arguments to disambiguate

error[E0041]: No matching function for call test(String, Int)
  --> src/main.silk:5:5
   |
 5 |     test("hello", 42)
   |     ^^^^^^^^^^^^^^^^^
   |
   = note: available overloads:
           fun test(x: Int)
           fun test(x: Int, y: Int)

error[E0042]: Unknown parameter name 'z' in function 'format'
  --> src/main.silk:3:12
   |
 3 |     format(z: 1)
   |            ^
   |
   = help: available parameters: a, b, c
```

## Deliverables

1. Method overloading with resolution
2. Default parameter values
3. Labeled argument support
4. Local functions with closures
5. Single-expression function syntax
6. Vararg parameters with spread

## Notes

- C# interop: default params via `[Optional]` + `[DefaultParameterValue]`
- Local functions: consider inlining simple cases
- Closure classes: generate `<>c__DisplayClass` style
- Vararg position: must be last, only one allowed
