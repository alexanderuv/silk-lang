# Milestone 15: Delegation

**Duration**: Weeks 29-30
**Status**: Not Started
**Dependencies**: M14 (Advanced Features)

## Objectives

1. Implement interface delegation (`by`)
2. Add property delegation
3. Implement standard delegates (lazy, observable)
4. Support custom delegate implementations

## Tasks

### Week 29: Interface Delegation

- [ ] Parse delegation syntax
  - [ ] `class C(b: B) : A by b`
  - [ ] Multiple delegations
  - [ ] Delegation expression

- [ ] Implement interface delegation
  - [ ] Forward all interface methods to delegate
  - [ ] Allow override to intercept
  - [ ] Delegate stored as field

- [ ] Handle multiple delegates
  - [ ] Different interfaces to different delegates
  - [ ] Conflict resolution (explicit override)

- [ ] Delegate expression evaluation
  - [ ] Evaluate once at construction
  - [ ] Store result
  - [ ] Access in forwarded methods

### Week 30: Property Delegation

- [ ] Parse property delegation
  - [ ] `val x by delegate`
  - [ ] `var x by delegate`
  - [ ] Explicit type: `val x: T by delegate`

- [ ] Implement delegation protocol
  - [ ] `getValue(thisRef, property): T`
  - [ ] `setValue(thisRef, property, value)` (for var)
  - [ ] `KProperty` metadata

- [ ] Implement lazy delegate
  - [ ] `lazy { initializer }`
  - [ ] Thread-safe by default
  - [ ] LazyThreadSafetyMode options

- [ ] Implement observable delegate
  - [ ] `observable(initial) { old, new -> ... }`
  - [ ] Callback on change
  - [ ] `vetoable` variant

- [ ] Implement map delegation
  - [ ] `val x by map`
  - [ ] Property name as key
  - [ ] For Map with var binding: read/write

- [ ] Local delegated properties
  - [ ] `val x by lazy { ... }` in function
  - [ ] Same delegation protocol

## Supported Syntax (This Milestone)

```kotlin
// Interface delegation
interface Printer {
    fun print(message: String)
    fun println(message: String)
}

class ConsolePrinter : Printer {
    override fun print(message: String) = kotlin.io.print(message)
    override fun println(message: String) = kotlin.io.println(message)
}

class LoggingPrinter(private val delegate: Printer) : Printer by delegate {
    // All Printer methods forwarded to delegate

    // Can override specific methods
    override fun println(message: String) {
        delegate.print("[LOG] ")
        delegate.println(message)
    }
}

fun main() {
    val printer = LoggingPrinter(ConsolePrinter())
    printer.print("Hello ")      // Forwarded directly
    printer.println("World")     // Uses override: "[LOG] World"
}

// Multiple interface delegation
interface A {
    fun a()
}

interface B {
    fun b()
}

class AImpl : A {
    override fun a() = println("A")
}

class BImpl : B {
    override fun b() = println("B")
}

class Combined(a: A, b: B) : A by a, B by b

// Lazy property delegation
class Config {
    val settings: Map<String, String> by lazy {
        println("Loading settings...")
        loadFromFile()
    }

    private fun loadFromFile(): Map<String, String> {
        return mapOf("key" to "value")
    }
}

fun main() {
    val config = Config()
    // Settings not loaded yet
    println(config.settings)  // "Loading settings..." then map
    println(config.settings)  // Just map (cached)
}

// Observable property delegation
class User {
    var name: String by observable("Anonymous") { old, new ->
        println("Name changed from $old to $new")
    }

    var age: Int by vetoable(0) { old, new ->
        new >= 0  // Reject negative ages
    }
}

fun main() {
    val user = User()
    user.name = "Alice"   // "Name changed from Anonymous to Alice"
    user.age = 25         // Accepted
    user.age = -1         // Rejected, stays 25
}

// Map delegation
class UserFromMap(map: Map<String, Any>) {
    val name: String by map
    val age: Int by map
}

fun main() {
    val data = mapOf("name" to "Bob", "age" to 30)
    val user = UserFromMap(data)
    println(user.name)  // "Bob"
    println(user.age)   // 30
}

// Custom delegate
class CachedProperty<T>(private val compute: () -> T) {
    private var cached: T? = null
    private var initialized = false

    operator fun getValue(thisRef: Any?, property: KProperty<*>): T {
        if (!initialized) {
            cached = compute()
            initialized = true
        }
        return cached!!
    }
}

fun <T> cached(compute: () -> T) = CachedProperty(compute)

class Example {
    val expensive: Int by cached {
        println("Computing...")
        42
    }
}

// Local delegated property
fun example() {
    val lazyValue by lazy {
        println("Computed!")
        "Hello"
    }

    println("Before access")
    println(lazyValue)  // "Computed!" then "Hello"
    println(lazyValue)  // Just "Hello"
}

// Delegate with explicit type
val number: Number by lazy { 42 }  // Type is Number, not Int

// Providing delegate (advanced)
class ResourceDelegate<T> {
    operator fun provideDelegate(
        thisRef: Any?,
        prop: KProperty<*>
    ): ReadOnlyProperty<Any?, T> {
        // Validation, setup, etc.
        return object : ReadOnlyProperty<Any?, T> {
            override fun getValue(thisRef: Any?, property: KProperty<*>): T {
                // ...
            }
        }
    }
}
```

