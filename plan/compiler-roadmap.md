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
│  - Data class → generated members                               │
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

## Phase 1: Foundation (Milestones 1-3)

**Goal**: Minimal compiler that can emit "Hello, World!" as a .NET executable.

---

### Milestone 1: Project Structure & Lexer
**Weeks 1-2**

#### Deliverables
- [ ] Solution structure with proper project separation
- [ ] Complete lexer implementation
- [ ] Token types for entire language (future-proof)
- [ ] Lexer test suite (>95% coverage)
- [ ] Basic diagnostic infrastructure

#### Project Structure
```
silk/
├── src/
│   ├── Silk.Compiler/           # Main compiler library
│   │   ├── Lexing/
│   │   │   ├── Lexer.cs
│   │   │   ├── Token.cs
│   │   │   ├── TokenKind.cs
│   │   │   └── SourceText.cs
│   │   ├── Diagnostics/
│   │   │   ├── Diagnostic.cs
│   │   │   ├── DiagnosticBag.cs
│   │   │   └── TextSpan.cs
│   │   └── Silk.Compiler.csproj
│   └── Silk.Cli/                # Command-line interface
│       ├── Program.cs
│       └── Silk.Cli.csproj
├── tests/
│   ├── Silk.Compiler.Tests/
│   │   ├── Lexing/
│   │   │   └── LexerTests.cs
│   │   └── Silk.Compiler.Tests.csproj
│   └── Silk.Integration.Tests/  # End-to-end tests
│       └── Silk.Integration.Tests.csproj
├── samples/                     # Example .silk files
├── plan/                        # This roadmap
└── Silk.sln
```

#### Token Categories
```
Keywords:        fun, val, var, class, interface, object, data, sealed,
                 if, else, when, while, for, in, return, throw, try,
                 catch, finally, is, as, true, false, null, this, super,
                 import, package, public, private, protected, internal,
                 open, override, abstract, final, companion, init,
                 get, set, by, where, out, in (variance)

Operators:       + - * / % = == != < > <= >= && || ! ?. ?: !! ?
                 += -= *= /= %= ++ -- -> .. ..<  ::

Punctuation:     ( ) { } [ ] , . : ; @ $ #

Literals:        integers, floats, strings, multiline strings, chars
```

#### Success Criteria
- Lexer correctly tokenizes all Kotlin-like syntax
- Source positions tracked accurately for error reporting
- String interpolation tokens handled (for later parsing)
- Unicode identifiers supported

---

### Milestone 2: Parser Foundation
**Weeks 3-4**

#### Deliverables
- [ ] AST node type hierarchy
- [ ] Expression parser (Pratt parsing)
- [ ] Statement parser
- [ ] Declaration parser (functions, variables)
- [ ] Parser test suite
- [ ] Pretty-printer for AST (debugging)

#### AST Node Categories
```
Expressions:     Literal, Identifier, Binary, Unary, Call, MemberAccess,
                 Index, If, When, Lambda, This, Super, As, Is, Elvis,
                 SafeCall, NotNull, StringTemplate, ObjectCreation

Statements:      Expression, Return, Throw, While, For, Assignment,
                 ValDeclaration, VarDeclaration

Declarations:    Function, Class, Interface, Object, Property, Parameter,
                 TypeParameter, CompanionObject, Init, Constructor

Types:           NamedType, NullableType, FunctionType, GenericType
```

#### Parsing Strategy
- Recursive descent for declarations and statements
- Pratt parsing for expressions (handles precedence elegantly)
- Lookahead limited to 2 tokens (keep it simple)

#### Success Criteria
- Parse basic Silk programs without semantic analysis
- Syntax errors report meaningful messages with locations
- AST can be pretty-printed back to valid Silk

---

### Milestone 3: Minimal End-to-End Compiler
**Weeks 5-6**

#### Deliverables
- [ ] Basic symbol table (scopes, name resolution)
- [ ] Minimal type representation
- [ ] IL emitter for trivial programs
- [ ] CLI tool (`silkc`) that compiles `.silk` → `.dll`
- [ ] "Hello, World!" compiles and runs

#### Supported Syntax (Milestone 3)
```kotlin
// hello.silk
fun main() {
    println("Hello, World!")
}
```

#### Implementation Notes
- Use `System.Reflection.Metadata` + `System.Reflection.PortableExecutable`
- Emit calls to `System.Console.WriteLine`
- Entry point marked with proper .NET attributes
- Produce executable that runs with `dotnet hello.dll`

