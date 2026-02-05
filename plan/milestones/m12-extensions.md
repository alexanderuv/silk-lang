# Milestone 12: Extensions

**Duration**: Weeks 23-24
**Status**: Not Started
**Dependencies**: M11 (Sealed Types, Objects & Enums)

## Objectives

1. Implement extension functions (Kotlin-style `func Type.name()`)
2. Implement extension properties
3. Implement extension blocks (Swift-style code partitioning)
4. Define resolution and scoping rules
5. Enable extensions on nullable types

## Two Extension Mechanisms

Silk has two distinct extension mechanisms:

1. **Extension Functions/Properties**: Kotlin-style syntax for adding methods to external types
   ```silk
   func String.Shout(): String = self.Uppercase() + "!"
   ```

2. **Extension Blocks**: Swift-style blocks for partitioning code of your own types
   ```silk
   class Person(let Name: String)

   extension Person {
       func Greet(): String = "Hello, I'm $Name"
   }

   extension Person : Serializable {
       func Serialize(): String = ...
   }
   ```

## Tasks

### Week 23: Extension Functions

- [ ] Parse extension function syntax
  - [ ] `fun Type.name()` syntax
  - [ ] Receiver type before function name
  - [ ] `this` refers to receiver

- [ ] Implement extension binding
  - [ ] Create `ExtensionFunctionSymbol`
  - [ ] Track receiver type
  - [ ] Bind `this` to receiver in body

- [ ] Implement extension resolution
  - [ ] Extensions are in scope when imported
  - [ ] Member functions take precedence
  - [ ] Match by receiver type compatibility

- [ ] Implement generic extensions
  - [ ] Type parameters on extensions
  - [ ] Constraints on type parameters
  - [ ] Infer types from receiver

- [ ] Implement extensions on nullable
  - [ ] `fun String?.orEmpty(): String`
  - [ ] `this` can be null inside
  - [ ] Callable on nullable values

- [ ] Update IL emitter
  - [ ] Emit as static method
  - [ ] Add `[Extension]` attribute
  - [ ] First parameter is receiver

### Week 24: Extension Properties, Blocks & Scoping

- [ ] Implement extension properties
  - [ ] `var Type.prop: T get() = ...`
  - [ ] Only getters (no backing field)
  - [ ] Var with custom setter allowed

- [ ] Implement extension blocks
  - [ ] Parse `extension Type { ... }` syntax
  - [ ] Parse `extension Type : Interface { ... }` syntax
  - [ ] Merge members into original type during binding
  - [ ] Full access to private members
  - [ ] Cannot add stored properties
  - [ ] Same-module restriction

- [ ] Implement scoping rules
  - [ ] Extension functions must be imported
  - [ ] Package-level extensions
  - [ ] Extensions in same file visible
  - [ ] Star imports include extension functions

- [ ] Handle shadowing and precedence
  - [ ] Member always beats extension function
  - [ ] More specific extension beats less specific
  - [ ] Local extension beats imported

- [ ] Extension on generic types
  - [ ] `func <T> List<T>.First(): T`
  - [ ] Match against parameterized types
  - [ ] Handle variance

- [ ] Extensions in class scope
  - [ ] Member extension functions
  - [ ] Access to both `self` instances
  - [ ] `self@Class` disambiguation

- [ ] Interoperability
  - [ ] C# can call extension functions as static methods
  - [ ] Silk can use C# extension methods
  - [ ] Import System.Linq extensions

## Supported Syntax (This Milestone)

### Extension Functions (Kotlin-style)

```silk
// Basic extension function
func String.AddExclamation(): String = self + "!"

func String.Repeat(times: Int): String {
    let builder = StringBuilder()
    for i in 1...times {
        builder.Append(self)
    }
    return builder.ToString()
}

func main() {
    Print("Hello".AddExclamation())  // "Hello!"
    Print("Hi".Repeat(3))            // "HiHiHi"
}

// Extension property
var String.WordCount: Int
    get() = self.Split(" ").Filter { it.IsNotEmpty() }.Count

var String.LastChar: Char
    get() = self[Length - 1]

func main() {
    Print("hello world".WordCount)  // 2
    Print("hello".LastChar)         // 'o'
}

// Extension on nullable type
func String?.OrEmpty(): String = self ?? ""

func String?.IsNullOrBlank(): Boolean = self == null || self.IsBlank()

func main() {
    let s: String? = null
    Print(s.OrEmpty())        // ""
    Print(s.IsNullOrBlank())  // true
}

// Generic extension
func <T> List<T>.SecondOrNull(): T? {
    if Count >= 2 { return self[1] } else { return null }
}

func <T : Comparable<T>> List<T>.IsSorted(): Boolean {
    for i in 0..<Count - 1 {
        if self[i] > self[i + 1] { return false }
    }
    return true
}

// Extension with type parameters (scope functions)
func <T, R> T.Let(block: (T) -> R): R = block(self)

func <T> T.Also(block: (T) -> Unit): T {
    block(self)
    return self
}

// Member extension (inside a class)
class Host {
    func Int.Double(): Int = self * 2

    func Test() {
        Print(5.Double())  // 10 - extension visible here
    }
}

// Extension disambiguation
class A {
    func B.Foo() {
        Print(self)         // B instance
        Print(self@A)       // A instance
    }
}

// Using C# extension methods
import System.Linq.Enumerable

func Main() {
    let numbers = [1, 2, 3, 4, 5]
    let sum = numbers.Sum()  // LINQ extension
    Print(sum)
}
```

