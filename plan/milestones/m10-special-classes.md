# Milestone 10: Data Classes & Special Classes

**Duration**: Weeks 19-20
**Status**: Not Started
**Dependencies**: M9 (Null Safety)

## Objectives

1. Implement data classes with auto-generated members
2. Add sealed classes/interfaces
3. Implement object declarations (singletons)
4. Add companion objects

## Tasks

### Week 19: Data Classes

- [ ] Implement `data class` modifier
  - [ ] Parse data class syntax
  - [ ] Validate: at least one primary constructor param
  - [ ] All primary params must be val or var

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

- [ ] Restrict data class features
  - [ ] Cannot be abstract, open, sealed, or inner
  - [ ] Can implement interfaces
  - [ ] Can have body with additional members

### Week 20: Sealed & Objects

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

- [ ] Update IL emitter
  - [ ] Generate data class methods
  - [ ] Emit sealed class hierarchy
  - [ ] Emit singleton pattern for objects
  - [ ] Emit companion as nested class

## Supported Syntax (This Milestone)

```kotlin
// Data class
data class User(
    val id: Int,
    val name: String,
    val email: String
) {
    // Additional members allowed
    val displayName: String get() = "$name <$email>"
}

fun main() {
    val user1 = User(1, "Alice", "alice@test.com")
    val user2 = User(1, "Alice", "alice@test.com")

    println(user1)                    // User(id=1, name=Alice, email=alice@test.com)
    println(user1 == user2)           // true (structural equality)
    println(user1.hashCode())

    // Copy with changes
    val user3 = user1.copy(name = "Bob")
    println(user3)                    // User(id=1, name=Bob, email=alice@test.com)

    // Destructuring
    val (id, name, email) = user1
    println("$id: $name")
}

// Sealed class hierarchy
sealed class Result<out T> {
    data class Success<T>(val value: T) : Result<T>()
    data class Error(val message: String) : Result<Nothing>()
    object Loading : Result<Nothing>()
}

fun handleResult(result: Result<String>): String = when (result) {
    is Result.Success -> "Got: ${result.value}"
    is Result.Error -> "Error: ${result.message}"
    Result.Loading -> "Loading..."
    // No else needed - exhaustive
}

// Sealed interface
sealed interface Command {
    data class Start(val id: String) : Command
    data class Stop(val id: String) : Command
    object Reset : Command
}

// Object declaration (singleton)
object Logger {
    private var logs: List<String> = []

    mutating func Log(message: String) {
        logs = logs + [message]
        Print(message)
    }

    func GetLogs(): List<String> = logs
}

fun main() {
    Logger.log("Starting...")
    Logger.log("Processing...")
    println(Logger.getLogs().size)  // 2
}

// Companion object
class MyClass {
    companion object Factory {
        fun create(): MyClass = MyClass()

        const val VERSION = "1.0"
    }

    fun doSomething() { }
}

fun main() {
    val instance = MyClass.create()      // Via companion
    println(MyClass.VERSION)             // "1.0"
    println(MyClass.Factory.VERSION)     // Also works with name
}

// Companion implementing interface
interface Factory<T> {
    fun create(): T
}

class Widget {
    companion object : Factory<Widget> {
        override fun create() = Widget()
    }
}

fun <T> build(factory: Factory<T>): T = factory.create()

fun main() {
    val widget = build(Widget)  // Pass companion as Factory
}
```

## IL Emission

### Data Class Members
```il
// equals(other: Any?): Boolean
.method public hidebysig virtual instance bool Equals(object other)
{
    ldarg.1
    isinst User
    brfalse.s IL_FALSE
    ldarg.0
    ldfld int32 User::id
    ldarg.1
    unbox.any User
    ldfld int32 User::id
    bne.un.s IL_FALSE
    // ... compare other fields
    ldc.i4.1
    ret
IL_FALSE:
    ldc.i4.0
    ret
}

// hashCode(): Int
.method public hidebysig virtual instance int32 GetHashCode()
{
    ldc.i4 17          // initial value
    ldc.i4 31          // multiplier
    ldarg.0
    ldfld int32 User::id
    mul
    add
    // ... combine other fields
    ret
}

// copy(...)
.method public hidebysig instance class User copy(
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

## Acceptance Criteria

- [ ] Data class generates all required members
- [ ] `equals`/`hashCode` are consistent
- [ ] `copy` allows partial changes
- [ ] Destructuring works with components
- [ ] Sealed exhaustiveness eliminates else
- [ ] Objects are true singletons
- [ ] Companion members accessible via class name

## Test Plan

```csharp
[Fact]
public void DataClass_Equals_StructuralEquality()
{
    var source = @"
        data class Point(val x: Int, val y: Int)
        fun main() {
            val p1 = Point(1, 2)
            val p2 = Point(1, 2)
            val p3 = Point(1, 3)
            println(p1 == p2)
            println(p1 == p3)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("true\nfalse\n", output);
}

[Fact]
public void DataClass_Copy_CreatesModifiedCopy()
{
    var source = @"
        data class User(val name: String, val age: Int)
        fun main() {
            val u1 = User(""Alice"", 30)
            val u2 = u1.copy(age = 31)
            println(u2)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("User(name=Alice, age=31)\n", output);
}

[Fact]
public void Sealed_WhenExhaustive_NoElseNeeded()
{
    var source = @"
        sealed class Expr
        data class Num(val value: Int) : Expr()
        data class Add(val left: Expr, val right: Expr) : Expr()

        fun eval(e: Expr): Int = when (e) {
            is Num -> e.value
            is Add -> eval(e.left) + eval(e.right)
        }
        fun main() { println(eval(Add(Num(1), Num(2)))) }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("3\n", output);
}

[Fact]
public void Object_IsSingleton()
{
    var source = @"
        object Counter {
            var count = 0
            fun increment() { count = count + 1 }
        }
        fun main() {
            Counter.increment()
            Counter.increment()
            println(Counter.count)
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
                fun create() = MyClass()
            }
        }
        fun main() {
            val x = MyClass.create()
            println(""created"")
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("created\n", output);
}
```

## Error Messages

```
error[E0070]: Data class must have at least one primary constructor parameter
  --> src/main.silk:1:1
   |
 1 | data class Empty
   | ^^^^^^^^^^^^^^^^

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
```

## Deliverables

1. Data classes with equals/hashCode/toString/copy/componentN
2. Sealed classes and interfaces
3. Exhaustive when for sealed types
4. Object declarations (singletons)
5. Companion objects

## Notes

- Data class: consider `[System.Runtime.CompilerServices.Record]` attribute
- Sealed: track subclasses at compile time
- Object: use `Lazy<T>` or double-checked locking
- Companion: can be referenced as `ClassName.Companion` or just `ClassName`