#### Success Criteria
- `silkc hello.silk` produces `hello.dll`
- `dotnet hello.dll` prints "Hello, World!"
- Error messages for undefined functions, syntax errors
- Foundation for incremental feature addition

---

## Phase 2: Type System (Milestones 4-5)

**Goal**: Working type system with primitives, classes, and basic type checking.

---

### Milestone 4: Primitive Types & Type Checking
**Weeks 7-8**

#### Deliverables
- [ ] Primitive types: Int, Long, Float, Double, Boolean, Char, String, Unit
- [ ] Type checking for expressions
- [ ] Type inference for local variables
- [ ] Binary operator type checking
- [ ] Function return type validation

#### Type Mapping to .NET
| Silk Type | .NET Type |
|-----------|-----------|
| Int | System.Int32 |
| Long | System.Int64 |
| Float | System.Single |
| Double | System.Double |
| Boolean | System.Boolean |
| Char | System.Char |
| String | System.String |
| Unit | System.Void |
| Any | System.Object |
| Nothing | (bottom type, special) |

#### Supported Syntax (Milestone 4)
```kotlin
fun add(a: Int, b: Int): Int {
    return a + b
}

fun main() {
    val x = 42           // type inferred as Int
    val y: Double = 3.14
    val sum = add(x, 10)
    println(sum)
}
```

#### Success Criteria
- Type errors caught at compile time with clear messages
- Numeric operations emit correct IL
- Type inference works for obvious cases

---

### Milestone 5: Classes & Objects
**Weeks 9-10**

#### Deliverables
- [ ] Class declarations (no inheritance yet)
- [ ] Properties (val/var)
- [ ] Primary constructors
- [ ] Secondary constructors
- [ ] Init blocks
- [ ] Object instantiation
- [ ] Member access (`.` operator)

#### Supported Syntax (Milestone 5)
```kotlin
class Person(val name: String, var age: Int) {
    init {
        require(age >= 0)
    }

    fun greet(): String {
        return "Hello, I'm $name"
    }
}

fun main() {
    val person = Person("Alice", 30)
    println(person.greet())
    person.age = 31
}
```

#### IL Generation Notes
- Classes emit as .NET classes
- Properties emit as fields + get/set methods
- Primary constructor becomes the default constructor
- Init blocks merged into constructor body

#### Success Criteria
- Classes interoperable with C# (can instantiate Silk class from C#)
- Property access works correctly
- Constructor validation runs

---

## Phase 3: Control Flow (Milestone 6)

**Goal**: Complete control flow constructs.

---

### Milestone 6: Control Flow Expressions
**Weeks 11-12**

#### Deliverables
- [ ] If/else as expressions
- [ ] When expressions (basic pattern matching)
- [ ] While loops
- [ ] For loops with ranges
- [ ] Break and continue
- [ ] Return with value

#### Supported Syntax (Milestone 6)
```kotlin
fun describe(x: Int): String {
    return when {
        x < 0 -> "negative"
        x == 0 -> "zero"
        x < 10 -> "small"
        else -> "large"
    }
}

fun factorial(n: Int): Int {
    var result = 1
    for (i in 1..n) {
        result = result * i
    }
    return result
}

fun main() {
    val message = if (factorial(5) > 100) "big" else "small"
    println(message)
}
```

#### When Expression Compilation
- Simple when → chain of if/else
- When with subject → switch on type or value
- Exhaustiveness checking for sealed types (later milestone)

#### Success Criteria
- If/when are expressions (have values)
- Ranges work with for loops
- Control flow type checking (all branches return compatible types)

---

## Phase 4: Functions Deep Dive (Milestone 7)

**Goal**: Full function capabilities matching Kotlin.

---

### Milestone 7: Advanced Functions
**Weeks 13-14**

#### Deliverables
- [ ] Method overloading
- [ ] Default parameter values
- [ ] Labeled arguments
- [ ] Local functions
- [ ] Single-expression functions
- [ ] Vararg parameters

#### Supported Syntax (Milestone 7)
```kotlin
fun greet(name: String, greeting: String = "Hello"): String = "$greeting, $name!"

fun process(vararg numbers: Int): Int {
    fun sum(a: Int, b: Int) = a + b  // local function
    var total = 0
    for (n in numbers) {
        total = sum(total, n)
    }
    return total
}

fun main() {
    println(greet("Alice"))                    // "Hello, Alice!"
    println(greet(name: "Bob", greeting: "Hi"))  // "Hi, Bob!"
    println(process(1, 2, 3, 4, 5))           // 15
}
```

