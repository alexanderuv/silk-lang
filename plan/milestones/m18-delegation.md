# Milestone 18: Delegation

**Duration**: Weeks 35-36
**Status**: Not Started
**Dependencies**: M17 (Standard Library)

## Objectives

1. Implement interface delegation (`by`)
2. Add property delegation
3. Implement standard delegates (lazy, observable)
4. Support custom delegate implementations

## Tasks

### Week 35: Interface Delegation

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

### Week 36: Property Delegation

**Note**: Property delegation syntax (`let x by delegate`) is not yet in the grammar.
The grammar needs to be extended to support this feature. See `grammar/silk.ebnf`.
The `by` keyword currently only supports interface delegation in class declarations.

- [ ] Extend grammar for property delegation
  - [ ] Add `by` clause to `propertyDeclaration`
  - [ ] `let x by delegate`
  - [ ] `var x by delegate`
  - [ ] Explicit type: `let x: T by delegate`

- [ ] Implement delegation protocol
  - [ ] `GetValue(thisRef, property): T`
  - [ ] `SetValue(thisRef, property, value)` (for var)
  - [ ] `PropertyInfo` metadata

- [ ] Implement lazy delegate
  - [ ] `Lazy { initializer }`
  - [ ] Thread-safe by default
  - [ ] LazyThreadSafetyMode options

- [ ] Implement observable delegate
  - [ ] `Observable(initial) { old, new -> ... }`
  - [ ] Callback on change
  - [ ] `Vetoable` variant

- [ ] Implement dictionary delegation
  - [ ] `let x by dict`
  - [ ] Property name as key
  - [ ] For Dictionary with var binding: read/write

- [ ] Local delegated properties
  - [ ] `let x by Lazy { ... }` in function
  - [ ] Same delegation protocol

## Supported Syntax (This Milestone)

```silk
// Interface delegation
interface Printer {
    func Print(message: String)
    func PrintLine(message: String)
}

class ConsolePrinter : Printer {
    override func Print(message: String) = Console.Write(message)
    override func PrintLine(message: String) = Console.WriteLine(message)
}

class LoggingPrinter(private let delegate: Printer) : Printer by delegate {
    // All Printer methods forwarded to delegate

    // Can override specific methods
    override func PrintLine(message: String) {
        delegate.Print("[LOG] ")
        delegate.PrintLine(message)
    }
}

func Main() {
    let printer = LoggingPrinter(ConsolePrinter())
    printer.Print("Hello ")       // Forwarded directly
    printer.PrintLine("World")    // Uses override: "[LOG] World"
}

// Multiple interface delegation
interface A {
    func DoA()
}

interface B {
    func DoB()
}

class AImpl : A {
    override func DoA() = Print("A")
}

class BImpl : B {
    override func DoB() = Print("B")
}

class Combined(a: A, b: B) : A by a, B by b

// Lazy property delegation
class Config {
    let Settings: Dictionary<String, String> by Lazy {
        Print("Loading settings...")
        LoadFromFile()
    }

    private func LoadFromFile(): Dictionary<String, String> {
        return ["key": "value"]
    }
}

func Main() {
    let config = Config()
    // Settings not loaded yet
    Print(config.Settings)  // "Loading settings..." then dictionary
    Print(config.Settings)  // Just dictionary (cached)
}

// Observable property delegation
class User {
    var Name: String by Observable("Anonymous") { old, new ->
        Print("Name changed from $old to $new")
    }

    var Age: Int by Vetoable(0) { old, new ->
        new >= 0  // Reject negative ages
    }
}

func Main() {
    let user = User()
    user.Name = "Alice"   // "Name changed from Anonymous to Alice"
    user.Age = 25         // Accepted
    user.Age = -1         // Rejected, stays 25
}

// Dictionary delegation
class UserFromDictionary(dict: Dictionary<String, Any>) {
    let Name: String by dict
    let Age: Int by dict
}

func Main() {
    let data = ["Name": "Bob", "Age": 30]
    let user = UserFromDictionary(data)
    Print(user.Name)  // "Bob"
    Print(user.Age)   // 30
}

// Custom delegate
class CachedProperty<T>(private let compute: () -> T) {
    private var cached: T? = null
    private var initialized = false

    operator func GetValue(thisRef: Any?, property: PropertyInfo): T {
        if !initialized {
            cached = compute()
            initialized = true
        }
        return cached!!
    }
}

func<T> Cached(compute: () -> T) = CachedProperty(compute)

class Example {
    let Expensive: Int by Cached {
        Print("Computing...")
        42
    }
}

// Local delegated property
func Example() {
    let lazyValue by Lazy {
        Print("Computed!")
        "Hello"
    }

    Print("Before access")
    Print(lazyValue)  // "Computed!" then "Hello"
    Print(lazyValue)  // Just "Hello"
}

// Delegate with explicit type
let Number: Number by Lazy { 42 }  // Type is Number, not Int

// Providing delegate (advanced)
class ResourceDelegate<T> {
    operator func ProvideDelegate(
        thisRef: Any?,
        prop: PropertyInfo
    ): ReadOnlyProperty<Any?, T> {
        // Validation, setup, etc.
        return object : ReadOnlyProperty<Any?, T> {
            override func GetValue(thisRef: Any?, property: PropertyInfo): T {
                // ...
            }
        }
    }
}
```

