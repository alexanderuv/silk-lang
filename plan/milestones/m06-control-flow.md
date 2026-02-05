# Milestone 6: Control Flow Expressions

**Duration**: Weeks 11-12
**Status**: Not Started
**Dependencies**: M5 (Classes)

## Objectives

1. Implement if/else as expressions
2. Implement when expressions (pattern matching)
3. Implement loops (while, for)
4. Add break/continue support

## Tasks

### Week 11: If and When Expressions

- [ ] Implement if expression
  - [ ] Parse if/else as expression
  - [ ] Type check: both branches must be compatible
  - [ ] If without else: returns Unit (statement context)
  - [ ] Emit as conditional IL

- [ ] Implement when expression
  - [ ] Parse when syntax (with and without subject)
  - [ ] Bind when entries
  - [ ] Type check: all branches compatible
  - [ ] Require else for non-exhaustive when

- [ ] When conditions
  - [ ] Literal matching: `1 -> ...`
  - [ ] Multiple values: `1, 2, 3 -> ...`
  - [ ] Range checking: `in 1..10 -> ...`
  - [ ] Type checking: `is String -> ...`
  - [ ] Boolean guards: `x > 0 -> ...`
  - [ ] Else clause: `else -> ...`

- [ ] When with subject
  - [ ] `when (x) { ... }` syntax
  - [ ] Subject used in conditions
  - [ ] Smart cast after type check (basic, expand in M9)

- [ ] IL emission for conditionals
  - [ ] If: `brfalse`, `br`
  - [ ] When: chain of branches or switch

### Week 12: Loops

- [ ] Implement while loop
  - [ ] Parse while statement
  - [ ] Bind condition (must be Boolean)
  - [ ] Bind body
  - [ ] Emit loop IL

- [ ] Implement for loop
  - [ ] Parse `for (x in collection)` syntax
  - [ ] Bind iteration variable
  - [ ] Bind iterable expression
  - [ ] Support ranges: `1..10`, `1 until 10`

- [ ] Implement ranges
  - [ ] `..` operator (inclusive)
  - [ ] `until` / `..<` (exclusive end)
  - [ ] `downTo` for reverse
  - [ ] `step` for increment

- [ ] Implement break/continue
  - [ ] Parse break/continue statements
  - [ ] Track loop context in binder
  - [ ] Error if used outside loop
  - [ ] Emit IL jumps

- [ ] Labeled loops (optional)
  - [ ] `loop@ for (...)` syntax
  - [ ] `break@loop`, `continue@loop`

## Supported Syntax (This Milestone)

```kotlin
// If expression
fun abs(x: Int): Int = if (x >= 0) x else -x

fun describe(x: Int): String {
    return if (x == 0) {
        "zero"
    } else if (x > 0) {
        "positive"
    } else {
        "negative"
    }
}

// When expression
fun gradeToLetter(grade: Int): String = when {
    grade >= 90 -> "A"
    grade >= 80 -> "B"
    grade >= 70 -> "C"
    grade >= 60 -> "D"
    else -> "F"
}

fun describe(obj: Any): String = when (obj) {
    1 -> "One"
    "Hello" -> "Greeting"
    is String -> "Some string"
    in 1..10 -> "Small number"
    else -> "Unknown"
}

// While loop
fun countDown(from: Int) {
    var n = from
    while (n > 0) {
        println(n)
        n = n - 1
    }
}

// For loop with range
fun sumTo(n: Int): Int {
    var sum = 0
    for (i in 1..n) {
        sum = sum + i
    }
    return sum
}

// Range variations
fun rangeExamples() {
    for (i in 1..5) { }        // 1, 2, 3, 4, 5
    for (i in 1 until 5) { }   // 1, 2, 3, 4
    for (i in 5 downTo 1) { }  // 5, 4, 3, 2, 1
    for (i in 1..10 step 2) { } // 1, 3, 5, 7, 9
}

// Break and continue
fun findFirst(items: List<Int>, target: Int): Int {
    var result = -1
    for (i in 0 until items.size) {
        if (items[i] == target) {
            result = i
            break
        }
    }
    return result
}

fun sumPositives(items: List<Int>): Int {
    var sum = 0
    for (item in items) {
        if (item < 0) continue
        sum = sum + item
    }
    return sum
}
```

