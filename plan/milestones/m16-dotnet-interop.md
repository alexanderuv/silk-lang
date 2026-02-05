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
  - [ ] Parse `@Attribute` syntax
  - [ ] Map to .NET custom attributes
  - [ ] Attribute arguments
  - [ ] Attribute targets

- [ ] Implement async/await
  - [ ] `suspend` functions (Silk syntax)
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

```kotlin
// Importing .NET types
import System.Collections.Generic.Dictionary
import System.Net.Http.HttpClient
import System.Text.Json.JsonSerializer
import System.Linq.*  // Extension methods

// Using .NET classes
fun main() {
    val dict = Dictionary<String, Int>()
    dict["one"] = 1
    dict["two"] = 2

    for ((key, value) in dict) {
        println("$key = $value")
    }
}

// Using LINQ
fun main() {
    val numbers = listOf(1, 2, 3, 4, 5)
    val sum = numbers.Sum()           // LINQ extension
    val evens = numbers.Where { it % 2 == 0 }.ToList()
    println(evens)
}

// Async/await
suspend fun fetchData(url: String): String {
    val client = HttpClient()
    return client.GetStringAsync(url).await()
}

suspend fun main() {
    val data = fetchData("https://api.example.com/data")
    println(data)
}

// Multiple async calls
suspend fun fetchAll(): List<String> {
    val urls = listOf("url1", "url2", "url3")
    return urls.map { url ->
        async { fetchData(url) }  // Launch concurrent
    }.awaitAll()
}

// Async with timeout
suspend fun fetchWithTimeout(url: String): String? {
    return withTimeoutOrNull(5000) {
        fetchData(url)
    }
}

// Attributes
@Serializable
data class User(val name: String, val age: Int)

@Deprecated("Use newMethod instead")
fun oldMethod() { }

@JvmStatic
fun staticForJava() { }

// Custom attribute
@Target(AnnotationTarget.CLASS)
@Retention(AnnotationRetention.RUNTIME)
annotation class MyAnnotation(val value: String)

@MyAnnotation("test")
class MyClass

// Exception handling
fun riskyOperation(): Int {
    try {
        return parseInt("not a number")
    } catch (e: NumberFormatException) {
        println("Invalid number: ${e.message}")
        return 0
    } catch (e: Exception) {
        println("Unexpected error")
        throw e
    } finally {
        println("Cleanup")
    }
}

// Working with events
class Button {
    fun onClick(handler: () -> Unit) {
        // Event subscription
    }
}

fun main() {
    val button = Button()
    button.onClick {
        println("Clicked!")
    }
}

// Nullable interop with .NET
fun processNetObject(obj: NetClass) {
    // obj.nullableProperty is String? in Silk
    val name = obj.nullableProperty ?: "default"

    // .NET method returning nullable
    val result: String? = obj.MaybeGetValue()
}

// Using .NET value types
fun main() {
    val guid = System.Guid.NewGuid()
    val dateTime = System.DateTime.Now
    val span = System.TimeSpan.FromHours(2.0)
}

// Generic .NET types
fun main() {
    val list = System.Collections.Generic.List<String>()
    list.Add("hello")
    list.Add("world")
    println(list.Count)
}
```

## Async/Await Mapping

| Silk | .NET |
|------|------|
| `suspend fun` | `async Task` / `async Task<T>` |
| `.await()` | `await` |
| `async { }` | `Task.Run { }` |
| `awaitAll()` | `Task.WhenAll()` |
| `withTimeout` | `Task.WaitAsync(TimeSpan)` |

## Attribute Mapping

| Silk | .NET |
|------|------|
| `@Serializable` | `[System.SerializableAttribute]` |
| `@Deprecated(msg)` | `[System.ObsoleteAttribute(msg)]` |
| `@JvmStatic` | Static method generation |
| `@Target(...)` | `[System.AttributeUsage(...)]` |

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
        fun main() {
            val list = List<Int>()
            list.Add(1)
            list.Add(2)
            println(list.Count)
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
        suspend fun delayed(): Int {
            Task.Delay(100).await()
            return 42
        }
        suspend fun main() {
            println(delayed())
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
        fun main() {
            val nums = listOf(1, 2, 3, 4, 5)
            println(nums.Where { it > 2 }.Sum())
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
            fun add(a: Int, b: Int): Int = a + b
        }
    ";
    var assembly = CompileSilk(silkSource);

    // Call from C#
    dynamic calc = Activator.CreateInstance(assembly.GetType("Calculator"));
    Assert.Equal(5, calc.add(2, 3));
}

[Fact]
public void Interop_Attributes()
{
    var source = @"
        @Deprecated(""Use newMethod"")
        fun oldMethod() { }
    ";
    var assembly = CompileSilk(source);
    var method = assembly.GetType("Program").GetMethod("oldMethod");
    var attr = method.GetCustomAttribute<ObsoleteAttribute>();
    Assert.NotNull(attr);
    Assert.Equal("Use newMethod", attr.Message);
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

error[E0131]: 'await' can only be used in suspend functions
  --> src/main.silk:3:10
   |
 3 |     task.await()
   |          ^^^^^
   |
   = help: mark enclosing function as 'suspend'

error[E0132]: Attribute '@Test' requires argument 'name'
  --> src/main.silk:1:1
   |
 1 | @Test
   | ^^^^^
   |
   = help: provide required argument: @Test(name = "...")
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
