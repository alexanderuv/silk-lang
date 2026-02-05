# Milestone 16: .NET Interoperability

**Duration**: Weeks 31-32
**Status**: Not Started
**Dependencies**: M15 (Advanced Features)

## Objectives

1. Enable seamless use of any .NET library
2. Ensure Silk types are consumable from C#/F#
3. Support .NET async/await
4. Implement attribute support

## Tasks

### Week 31: Consuming .NET Libraries

- [ ] Reference assembly loading
  - [ ] Read .NET metadata
  - [ ] Import types, methods, properties
  - [ ] Handle generics
  - [ ] Handle nullability annotations

- [ ] Type mapping
  - [ ] .NET primitives to Silk types
  - [ ] .NET collections to Silk collections
  - [ ] Generic type instantiation
  - [ ] Nullable reference types

- [ ] Method calls to .NET
  - [ ] Instance methods
  - [ ] Static methods
  - [ ] Extension methods (LINQ)
  - [ ] Property access
  - [ ] Indexers
  - [ ] Events (subscribe/unsubscribe)

- [ ] Constructor calls
  - [ ] `ClassName(args)` syntax
  - [ ] Overload resolution
  - [ ] Labeled arguments if supported

- [ ] Import statements
  - [ ] `import System.Collections.Generic.*`
  - [ ] Type aliases
  - [ ] Static imports

### Week 32: Exposing Silk to .NET & Async

- [ ] Generate .NET-compatible types
  - [ ] Correct visibility
  - [ ] Properties as .NET properties
  - [ ] Methods with CLSCompliant signatures
  - [ ] XML documentation comments

- [ ] Implement attributes
  - [ ] Add `[Attribute]` syntax to grammar (see grammar/silk.ebnf)
  - [ ] Parse `[Attribute]` syntax
  - [ ] Map to .NET custom attributes
  - [ ] Attribute arguments
  - [ ] Attribute targets

- [ ] Implement async/await
  - [ ] Add `async` modifier to grammar (see grammar/silk.ebnf)
  - [ ] `async func` functions (Silk syntax)
  - [ ] Map to `async` in IL
  - [ ] Return `Task<T>`
  - [ ] `await` expressions

- [ ] Async interop
  - [ ] Call .NET async methods
  - [ ] `.await()` or `await` keyword
  - [ ] Handle `Task` and `ValueTask`
  - [ ] Cancellation tokens

- [ ] Exception handling
  - [ ] try/catch/finally
  - [ ] Throw .NET exceptions
  - [ ] Catch by type
  - [ ] Exception hierarchy

- [ ] NuGet package support
  - [ ] Reference NuGet packages
  - [ ] Resolve transitive dependencies
  - [ ] Framework targeting

## Supported Syntax (This Milestone)

```silk
// Importing .NET types
import System.Collections.Generic.Dictionary
import System.Net.Http.HttpClient
import System.Text.Json.JsonSerializer
import System.Linq.*  // Extension methods

// Using .NET classes
func Main() {
    let dict = Dictionary<String, Int>()
    dict["one"] = 1
    dict["two"] = 2

    for (key, value) in dict {
        Print("$key = $value")
    }
}

// Using LINQ
func Main() {
    let numbers = [1, 2, 3, 4, 5]
    let sum = numbers.Sum()           // LINQ extension
    let evens = numbers.Where { it % 2 == 0 }.ToList()
    Print(evens)
}

// Async/await
// NOTE: Async syntax needs grammar addition. Proposed: `async func` modifier
// For now, showing the intended semantics:
async func FetchData(url: String): String {
    let client = HttpClient()
    return client.GetStringAsync(url).await()
}

async func Main() {
    let data = FetchData("https://api.example.com/data")
    Print(data)
}

// Multiple async calls
async func FetchAll(): List<String> {
    let urls = ["url1", "url2", "url3"]
    return urls.Map { url ->
        async { FetchData(url) }  // Launch concurrent
    }.awaitAll()
}

// Async with timeout
async func FetchWithTimeout(url: String): String? {
    return withTimeoutOrNull(5000) {
        FetchData(url)
    }
}

// Attributes
// NOTE: Attribute syntax needs grammar addition. Proposed: `[Attribute]` syntax
// For now, showing the intended semantics:
// [Serializable]
class User(let Name: String, let Age: Int)

// [Deprecated("Use NewMethod instead")]
func OldMethod() { }

// [DotNetStatic]
func StaticForDotNet() { }

// NOTE: Custom attributes need grammar addition
// Proposed syntax for attribute declaration:
// class MyAttribute : Attribute {
//     let Value: String
//     init(value: String) { self.Value = value }
// }

// [MyAttribute("test")]
class MyClass

// Exception handling
func RiskyOperation(): Int {
    try {
        return parseInt("not a number")
    } catch (e: NumberFormatException) {
        Print("Invalid number: ${e.message}")
        return 0
    } catch (e: Exception) {
        Print("Unexpected error")
        throw e
    } finally {
        Print("Cleanup")
    }
}

// Working with events
class Button {
    func OnClick(handler: () -> Unit) {
        // Event subscription
    }
}

func Main() {
    let button = Button()
    button.OnClick {
        Print("Clicked!")
    }
}

// Nullable interop with .NET
func ProcessNetObject(obj: NetClass) {
    // obj.NullableProperty is String? in Silk
    let name = obj.NullableProperty ?: "default"

    // .NET method returning nullable
    let result: String? = obj.MaybeGetValue()
}

// Using .NET value types
func Main() {
    let guid = System.Guid.NewGuid()
    let dateTime = System.DateTime.Now
    let span = System.TimeSpan.FromHours(2.0)
}

// Generic .NET types
func Main() {
    let list = System.Collections.Generic.List<String>()
    list.Add("hello")
    list.Add("world")
    Print(list.Count)
}
```