### Extension Blocks (Swift-style code partitioning)

```silk
// Primary class definition
class Person(let Name: String, let Email: String) {
    func Greet(): String = "Hello, I'm $Name"
}

// Extension block adds more functionality (can be in same or different file)
extension Person {
    var Initials: String
        get() = Name.Split(" ").Map { it[0] }.JoinToString("")

    func SendEmail(message: String) {
        Mailer.Send(to: Email, body: message)
    }
}

// Extension block with interface conformance
interface Serializable {
    func Serialize(): String
}

extension Person : Serializable {
    func Serialize(): String = """{"name": "$Name", "email": "$Email"}"""
}

// Multiple conformances in one extension
extension Person : Comparable<Person>, Hashable {
    func CompareTo(other: Person): Int = Name.CompareTo(other.Name)
    func GetHashCode(): Int = Name.GetHashCode()
}

// Private helpers in extension (full access to type)
extension Person {
    private func ValidateEmail(): Boolean = Email.Contains("@")

    func IsValid(): Boolean = Name.IsNotEmpty() && ValidateEmail()
}
```

## IL Emission

### Extension Function
```il
// func String.AddExclamation(): String = self + "!"
.method public static string AddExclamation(string 'this') cil managed
{
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.ExtensionAttribute::.ctor()
    .param [1]
    ldarg.0           // load receiver
    ldstr "!"
    call string string::Concat(string, string)
    ret
}
```

### Extension Property
```il
// var String.WordCount: Int
.method public static int32 get_WordCount(string 'this') cil managed
{
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.ExtensionAttribute::.ctor()
    // implementation
}
```

### Static Class for Extension Functions
```il
.class public abstract sealed auto ansi StringExtensions
    extends [System.Runtime]System.Object
{
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.ExtensionAttribute::.ctor()

    .method public static string AddExclamation(string 'this') { ... }
    .method public static int32 get_WordCount(string 'this') { ... }
}
```

### Extension Block (merged into original type)
```silk
class Person(let Name: String)

extension Person {
    func Greet(): String = "Hello, $Name"
}
```

```il
// Extension block members are merged into the original class
.class public auto ansi Person extends [System.Runtime]System.Object
{
    .field public initonly string Name

    // From primary declaration
    .method public specialname rtspecialname instance void .ctor(string name) { ... }

    // From extension block - merged in
    .method public instance string Greet() cil managed
    {
        ldstr "Hello, "
        ldarg.0
        ldfld string Person::Name
        call string string::Concat(string, string)
        ret
    }
}
```

## Resolution Rules

1. **Members first**: `class.method()` always calls member, never extension
2. **Explicit import**: Extensions require import or same package
3. **Type matching**: Receiver type must match or be supertype
4. **Specificity**: More specific receiver type wins
5. **Nullability**: `T?.ext()` matches nullable, `T.ext()` requires non-null

```kotlin
class Example {
    fun foo() = "member"
}

fun Example.foo() = "extension"  // Never called!

fun main() {
    Example().foo()  // "member"
}
```

## Acceptance Criteria

### Extension Functions
- [ ] Extension functions callable on receiver types
- [ ] Extension properties work (getters)
- [ ] Extensions on nullable types work
- [ ] Generic extensions work with inference
- [ ] Member functions take precedence over extension functions
- [ ] Extension functions require import
- [ ] C# can use Silk extension functions as static methods
- [ ] Silk can use C# extension methods

### Extension Blocks
- [ ] Extension blocks can add methods to types
- [ ] Extension blocks can add computed properties
- [ ] Extension blocks can add interface conformance
- [ ] Extension blocks have full access to private members
- [ ] Extension blocks cannot add stored properties (error)
- [ ] Extension blocks limited to same-module types (error for external)
- [ ] Multiple extension blocks merge correctly

## Test Plan

### Extension Functions

```csharp
[Fact]
public void ExtensionFunction_CalledOnReceiver()
{
    var source = @"
        func String.Shout(): String = self.ToUpper() + ""!""
        func main() { Print(""hello"".Shout()) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("HELLO!\n", output);
}

[Fact]
public void ExtensionProperty_HasGetter()
{
    var source = @"
        var String.Doubled: String get() = self + self
        func main() { Print(""hi"".Doubled) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("hihi\n", output);
}

[Fact]
public void ExtensionFunction_OnNullable_WorksWithNull()
{
    var source = @"
        func String?.Safe(): String = self ?? ""(null)""
        func main() {
            let s: String? = null
            Print(s.Safe())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("(null)\n", output);
}

[Fact]
public void ExtensionFunction_MemberTakesPrecedence()
{
    var source = @"
        class Example { func Test() = ""member"" }
        func Example.Test() = ""extension""
        func main() { Print(Example().Test()) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("member\n", output);
}

[Fact]
public void ExtensionFunction_InteropWithCSharp()
{
    var silkSource = @"func Int.Doubled(): Int = self * 2";
    var assembly = CompileSilk(silkSource);

    var type = assembly.GetType("IntExtensions");
    var method = type.GetMethod("Doubled");
    var result = method.Invoke(null, new object[] { 5 });
    Assert.Equal(10, result);
}
```

