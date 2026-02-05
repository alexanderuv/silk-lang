# Milestone 11: Sealed Types, Objects & Enums

**Duration**: Weeks 21-22
**Status**: Not Started
**Dependencies**: M10 (Null Safety)

## Objectives

1. Implement classes with auto-generated members
2. Add sealed classes/interfaces
3. Implement object declarations (singletons)
4. Add companion objects
5. Implement enum classes with properties and methods

## Tasks

### Week 21: Classes with Auto-Generated Members & Sealed Types

- [ ] Implement auto-generated members for classes with primary constructors
  - [ ] Parse class syntax with primary constructor
  - [ ] Validate: at least one primary constructor param for auto-generation
  - [ ] All primary params must be let or var

- [ ] Generate `equals()` method
  - [ ] Compare all primary constructor properties
  - [ ] Handle null correctly
  - [ ] Type check before comparison

- [ ] Generate `hashCode()` method
  - [ ] Combine hashes of all primary properties
  - [ ] Consistent with equals

- [ ] Generate `toString()` method
  - [ ] Format: `ClassName(prop1=value1, prop2=value2)`
  - [ ] Include all primary properties

- [ ] Generate `copy()` method
  - [ ] Same parameters as primary constructor
  - [ ] All parameters have default = current value
  - [ ] Return new instance with changes

- [ ] Generate `componentN()` methods
  - [ ] `component1()`, `component2()`, etc.
  - [ ] For destructuring support
  - [ ] One per primary property

- [ ] Restrict auto-generated member features
  - [ ] Cannot be abstract, open, sealed, or inner
  - [ ] Can implement interfaces
  - [ ] Can have body with additional members

- [ ] Implement sealed classes
  - [ ] Parse `sealed class` syntax
  - [ ] Subclasses must be in same file
  - [ ] Track known subclasses
  - [ ] Enable exhaustive when

- [ ] Implement sealed interfaces
  - [ ] Parse `sealed interface` syntax
  - [ ] Same file restriction
  - [ ] Implementations tracked

- [ ] Implement exhaustive when
  - [ ] When subject is sealed type
  - [ ] All subclasses covered → no else needed
  - [ ] Error if not exhaustive and no else

### Week 22: Objects, Companions & Enums

- [ ] Implement object declarations
  - [ ] Parse `object Name { }` syntax
  - [ ] Single instance (singleton)
  - [ ] Lazy initialization
  - [ ] Can implement interfaces
  - [ ] Access via name directly

- [ ] Implement companion objects
  - [ ] Parse `companion object { }` in class
  - [ ] Only one per class
  - [ ] Optional name
  - [ ] Members accessible via class name
  - [ ] Can implement interfaces

- [ ] Implement enum classes
  - [ ] Parse `enum class Name { ENTRY1, ENTRY2 }` syntax
  - [ ] Each entry is a singleton instance
  - [ ] Enum entries can have constructor arguments
  - [ ] Enum entries can override methods
  - [ ] Auto-generate `values()` and `valueOf()`
  - [ ] Support `ordinal` and `name` properties
  - [ ] Enums can implement interfaces
  - [ ] Enums can have properties and methods

- [ ] Update IL emitter
  - [ ] Generate auto-generated class methods (Equals, GetHashCode, ToString, Copy, ComponentN)
  - [ ] Emit sealed class hierarchy
  - [ ] Emit singleton pattern for objects
  - [ ] Emit companion as nested class
  - [ ] Emit enums as .NET enum + entry classes

## Supported Syntax (This Milestone)

