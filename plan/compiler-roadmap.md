# Silk Compiler Implementation Roadmap

**Project**: Silk Language Compiler
**Target**: .NET 8.0+ / .NET Standard 2.1
**Methodology**: Incremental delivery with working compiler at each milestone
**Milestone Duration**: 2 weeks each
**Total Estimated Duration**: 40 weeks (20 milestones)

## Guiding Principles

1. **Always Shippable**: Each milestone produces a working (if limited) compiler
2. **Test-First**: Tests written before implementation per constitution
3. **Vertical Slices**: Features implemented end-to-end (lexer → parser → semantics → codegen)
4. **.NET Interop Early**: Validate IL generation works with .NET ecosystem continuously
5. **Error Messages Matter**: Good diagnostics from the start, not bolted on later

## Architecture Overview

```
┌─────────────────────────────────────────────────────────────────┐
│                        Source Code (.silk)                       │
└─────────────────────────────────────────────────────────────────┘
                                │
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│  LEXER                                                          │
│  - Character stream → Token stream                              │
│  - Handles whitespace, comments, string interpolation           │
└─────────────────────────────────────────────────────────────────┘
                                │
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│  PARSER                                                         │
│  - Token stream → Abstract Syntax Tree (AST)                    │
│  - Recursive descent with Pratt parsing for expressions         │
│  - Error recovery for IDE support                               │
└─────────────────────────────────────────────────────────────────┘
                                │
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│  SEMANTIC ANALYSIS                                              │
│  - Name resolution (scopes, imports)                            │
│  - Type checking and inference                                  │
│  - Null safety analysis                                         │
│  - Smart cast tracking                                          │
│  - Produces Typed AST / HIR                                     │
└─────────────────────────────────────────────────────────────────┘
                                │
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│  LOWERING                                                       │
│  - Desugar high-level constructs                                │
│  - When → IL switch/jumps                                       │
│  - Struct → generated members                                   │
│  - Extension functions → static methods                         │
└─────────────────────────────────────────────────────────────────┘
                                │
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│  CODE GENERATION                                                │
│  - Emit .NET IL via System.Reflection.Metadata                  │
│  - Produce .dll/.exe assemblies                                 │
│  - Debug symbol generation (.pdb)                               │
└─────────────────────────────────────────────────────────────────┘
                                │
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│                      .NET Assembly (.dll)                        │
└─────────────────────────────────────────────────────────────────┘
```

## Technology Choices

| Component | Technology | Rationale |
|-----------|------------|-----------|
| Language | C# 12 | .NET ecosystem, performance, familiar to contributors |
| IL Emission | System.Reflection.Metadata | Modern, supported, no external deps |
| Testing | xUnit + FluentAssertions | Standard .NET testing stack |
| CLI | System.CommandLine | Modern .NET CLI framework |
| Build | MSBuild + dotnet CLI | Standard .NET tooling |

---

## Phase 1: Foundation (Milestones 1-3)

**Goal**: Minimal compiler that can emit "Hello, World!" as a .NET executable.

### Milestone 1: Project Structure & Lexer
**Weeks 1-2**

- Complete lexer for Silk syntax
- Keywords: `func`, `let`, `var`, `struct`, `class`, `interface`, etc.
- All operators per lang-spec
- Token types for entire language (future-proof)
- Lexer test suite (>95% coverage)

### Milestone 2: Parser Foundation
**Weeks 3-4**

- AST node type hierarchy
- Recursive descent parser for declarations
- Pratt parser for expressions
- Expression/statement/declaration parsing
- AST pretty-printer for debugging

### Milestone 3: Minimal End-to-End Compiler
**Weeks 5-6**

**Minimal supported syntax:**
```silk
func Main() {
    Print("Hello, World!")
}
```

**Key points:**
- `Print()` is a **compiler built-in** mapping to `Console.WriteLine`
- No stdlib required yet
- Only `String` and basic literals needed

---

## Phase 2: Type System (Milestones 4-5)

**Goal**: Working type system with primitives and structs.

### Milestone 4: Primitive Types & Type Checking
**Weeks 7-8**

- Types: `Int`, `Long`, `Float`, `Double`, `Boolean`, `Char`, `String`, `Unit`
- Type inference for locals
- Operator type checking
- Type mapping to .NET types

```silk
func Add(a: Int, b: Int): Int = a + b

func Main() {
    let x = 42           // inferred as Int
    let y: Double = 3.14
    Print(Add(x, 10))
}
```

### Milestone 5: Structs
**Weeks 9-10**

**Rationale:** Structs are simpler than classes:
- Value types with automatic equality/hashCode/toString
- No inheritance concerns
- No deinit/finalizers
- `mutating` keyword is straightforward