#### IL Notes
- Default parameters: emit overloads or use `[Optional]` + `[DefaultParameterValue]`
- Labeled arguments: reorder at call site during lowering
- Local functions: emit as private methods or lambdas (closure analysis)
- Vararg: emit as `params` array

#### Success Criteria
- Overload resolution matches Kotlin semantics
- Default/labeled args interop with C# callers
- Local functions can capture outer variables

---

## Phase 5: OOP Completion (Milestones 8-10)

**Goal**: Full object-oriented features including inheritance, interfaces, and special classes.

---

### Milestone 8: Inheritance & Interfaces
**Weeks 15-16**

#### Deliverables
- [ ] Class inheritance (`open`, `override`, `final`)
- [ ] Interface definitions
- [ ] Interface implementation
- [ ] Abstract classes and methods
- [ ] Super calls
- [ ] Multiple interface inheritance

#### Supported Syntax (Milestone 8)
```kotlin
interface Drawable {
    fun draw()
    fun getColor(): String = "black"  // default implementation
}

abstract class Shape : Drawable {
    abstract fun area(): Double
}

open class Rectangle(val width: Double, val height: Double) : Shape() {
    override fun area() = width * height
    override fun draw() { println("Drawing rectangle") }
}

class Square(size: Double) : Rectangle(size, size) {
    override fun draw() {
        super.draw()
        println("(it's a square)")
    }
}
```

#### IL Notes
- `open` → class/method not sealed
- `override` → IL override flag
- `abstract` → IL abstract flag
- Interface default methods → default interface methods (.NET 8+) or traits pattern

#### Success Criteria
- Polymorphism works correctly
- Interface default methods callable
- C# can extend Silk classes and implement Silk interfaces

---

### Milestone 9: Null Safety
**Weeks 17-18**

#### Deliverables
- [ ] Nullable types (`Type?`)
- [ ] Safe call operator (`?.`)
- [ ] Elvis operator (`?:`)
- [ ] Not-null assertion (`!!`)
- [ ] Smart casts after null checks
- [ ] Platform types for .NET interop

#### Supported Syntax (Milestone 9)
```kotlin
fun processName(name: String?) {
    // Safe call
    val length = name?.length ?: 0

    // Smart cast after check
    if (name != null) {
        println(name.uppercase())  // name is String here, not String?
    }

    // Not-null assertion (throws if null)
    val forced = name!!
}

fun main() {
    processName("hello")
    processName(null)
}
```

#### Implementation Notes
- Nullable tracking in type system (not runtime)
- Smart casts require flow analysis
- Platform types: .NET reference types treated as `Type!` (nullable unknown)
- `!!` emits null check + throw

#### Success Criteria
- Null dereference caught at compile time
- Smart casts work in if/when branches
- .NET nullability annotations respected where present

---

### Milestone 10: Data Classes & Special Classes
**Weeks 19-20**

#### Deliverables
- [ ] Data classes (auto-generated equals, hashCode, toString, copy)
- [ ] Sealed classes and interfaces
- [ ] Object declarations (singletons)
- [ ] Companion objects
- [ ] Exhaustive when for sealed hierarchies

#### Supported Syntax (Milestone 10)
```kotlin
data class User(val id: Int, val name: String, val email: String)

sealed interface Result {
    data class Success(val value: String) : Result
    data class Error(val message: String) : Result
    object Loading : Result
}

class UserService {
    companion object {
        fun create(): UserService = UserService()
    }
}

fun handle(result: Result): String = when (result) {
    is Result.Success -> result.value
    is Result.Error -> "Error: ${result.message}"
    Result.Loading -> "Loading..."
    // No else needed - sealed is exhaustive
}
```

#### IL Notes
- Data class → generate members during lowering phase
- Sealed → emit class hierarchy, track for exhaustiveness
- Object → emit as class with private ctor + static INSTANCE field
- Companion → emit as nested static class

#### Success Criteria
- Data class equals/hashCode match Kotlin behavior
- Sealed when requires no else branch (exhaustive)
- Objects are true singletons

---

## Phase 6: Extensions & Generics (Milestones 11-12)