## Delegation Protocol

### For `val` (read-only):
```kotlin
operator fun getValue(thisRef: R, property: KProperty<*>): T
```

### For `var` (mutable):
```kotlin
operator fun getValue(thisRef: R, property: KProperty<*>): T
operator fun setValue(thisRef: R, property: KProperty<*>, value: T)
```

### KProperty Interface:
```kotlin
interface KProperty<out V> {
    val name: String
    // ... other metadata
}
```

## IL Emission

### Interface Delegation
```il
// class LoggingPrinter(delegate: Printer) : Printer by delegate
.class public LoggingPrinter implements Printer
{
    .field private class Printer delegate

    // Forwarded method
    .method public virtual void print(string message)
    {
        ldarg.0
        ldfld class Printer LoggingPrinter::delegate
        ldarg.1
        callvirt instance void Printer::print(string)
        ret
    }
}
```

### Lazy Delegation
```il
// val x by lazy { ... }
.field private class [System.Runtime]System.Lazy`1<int32> '<x>k__BackingLazy'

.method public instance int32 get_x()
{
    ldarg.0
    ldfld class [System.Runtime]System.Lazy`1<int32> '<x>k__BackingLazy'
    callvirt instance !0 [System.Runtime]System.Lazy`1<int32>::get_Value()
    ret
}
```

## Acceptance Criteria

- [ ] Interface delegation forwards all methods
- [ ] Can override delegated methods
- [ ] Multiple interface delegation works
- [ ] Lazy delegate evaluates once
- [ ] Observable delegate notifies on change
- [ ] Vetoable can reject changes
- [ ] Map delegation works
- [ ] Custom delegates work
- [ ] Local delegated properties work

## Test Plan

```csharp
[Fact]
public void InterfaceDelegation_ForwardsMethods()
{
    var source = @"
        interface Greeter { fun greet(): String }
        class HelloGreeter : Greeter { override fun greet() = ""Hello"" }
        class PrefixedGreeter(g: Greeter) : Greeter by g

        fun main() {
            val g = PrefixedGreeter(HelloGreeter())
            println(g.greet())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Hello\n", output);
}

[Fact]
public void LazyDelegate_EvaluatesOnce()
{
    var source = @"
        class Example {
            val value: Int by lazy {
                print(""computing "")
                42
            }
        }
        fun main() {
            val e = Example()
            print(e.value)
            print("" "")
            print(e.value)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("computing 42 42", output);
}

[Fact]
public void ObservableDelegate_NotifiesOnChange()
{
    var source = @"
        class User {
            var name: String by observable(""?"") { old, new ->
                print(""$old->$new "")
            }
        }
        fun main() {
            val u = User()
            u.name = ""A""
            u.name = ""B""
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("?->A A->B ", output);
}

[Fact]
public void MapDelegate_ReadsFromMap()
{
    var source = @"
        class Config(map: Map<String, Any>) {
            val host: String by map
            val port: Int by map
        }
        fun main() {
            val c = Config(mapOf(""host"" to ""localhost"", ""port"" to 8080))
            println(""${c.host}:${c.port}"")
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("localhost:8080\n", output);
}
```

## Error Messages

```
error[E0120]: Delegate type must have 'getValue' operator
  --> src/main.silk:3:15
   |
 3 |     val x by InvalidDelegate()
   |              ^^^^^^^^^^^^^^^^^
   |
   = note: required signature: operator fun getValue(thisRef: Any?, property: KProperty<*>): T

error[E0121]: Cannot delegate to interface not implemented by delegate
  --> src/main.silk:2:25
   |
 2 | class C(d: D) : A by d
   |                      ^
   |
   = note: D does not implement A

error[E0122]: Var property requires 'setValue' operator on delegate
  --> src/main.silk:3:15
   |
 3 |     var x by readOnlyDelegate
   |              ^^^^^^^^^^^^^^^^
   |
   = help: use 'val' for read-only delegate, or add setValue to delegate
```

## Deliverables

1. Interface delegation (`by` keyword)
2. Property delegation protocol
3. Built-in lazy delegate
4. Built-in observable/vetoable delegates
5. Map delegation
6. Custom delegate support
7. Local delegated properties

## Notes

- Lazy: use `System.Lazy<T>` for thread safety
- KProperty: lightweight metadata struct
- Interface delegation: generate forwarding methods at compile time
- Multiple delegates: each interface to its own delegate
