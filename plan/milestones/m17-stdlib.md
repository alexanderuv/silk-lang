# Milestone 17: Standard Library

**Duration**: Weeks 33-34
**Status**: Not Started
**Dependencies**: M16 (.NET Interop)

## Objectives

1. Implement collection extensions
2. Add scope functions (let, run, apply, also, with)
3. Implement preconditions and utilities
4. Provide string and I/O helpers

## Tasks

### Week 33: Collections & Scope Functions

- [ ] Collection literals
  - [ ] List literals `[1, 2, 3]`
  - [ ] Dictionary literals `["key": value]`
  - [ ] `ExpressibleByArrayLiteral` protocol (like Swift)
    - [ ] `let list: List<Int> = [1, 2, 3]`
    - [ ] `let set: Set<Int> = [1, 2, 3]`
    - [ ] `let array: Array<Int> = [1, 2, 3]`
  - [ ] `ExpressibleByDictionaryLiteral` protocol
    - [ ] `let dict: Dictionary<String, Int> = ["a": 1]`

- [ ] Collection transformations
  - [ ] `map`, `flatMap`, `mapNotNull`
  - [ ] `filter`, `filterNot`, `filterNotNull`
  - [ ] `take`, `drop`, `takeLast`, `dropLast`
  - [ ] `sorted`, `sortedBy`, `sortedDescending`
  - [ ] `distinct`, `distinctBy`
  - [ ] `reversed`, `shuffled`

- [ ] Collection aggregations
  - [ ] `fold`, `reduce`, `scan`
  - [ ] `sum`, `sumOf`, `average`
  - [ ] `count`, `maxOrNull`, `minOrNull`
  - [ ] `first`, `last`, `single` (and OrNull variants)
  - [ ] `any`, `all`, `none`

- [ ] Collection conversions
  - [ ] `ToList`, `ToSet`, `ToDictionary`
  - [ ] `associate`, `associateBy`, `associateWith`
  - [ ] `groupBy`, `partition`

- [ ] Scope functions
  - [ ] `let` - transform with it
  - [ ] `run` - transform with this
  - [ ] `with` - receiver function
  - [ ] `apply` - configure and return this
  - [ ] `also` - side effect and return this
  - [ ] `takeIf`, `takeUnless`

### Week 34: Utilities & I/O

- [ ] String extensions
  - [ ] `trim`, `trimStart`, `trimEnd`
  - [ ] `split`, `lines`
  - [ ] `replace`, `replaceFirst`
  - [ ] `startsWith`, `endsWith`, `contains`
  - [ ] `uppercase`, `lowercase`, `capitalize`
  - [ ] `isBlank`, `isEmpty`, `isNotBlank`, `isNotEmpty`
  - [ ] `toInt`, `toDouble`, `toBoolOrNull`
  - [ ] `padStart`, `padEnd`
  - [ ] `repeat`

- [ ] Preconditions
  - [ ] `require(condition)` - IllegalArgumentException
  - [ ] `requireNotNull(value)` - IllegalArgumentException
  - [ ] `check(condition)` - IllegalStateException
  - [ ] `checkNotNull(value)` - IllegalStateException
  - [ ] `error(message)` - IllegalStateException

- [ ] Type utilities
  - [ ] `TODO(message)` - NotImplementedError
  - [ ] `run { }` - execute block
  - [ ] `repeat(n) { }` - repeat n times
  - [ ] `lazy { }` - lazy initialization

- [ ] I/O utilities
  - [ ] `Print`
  - [ ] `ReadLine`
  - [ ] `File.ReadText`, `File.WriteText`
  - [ ] `File.ReadLines`, `File.UseLines`

- [ ] Numeric utilities
  - [ ] `coerceIn`, `coerceAtLeast`, `coerceAtMost`
  - [ ] `Int.until` (range exclusive)
  - [ ] `Int.downTo` (reverse range)
  - [ ] `IntRange`, `LongRange`

- [ ] Time utilities (basic)
  - [ ] `measureTimeMillis { }`
  - [ ] `measureTime { }`

## Supported Syntax (This Milestone)