```silk
// Class with auto-generated members (Equals, GetHashCode, ToString, Copy, ComponentN)
class User(
    let Id: Int,
    let Name: String,
    let Email: String
) {
    // Additional members allowed
    var DisplayName: String
        get() = "$Name <$Email>"
}

func Main() {
    let user1 = User(1, "Alice", "alice@test.com")
    let user2 = User(1, "Alice", "alice@test.com")

    Print(user1)                    // User(Id=1, Name=Alice, Email=alice@test.com)
    Print(user1 == user2)           // true (structural equality)
    Print(user1.GetHashCode())

    // Copy with changes
    let user3 = user1.Copy(Name: "Bob")
    Print(user3)                    // User(Id=1, Name=Bob, Email=alice@test.com)

    // Destructuring
    let (id, name, email) = user1
    Print("$id: $name")
}

// Sealed class hierarchy
sealed class Result<out T> {
    class Success<T>(let Value: T) : Result<T>()
    class Error(let Message: String) : Result<Nothing>()
    object Loading : Result<Nothing>()
}

func HandleResult(result: Result<String>): String = when result {
    is Result.Success -> "Got: ${result.Value}"
    is Result.Error -> "Error: ${result.Message}"
    Result.Loading -> "Loading..."
    // No else needed - exhaustive
}

// Sealed interface
sealed interface Command {
    class Start(let Id: String) : Command
    class Stop(let Id: String) : Command
    object Reset : Command
}

// Object declaration (singleton)
object Logger {
    private var Logs: List<String> = []

    func Log(message: String) {
        Logs = Logs + [message]
        Print(message)
    }

    func GetLogs(): List<String> = Logs
}

func Main() {
    Logger.Log("Starting...")
    Logger.Log("Processing...")
    Print(Logger.GetLogs().Count)  // 2
}

// Companion object
class MyClass {
    companion object Factory {
        func Create(): MyClass = MyClass()

        let VERSION = "1.0"
    }

    func DoSomething() { }
}

func Main() {
    let instance = MyClass.Create()      // Via companion
    Print(MyClass.VERSION)               // "1.0"
    Print(MyClass.Factory.VERSION)       // Also works with name
}

// Companion implementing interface
interface Factory<T> {
    func Create(): T
}

class Widget {
    companion object : Factory<Widget> {
        override func Create() = Widget()
    }
}

func<T> Build(factory: Factory<T>): T = factory.Create()

func Main() {
    let widget = Build(Widget)  // Pass companion as Factory
}

// ===================
// ENUM CLASSES (NEW)
// ===================

// Simple enum
enum class Direction {
    NORTH,
    SOUTH,
    EAST,
    WEST
}

func Main() {
    let dir = Direction.NORTH
    Print(dir.Name)      // "NORTH"
    Print(dir.Ordinal)   // 0

    // All values
    for d in Direction.Values() {
        Print(d)
    }

    // Parse from string
    let parsed = Direction.ValueOf("EAST")
}

// Enum with properties (defined in body, entries provide values)
enum class Color {
    RED(0xFF0000),
    GREEN(0x00FF00),
    BLUE(0x0000FF);

    let Rgb: Int

    init(rgb: Int) {
        Rgb = rgb
    }

    func ToHex(): String = Rgb.ToString("X6")
}

func Main() {
    let color = Color.RED
    Print(color.Rgb)       // 16711680
    Print(color.ToHex())   // "FF0000"
}

// Enum with abstract method (each entry overrides)
enum class Operation {
    ADD {
        override func Apply(a: Int, b: Int): Int = a + b
    },
    SUBTRACT {
        override func Apply(a: Int, b: Int): Int = a - b
    },
    MULTIPLY {
        override func Apply(a: Int, b: Int): Int = a * b
    };

    abstract func Apply(a: Int, b: Int): Int
}

func Calculate(op: Operation, x: Int, y: Int): Int = op.Apply(x, y)

func Main() {
    Print(Calculate(Operation.ADD, 5, 3))       // 8
    Print(Calculate(Operation.MULTIPLY, 5, 3)) // 15
}

// Enum implementing interface
interface Describable {
    func Describe(): String
}

enum class Planet : Describable {
    MERCURY(3.303e23, 2.4397e6),
    VENUS(4.869e24, 6.0518e6),
    EARTH(5.976e24, 6.37814e6);

    let Mass: Double
    let Radius: Double

    init(mass: Double, radius: Double) {
        Mass = mass
        Radius = radius
    }

    override func Describe(): String = "$Name: mass=$Mass, radius=$Radius"

    func SurfaceGravity(): Double {
        let G = 6.67300e-11
        return G * Mass / (Radius * Radius)
    }
}

// Exhaustive when with enum
func ToSymbol(dir: Direction): String = when dir {
    Direction.NORTH -> "^"
    Direction.SOUTH -> "v"
    Direction.EAST -> ">"
    Direction.WEST -> "<"
    // No else needed - exhaustive
}
```

## IL Emission