**Goal**: Extension mechanisms and generic programming.

---

### Milestone 11: Extension Functions & Properties
**Weeks 21-22**

#### Deliverables
- [ ] Extension function declarations
- [ ] Extension function resolution
- [ ] Extension properties
- [ ] Extensions on nullable types
- [ ] Scope and import rules for extensions

#### Supported Syntax (Milestone 11)
```kotlin
fun String.addExclamation(): String = this + "!"

fun Int?.orZero(): Int = this ?: 0

val String.wordCount: Int
    get() = this.split(" ").size

fun main() {
    println("Hello".addExclamation())  // "Hello!"

    val x: Int? = null
    println(x.orZero())  // 0

    println("hello world".wordCount)  // 2
}
```

#### IL Notes
- Extension functions → static methods with `[Extension]` attribute
- First parameter is the receiver type
- Resolution: member functions take precedence over extensions

#### Success Criteria
- Extensions callable from C# as static methods
- Extension resolution follows Kotlin rules
- Extensions on primitives work

---

### Milestone 12: Generics Foundation
**Weeks 23-24**

#### Deliverables
- [ ] Generic class declarations
- [ ] Generic function declarations
- [ ] Type parameter constraints (`: Type`, `where`)
- [ ] Variance (`in`, `out`)
- [ ] Generic type inference

#### Supported Syntax (Milestone 12)
```kotlin
class Box<T>(val value: T) {
    fun map<R>(transform: (T) -> R): Box<R> = Box(transform(value))
}

interface Producer<out T> {
    fun produce(): T
}

interface Consumer<in T> {
    fun consume(item: T)
}

fun <T : Comparable<T>> max(a: T, b: T): T = if (a > b) a else b

fun main() {
    val box = Box(42)
    val stringBox = box.map { it.toString() }
    println(max(10, 20))
}
```

#### IL Notes
- Generics map directly to .NET generics
- Variance annotations → IL covariant/contravariant flags
- Constraints → IL generic constraints

#### Success Criteria
- Generic types interoperable with .NET generic collections
- Variance allows safe substitution
- Type inference works for common cases

---

## Phase 7: Lambdas & Functional (Milestones 13-14)

**Goal**: First-class functions and functional programming support.

---

### Milestone 13: Lambdas & Higher-Order Functions
**Weeks 25-26**

#### Deliverables
- [ ] Lambda expressions
- [ ] Function types (`(A, B) -> C`)
- [ ] Higher-order functions
- [ ] Closures (capturing outer variables)
- [ ] Trailing lambda syntax
- [ ] `it` implicit parameter

#### Supported Syntax (Milestone 13)
```silk
func<T, R> List<T>.Map(transform: (T) -> R): List<R> {
    var result: List<R> = []
    for item in self {
        result = result + [transform(item)]
    }
    return result
}

func Main() {
    let numbers = [1, 2, 3]

    // Full lambda
    let doubled = numbers.Map({ n: Int -> n * 2 })

    // Trailing lambda with `it`
    let tripled = numbers.Map { it * 3 }

    // Closure
    val factor = 4
    val quadrupled = numbers.map { it * factor }
}
```

#### IL Notes
- Lambdas → delegate instances (System.Func/System.Action or custom)
- Closures → generate closure class capturing variables
- Trailing lambda is purely syntactic (parsing)

#### Success Criteria
- Lambdas work with .NET LINQ
- Closures capture correctly (by reference for var, by value for val)
- Trailing lambda syntax feels natural

---

### Milestone 14: Inline Functions & Advanced Features
**Weeks 27-28**

#### Deliverables
- [ ] Inline functions
- [ ] Destructuring declarations
- [ ] Operator overloading
- [ ] Component functions for destructuring

#### Supported Syntax (Milestone 14)
```silk
func<T> IsInstance(value: Any): Boolean = value is T  // works on .NET, no special syntax

operator func Point.+(other: Point) = Point(x + other.x, y + other.y)

struct Point(let x: Int, let y: Int)

func Main() {
    let (x, y) = Point(10, 20)  // destructuring
    Print("x=$x, y=$y")

    let p1 = Point(1, 2)
    let p2 = Point(3, 4)
    let p3 = p1 + p2  // operator overloading

    Print(IsInstance<String>("hello"))  // true
}
```

#### IL Notes
- Operators: emit as specially named methods (`op_Addition`, etc.)
- Destructuring: call `Component1()`, `Component2()`, etc.