## Async/Await Mapping

| Silk | .NET |
|------|------|
| `async func` | `async Task` / `async Task<T>` |
| `.await()` | `await` |
| `async { }` | `Task.Run { }` |
| `awaitAll()` | `Task.WhenAll()` |
| `withTimeout` | `Task.WaitAsync(TimeSpan)` |

**Note**: The `async` modifier needs to be added to the grammar. See grammar/silk.ebnf.

## Attribute Mapping

| Silk (proposed) | .NET |
|------|------|
| `[Serializable]` | `[System.SerializableAttribute]` |
| `[Deprecated(msg)]` | `[System.ObsoleteAttribute(msg)]` |
| `[DotNetStatic]` | Static method generation |
| `[AttributeUsage(...)]` | `[System.AttributeUsage(...)]` |

**Note**: Attribute syntax `[Attribute]` needs to be added to the grammar. See grammar/silk.ebnf.

## IL Emission

### Async Method
```il
.method public static class [System.Runtime]System.Threading.Tasks.Task`1<string>
    fetchData(string url) cil managed
{
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.AsyncStateMachineAttribute::.ctor(class System.Type)
    // State machine implementation
}
```

### Attribute
```il
.class public User
{
    .custom instance void [System.Text.Json]System.Text.Json.Serialization.JsonSerializableAttribute::.ctor()
    // ...
}
```

## Acceptance Criteria

- [ ] Can use any .NET library from Silk
- [ ] Silk types usable from C# without wrappers
- [ ] Async/await works with .NET Tasks
- [ ] Attributes map to .NET attributes
- [ ] LINQ extension methods work
- [ ] Exception handling interops correctly
- [ ] Nullable annotations respected

## Test Plan

```csharp
[Fact]
public void Interop_UseNetLibrary()
{
    var source = @"
        import System.Collections.Generic.List
        func Main() {
            let list = List<Int>()
            list.Add(1)
            list.Add(2)
            Print(list.Count)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("2\n", output);
}

[Fact]
public void Interop_AsyncAwait()
{
    var source = @"
        import System.Threading.Tasks.Task
        async func Delayed(): Int {
            Task.Delay(100).await()
            return 42
        }
        async func Main() {
            Print(Delayed())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("42\n", output);
}

[Fact]
public void Interop_LinqExtensions()
{
    var source = @"
        import System.Linq.*
        func Main() {
            let nums = [1, 2, 3, 4, 5]
            Print(nums.Where { it > 2 }.Sum())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("12\n", output);  // 3 + 4 + 5
}

[Fact]
public void Interop_SilkCallableFromCSharp()
{
    var silkSource = @"
        class Calculator {
            func Add(a: Int, b: Int): Int = a + b
        }
    ";
    var assembly = CompileSilk(silkSource);

    // Call from C#
    dynamic calc = Activator.CreateInstance(assembly.GetType("Calculator"));
    Assert.Equal(5, calc.Add(2, 3));
}

[Fact]
public void Interop_Attributes()
{
    // NOTE: Attribute syntax [Attribute] needs grammar addition
    var source = @"
        [Deprecated(""Use NewMethod"")]
        func OldMethod() { }
    ";
    var assembly = CompileSilk(source);
    var method = assembly.GetType("Program").GetMethod("OldMethod");
    var attr = method.GetCustomAttribute<ObsoleteAttribute>();
    Assert.NotNull(attr);
    Assert.Equal("Use NewMethod", attr.Message);
}
```

## Error Messages

```
error[E0130]: Cannot find type 'System.NonExistent'
  --> src/main.silk:1:8
   |
 1 | import System.NonExistent
   |        ^^^^^^^^^^^^^^^^^^
   |
   = help: check the assembly reference and type name

error[E0131]: 'await' can only be used in async functions
  --> src/main.silk:3:10
   |
 3 |     task.await()
   |          ^^^^^
   |
   = help: mark enclosing function as 'async func'

error[E0132]: Attribute '[Test]' requires argument 'name'
  --> src/main.silk:1:1
   |
 1 | [Test]
   | ^^^^^^
   |
   = help: provide required argument: [Test(name: "...")]
```

## Deliverables

1. Full .NET library consumption
2. Silk types exposed to .NET
3. Async/await with Task integration
4. Attribute support
5. Exception handling
6. LINQ compatibility
7. NuGet package references

## Notes

- Async: consider `IAsyncEnumerable` support
- Attributes: some require runtime reflection
- Events: consider += / -= operator mapping
- Platform types: warn but allow flexible usage