### Auto-Generated Class Members
```il
// Equals(other: Any?): Boolean
.method public hidebysig virtual instance bool Equals(object other)
{
    ldarg.1
    isinst User
    brfalse.s IL_FALSE
    ldarg.0
    ldfld int32 User::Id
    ldarg.1
    unbox.any User
    ldfld int32 User::Id
    bne.un.s IL_FALSE
    // ... compare other fields
    ldc.i4.1
    ret
IL_FALSE:
    ldc.i4.0
    ret
}

// GetHashCode(): Int
.method public hidebysig virtual instance int32 GetHashCode()
{
    ldc.i4 17          // initial value
    ldc.i4 31          // multiplier
    ldarg.0
    ldfld int32 User::Id
    mul
    add
    // ... combine other fields
    ret
}

// Copy(...)
.method public hidebysig instance class User Copy(
    [opt] int32 id,
    [opt] string name,
    [opt] string email)
{
    // Create new instance with params (or current values)
}
```

### Object (Singleton)
```il
.class public sealed Logger extends [System.Runtime]System.Object
{
    .field private static class Logger '<Instance>k__BackingField'
    .field private static bool '<initialized>k__BackingField'
    .field private static object '<lock>k__BackingField'

    .property class Logger Instance()
    {
        .get class Logger Logger::get_Instance()
    }

    .method private static class Logger get_Instance()
    {
        // Double-checked locking or Lazy<T>
    }

    .method private hidebysig specialname rtspecialname
        instance void .ctor()
    {
        // Private constructor
    }
}
```

### Companion Object
```il
.class public MyClass
{
    .class nested public sealed Factory extends [System.Runtime]System.Object
    {
        .field private static class Factory '<Instance>k__BackingField'
        // ... singleton pattern
    }

    .field private static class Factory 'Companion'

    .method private static void .cctor()
    {
        // Initialize companion singleton
    }
}
```

### Enum Class
```il
// enum class Direction { NORTH, SOUTH, EAST, WEST }
.class public sealed Direction extends [System.Runtime]System.Enum
{
    .field public specialname rtspecialname int32 value__

    .field public static literal valuetype Direction NORTH = int32(0)
    .field public static literal valuetype Direction SOUTH = int32(1)
    .field public static literal valuetype Direction EAST = int32(2)
    .field public static literal valuetype Direction WEST = int32(3)
}

// Enum with properties: emit as sealed class with static instances
// enum class Color { RED(0xFF0000), ... ; let Rgb: Int; init(rgb: Int) { ... } }
.class public abstract sealed Color extends [System.Runtime]System.Object
{
    .field public initonly int32 Rgb
    .field public initonly int32 Ordinal
    .field public initonly string Name

    .field public static initonly class Color RED
    .field public static initonly class Color GREEN
    .field public static initonly class Color BLUE

    .method private static void .cctor()
    {
        // Initialize RED, GREEN, BLUE instances
    }

    .method public static class Color[] Values() { ... }
    .method public static class Color ValueOf(string name) { ... }
}
```

## Acceptance Criteria

- [ ] Class with primary constructor generates all required members
- [ ] `Equals`/`GetHashCode` are consistent
- [ ] `Copy` allows partial changes
- [ ] Destructuring works with components
- [ ] Sealed exhaustiveness eliminates else
- [ ] Objects are true singletons
- [ ] Companion members accessible via class name
- [ ] Simple enums work with `Values()` and `ValueOf()`
- [ ] Enums with constructor parameters work
- [ ] Enums with methods work
- [ ] Enums with abstract methods + overrides work
- [ ] Exhaustive `when` on enums requires no else

## Test Plan