#### Success Criteria
- Inline functions reduce allocation for lambdas
- Operators interop with C# operator overloading

---

## Phase 8: Delegation & Advanced OOP (Milestone 15)

**Goal**: Kotlin's delegation pattern.

---

### Milestone 15: Delegation
**Weeks 29-30**

#### Deliverables
- [ ] Interface delegation (`by` keyword)
- [ ] Property delegation (lazy, observable patterns)
- [ ] Delegated properties infrastructure
- [ ] Built-in delegates: `lazy`, `observable`

#### Supported Syntax (Milestone 15)
```kotlin
interface Printer {
    fun print(message: String)
}

class ConsolePrinter : Printer {
    override fun print(message: String) = println(message)
}

class EnhancedPrinter(printer: Printer) : Printer by printer {
    fun printBold(message: String) = print("**$message**")
}

class Config {
    val lazyValue: String by lazy {
        println("Computing...")
        "Hello"
    }

    var observed: Int by observable(0) { old, new ->
        println("Changed from $old to $new")
    }
}
```

#### IL Notes
- Interface delegation: generate forwarding methods
- Property delegation: store delegate instance, call getValue/setValue
- Lazy: use `System.Lazy<T>` or custom implementation

#### Success Criteria
- Delegation reduces boilerplate correctly
- Lazy initialization works as expected
- Observable pattern notifies on changes

---

## Phase 9: .NET Interop Deep Dive (Milestone 16)

**Goal**: Seamless interoperability with .NET ecosystem.

---

### Milestone 16: .NET Interoperability
**Weeks 31-32**

#### Deliverables
- [ ] Calling any .NET library from Silk
- [ ] Silk types usable from C#/F#
- [ ] Attribute support (`@Annotation`)
- [ ] Async/await with .NET Tasks
- [ ] Exception handling interop
- [ ] Reference assembly reading

#### Supported Syntax (Milestone 16)
```kotlin
import System.Net.Http.HttpClient
import System.Threading.Tasks.Task

@Serializable
data class ApiResponse(val data: String)

suspend fun fetchData(url: String): String {
    val client = HttpClient()
    return client.GetStringAsync(url).await()
}

fun main() {
    try {
        val result = runBlocking { fetchData("https://api.example.com") }
        println(result)
    } catch (e: Exception) {
        println("Error: ${e.message}")
    }
}
```

#### Notes
- Async/await maps to .NET Task (not Kotlin coroutines)
- `suspend` becomes `async` in IL
- Attributes → .NET custom attributes
- Exception hierarchy matches .NET

#### Success Criteria
- Can use any NuGet package from Silk
- Silk libraries publishable to NuGet
- Async code interops with C# async

---

## Phase 10: Standard Library (Milestone 17)

**Goal**: Essential standard library extensions.

---

### Milestone 17: Standard Library
**Weeks 33-34**

#### Deliverables
- [ ] Collection extensions (map, filter, flatMap, fold, etc.)
- [ ] String extensions (trim, split, replace, etc.)
- [ ] Scope functions (let, run, with, apply, also)
- [ ] Preconditions (require, check, error)
- [ ] Range utilities
- [ ] Basic I/O utilities

#### Standard Library Structure
```
Silk.Stdlib/
├── Collections/
│   ├── CollectionExtensions.cs
│   ├── ListExtensions.cs
│   └── MapExtensions.cs
├── Text/
│   ├── StringExtensions.cs
│   └── StringBuilder.cs
├── Scope/
│   └── ScopeFunctions.cs
├── Preconditions/
│   └── Preconditions.cs
└── IO/
    └── Files.cs
```

#### Sample API
```kotlin
// Scope functions
val result = someNullable?.let {
    process(it)
} ?: defaultValue

// Collection extensions
val evens = (1..100).filter { it % 2 == 0 }
                    .map { it * 2 }
                    .take(10)
                    .toList()

// Preconditions
fun divide(a: Int, b: Int): Int {
    require(b != 0) { "Divisor cannot be zero" }
    return a / b
}
```

#### Success Criteria
- Scope functions work as in Kotlin
- Collection operations chain fluently
- Standard library feels familiar to Kotlin developers

---

## Phase 11: Tooling (Milestones 18-19)

**Goal**: Developer experience tooling.

---

### Milestone 18: Error Messages & Diagnostics
**Weeks 35-36**