### Extension Blocks

```csharp
[Fact]
public void ExtensionBlock_AddsMethods()
{
    var source = @"
        class Person(let Name: String)

        extension Person {
            func Greet(): String = ""Hello, "" + Name
        }

        func main() { Print(Person(""Alice"").Greet()) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Hello, Alice\n", output);
}

[Fact]
public void ExtensionBlock_AddsInterfaceConformance()
{
    var source = @"
        interface Greeter {
            func Greet(): String
        }

        class Person(let Name: String)

        extension Person : Greeter {
            func Greet(): String = ""Hi, I'm "" + Name
        }

        func greetAny(g: Greeter) = g.Greet()

        func main() { Print(greetAny(Person(""Bob""))) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Hi, I'm Bob\n", output);
}

[Fact]
public void ExtensionBlock_HasFullAccessToPrivate()
{
    var source = @"
        class Counter(private var count: Int = 0)

        extension Counter {
            func Increment() { count += 1 }
            func Get(): Int = count
        }

        func main() {
            let c = Counter()
            c.Increment()
            c.Increment()
            Print(c.Get())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("2\n", output);
}

[Fact]
public void ExtensionBlock_CannotAddStoredProperties()
{
    var source = @"
        class Person(let Name: String)

        extension Person {
            let Age: Int = 0  // ERROR: cannot add stored property
        }
    ";
    var diagnostics = Compile(source);
    Assert.Contains(diagnostics, d => d.Code == "E0083");
}

[Fact]
public void ExtensionBlock_MultipleExtensions_Merged()
{
    var source = @"
        class Math

        extension Math {
            func Add(a: Int, b: Int): Int = a + b
        }

        extension Math {
            func Mul(a: Int, b: Int): Int = a * b
        }

        func main() {
            let m = Math()
            Print(m.Add(2, 3))
            Print(m.Mul(2, 3))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("5\n6\n", output);
}
```

## Error Messages

### Extension Functions

```
error[E0080]: Extension 'String.Foo' is not imported
  --> src/main.silk:5:10
   |
 5 |     "test".Foo()
   |            ^^^
   |
   = help: import the extension: import mypackage.Foo

error[E0081]: Extension property cannot have backing field
  --> src/main.silk:2:5
   |
 2 |     var String.Prop = "value"
   |     ^^^^^^^^^^^^^^^^^^^^^^^^^
   |
   = help: use custom getter: var String.Prop: String get() = "value"

error[E0082]: Cannot define extension on 'Nothing' type
  --> src/main.silk:1:5
   |
 1 | func Nothing.Foo() { }
   |      ^^^^^^^
```

### Extension Blocks

```
error[E0083]: Extension block cannot add stored property
  --> src/main.silk:4:5
   |
 4 |     let Age: Int = 0
   |     ^^^^^^^^^^^^^^^^^
   |
   = help: use a computed property instead: var Age: Int get() = ...

error[E0084]: Extension block can only extend types in the same module
  --> src/main.silk:1:11
   |
 1 | extension String { }
   |           ^^^^^^
   |
   = help: use extension functions to add methods to external types: func String.MyMethod()

error[E0085]: Duplicate member 'Greet' in extension
  --> src/main.silk:5:5
   |
 5 |     func Greet(): String = "Hi"
   |     ^^^^^^^^^^^^^^^^^^^^^^^^^^^^
   |
   = note: 'Greet' is already defined in the primary class declaration

error[E0086]: Extension block cannot add primary constructor parameters
  --> src/main.silk:1:17
   |
 1 | extension Person(let Age: Int) { }
   |                  ^^^^^^^^^^^^^
```

## Deliverables

1. Extension function declarations (Kotlin-style)
2. Extension property declarations
3. Extensions on nullable types
4. Generic extension support
5. Extension blocks (Swift-style code partitioning)
6. Extension blocks with interface conformance
7. Proper scoping and import rules
8. C# interoperability

## Notes

### Extension Functions
- Extension functions emit to static class named `{ReceiverType}Extensions`
- Multiple extension files for same type: merge into same class
- Consider `@JvmStatic`-like annotation for naming control
- Extension `self` is first parameter, named `$this` in IL

### Extension Blocks
- Extension blocks are purely a compile-time organizational feature
- Members are merged into the original type during compilation
- No runtime overhead or separate type generated
- Similar to C# partial classes but more flexible (can add interface conformance)
- Unlike Swift, cannot extend external types with extension blocks (use extension functions instead)