```csharp
[Fact]
public void Class_Equals_StructuralEquality()
{
    var source = @"
        class Point(let X: Int, let Y: Int)
        func Main() {
            let p1 = Point(1, 2)
            let p2 = Point(1, 2)
            let p3 = Point(1, 3)
            Print(p1 == p2)
            Print(p1 == p3)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("true\nfalse\n", output);
}

[Fact]
public void Class_Copy_CreatesModifiedCopy()
{
    var source = @"
        class User(let Name: String, let Age: Int)
        func Main() {
            let u1 = User(""Alice"", 30)
            let u2 = u1.Copy(Age: 31)
            Print(u2)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("User(Name=Alice, Age=31)\n", output);
}

[Fact]
public void Sealed_WhenExhaustive_NoElseNeeded()
{
    var source = @"
        sealed class Expr
        class Num(let Value: Int) : Expr()
        class Add(let Left: Expr, let Right: Expr) : Expr()

        func Eval(e: Expr): Int = when e {
            is Num -> e.Value
            is Add -> Eval(e.Left) + Eval(e.Right)
        }
        func Main() { Print(Eval(Add(Num(1), Num(2)))) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("3\n", output);
}

[Fact]
public void Object_IsSingleton()
{
    var source = @"
        object Counter {
            var Count = 0
            func Increment() { Count = Count + 1 }
        }
        func Main() {
            Counter.Increment()
            Counter.Increment()
            Print(Counter.Count)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("2\n", output);
}

[Fact]
public void Companion_AccessibleViaClassName()
{
    var source = @"
        class MyClass {
            companion object {
                func Create() = MyClass()
            }
        }
        func Main() {
            let x = MyClass.Create()
            Print(""created"")
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("created\n", output);
}

[Fact]
public void Enum_BasicUsage()
{
    var source = @"
        enum class Direction { NORTH, SOUTH, EAST, WEST }
        func Main() {
            let dir = Direction.NORTH
            Print(dir.Name)
            Print(dir.Ordinal)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("NORTH\n0\n", output);
}

[Fact]
public void Enum_WithProperties()
{
    var source = @"
        enum class Color {
            RED(0xFF0000),
            GREEN(0x00FF00),
            BLUE(0x0000FF);

            let Rgb: Int

            init(rgb: Int) {
                Rgb = rgb
            }
        }
        func Main() {
            Print(Color.RED.Rgb)
            Print(Color.GREEN.Rgb)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("16711680\n65280\n", output);
}

[Fact]
public void Enum_ValuesAndValueOf()
{
    var source = @"
        enum class Status { PENDING, ACTIVE, COMPLETED }
        func Main() {
            Print(Status.Values().Count)
            Print(Status.ValueOf(""ACTIVE"").Ordinal)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("3\n1\n", output);
}

[Fact]
public void Enum_ExhaustiveWhen()
{
    var source = @"
        enum class Light { RED, YELLOW, GREEN }
        func Action(light: Light): String = when light {
            Light.RED -> ""Stop""
            Light.YELLOW -> ""Caution""
            Light.GREEN -> ""Go""
        }
        func Main() { Print(Action(Light.GREEN)) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Go\n", output);
}
```

## Error Messages

```
error[E0070]: Class with auto-generated members must have at least one primary constructor parameter
  --> src/main.silk:1:1
   |
 1 | class Empty
   | ^^^^^^^^^^^

error[E0071]: 'when' expression on sealed type must be exhaustive
  --> src/main.silk:5:5
   |
 5 |     when (result) {
   |     ^^^^
   |
   = note: missing cases: Result.Loading
   = help: add missing cases or 'else' branch

error[E0072]: Sealed class subclass must be in same file
  --> src/other.silk:1:1
   |
 1 | class Derived : SealedBase()
   | ^^^^^^^^^^^^^^^^^^^^^^^^^^^^
   |
   = note: SealedBase is defined in base.silk

error[E0073]: Enum entry 'INVALID' not found in 'Direction'
  --> src/main.silk:3:10
   |
 3 |     Direction.ValueOf("INVALID")
   |               ^^^^^^^^^^^^^^^^^
   |
   = help: valid entries are: NORTH, SOUTH, EAST, WEST

error[E0074]: Enum class cannot be extended
  --> src/main.silk:2:1
   |
 2 | class MyDirection : Direction
   | ^^^^^^^^^^^^^^^^^^^^^^^^^^^^^
   |
   = note: enum classes are implicitly final

error[E0075]: 'when' expression on enum must be exhaustive
  --> src/main.silk:5:5
   |
 5 |     when (dir) {
   |     ^^^^
   |
   = note: missing cases: Direction.WEST
   = help: add missing cases or 'else' branch
```

## Deliverables

1. Classes with auto-generated Equals/GetHashCode/ToString/Copy/ComponentN
2. Sealed classes and interfaces
3. Exhaustive when for sealed types
4. Object declarations (singletons)
5. Companion objects
6. Enum classes with properties and methods
7. Enum `Values()` and `ValueOf()` methods
8. Exhaustive when for enum types

## Notes

- Classes with auto-generated members: consider `[System.Runtime.CompilerServices.Record]` attribute
- Sealed: track subclasses at compile time
- Object: use `Lazy<T>` or double-checked locking
- Companion: can be referenced as `ClassName.Companion` or just `ClassName`
- Simple enums: emit as .NET `enum` for interop
- Complex enums (with properties/methods): emit as sealed class with static instances
- Enum `Name`/`Ordinal`: standard properties like Kotlin
