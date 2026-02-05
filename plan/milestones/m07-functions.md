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
  - [ ] Parse `_` for unlabeled external name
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
  - [ ] Parse `func F() = expr` syntax
  - [ ] Infer return type from expression
  - [ ] Emit as regular function body

- [ ] Implement vararg parameters
  - [ ] Parse `vararg` modifier
  - [ ] Single vararg per function (last position)
  - [ ] Caller: pack arguments into array
  - [ ] Emit as `params` array in IL

## Supported Syntax (This Milestone)

```silk
// Method overloading
func Greet() {
    Print("Hello!")
}

func Greet(name: String) {
    Print("Hello, $name!")
}

func Greet(name: String, times: Int) {
    for i in 1...times {
        Print("Hello, $name!")
    }
}

// Default parameters
func CreateUser(
    name: String,
    age: Int = 0,
    email: String = ""
): User {
    return User(name, age, email)
}

// Labeled arguments (Swift-style with underscore)
func Greet(_ name: String, with greeting: String = "Hello"): String {
    return "$greeting, $name!"
}

func Main() {
    // Unlabeled first arg, labeled second arg
    Print(Greet("Alice"))                    // "Hello, Alice!"
    Print(Greet("Bob", with: "Hi"))          // "Hi, Bob!"
}

// More labeled argument examples
func SendEmail(
    to recipient: String,
    subject: String,
    body: String
) {
    // Implementation
}

func Main() {
    SendEmail(to: "user@example.com", subject: "Hello", body: "Hi there")
}

// Single-expression functions
func Double(x: Int) = x * 2
func IsEven(x: Int) = x % 2 == 0

// Local functions
func ProcessData(items: List<Int>): Int {
    func IsValid(item: Int): Boolean {
        return item > 0 && item < 100
    }

    var sum = 0
    for item in items {
        if IsValid(item) {
            sum = sum + item
        }
    }
    return sum
}

// Local function with closure
func MakeCounter(): () -> Int {
    var count = 0
    func Increment(): Int {
        count = count + 1
        return count
    }
    return Increment
}

// Vararg parameters
func Sum(vararg numbers: Int): Int {
    var total = 0
    for n in numbers {
        total = total + n
    }
    return total
}

func Main() {
    Print(Sum(1, 2, 3))        // 6
    Print(Sum(1, 2, 3, 4, 5))  // 15
}
```

## Parameter Label Rules

| Declaration | Call Site |
|------------|-----------|
| `func F(name: String)` | `F(name: "Alice")` |
| `func F(_ name: String)` | `F("Alice")` |
| `func F(to name: String)` | `F(to: "Alice")` |

```silk
// Internal name vs external label
func Move(from source: Point, to destination: Point) {
    // Use 'source' and 'destination' internally
}

// Called with external labels
Move(from: p1, to: p2)
```

## Overload Resolution Rules

1. **Arity match**: Filter by number of arguments (considering defaults)
2. **Type match**: Filter by argument type compatibility
3. **Specificity**: Prefer more specific types (Int over Any)
4. **Labeled args**: Labeled arguments must match parameter labels
5. **Ambiguity**: Error if multiple candidates remain

```silk
func Test(x: Int) { }
func Test(x: Int, y: Int) { }
func Test(x: Int, y: Int = 0) { }

Test(1)       // Ambiguous between #1 and #3
Test(1, 2)    // Ambiguous between #2 and #3
```

## IL Emission

### Default Parameters (Strategy 1: Overloads)
```csharp
// func Greet(name: String, greeting: String = "Hello")
// Generates:
void Greet(string name) => Greet(name, "Hello");
void Greet(string name, string greeting) { ... }
```

### Default Parameters (Strategy 2: Optional)
```il
.method public static void Greet(
    string name,
    [opt] string greeting) cil managed
{
    .param [2] = "Hello"
    // body
}
```

### Vararg
```il
// func Sum(vararg numbers: Int)
.method public static int32 Sum(int32[] numbers) cil managed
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
- [ ] Underscore label allows unlabeled calls
- [ ] Local functions can access outer scope
- [ ] Vararg accepts variable argument count

## Test Plan

```csharp
[Fact]
public void Overload_SelectsByArity()
{
    var source = @"
        func Test(): String = ""zero""
        func Test(x: Int): String = ""one""
        func Main() {
            Print(Test())
            Print(Test(1))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("zero\none\n", output);
}

[Fact]
public void DefaultParams_UsedWhenOmitted()
{
    var source = @"
        func Greet(_ name: String, with greeting: String = ""Hello""): String =
            ""$greeting, $name!""
        func Main() {
            Print(Greet(""World""))
            Print(Greet(""World"", with: ""Hi""))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Hello, World!\nHi, World!\n", output);
}

[Fact]
public void LabeledArgs_AllowReordering()
{
    var source = @"
        func Format(a: Int, b: Int, c: Int): String = ""$a-$b-$c""
        func Main() {
            Print(Format(c: 3, a: 1, b: 2))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("1-2-3\n", output);
}

[Fact]
public void LocalFunction_CapturesVariable()
{
    var source = @"
        func Main() {
            var counter = 0
            func Increment() { counter = counter + 1 }
            Increment()
            Increment()
            Print(counter)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("2\n", output);
}

[Fact]
public void Vararg_AcceptsMultipleArgs()
{
    var source = @"
        func Sum(vararg nums: Int): Int {
            var total = 0
            for n in nums { total = total + n }
            return total
        }
        func Main() {
            Print(Sum(1, 2, 3, 4, 5))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("15\n", output);
}
```

## Error Messages

```
error[E0040]: Ambiguous overload for 'Test'
  --> src/main.silk:8:5
   |
 8 |     Test(1)
   |     ^^^^^^^
   |
   = note: candidates:
           func Test(x: Int)
           func Test(x: Int, y: Int = 0)
   = help: use labeled arguments to disambiguate

error[E0041]: No matching function for call Test(String, Int)
  --> src/main.silk:5:5
   |
 5 |     Test("hello", 42)
   |     ^^^^^^^^^^^^^^^^^
   |
   = note: available overloads:
           func Test(x: Int)
           func Test(x: Int, y: Int)

error[E0042]: Unknown parameter label 'z' in function 'Format'
  --> src/main.silk:3:12
   |
 3 |     Format(z: 1)
   |            ^
   |
   = help: available parameters: a, b, c
```

## Deliverables

1. Method overloading with resolution
2. Default parameter values
3. Labeled argument support with underscore
4. Local functions with closures
5. Single-expression function syntax
6. Vararg parameters

## Notes

- C# interop: default params via `[Optional]` + `[DefaultParameterValue]`
- Local functions: consider inlining simple cases
- Closure classes: generate `<>c__DisplayClass` style
- Vararg position: must be last, only one allowed
- Label `_` means "no external label required"