## IL Emission

### If Expression
```il
// if (x > 0) 1 else -1
ldloc.0        // load x
ldc.i4.0       // load 0
bgt IL_TRUE    // branch if greater
ldc.i4.m1      // load -1 (else branch)
br IL_END
IL_TRUE:
ldc.i4.1       // load 1 (then branch)
IL_END:
// result on stack
```

### While Loop
```il
// while (x > 0) { x = x - 1 }
IL_LOOP:
ldloc.0        // load x
ldc.i4.0       // load 0
ble IL_END     // if x <= 0, exit
ldloc.0        // load x
ldc.i4.1       // load 1
sub            // subtract
stloc.0        // store x
br IL_LOOP     // repeat
IL_END:
```

### For Loop (Range)
```il
// for (i in 1..5) { println(i) }
ldc.i4.1
stloc.0        // i = 1
IL_LOOP:
ldloc.0        // load i
ldc.i4.5       // load 5
bgt IL_END     // if i > 5, exit
ldloc.0        // load i for println
call void System.Console::WriteLine(int32)
ldloc.0        // load i
ldc.i4.1       // load 1
add            // i + 1
stloc.0        // store i
br IL_LOOP
IL_END:
```

## Type Rules for Control Flow

| Expression | Type |
|------------|------|
| `if (c) a else b` | Common supertype of a and b |
| `if (c) a` (no else) | Unit |
| `when { ... }` | Common supertype of all branches |
| `while (c) body` | Unit |
| `for (x in r) body` | Unit |

## Acceptance Criteria

- [ ] If/else works as expression (returns value)
- [ ] When expression covers all patterns
- [ ] When requires else unless exhaustive
- [ ] For loops work with ranges
- [ ] While loops work correctly
- [ ] Break/continue function in loops
- [ ] Nested control flow works

## Test Plan

```csharp
[Fact]
public void If_Expression_ReturnsValue()
{
    var source = @"
        fun main() {
            val x = if (true) 1 else 2
            println(x)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("1\n", output);
}

[Fact]
public void When_Expression_MatchesCorrectBranch()
{
    var source = @"
        fun describe(x: Int): String = when {
            x < 0 -> ""negative""
            x == 0 -> ""zero""
            else -> ""positive""
        }
        fun main() {
            println(describe(-5))
            println(describe(0))
            println(describe(10))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("negative\nzero\npositive\n", output);
}

[Fact]
public void For_Range_Iterates()
{
    var source = @"
        fun main() {
            var sum = 0
            for (i in 1..5) {
                sum = sum + i
            }
            println(sum)  // 1+2+3+4+5 = 15
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("15\n", output);
}

[Fact]
public void While_Loop_Executes()
{
    var source = @"
        fun main() {
            var x = 3
            while (x > 0) {
                println(x)
                x = x - 1
            }
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("3\n2\n1\n", output);
}

[Fact]
public void Break_ExitsLoop()
{
    var source = @"
        fun main() {
            for (i in 1..10) {
                if (i == 4) break
                println(i)
            }
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("1\n2\n3\n", output);
}
```

## Error Messages

```
error[E0030]: 'when' expression must be exhaustive
  --> src/main.silk:2:5
   |
 2 |     when (x) {
   |     ^^^^
   |
   = help: add an 'else' branch or cover all cases

error[E0031]: 'if' used as expression requires 'else' branch
  --> src/main.silk:3:10
   |
 3 |     val x = if (cond) 1
   |             ^^^^^^^^^^^
   |
   = help: add 'else' with a value: if (cond) 1 else 0

error[E0032]: 'break' is not allowed outside a loop
  --> src/main.silk:5:5
   |
 5 |     break
   |     ^^^^^
```

## Deliverables

1. If/else expressions
2. When expressions with pattern matching
3. While loops
4. For loops with ranges
5. Break/continue statements
6. Proper type inference for control flow

## Notes

- If used as statement (no value needed) → emit pop if needed
- When may compile to switch IL for dense int cases
- Range expressions need `IntRange` type (or inline expansion)
- Consider `IntProgression` for step/downTo