**Supported syntax:**
```silk
struct Point(let X: Int, let Y: Int)

struct Counter(var Count: Int) {
    mutating func Increment() {
        Count += 1
    }

    func Get(): Int = Count
}

func Main() {
    let p = Point(10, 20)
    Print(p.X)           // 10

    var c = Counter(0)
    c.Increment()
    Print(c.Get())       // 1
}
```

**IL generation:**
- Emit as .NET `struct` (value type)
- Auto-generate `Equals`, `GetHashCode`, `ToString`
- `let` fields → `initonly`
- `mutating` → compile-time check only

---

## Phase 3: Control Flow (Milestone 6)

**Goal**: Complete control flow constructs.

### Milestone 6: Control Flow Expressions
**Weeks 11-12**

```silk
func Describe(x: Int): String = when {
    x < 0 -> "negative"
    x == 0 -> "zero"
    else -> "positive"
}

func Factorial(n: Int): Int {
    var result = 1
    for i in 1..n {
        result = result * i
    }
    return result
}
```

**Note:** Ranges (`1..n`) can be compiler built-ins initially.

---

## Phase 4: Functions (Milestone 7)

**Goal**: Full function capabilities.

### Milestone 7: Advanced Functions
**Weeks 13-14**

```silk
func Greet(_ name: String, with greeting: String = "Hello"): String {
    return "$greeting, $name!"
}

func Sum(vararg numbers: Int): Int {
    var total = 0
    for n in numbers { total += n }
    return total
}

func Main() {
    Print(Greet("Alice"))                    // "Hello, Alice!"
    Print(Greet("Bob", with: "Hi"))          // "Hi, Bob!"
    Print(Sum(1, 2, 3, 4, 5))                // 15
}
```

---

## Phase 5: OOP (Milestones 8-11)

**Goal**: Full object-oriented features including classes, inheritance, null safety, and special classes.

### Milestone 8: Classes
**Weeks 15-16**

Now that structs work, add reference types:

```silk
class Person(let Name: String, var Age: Int) {
    init {
        Require(Age >= 0) { "Age cannot be negative" }
    }

    func Greet(): String = "Hello, I'm $Name"
}

func Main() {
    let person = Person("Alice", 30)
    Print(person.Greet())
    person.Age = 31
}
```

**Key differences from structs:**
- Reference semantics (heap allocated)
- `init` blocks
- No auto-generated equality (must override explicitly)
- Foundation for inheritance

### Milestone 9: Inheritance & Interfaces
**Weeks 17-18**

```silk
interface Drawable {
    func Draw()
    func GetColor(): String = "black"  // default impl
}

open class Shape(let Name: String) {
    open func Area(): Double = 0.0
}

class Circle(let Radius: Double) : Shape("Circle"), Drawable {
    override func Area(): Double = 3.14159 * Radius * Radius
    override func Draw() { Print("Drawing $Name") }
}
```

### Milestone 10: Null Safety
**Weeks 19-20**

```silk
func ProcessName(name: String?) {
    let length = name?.Length ?? 0

    if name != null {
        Print(name.ToUpper())  // smart cast
    }
}
```

### Milestone 11: Sealed Classes & Enums
**Weeks 21-22**

```silk
sealed class Result<out T> {
    struct Success<T>(let Value: T) : Result<T>()
    struct Error(let Message: String) : Result<Nothing>()
    object Loading : Result<Nothing>()
}

func Handle(result: Result<String>): String = when result {
    is Result.Success -> result.Value
    is Result.Error -> "Error: ${result.Message}"
    Result.Loading -> "Loading..."
    // No else needed - exhaustive
}
```

---

## Phase 6: Extensions & Generics (Milestones 12-13)

**Goal**: Extension mechanisms and generic programming.

### Milestone 12: Extensions
**Weeks 23-24**

```silk
func String.AddExclamation(): String = self + "!"

var String.WordCount: Int
    get() = self.Split(" ").Count

func Main() {
    Print("Hello".AddExclamation())  // "Hello!"
}
```

### Milestone 13: Generics
**Weeks 25-26**

```silk
class Box<T>(let Value: T) {
    func<R> Map(transform: (T) -> R): Box<R> = Box(transform(Value))
}

interface Producer<out T> {
    func Produce(): T
}

func<T : Comparable<T>> Max(a: T, b: T): T = if a > b then a else b
```

---

## Phase 7: Functional (Milestones 14-15)

**Goal**: First-class functions and functional programming support.

### Milestone 14: Lambdas & Higher-Order Functions
**Weeks 27-28**