```silk
// Collection creation
let list = [1, 2, 3]                        // List<Int> inferred
var mutable: List<String> = []              // Empty list
let set: Set<Int> = [1, 2, 3]               // Set via ExpressibleByArrayLiteral
let dict = ["key": "value", "foo": "bar"]   // Dictionary<String, String> inferred

// Collection operations
let numbers = (1...100).ToList()

let result = numbers
    .Filter { it % 2 == 0 }
    .Map { it * 2 }
    .Take(10)
    .Sorted()

let sum = numbers.Fold(0) { acc, n -> acc + n }
let max = numbers.MaxOrNull()
let grouped = numbers.GroupBy { it % 10 }

// Scope functions
let length = "hello".Let { it.Length }

let user = User().Apply {
    name = "Alice"
    email = "alice@example.com"
}

let result = StringBuilder().Run {
    Append("Hello, ")
    Append("World!")
    ToString()
}

With(config) {
    Validate()
    Save()
}

ProcessUser(user.Also { Print("Processing: $it") })

let positive = value.TakeIf { it > 0 }
let nonEmpty = list.TakeUnless { it.IsEmpty() }

// Nullable handling with scope functions
let name = user?.name?.Let { ProcessName(it) } ?: "default"

// String utilities
let input = "  Hello World  "
let trimmed = input.Trim()
let words = input.Split(" ")
let upper = input.Uppercase()

let number = "42".ToIntOrNull() ?: 0

"hello".Run {
    Print(Uppercase())
    Print(Reversed())
}

// Preconditions
func Divide(a: Int, b: Int): Int {
    Require(b != 0) { "Divisor cannot be zero" }
    return a / b
}

func Process(data: Data?) {
    let validated = RequireNotNull(data) { "Data is required" }
    Check(validated.isValid) { "Data must be valid" }
}

func NotYet(): Nothing {
    TODO("Implement this feature")
}

// I/O
func Main() {
    Print("Enter name: ")
    let name = ReadLine() ?: "Anonymous"
    Print("Hello, $name!")
}

// File I/O
let content = File("data.txt").ReadText()
File("output.txt").WriteText("Hello!")

File("large.txt").UseLines { lines ->
    lines.Filter { it.IsNotBlank() }
         .ForEach { Print(it) }
}

// Numeric utilities
let clamped = value.CoerceIn(0, 100)
let atLeast = value.CoerceAtLeast(0)

for i in 10.DownTo(1) {
    Print(i)
}

for i in 0.Until(10) {  // 0..9
    Print(i)
}

// Timing
let elapsed = MeasureTimeMillis {
    HeavyComputation()
}
Print("Took ${elapsed}ms")

// Repeat
Repeat(5) {
    Print("Hello!")
}
```

## Scope Function Reference

| Function | Object ref | Return | Use case |
|----------|------------|--------|----------|
| `let` | `it` | Lambda result | Transform nullable |
| `run` | `this` | Lambda result | Object config + compute |
| `with` | `this` | Lambda result | Grouping calls |
| `apply` | `this` | Context object | Object configuration |
| `also` | `it` | Context object | Side effects |

```silk
// Decision tree
let result = obj?.Let { }         // Transform nullable
let result = obj.Run { }          // Config + compute
With(obj) { }                     // Group calls on obj
obj.Apply { }                     // Configure obj
obj.Also { }                      // Side effect, keep obj
```

## Implementation Notes

```silk
// Scope function implementations using extension blocks
extension<T> T {
    func Let<R>(block: (T) -> R): R = block(self)

    func Run<R>(block: T.() -> R): R = block()

    func Apply(block: T.() -> Unit): T {
        block()
        return self
    }

    func Also(block: (T) -> Unit): T {
        block(self)
        return self
    }

    func TakeIf(predicate: (T) -> Bool): T? =
        if predicate(self) { self } else { null }

    func TakeUnless(predicate: (T) -> Bool): T? =
        if !predicate(self) { self } else { null }
}

// Standalone function (not an extension)
func With<T, R>(receiver: T, block: T.() -> R): R = receiver.block()
```

## Acceptance Criteria

- [ ] All collection functions work as expected
- [ ] Scope functions chain correctly
- [ ] Preconditions throw correct exceptions
- [ ] String extensions comprehensive
- [ ] I/O utilities work
- [ ] Compatible with .NET collections
- [ ] Performance comparable to direct calls

## Test Plan

```csharp
[Fact]
public void Collections_MapFilter()
{
    var source = @"
        func Main() {
            let result = [1, 2, 3, 4, 5]
                .Filter { it % 2 == 0 }
                .Map { it * 10 }
            Print(result)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("[20, 40]\n", output);
}

[Fact]
public void ScopeFunctions_Let()
{
    var source = @"
        func Main() {
            let result = ""hello"".Let { it.Length }
            Print(result)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("5\n", output);
}

[Fact]
public void ScopeFunctions_Apply()
{
    var source = @"
        class Config { var host = """"; var port = 0 }
        func Main() {
            let c = Config().Apply {
                host = ""localhost""
                port = 8080
            }
            Print(""${c.host}:${c.port}"")
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("localhost:8080\n", output);
}

[Fact]
public void Preconditions_RequireThrows()
{
    var source = @"
        func Test(x: Int) { Require(x > 0) { ""Must be positive"" } }
        func Main() { Test(-1) }
    ";
    Assert.Throws<ArgumentException>(() => CompileAndRun(source));
}

[Fact]
public void String_Extensions()
{
    var source = @"
        func Main() {
            Print(""  hello  "".Trim())
            Print(""hello"".Uppercase())
            Print(""42"".ToIntOrNull())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("hello\nHELLO\n42\n", output);
}
```

## Project Structure

```
Silk.Stdlib/
├── Collections/
│   ├── Lists.silk
│   ├── Sets.silk
│   ├── Maps.silk
│   └── Sequences.silk
├── Scope/
│   └── ScopeFunctions.silk
├── Text/
│   └── Strings.silk
├── Preconditions/
│   └── Preconditions.silk
├── IO/
│   └── Console.silk
│   └── Files.silk
├── Ranges/
│   └── Ranges.silk
└── Time/
    └── Timing.silk
```

## Deliverables

1. Collection creation and transformation functions
2. Scope functions (let, run, with, apply, also)
3. Preconditions (require, check, error)
4. String extensions
5. I/O utilities
6. Range utilities
7. Timing utilities

## Notes

- Collection operations should work on `Iterable<T>`
- Consider lazy sequences for large collections
- File I/O wraps .NET `System.IO`
