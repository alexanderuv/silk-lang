# .NET Runtime Semantics and Silk Design Decisions

This document explains how .NET and the CLR work at a fundamental level, and documents Silk's design decisions for leveraging IL and runtime features optimally.

## Table of Contents

1. [Execution Model](#1-execution-model)
2. [Type System: Value vs Reference Types](#2-type-system-value-vs-reference-types)
3. [Memory Layout: Stack vs Heap](#3-memory-layout-stack-vs-heap)
4. [Parameter Passing Semantics](#4-parameter-passing-semantics)
5. [Structs vs Classes in .NET](#5-structs-vs-classes-in-net)
6. [Boxing and Unboxing](#6-boxing-and-unboxing)
7. [Memory, Spans, and Stack Allocation](#7-memory-spans-and-stack-allocation)
8. [Generic Math and Static Abstracts](#8-generic-math-and-static-abstracts)
9. [C# Version History (Semantic Changes)](#9-c-version-history-semantic-changes)
10. [Silk Design Decisions](#10-silk-design-decisions)
    - 10.1 No Records - Structs Have Record Semantics
    - 10.2 Two Struct Types: Regular and Stack-Only
    - 10.3 Binding-Based Mutability
    - 10.4 The `mutating` Keyword
    - 10.5 Struct Field Mutability
    - 10.6 Automatic Pass-by-Reference for Large Structs
    - 10.7 Indexers Return References
    - 10.8 Stack Allocation Syntax
    - 10.9 Generic Numeric Constraints
    - 10.10 Classes for Heap Allocation
    - 10.11 .NET Interop and Mutability
    - 10.12 Silk Standard Library (BCL Replacements)
    - 10.13 Summary Table
11. [Appendix A: IL Patterns for Silk Compiler](#appendix-a-il-patterns-for-silk-compiler)

---

## 1. Execution Model

### Compilation Pipeline

```
Silk Source → Silk Compiler → IL (Intermediate Language) → JIT/AOT → Native Code
```

**IL (Intermediate Language)** is a stack-based bytecode. The .NET runtime (CLR - Common Language Runtime) executes it via:

- **JIT (Just-In-Time)**: Compiles IL to native code at runtime, method by method
- **AOT (Ahead-of-Time)**: Pre-compiles to native (used by NativeAOT, iOS, Android)

### What the CLR Provides

| Feature | Description |
|---------|-------------|
| Garbage Collection | Automatic memory management with generational GC |
| Type Safety | Runtime verification of type operations |
| Exception Handling | Structured exception handling (SEH-based) |
| Thread Management | Thread pool, synchronization primitives |
| JIT Optimizations | Inlining, devirtualization, bounds check elimination |
| Metadata | Full reflection and introspection capabilities |

### IL Characteristics

- Stack-based (not register-based)
- Strongly typed at the bytecode level
- Supports generics natively (no type erasure like Java)
- Method calls: `call`, `callvirt`, `calli` (function pointers)
- Value type support: `ldobj`, `stobj`, `initobj`, `cpobj`

---

## 2. Type System: Value vs Reference Types

### Value Types (stored inline, copied by value)

- Primitives: `int`, `float`, `bool`, `char`, etc.
- `struct`
- `enum`
- Tuples (`ValueTuple<...>`)

### Reference Types (stored on heap, variables hold pointers)

- `class`
- `interface`
- `delegate`
- `string` (immutable reference type)
- Arrays

### Key Behavioral Differences

```csharp
// Value type - independent copies
struct Point { public int X, Y; }
Point a = new Point { X = 1, Y = 2 };
Point b = a;      // COPY of all data
b.X = 10;         // a.X is still 1

// Reference type - shared reference
class PointClass { public int X, Y; }
PointClass a = new PointClass { X = 1, Y = 2 };
PointClass b = a; // Same object
b.X = 10;         // a.X is now 10
```

---

## 3. Memory Layout: Stack vs Heap

### Stack Allocation

- Local value type variables
- Method parameters (value types passed by value)
- Return addresses and call frames
- **Fast**: Just move stack pointer
- **Automatic cleanup**: When method returns, stack frame is popped

### Heap Allocation

- All reference type instances
- Value types when boxed
- Value types as fields inside reference types
- **Managed by GC**: Generational, concurrent collection

### Important Nuance: "Value types go on stack" is OVERSIMPLIFIED

```csharp
class Container {
    public int X;  // X lives on HEAP (inside Container instance)
}

void Method() {
    int local = 5;                    // Stack
    int[] arr = new int[10];          // Array on heap, ints inside on heap
    Span<int> span = stackalloc int[10]; // Explicitly stack-allocated
}

struct Outer {
    public int Inner;  // If Outer is on stack, Inner is on stack
                       // If Outer is on heap (boxed or in class), Inner is on heap
}
```

### Memory Layout Visualization

```
STACK                          HEAP
┌─────────────────┐           ┌─────────────────────────────┐
│ return address  │           │  ┌─────────────────────┐    │
├─────────────────┤           │  │ Container instance  │    │
│ int local = 5   │           │  │  X: 10              │    │
├─────────────────┤           │  └─────────────────────┘    │
│ Point p (X,Y)   │           │                             │
├─────────────────┤           │  ┌─────────────────────┐    │
│ ref to array ───┼───────────┼─►│ int[10] array       │    │
└─────────────────┘           │  │ [0,1,2,3,4,5,6,7,8,9]    │
                              │  └─────────────────────┘    │
                              └─────────────────────────────┘
```

---

## 4. Parameter Passing Semantics

### By Value (default in C#)

```csharp
void Foo(int x) { x = 10; }           // Caller's value unchanged
void Bar(MyClass c) { c = new(); }    // Caller's reference unchanged
                                       // BUT: c.Field = 5 DOES affect caller's object
```

### By Reference: `ref`

```csharp
void Foo(ref int x) { x = 10; }  // Caller's variable modified
```

- Must be initialized before call
- Two-way: reads and writes affect caller
- IL: passes pointer to variable

### Out: `out`

```csharp
void Foo(out int x) { x = 10; }  // Must assign before return
```

- Doesn't need initialization before call
- One-way out: method must assign before returning
- IL: same as `ref` but with different definite assignment rules

### In: `in` (C# 7.2+)

```csharp
void Foo(in LargeStruct s) { /* read-only access */ }
```

- Passed by reference for performance
- Compiler enforces no mutation
- Avoids copy for large structs
- IL: passes pointer, compiler prevents writes

### ref readonly Returns (C# 7.2+)

```csharp
ref readonly int GetValue() => ref _field;
```

Returns a reference instead of copying. The caller gets a read-only view.

### Performance Implications

| Struct Size | Pass by Value | Pass by `in` |
|-------------|---------------|--------------|
| ≤16 bytes   | Often faster (register) | Slight overhead (indirection) |
| >16 bytes   | Copy cost     | Faster (pointer only) |

The JIT can optimize small `in` parameters to pass in registers anyway.

---

## 5. Structs vs Classes in .NET

### Comparison Table

| Aspect | `struct` | `class` |
|--------|----------|---------|
| Allocation | Inline (stack or embedded) | Heap |
| Assignment | Copies all data | Copies reference (8 bytes) |
| Default value | All bits zero | `null` |
| Inheritance | No (can implement interfaces) | Yes |
| Can be null | No (unless `Nullable<T>`) | Yes |
| Identity | No (value equality natural) | Yes (reference equality default) |
| GC pressure | None (unless boxed) | Yes |

### Struct Gotchas

```csharp
// Mutable structs are dangerous
struct Point { public int X; }

List<Point> list = new() { new Point { X = 1 } };
list[0].X = 2;  // ERROR: list[0] returns a COPY, modification is lost

// This is why indexers return copies - modification would be misleading
```

### readonly struct (C# 7.2+)

```csharp
readonly struct ImmutablePoint {
    public readonly int X;
    public readonly int Y;
    public ImmutablePoint(int x, int y) => (X, Y) = (x, y);
}
```

- Compiler enforces immutability
- Enables optimizations (no defensive copies)
- IL: Adds `IsReadOnlyAttribute` to the type

### Defensive Copies Problem

```csharp
struct Mutable {
    public int X;
    public void Increment() => X++;
}

void Process(in Mutable m) {
    m.Increment();  // Would mutate caller's data!
}
```

Without `readonly struct`, the compiler inserts a **defensive copy**:

```csharp
void Process(in Mutable m) {
    Mutable copy = m;  // Hidden copy!
    copy.Increment();  // Mutates the copy
}
```

With `readonly struct`, no defensive copy is needed.

### ref struct (C# 7.2+)

```csharp
ref struct StackOnlyType {
    public Span<int> Data;
}
```

**Restrictions:**

| Operation | Allowed? |
|-----------|----------|
| Box to object | No |
| Field in class | No |
| Field in non-ref struct | No |
| Implement interfaces | Yes (C# 13+) |
| Use in async methods | No |
| Use in iterators | No |
| Captured in lambda/closure | No |
| Generic type argument | Limited (C# 13+) |

**Purpose**: Types that hold interior pointers (like `Span<T>`) that would become invalid if moved to the heap.

---

## 6. Boxing and Unboxing

### What Happens

```csharp
int x = 5;
object boxed = x;    // Boxing: heap allocation, copy value into box
int y = (int)boxed;  // Unboxing: copy value back to stack
```

### Memory Layout

```
Stack              Heap
┌─────┐           ┌─────────────────┐
│  5  │  ──box──► │ Object header   │
└─────┘           │ Type pointer    │
                  │ Value: 5        │
                  └─────────────────┘
```

### Performance Cost

- Heap allocation (~24 bytes overhead + value size)
- Memory copy
- GC pressure
- Cache unfriendly

### Avoiding Boxing

```csharp
// BAD: Boxing occurs
void Bad(object x) { }
Bad(5);  // int boxed to object

// GOOD: Generics avoid boxing
void Good<T>(T x) { }
Good(5);  // No boxing, specialized for int

// BAD: Interface on value type boxes
interface IValue { int Get(); }
struct MyStruct : IValue { public int Get() => 42; }
IValue v = new MyStruct();  // BOXED

// GOOD: Generic constraint avoids boxing
void Process<T>(T value) where T : IValue {
    value.Get();  // No boxing, constrained call
}
```

---

## 7. Memory, Spans, and Stack Allocation

### stackalloc

Allocates contiguous memory on the stack:

```csharp
Span<int> nums = stackalloc int[100];  // 400 bytes on stack
nums[0] = 42;
// Memory automatically freed when method returns
```

**Not limited to arrays conceptually:**

```csharp
// Single struct on stack
Span<BigStruct> single = stackalloc BigStruct[1];
ref BigStruct s = ref single[0];
```

### Span<T> - The Universal Memory View

`Span<T>` is a `ref struct` that provides a safe view into contiguous memory:

```csharp
// Can point to:
int[] array = new int[10];
Span<int> span1 = array;                    // Heap array

Span<int> span2 = stackalloc int[10];       // Stack

Span<int> span3 = new Span<int>(ptr, len);  // Unmanaged memory

string s = "hello";
ReadOnlySpan<char> span4 = s.AsSpan();      // String interior (no copy!)
```

### Span vs Array vs Memory

| Aspect | `T[]` | `Span<T>` | `Memory<T>` |
|--------|-------|-----------|-------------|
| Owns data | Yes | No (view) | No (view) |
| Allocation | Heap | None | None |
| Can slice | Copy | Zero-copy | Zero-copy |
| Can escape stack | Yes | No (ref struct) | Yes |
| async/await | Yes | No | Yes |
| Points to | Heap array | Anything | Heap only |

### Why Both Span and Memory?

`Span<T>` is a `ref struct` - it cannot be stored on the heap or used in async methods:

```csharp
class MyClass {
    Memory<byte> _buffer;  // OK
    // Span<byte> _buffer; // ERROR: ref struct cannot be field in class

    async Task ProcessAsync() {
        // Span<byte> span;       // ERROR: cannot use in async
        Memory<byte> mem = _buffer;  // OK
        await ProcessAsync(mem);

        // Convert to Span for sync processing
        Span<byte> span = mem.Span;
        ProcessSync(span);
    }
}
```

### Memory Layout

```
Array<T>             Span<T>              Memory<T>
┌─────────────┐      ┌─────────────┐      ┌─────────────┐
│ Object hdr  │      │ Pointer ────┼──┐   │ Object ref ─┼──┐
│ Length      │      │ Length      │  │   │ Start index │  │
│ Data[0]     │◄─────┼─────────────┼──┘   │ Length      │  │
│ Data[1]     │                          └─────────────┘  │
│ ...         │◄──────────────────────────────────────────┘
└─────────────┘
```

---

## 8. Generic Math and Static Abstracts

### The Problem (Pre-C# 11)

```csharp
T Add<T>(T a, T b) => a + b;  // ERROR: T doesn't have + operator
```

### The Solution: Static Abstract Interface Members

```csharp
public interface IAdditionOperators<TSelf, TOther, TResult> {
    static abstract TResult operator +(TSelf left, TOther right);
}

public interface INumber<TSelf> :
    IAdditionOperators<TSelf, TSelf, TSelf>,
    ISubtractionOperators<TSelf, TSelf, TSelf>,
    IMultiplyOperators<TSelf, TSelf, TSelf>,
    // ... more
    where TSelf : INumber<TSelf>
{
    static abstract TSelf Zero { get; }
    static abstract TSelf One { get; }
}
```

### Usage

```csharp
T Sum<T>(IEnumerable<T> values) where T : INumber<T> {
    T result = T.Zero;  // Static abstract property
    foreach (var v in values)
        result += v;    // Operator from interface
    return result;
}

// Works with any numeric type:
Sum(new[] { 1, 2, 3 });           // int
Sum(new[] { 1.5, 2.5, 3.5 });     // double
Sum(new[] { 1m, 2m, 3m });        // decimal
```

### Key Interfaces in .NET

| Interface | Purpose |
|-----------|---------|
| `INumber<T>` | General numeric operations |
| `IFloatingPoint<T>` | Float-specific (NaN, Infinity) |
| `IInteger<T>` | Integer-specific (DivRem) |
| `IBinaryInteger<T>` | Bit operations |
| `ISignedNumber<T>` | Has negative values |
| `IUnsignedNumber<T>` | No negative values |
| `IParsable<T>` | T.Parse(string) |

---

## 9. C# Version History (Semantic Changes)

Only features that change runtime behavior or enable new IL patterns. Syntax sugar omitted.

### C# 2.0 / .NET 2.0 (2005)

| Feature | Impact |
|---------|--------|
| **Generics** | True runtime generics (not type erasure). Specialized per type. |
| **Nullable<T>** | Value types can be null (`int?`) |
| **Iterators** | `yield return` - compiler generates state machine |
| **Anonymous methods** | `delegate(int x) { return x * 2; }` |

### C# 3.0 / .NET 3.5 (2007)

| Feature | Impact |
|---------|--------|
| **LINQ** | Query expressions → method chains |
| **Expression trees** | `Expression<Func<T>>` captures AST, not compiled code |
| **Lambda expressions** | `x => x * 2` |
| **Extension methods** | Add methods to existing types |
| **Anonymous types** | `new { X = 1, Y = 2 }` |

### C# 4.0 / .NET 4.0 (2010)

| Feature | Impact |
|---------|--------|
| **dynamic** | Runtime binding, bypasses static typing |
| **Variance** | `IEnumerable<Derived>` → `IEnumerable<Base>` |
| **Optional/named params** | `void Foo(int x = 5)`, `Foo(y: 10)` |

### C# 5.0 / .NET 4.5 (2012)

| Feature | Impact |
|---------|--------|
| **async/await** | Compiler transforms to state machine |
| **Caller info** | `[CallerMemberName]`, `[CallerFilePath]` |

### C# 6.0 / .NET 4.6 (2015)

| Feature | Impact |
|---------|--------|
| **Exception filters** | `catch (Exception e) when (condition)` |

### C# 7.0-7.3 (2017-2018)

| Feature | Impact |
|---------|--------|
| **ref returns/locals** | Return references to variables |
| **ref struct** | Stack-only types |
| **Span<T>** | Zero-allocation slicing |
| **in parameters** | Read-only ref passing |
| **readonly struct** | Guaranteed immutable, no defensive copies |
| **Tuples** | `(int X, int Y)` with value semantics |
| **Pattern matching** | `if (obj is int x)` with binding |
| **Local functions** | Functions inside functions |
| **stackalloc in expressions** | `Span<int> s = stackalloc int[10]` |

### C# 8.0 / .NET Core 3.0 (2019)

| Feature | Impact |
|---------|--------|
| **Nullable reference types** | Compiler tracks null flow |
| **Default interface methods** | Interfaces can have implementations |
| **Async streams** | `IAsyncEnumerable<T>`, `await foreach` |
| **Indices/ranges** | `arr[^1]`, `arr[1..3]` |
| **Unmanaged constraint** | `where T : unmanaged` |

### C# 9.0 / .NET 5.0 (2020)

| Feature | Impact |
|---------|--------|
| **Records** | Value equality, immutable by convention |
| **Init-only setters** | `init` - set only during initialization |
| **Covariant returns** | Override can return more derived type |
| **Native ints** | `nint`, `nuint` - platform-sized integers |
| **Function pointers** | `delegate*<int, int, int>` |
| **Module initializers** | `[ModuleInitializer]` |

### C# 10.0 / .NET 6.0 (2021)

| Feature | Impact |
|---------|--------|
| **record struct** | Value-type records |
| **Interpolated string handlers** | Custom `$""` handling |
| **CallerArgumentExpression** | Capture expression as string |

### C# 11.0 / .NET 7.0 (2022)

| Feature | Impact |
|---------|--------|
| **Generic math** | Static abstract interface members |
| **Required members** | `required` keyword |
| **File-local types** | `file class` |
| **ref fields in ref structs** | `ref struct` can have `ref` fields |
| **scoped** | Explicit lifetime annotation |
| **UTF-8 literals** | `"hello"u8` → `ReadOnlySpan<byte>` |
| **List patterns** | `[first, .., last]` |

### C# 12.0 / .NET 8.0 (2023)

| Feature | Impact |
|---------|--------|
| **Primary constructors** | `class Point(int x, int y)` |
| **Collection expressions** | `[1, 2, 3]` for any collection |
| **Inline arrays** | Fixed-size buffers in structs |
| **Alias any type** | `using Point = (int X, int Y)` |

### C# 13.0 / .NET 9.0 (2024)

| Feature | Impact |
|---------|--------|
| **params collections** | `params` works with any collection |
| **Lock type** | `System.Threading.Lock` |
| **ref struct interfaces** | `ref struct` can implement interfaces |
| **allows ref struct** | Generic constraint permitting ref structs |

---

## 10. Silk Design Decisions

Based on the above analysis, here are Silk's design decisions for type system and memory management.

### 10.1 No Records - Structs Have Record Semantics

**Decision**: Silk will not have a separate `record` keyword. All structs automatically have:

- Value-based `equals()` and `hashCode()`
- Generated `toString()`
- Copy/`with` expression support
- Destructuring support

This is similar to Kotlin's `data class` but as a value type.

```silk
struct Point(x: Int, y: Int)

let p1 = Point(1, 2)
let p2 = Point(1, 2)
p1 == p2  // true (value equality)

let p3 = p1.copy(x = 10)  // Point(10, 2)
let(x, y) = p1           // Destructuring
```

**Rationale**: C#'s distinction between `record` (heap) and `record struct` (stack) exists because of the fundamental value/reference split. Silk can simplify by making structs the primary data carrier with full value semantics.

### 10.2 Two Struct Types: Regular and Stack-Only

**Decision**: Silk supports two struct kinds:

| Declaration | Behavior | Use Case |
|-------------|----------|----------|
| `struct` | Can live anywhere | General data types |
| `local struct` | Stack-only | Span-like types with interior pointers |

```silk
// Regular struct - can be used anywhere
struct Point(x: Int, y: Int)

// Stack-only struct - cannot escape to heap
local struct Slice<T>(ptr: Ptr<T>, len: Int)
```

**Rationale**: The `ref struct` restriction is fundamental to memory safety for types containing interior pointers. This cannot be unified with regular structs.

**local struct Restrictions in Silk:**

- Cannot be boxed to `Any`
- Cannot be a field in a class
- Cannot be a field in a regular struct
- Cannot be captured in closures
- Cannot be used across `await` boundaries
- Can implement interfaces (following C# 13)

### 10.3 Binding-Based Mutability

**Decision**: Mutability is a property of the **binding**, not the type. The `let` vs `var` distinction controls whether mutating operations are allowed.

```silk
let list = List<Int>()     // Immutable binding - cannot call mutating methods
var list2 = List<Int>()    // Mutable binding - can call mutating methods

// Same type, different capabilities based on binding
list.add(1)                // ERROR: cannot call mutating method on 'let' binding
list2.add(1)               // OK: 'var' binding allows mutation

list = otherList           // ERROR: cannot reassign 'let' binding
list2 = otherList          // OK: can reassign 'var' binding
```

**Rationale**:
1. Cleaner than having separate mutable/immutable types (e.g., `List` vs `MutableList`)
2. Same type can be used in both contexts
3. Caller controls mutability, not the type definition
4. Similar to Rust's `&T` vs `&mut T` model

### 10.4 The `mutating` Keyword

**Decision**: Methods that modify state must be marked with `mutating`. These can only be called on `var` bindings.

```silk
// For structs
struct Counter(var count: Int) {
    mutating func increment() {  // Modifies self
        count += 1
    }

    func get(): Int = count      // Read-only, no 'mutating'
}

// For classes
class List<T> {
    private var items: Array<T>

    mutating func add(item: T) { ... }      // Modifies internal state
    mutating func remove(item: T) { ... }   // Modifies internal state
    mutating func clear() { ... }           // Modifies internal state

    func get(index: Int): T { ... }         // Read-only
    func contains(item: T): Bool { ... }    // Read-only
    func size(): Int { ... }                // Read-only
}

// Usage
let counter = Counter(0)
counter.get()           // OK: non-mutating method
counter.increment()     // ERROR: cannot call mutating method on 'let' binding

var counter2 = Counter(0)
counter2.increment()    // OK: 'var' binding allows mutating calls
```

**Compiler Enforcement**:
1. `mutating` methods can only be called on `var` bindings
2. `mutating` methods can call other `mutating` methods
3. Non-mutating methods cannot call `mutating` methods on `self`
4. Compiler verifies `mutating` annotation matches actual behavior

**IL Generation**: The `mutating` keyword is compile-time only. No runtime enforcement exists in IL.

### 10.5 Struct Field Mutability

**Decision**: Struct fields use `let` (immutable) or `var` (mutable). Methods that modify fields must be marked `mutating`.

```silk
// Struct with immutable fields
struct Point(let x: Int, let y: Int)

var p = Point(1, 2)
p.x = 3  // ERROR: field 'x' is immutable (let)

// Struct with mutable fields
struct Counter(var count: Int) {
    mutating func increment() {
        count += 1
    }

    func get(): Int = count  // Non-mutating, can be called on 'let' binding
}

let c1 = Counter(0)
c1.increment()  // ERROR: cannot call mutating method on 'let' binding
c1.get()        // OK: non-mutating method

var c2 = Counter(0)
c2.increment()  // OK: 'var' binding allows mutating calls
c2.count = 5    // OK: 'var' binding + 'var' field
```

**Key Points**:
1. Field mutability (`let`/`var`) controls whether the field can be assigned
2. Binding mutability (`let`/`var`) controls whether mutating methods can be called
3. Both must align for mutation to succeed

**IL Generation**:
- `let` fields → `initonly` in IL
- Structs with only `let` fields → `IsReadOnlyAttribute` added (enables JIT optimizations)

### 10.6 Automatic Pass-by-Reference for Large Structs

**Decision**: The compiler automatically passes large structs by `in` (ref readonly):

```silk
struct LargeData(
    a: Long, b: Long, c: Long, d: Long,
    e: Long, f: Long, g: Long, h: Long
)

func process(data: LargeData) {  // Compiler passes by 'in' automatically
    // Read-only access
}
```

**Threshold**: Structs larger than 16 bytes (2 machine words on x64) are passed by reference.

**Rationale**:
- Eliminates copy overhead for large structs
- Transparent to the programmer
- JIT already optimizes small `in` parameters to use registers
- Immutable-by-default makes this safe

**For mutable structs**: Must use explicit `ref` or `inout`:

```silk
struct Counter(var count: Int)

func increment(ref counter: Counter) {
    counter.count += 1
}
```

### 10.7 Indexers Return References

**Decision**: Collection indexers return references by default, enabling direct mutation:

```silk
let arr = [1, 2, 3]
arr[0] = 5  // Modifies in-place, no copy

struct Point(var x: Int, var y: Int)
let points = [Point(0, 0), Point(1, 1)]
points[0].x = 10  // Works! Modifies the actual struct
```

**IL Generation**: Indexers generate `ref T` returns, similar to `Span<T>`.

**Rationale**: The C# behavior where `list[0].X = 5` silently does nothing (modifies a copy) is a common source of bugs. Returning references makes mutation explicit and correct.

**Safety**: For immutable collections, indexers return `ref readonly`.

### 10.8 Stack Allocation Syntax

**Decision**: Explicit stack allocation for arrays and single values:

```silk
// Stack-allocated array
let buffer = stackalloc[100] Int

// Stack-allocated single struct (when heap allocation would otherwise occur)
let big = stackalloc LargeStruct(...)
```

**Future Consideration**: Escape analysis could automatically stack-allocate values that don't escape the current scope, similar to Go.

### 10.9 Generic Numeric Constraints

**Decision**: Silk provides built-in numeric constraints leveraging .NET's generic math:

```silk
func <T: Numeric> sum(values: List<T>): T {
    var result = T.zero
    for (v in values) {
        result += v
    }
    return result
}
```

**Constraint Hierarchy**:

| Constraint | Maps To |
|------------|---------|
| `Numeric` | `INumber<T>` |
| `Integer` | `IBinaryInteger<T>` |
| `FloatingPoint` | `IFloatingPoint<T>` |
| `Signed` | `ISignedNumber<T>` |
| `Unsigned` | `IUnsignedNumber<T>` |

### 10.10 Classes for Heap Allocation

**Decision**: Use `class` when heap allocation and reference semantics are needed:

```silk
// Heap-allocated, reference semantics
class Node<T>(
    let value: T,
    var next: Node<T>?  // Nullable, recursive - must be heap
)

// Tree structures, shared state, polymorphism
class abstract Shape {
    abstract func area(): Double
}

class Circle(let radius: Double) : Shape() {
    override func area() = Math.PI * radius * radius
}
```

**When to Use Class vs Struct**:

| Use `struct` | Use `class` |
|--------------|-------------|
| Small, fixed-size data | Large or variable-size data |
| Value semantics desired | Reference semantics needed |
| No inheritance needed | Polymorphism required |
| Performance-critical paths | Recursive data structures |
| Embedding in arrays | Shared mutable state |

### 10.11 .NET Interop and Mutability

**Problem**: The Silk compiler cannot know which methods on external .NET types are mutating.

```silk
import System.Collections.Generic.List as DotNetList

let list = DotNetList<Int>()
list.Add(1)  // Should this be allowed? Silk doesn't know Add() mutates
```

**Decision**: Three-tier approach for .NET interop:

```
┌─────────────────────────────────────────────────────────────────┐
│ Tier 1: Silk-defined types                                      │
│ → Full mutability enforcement via 'mutating' keyword            │
│ → Compiler has complete knowledge                               │
├─────────────────────────────────────────────────────────────────┤
│ Tier 2: Annotated .NET types                                    │
│ → Annotation files declare which methods are mutating           │
│ → Silk ships annotations for common BCL types                   │
│ → Users can provide additional annotation files                 │
├─────────────────────────────────────────────────────────────────┤
│ Tier 3: Unknown external types                                  │
│ → 'let' only prevents reassignment of the binding               │
│ → All methods allowed (cannot verify mutability)                │
│ → Compiler emits warning: "mutability cannot be verified"       │
└─────────────────────────────────────────────────────────────────┘
```

**Annotation File Format**:

```silk
// silk-annotations/System.Collections.Generic.List.silk
@extern class List<T> {
    mutating func Add(item: T)
    mutating func Remove(item: T): Bool
    mutating func Clear()
    mutating func Insert(index: Int, item: T)

    func Contains(item: T): Bool
    func IndexOf(item: T): Int
    func get Count(): Int

    mutating operator set(index: Int, value: T)
    operator get(index: Int): T
}
```

**Usage with Annotations**:

```silk
import System.Collections.Generic.List

let list = List<Int>()
list.Add(1)       // ERROR: Add is annotated as mutating
list.Contains(1)  // OK: Contains is annotated as non-mutating
list.Count        // OK: property getter is non-mutating

var list2 = List<Int>()
list2.Add(1)      // OK: 'var' binding allows mutating
```

### 10.12 Silk Standard Library (BCL Replacements)

**Decision**: Silk provides its own standard library types that wrap or replace .NET BCL types when:

1. Annotations are insufficient (complex mutability patterns)
2. A more idiomatic API is desired
3. Additional safety guarantees are needed

**Core Collection Types**:

| Silk Type | Backing Implementation | Notes |
|-----------|------------------------|-------|
| `List<T>` | Custom / wraps `List<T>` | Full mutability tracking |
| `Array<T>` | `T[]` | Fixed-size, bounds checked |
| `Map<K,V>` | Wraps `Dictionary<K,V>` | Full mutability tracking |
| `Set<T>` | Wraps `HashSet<T>` | Full mutability tracking |
| `Sequence<T>` | `IEnumerable<T>` | Lazy, immutable |
| `Slice<T>` | `Span<T>` | Stack-only view |
| `String` | `System.String` | Immutable (same as .NET) |

**Example: Silk List Implementation**:

```silk
class List<T> {
    private var inner: System.Collections.Generic.List<T>

    mutating func add(item: T) {
        inner.Add(item)
    }

    mutating func remove(item: T): Bool {
        return inner.Remove(item)
    }

    mutating func clear() {
        inner.Clear()
    }

    func contains(item: T): Bool {
        return inner.Contains(item)
    }

    func size(): Int {
        return inner.Count
    }

    operator get(index: Int): T {
        return inner[index]
    }

    mutating operator set(index: Int, value: T) {
        inner[index] = value
    }

    // Iterator support
    func iterator(): Iterator<T> { ... }
}
```

**Direct .NET Access**:

When users need direct access to .NET types:

```silk
import System.Collections.Generic.List as DotNetList  // Explicit import

// Or via fully qualified name
let list = System.Collections.Generic.List<Int>()
// Warning: mutability cannot be verified for external type
```

### 10.13 Summary Table

| Feature | C# Default | Silk Decision |
|---------|------------|---------------|
| Mutability model | Type-based | Binding-based (`let`/`var`) |
| Mutating methods | Implicit | Explicit `mutating` keyword |
| Struct equality | Reference-like | Value equality (auto-generated) |
| Large struct passing | By value | Auto `in` for >16 bytes |
| Indexer returns | Copy | Reference |
| Records | Separate concept | No records, structs have semantics |
| ref struct | Opt-in | Opt-in (`local struct`) |
| Stack allocation | Explicit `stackalloc` | Explicit with cleaner syntax |
| Generic numerics | Explicit constraints | Built-in `Numeric` etc. |
| .NET interop | Full access | Annotations + warnings for unknown types |
| Standard library | Use BCL directly | Silk wrappers with full mutability tracking |

---

## Appendix A: IL Patterns for Silk Compiler

### Immutable Struct

```silk
struct Point(x: Int, y: Int)
```

Generates:

```il
.class public sequential sealed Point
    extends [System.Runtime]System.ValueType
{
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.IsReadOnlyAttribute::.ctor()

    .field public initonly int32 x
    .field public initonly int32 y

    // Constructor, Equals, GetHashCode, ToString...
}
```

### local struct

```silk
local struct Slice<T>(ptr: Ptr<T>, len: Int)
```

Generates:

```il
.class public sequential sealed Slice`1<T>
    extends [System.Runtime]System.ValueType
{
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.IsByRefLikeAttribute::.ctor()
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.IsReadOnlyAttribute::.ctor()

    .field public initonly !T& ptr  // ref field (C# 11+)
    .field public initonly int32 len
}
```

### Auto in-parameter

```silk
func process(data: LargeData)
```

Generates:

```il
.method public static void process(
    [in] valuetype LargeData& data
) {
    .param [1]
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.IsReadOnlyAttribute::.ctor()
    // ...
}
```

### Ref-returning Indexer

```silk
// In Array<T> or similar
operator get(index: Int): ref T
```

Generates:

```il
.method public instance !T& get_Item(int32 index) {
    // Return reference to element
}
```