```silk
func Main() {
    let numbers = [1, 2, 3]

    // Full lambda
    let doubled = numbers.Map({ n: Int -> n * 2 })

    // Trailing lambda with `it`
    let tripled = numbers.Map { it * 3 }
}
```

### Milestone 15: Advanced Features
**Weeks 29-30**

- Destructuring declarations
- Operator overloading
- Inline functions

```silk
struct Point(let X: Int, let Y: Int) {
    operator func +(other: Point) = Point(X + other.X, Y + other.Y)
}

func Main() {
    let (x, y) = Point(10, 20)  // destructuring
    Print("x=$x, y=$y")
}
```

---

## Phase 8: Interop & Stdlib (Milestones 16-17)

**Goal**: .NET interoperability and standard library.

### Milestone 16: .NET Interop
**Weeks 31-32**

```silk
import System.Net.Http.HttpClient

func Main() {
    let client = HttpClient()
    // Use .NET types directly
}
```

### Milestone 17: Standard Library
**Weeks 33-34**

**Dependencies satisfied:**
- Generics (M13) - for `List<T>`, `Map<K,V>`
- Extensions (M12) - for `.Map()`, `.Filter()`
- Lambdas (M14) - for scope functions, HOFs
- .NET Interop (M16) - to wrap BCL collections

**Stdlib contents:**
- Collection extensions: `Map`, `Filter`, `FlatMap`, `Fold`
- Scope functions: `Let`, `Run`, `With`, `Apply`, `Also`
- String extensions
- Preconditions: `Require`, `Check`, `Error`

---

## Phase 9: Tooling (Milestones 18-20)

**Goal**: Developer experience and build integration.

### Milestone 18: Objects & Delegation
**Weeks 35-36**

```silk
object Logger {
    func Log(message: String) { Print(message) }
}

class Config {
    let LazyValue: String by lazy { "computed" }
}
```

### Milestone 19: Diagnostics & LSP
**Weeks 37-38**

- Comprehensive error messages
- Language Server Protocol
- VS Code extension

### Milestone 20: Build Integration
**Weeks 39-40**

- MSBuild task
- `.silkproj` format
- `dotnet new silk` template

---

## Dependency Graph

```
M1 ──► M2 ──► M3 (Foundation)
              │
              ▼
              M4 (Primitives)
              │
              ▼
              M5 (Structs)
              │
              ▼
              M6 (Control Flow)
              │
              ▼
              M7 (Functions)
              │
              ▼
              M8 (Classes)
              │
              ▼
         M9 ──► M10 ──► M11 (OOP complete)
              │
              ▼
        M12 ──► M13 (Extensions + Generics)
              │
              ▼
        M14 ──► M15 (Functional)
              │
              ▼
             M16 (.NET Interop)
              │
              ▼
             M17 (Stdlib)
              │
              ├──► M18 (Objects/Delegation)
              │
              ├──► M19 (Diagnostics/LSP)
              │
              └──► M20 (Build System)
```

---

## Stdlib Dependency Analysis

| Stdlib Feature | Required Compiler Feature | Milestone |
|----------------|--------------------------|-----------|
| `List<T>`, `Map<K,V>` | Generics | M13 |
| `.Map()`, `.Filter()` | Extension functions + Lambdas | M12, M14 |
| Scope functions (`Let`, `Run`) | Lambdas + receiver syntax | M14 |
| `TakeIf`, `TakeUnless` | Extensions + Nullability | M12, M10 |
| `Require`, `Check` | Function overloading | M7 |
| Collection wrappers | .NET Interop | M16 |

**Conclusion:** Stdlib (M17) cannot come earlier than after M16 without significant feature reduction.

---

## Risk Mitigation

| Risk | Impact | Mitigation |
|------|--------|------------|
| IL generation complexity | High | Start simple, use well-tested patterns from Roslyn |
| Type inference edge cases | Medium | Follow Kotlin spec closely, extensive test suite |
| .NET interop corner cases | Medium | Continuous integration testing with real .NET libraries |
| Performance of generated code | Medium | Benchmark early, optimize hot paths |
| LSP complexity | Low | Use existing LSP libraries, start minimal |

---

## Success Metrics

| Metric | Target |
|--------|--------|
| Compilation speed | 10,000 lines/second |
| Test coverage | >90% on compiler core |
| Error message quality | 100% have actionable suggestions |
| .NET interop | 100% of BCL callable |
| IDE responsiveness | <500ms for diagnostics |

---

## Post-1.0 Roadmap (Future)

- **1.1**: Performance optimizations, more stdlib
- **1.2**: REPL (read-eval-print loop)
- **1.3**: Incremental compilation
- **1.4**: IntelliJ/Rider plugin
- **2.0**: Consider DSL features based on community feedback