## Delegation Protocol

### For `let` (read-only):
```silk
operator func GetValue(thisRef: R, property: PropertyInfo): T
```

### For `var` (mutable):
```silk
operator func GetValue(thisRef: R, property: PropertyInfo): T
operator func SetValue(thisRef: R, property: PropertyInfo, value: T)
```

### PropertyInfo Interface:
```silk
interface PropertyInfo {
    let Name: String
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
    .method public virtual void Print(string message)
    {
        ldarg.0
        ldfld class Printer LoggingPrinter::delegate
        ldarg.1
        callvirt instance void Printer::Print(string)
        ret
    }
}
```

### Lazy Delegation
```il
// let x by Lazy { ... }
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
- [ ] Dictionary delegation works
- [ ] Custom delegates work
- [ ] Local delegated properties work

## Test Plan

```csharp
[Fact]
public void InterfaceDelegation_ForwardsMethods()
{
    var source = @"
        interface Greeter { func Greet(): String }
        class HelloGreeter : Greeter { override func Greet() = ""Hello"" }
        class PrefixedGreeter(g: Greeter) : Greeter by g

        func Main() {
            let g = PrefixedGreeter(HelloGreeter())
            Print(g.Greet())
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
            let Value: Int by Lazy {
                Print(""computing "")
                42
            }
        }
        func Main() {
            let e = Example()
            Print(e.Value)
            Print("" "")
            Print(e.Value)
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
            var Name: String by Observable(""?"") { old, new ->
                Print(""$old->$new "")
            }
        }
        func Main() {
            let u = User()
            u.Name = ""A""
            u.Name = ""B""
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("?->A A->B ", output);
}

[Fact]
public void MapDelegate_ReadsFromMap()
{
    var source = @"
        class Config(dict: Dictionary<String, Any>) {
            let Host: String by dict
            let Port: Int by dict
        }
        func Main() {
            let c = Config([""Host"": ""localhost"", ""Port"": 8080])
            Print(""${c.Host}:${c.Port}"")
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("localhost:8080\n", output);
}
```

## Error Messages

```
error[E0120]: Delegate type must have 'GetValue' operator
  --> src/main.silk:3:15
   |
 3 |     let x by InvalidDelegate()
   |              ^^^^^^^^^^^^^^^^^
   |
   = note: required signature: operator func GetValue(thisRef: Any?, property: PropertyInfo): T

error[E0121]: Cannot delegate to interface not implemented by delegate
  --> src/main.silk:2:25
   |
 2 | class C(d: D) : A by d
   |                      ^
   |
   = note: D does not implement A

error[E0122]: Var property requires 'SetValue' operator on delegate
  --> src/main.silk:3:15
   |
 3 |     var x by readOnlyDelegate
   |              ^^^^^^^^^^^^^^^^
   |
   = help: use 'let' for read-only delegate, or add SetValue to delegate
```

## Deliverables

1. Interface delegation (`by` keyword)
2. Property delegation protocol
3. Built-in lazy delegate
4. Built-in observable/vetoable delegates
5. Dictionary delegation
6. Custom delegate support
7. Local delegated properties

## Notes

- Lazy: use `System.Lazy<T>` for thread safety
- PropertyInfo: lightweight metadata struct wrapping .NET PropertyInfo
- Interface delegation: generate forwarding methods at compile time
- Multiple delegates: each interface to its own delegate
