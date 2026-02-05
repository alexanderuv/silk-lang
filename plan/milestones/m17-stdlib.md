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
  - [ ] Set literals `Set([1, 2, 3])`
  - [ ] Map literals `["key": value]`
  - [ ] `arrayOf()`, typed arrays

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
  - [ ] `ToList`, `ToSet`, `ToMap`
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
  - [ ] `toInt`, `toDouble`, `toBooleanOrNull`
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
  - [ ] `print`, `println`
  - [ ] `readLine`
  - [ ] `File.readText`, `File.writeText`
  - [ ] `File.readLines`, `File.useLines`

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
let list = [1, 2, 3]
var mutable: List<String> = []
let set = Set(["a", "b", "c"])
let map = ["key": "value", "foo": "bar"]

// Collection operations
let numbers = (1...100).ToList()

val result = numbers
    .filter { it % 2 == 0 }
    .map { it * 2 }
    .take(10)
    .sorted()

val sum = numbers.fold(0) { acc, n -> acc + n }
val max = numbers.maxOrNull()
val grouped = numbers.groupBy { it % 10 }

// Scope functions
val length = "hello".let { it.length }

val user = User().apply {
    name = "Alice"
    email = "alice@example.com"
}

val result = StringBuilder().run {
    append("Hello, ")
    append("World!")
    toString()
}

with(config) {
    validate()
    save()
}

processUser(user.also { println("Processing: $it") })

val positive = value.takeIf { it > 0 }
val nonEmpty = list.takeUnless { it.isEmpty() }

// Nullable handling with scope functions
val name = user?.name?.let { processName(it) } ?: "default"

// String utilities
val input = "  Hello World  "
val trimmed = input.trim()
val words = input.split(" ")
val upper = input.uppercase()

val number = "42".toIntOrNull() ?: 0

"hello".run {
    println(uppercase())
    println(reversed())
}

// Preconditions
fun divide(a: Int, b: Int): Int {
    require(b != 0) { "Divisor cannot be zero" }
    return a / b
}

fun process(data: Data?) {
    val validated = requireNotNull(data) { "Data is required" }
    check(validated.isValid) { "Data must be valid" }
}

fun notYet(): Nothing {
    TODO("Implement this feature")
}

// I/O
fun main() {
    print("Enter name: ")
    val name = readLine() ?: "Anonymous"
    println("Hello, $name!")
}

// File I/O
val content = File("data.txt").readText()
File("output.txt").writeText("Hello!")

File("large.txt").useLines { lines ->
    lines.filter { it.isNotBlank() }
         .forEach { println(it) }
}

// Numeric utilities
val clamped = value.coerceIn(0, 100)
val atLeast = value.coerceAtLeast(0)

for (i in 10 downTo 1) {
    println(i)
}

for (i in 0 until 10) {  // 0..9
    println(i)
}

// Timing
val elapsed = measureTimeMillis {
    heavyComputation()
}
println("Took ${elapsed}ms")

// Repeat
repeat(5) {
    println("Hello!")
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

```kotlin
// Decision tree
val result = obj?.let { }         // Transform nullable
val result = obj.run { }          // Config + compute
with(obj) { }                     // Group calls on obj
obj.apply { }                     // Configure obj
obj.also { }                      // Side effect, keep obj
```

## Implementation Notes

```silk
// Scope function implementations
func<T, R> T.Let(block: (T) -> R): R = block(self)

func<T, R> T.Run(block: T.() -> R): R = block()

func<T, R> With(receiver: T, block: T.() -> R): R = receiver.block()

func<T> T.Apply(block: T.() -> Unit): T {
    block()
    return self
}

func<T> T.Also(block: (T) -> Unit): T {
    block(self)
    return self
}

func<T> T.TakeIf(predicate: (T) -> Boolean): T? =
    if predicate(self) { self } else { null }

func<T> T.TakeUnless(predicate: (T) -> Boolean): T? =
    if !predicate(self) { self } else { null }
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
        fun main() {
            val result = listOf(1, 2, 3, 4, 5)
                .filter { it % 2 == 0 }
                .map { it * 10 }
            println(result)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("[20, 40]\n", output);
}

[Fact]
public void ScopeFunctions_Let()
{
    var source = @"
        fun main() {
            val result = ""hello"".let { it.length }
            println(result)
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
        fun main() {
            val c = Config().apply {
                host = ""localhost""
                port = 8080
            }
            println(""${c.host}:${c.port}"")
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("localhost:8080\n", output);
}

[Fact]
public void Preconditions_RequireThrows()
{
    var source = @"
        fun test(x: Int) { require(x > 0) { ""Must be positive"" } }
        fun main() { test(-1) }
    ";
    Assert.Throws<ArgumentException>(() => CompileAndRun(source));
}

[Fact]
public void String_Extensions()
{
    var source = @"
        fun main() {
            println(""  hello  "".trim())
            println(""hello"".uppercase())
            println(""42"".toIntOrNull())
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