#### Deliverables
- [ ] Comprehensive, clear error messages
- [ ] Warning system with severity levels
- [ ] Error codes for documentation
- [ ] Suggestions/hints for common mistakes
- [ ] Parser error recovery
- [ ] Multiple errors per compilation

#### Error Message Quality
```
error[E0001]: Type mismatch
  --> src/main.silk:15:12
   |
15 |     val x: String = 42
   |            ^^^^^^   ^^ expected String, found Int
   |            |
   |            expected due to this type annotation
   |
   = help: consider converting: 42.toString()
```

#### Success Criteria
- Errors are actionable (tell user how to fix)
- Multiple errors reported (don't stop at first)
- Parser recovers to find more errors

---

### Milestone 19: Language Server Protocol (LSP)
**Weeks 37-38**

#### Deliverables
- [ ] LSP server implementation
- [ ] Go to definition
- [ ] Find references
- [ ] Hover information
- [ ] Diagnostics (real-time errors)
- [ ] Basic completion
- [ ] VS Code extension skeleton

#### LSP Features Priority
1. **Diagnostics** - Errors/warnings as you type
2. **Go to Definition** - Navigate to declarations
3. **Hover** - Type information on hover
4. **Find References** - Find all usages
5. **Completion** - Basic autocomplete

#### Success Criteria
- VS Code extension provides useful IDE features
- Diagnostics update within 500ms of typing
- Go to definition works across files

---

## Phase 12: Build Integration (Milestone 20)

**Goal**: Integrate with .NET build ecosystem.

---

### Milestone 20: Build System Integration
**Weeks 39-40**

#### Deliverables
- [ ] MSBuild task for Silk compilation
- [ ] `.silkproj` project file format
- [ ] `dotnet new silk` template
- [ ] NuGet package creation support
- [ ] Multi-project solution support
- [ ] Debug symbol generation (.pdb)

#### Project File Format
```xml
<!-- MyProject.silkproj -->
<Project Sdk="Silk.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Newtonsoft.Json" Version="13.0.1" />
  </ItemGroup>
</Project>
```

#### CLI Commands
```bash
dotnet new silk -n MyProject      # Create new Silk project
dotnet build                      # Build using MSBuild
dotnet run                        # Build and run
dotnet pack                       # Create NuGet package
silkc src/*.silk -o out.dll       # Direct compiler invocation
```

#### Success Criteria
- `dotnet build` works on Silk projects
- NuGet packages created from Silk code
- Debugging works in VS Code / Rider

---

## Risk Mitigation

| Risk | Impact | Mitigation |
|------|--------|------------|
| IL generation complexity | High | Start simple, use well-tested patterns from Roslyn |
| Type inference edge cases | Medium | Follow Kotlin spec closely, extensive test suite |
| .NET interop corner cases | Medium | Continuous integration testing with real .NET libraries |
| Performance of generated code | Medium | Benchmark early, optimize hot paths |
| LSP complexity | Low | Use existing LSP libraries, start minimal |

## Dependencies Between Milestones

```
M1 ──► M2 ──► M3 (Foundation complete)
              │
              ▼
         M4 ──► M5 (Types + Classes)
              │
              ▼
              M6 (Control Flow)
              │
              ▼
              M7 (Functions)
              │
              ▼
         M8 ──► M9 ──► M10 (OOP complete)
              │
              ▼
        M11 ──► M12 (Extensions + Generics)
              │
              ▼
        M13 ──► M14 (Functional)
              │
              ▼
             M15 (Delegation)
              │
              ▼
             M16 (.NET Interop)
              │
              ▼
             M17 (Stdlib)
              │
              ├──► M18 (Diagnostics)
              │
              ├──► M19 (LSP) ─► requires M18
              │
              └──► M20 (Build System)
```

## Success Metrics

| Metric | Target |
|--------|--------|
| Compilation speed | 10,000 lines/second |
| Test coverage | >90% on compiler core |
| Error message quality | 100% have actionable suggestions |
| .NET interop | 100% of BCL callable |
| IDE responsiveness | <500ms for diagnostics |

## Post-1.0 Roadmap (Future)

- **1.1**: Performance optimizations, more stdlib
- **1.2**: REPL (read-eval-print loop)
- **1.3**: Incremental compilation
- **1.4**: IntelliJ/Rider plugin
- **2.0**: Consider DSL features based on community feedback
