# .NET Runtime Semantics for Silk Implementors

This document explains the CLR behavior that shapes how Silk compiles, and records the design decisions that follow from it. It is written for people working on the binder and emitter.

**Precedence.** `grammar/silk.ebnf` decides syntax and `docs/lang-spec/` decides semantics. This document explains the runtime and proposes designs, and it does not override either one. Each design in [section 11](#11-silk-design-decisions) carries a status:

| Status | Meaning |
|--------|---------|
| **Specified** | The language spec says this; implement it. |
| **Proposed** | Only this document says this. Settle it in the owning vertical, and update the spec, before implementing. |
| **Conflict** | This document, the spec, or a vertical's done-when program disagree. Resolve the conflict before implementing. |

Runtime facts in sections 1–10 hold for .NET 10 unless a section says otherwise. Silk applications target .NET 10 as the minimum, and libraries target .NET Standard 2.1 (see [section 9](#9-runtime-features-and-target-frameworks) for what that rules out).

## Table of Contents

1. [Execution Model](#1-execution-model)
2. [Value Types and Reference Types](#2-value-types-and-reference-types)
3. [Where Values Live](#3-where-values-live)
4. [Parameter Passing](#4-parameter-passing)
5. [Structs in Practice](#5-structs-in-practice)
6. [Boxing](#6-boxing)
7. [Spans and Stack Allocation](#7-spans-and-stack-allocation)
8. [Generic Math and Static Abstract Members](#8-generic-math-and-static-abstract-members)
9. [Runtime Features and Target Frameworks](#9-runtime-features-and-target-frameworks)
10. [Emitter Rules and Pitfalls](#10-emitter-rules-and-pitfalls)
11. [Silk Design Decisions](#11-silk-design-decisions)
12. [Open Questions](#12-open-questions)
13. [Appendix A: IL Patterns](#appendix-a-il-patterns)

---

## 1. Execution Model

```
Silk source → Silk compiler → IL + metadata (.dll) → JIT / AOT → native code
```

**IL** is a stack-based, strongly typed bytecode. The runtime turns it into native code in one of these ways:

- **JIT**: compiles each method on first call. Tiered compilation starts with a quick unoptimized version and recompiles hot methods with full optimization.
- **ReadyToRun**: precompiled native code shipped alongside the IL. The JIT can still replace it.
- **NativeAOT**: whole-program ahead-of-time compilation with no JIT at runtime. It forbids runtime code generation and limits reflection. iOS requires AOT.

### What the CLR Provides

| Feature | Notes for Silk |
|---------|----------------|
| Garbage collection | Generational, with a separate Large Object Heap for objects of 85,000 bytes or more |
| Type safety | Enforced by checked operations at runtime: `castclass`, `unbox`, array bounds checks, and covariant array stores. **CoreCLR does not verify IL.** Invalid IL either fails at JIT time with `InvalidProgramException` or misbehaves silently, so the compiler must emit correct IL. The test harness (`tests/Silk.Testing`) runs `ILVerify` (`Microsoft.ILVerification`) on every assembly it compiles or runs to catch such mistakes early. |
| Exception handling | Two-pass: the first pass finds a handler and runs `filter` blocks, and the second pass unwinds through `finally`/`fault` blocks. Filters therefore run before inner `finally` blocks. |
| Generics | Reified: type arguments exist at runtime. Code for value-type instantiations is specialized per type, while reference-type instantiations share one body. |
| Metadata | Every type, member, and signature is described in tables that reflection and other compilers read. Anything Silk wants another compiler to see, such as nullability, `readonly`-ness, or Silk-only modifiers, must be written into metadata. |

### IL Essentials

- **Calls**: `call` (static dispatch), `callvirt` (virtual dispatch, plus a null check on the receiver), `calli` (function pointer), and `newobj` (allocate and construct). C# emits `callvirt` even for non-virtual instance methods on classes so that a call on `null` throws at the call site; Silk should do the same.
- **Value types**: `ldloca`/`ldarga`/`ldflda`/`ldelema` take addresses, and `ldobj`/`stobj`/`initobj`/`cpobj` move values through them. `box`, `unbox` (returns a pointer into the box), and `unbox.any` (copies the value out) convert to and from objects.
- **Generic receivers**: calling an interface or `object` method on a value of type `T` uses the `constrained. !!T` prefix, so value types are called directly instead of being boxed.

---

## 2. Value Types and Reference Types

| Value types (copied by value) | Reference types (variables hold a reference) |
|-------------------------------|----------------------------------------------|
| Primitives (`int`, `double`, `bool`, `char`, …) | `class` |
| `struct`, including `Nullable<T>` and `ValueTuple<…>` | `interface` (a reference to some object) |
| `enum` | `delegate` |
| | `string` (immutable), arrays |

```csharp
struct Point { public int X, Y; }
Point a = new Point { X = 1, Y = 2 };
Point b = a;      // copies every field
b.X = 10;         // a.X is still 1

class PointClass { public int X, Y; }
PointClass c = new PointClass { X = 1, Y = 2 };
PointClass d = c; // both variables refer to the same object
d.X = 10;         // c.X is now 10
```

### Rules Value Types Cannot Escape

- **No class inheritance.** A value type derives only from `System.ValueType`, or `System.Enum` for enums. It can implement interfaces, but it cannot extend a class, abstract or sealed. A Silk `struct` therefore cannot be a case of a `sealed class` hierarchy.
- **A zero default always exists.** The runtime creates all-zero instances without running any constructor: in array elements, uninitialized fields, `default(T)`, and `initobj`. A struct field of non-nullable reference type, such as `String`, is `null` in those instances. Silk's null-safety guarantees for struct properties stop at this point (spec rule 4.4.12).
- **Default equality is slow or wrong.** `ValueType.Equals` compares bytes when the struct has no references and no padding, and otherwise uses reflection over the fields, which boxes. `ValueType.GetHashCode` can hash poorly. Generated struct members must override both.

---

## 3. Where Values Live

"Value types live on the stack" is a simplification. A value is stored wherever its **container** is:

| Storage | Location |
|---------|----------|
| Local variable or parameter | Stack frame or register, unless hoisted (see below) |
| Field of a class, array element, boxed value | Inside the heap object |
| Field of a struct | Wherever the containing struct is |
| `stackalloc` buffer | Stack frame |

**Hoisting.** A local or parameter moves to the heap when it is:

- **captured by a lambda or local function**: it becomes a field of a compiler-generated closure class (C# calls it a "display class"). Every closure and the enclosing method share that one field, so writes are visible to all of them.
- **live across an `await` or `yield`**: it becomes a field of the state machine.

This is why `ref` parameters, `in` parameters, and ref-struct locals cannot be captured: the closure would outlive the frame they point into.

```
STACK (frame of Method)        HEAP
┌──────────────────┐          ┌──────────────────────────┐
│ int local = 5    │          │ Container { X: 10 }      │
├──────────────────┤          ├──────────────────────────┤
│ Point p {X, Y}   │          │ int[10] { 0, 0, …, 0 }   │
├──────────────────┤          └──────────────────────────┘
│ int[] arr  ──────┼─────────────►  (array above)
└──────────────────┘
```

---

## 4. Parameter Passing

| C# form | IL signature | Semantics |
|---------|--------------|-----------|
| `T x` | `T` | Copy (for a reference type, a copy of the reference) |
| `ref T x` | `T&` | Alias of the caller's variable. It must be definitely assigned before the call. |
| `out T x` | `[out] T&` | Alias. The callee must assign it before returning. |
| `in T x` | `[in] T&` + `[IsReadOnly]` on the parameter | Read-only alias. On virtual and interface methods, the parameter type also carries `modreq(InAttribute)`. |
| `ref readonly T x` (C# 12) | like `in` | Like `in`, but the caller must pass a variable |
| `ref readonly T F()` | `T&` return + `[IsReadOnly]` | Returns a read-only alias |

**A by-reference parameter is always passed as a pointer.** The JIT never turns an `in` parameter back into a by-value register parameter. It can only avoid the indirection by inlining the callee.

**Aliasing is observable.** An `in` parameter is not a snapshot of the argument. If the callee does something that writes to the caller's variable while it runs (a field of a shared object, a captured local), it sees the new value through `in`, and it would not have seen it through a by-value copy. That is why C# makes `in` opt-in.

**Passing a non-variable by `in`.** C# copies an rvalue argument into a hidden temporary and passes the temporary's address. In IL, the caller has to provide that temporary itself (`stloc` then `ldloca`).

### Struct Size and the Calling Convention

Whether passing a struct by value is cheap depends on the platform ABI, not on a single byte threshold:

| ABI | Struct passed in registers when | Otherwise |
|-----|---------------------------------|-----------|
| Windows x64 | Size is exactly 1, 2, 4, or 8 bytes | The caller copies it to a temporary and passes a pointer |
| System V x64 (Linux, Intel macOS) | Size is at most 16 bytes and it classifies into at most 2 registers | Copied onto the stack |
| Arm64 | Size is at most 16 bytes, or it is a homogeneous aggregate of at most 4 floating-point values | The caller copies it and passes a pointer |

Large by-value structs therefore cost a copy whichever way they are passed. The JIT can also promote struct fields into registers inside a method, and that matters more than the calling convention for small structs.

---

## 5. Structs in Practice

| Aspect | `struct` | `class` |
|--------|----------|---------|
| Storage | Inline in its container | Heap object (16 bytes of header and method-table pointer on 64-bit) |
| Assignment | Copies all fields | Copies one pointer-sized reference |
| Default value | All bits zero | `null` |
| Inheritance | None (interfaces only) | Single class inheritance |
| Identity | None | Reference identity |
| GC cost | None unless boxed or inside a heap object | Allocation and collection |

### Mutating a Copy

In C#, an indexer or property returns a struct **by value**, which is a temporary. C# rejects assigning to a field of that temporary, but it accepts calling a mutating method on it:

```csharp
struct Point { public int X; public void Bump() => X++; }
List<Point> list = new() { new Point { X = 1 } };

list[0].X = 2;    // compile error CS1612: not a variable
list[0].Bump();   // compiles, then mutates a temporary copy. The change is lost silently.

var p = list[0];  // the correct pattern: copy out, modify, write back
p.X = 2;
list[0] = p;
```

Arrays are different: `array[i]` is a variable (`ldelema`), so `array[0].X = 2` modifies the element in place.

### Readonly Structs and Readonly Members

- `readonly struct` requires every field to be `initonly`. IL: `[IsReadOnly]` on the type.
- A `readonly` instance member (C# 8) promises not to modify `this`. IL: `[IsReadOnly]` on the method or accessor. On a non-readonly struct, C# still treats every member without this attribute as possibly mutating.

### Defensive Copies

The CLR does not enforce read-only access through managed pointers. When C# calls a member that might mutate on a **read-only location** (an `in` parameter, a `readonly` field outside a constructor, or a `ref readonly` local), it copies the value first and calls the member on the copy:

```csharp
struct Counter { public int N; public void Inc() => N++; }

void Process(in Counter c) {
    c.Inc();   // C# emits: var tmp = c; tmp.Inc();  (hidden copy, change lost)
}
```

No copy is made when the struct is `readonly` or the member is `readonly`. A Silk compiler must make the same decision when it emits calls on read-only locations, and it must mark non-mutating struct members `[IsReadOnly]` so that C# callers avoid the copy too (see [11.4](#114-the-mutating-keyword)).

### Ref Structs (byref-like types)

A `ref struct` may contain managed pointers (`ref` fields, `Span<T>`). The GC only allows managed pointers on the stack, so a ref struct can never end up on the heap:

| Operation | Allowed? |
|-----------|----------|
| Box, or convert to `object` or to an interface type | No |
| Field of a class or of a non-ref struct; static field | No |
| Array element type | No |
| Generic type argument | Only for type parameters declared `allows ref struct` (C# 13 / .NET 9) |
| Implement interfaces | Yes (C# 13), but usable only through generics, never as the interface type |
| Captured by a lambda | No |
| Local in an `async` method or iterator | C# 13: yes, as long as it is not live across `await`/`yield`. Before C# 13: no. |

IL marking, as found on `System.Span<T>`:

- `[IsByRefLike]`, the attribute the runtime enforces.
- `[Obsolete("Types with embedded references are not supported in this version of your compiler.", true)]`, so that compilers that do not understand ref structs refuse to use the type.
- `[CompilerFeatureRequired("RefStructs")]`, which newer compilers check instead.

When reading metadata, a compiler that understands `IsByRefLike` must ignore that `Obsolete`. When emitting a ref struct, emit all three attributes.

---

## 6. Boxing

```csharp
int x = 5;
object boxed = x;    // box: allocate a heap object, copy the value into it
int y = (int)boxed;  // unbox.any: type-check, then copy the value out
```

On 64-bit a box is 16 bytes of overhead (object header + method-table pointer) plus the value, rounded up, with a 24-byte minimum. A boxed `int` is 24 bytes.

**Implicit boxing to look out for when emitting code:**

| Situation | Avoid it by |
|-----------|-------------|
| Value type passed where `object`/`Any` is expected | Using a generic method instead |
| Value type converted to an interface type | Using a generic constraint with a `constrained.` call |
| `Equals(object)` on a struct | Implementing `IEquatable<T>` (`EqualityComparer<T>.Default` and the generic collections use it) |
| `ToString`/`GetHashCode`/`Equals` on a struct that does not override them | Generating the overrides |
| `foreach` over a struct enumerator through `IEnumerable<T>` | Binding `GetEnumerator()` on the static type (section 10.6) |

```csharp
interface IValue { int Get(); }
struct MyStruct : IValue { public int Get() => 42; }

IValue v = new MyStruct();            // boxed
void Process<T>(T value) where T : IValue
    => value.Get();                   // IL: ldarga value; constrained. !!T; callvirt IValue::Get. No box.
```

---

## 7. Spans and Stack Allocation

### stackalloc

```csharp
Span<int> nums = stackalloc int[100];   // 400 bytes in the current frame
```

- **IL**: `localloc`. The memory is zeroed only if the method has the `localsinit` flag (`MethodBodyAttributes.InitLocals`, which the Silk emitter sets today). C#'s `[SkipLocalsInit]` turns the flag off.
- **The element type must be unmanaged**, meaning it contains no object references at any depth. `stackalloc` cannot allocate a struct that holds a `String`.
- **The memory is freed only when the method returns.** A `stackalloc` inside a loop grows the frame on every iteration.
- **Stack overflow kills the process** and cannot be caught. Keep stack buffers small (well under 1 KB is the usual guidance) and fall back to `ArrayPool<T>` above a threshold.
- A single struct does not need `stackalloc`: a struct local already lives in the frame. `stackalloc T[1]` exists only for code that needs a `Span<T>` over a single value.

### Span<T> and Memory<T>

`Span<T>` is a ref struct holding a `ref T` and a length. It can view any contiguous memory:

```csharp
Span<int> a = new int[10];                 // array on the heap
Span<int> b = stackalloc int[10];          // the stack
Span<int> c = new Span<int>(ptr, len);     // native memory (unsafe pointer)
ReadOnlySpan<char> d = "hello".AsSpan();   // a string's characters, no copy
```

| Aspect | `T[]` | `Span<T>` | `Memory<T>` |
|--------|-------|-----------|-------------|
| Owns its data | Yes | No (view) | No (view) |
| Slicing | Range syntax copies; `AsSpan` gives a view | Zero-copy | Zero-copy |
| Can be stored on the heap | Yes | No (ref struct) | Yes |
| Usable across `await` | Yes | No | Yes |
| Can view | Itself | Arrays, strings, the stack, native memory | Arrays, strings, or native memory through a `MemoryManager<T>` |

`Memory<T>` exists for the cases Span cannot handle: fields of classes and values that must survive an `await`. The usual pattern is to store a `Memory<T>` and take `.Span` for synchronous processing:

```csharp
class Parser {
    Memory<byte> _buffer;

    async Task ParseAsync(Stream s) {
        int n = await s.ReadAsync(_buffer);   // Memory<T> may cross await
        Process(_buffer.Span[..n]);           // Span<T> only in synchronous code
    }

    void Process(ReadOnlySpan<byte> data) { /* … */ }
}
```

---

## 8. Generic Math and Static Abstract Members

Since C# 11 / .NET 7, interfaces can declare `static abstract` members, including operators. The BCL uses this for generic math:

```csharp
T Sum<T>(IEnumerable<T> values) where T : INumber<T> {
    T result = T.Zero;            // IL: constrained. !!T call !0 INumberBase`1<!!T>::get_Zero()
    foreach (var v in values)
        result += v;              // IL: constrained. !!T call op_Addition
    return result;
}
```

The interfaces are self-referencing ("curiously recurring"): `INumber<T>` requires `T : INumber<T>`. Calls to static abstract members always go through the `constrained. !!T call` form.

| Interface | Provides |
|-----------|----------|
| `INumberBase<T>` | `Zero`, `One`, basic arithmetic, parsing and formatting |
| `INumber<T>` | Comparison, `Clamp`, `Max`, `Min`, `Sign` |
| `IBinaryInteger<T>` | Integer division with remainder (`DivRem`), shifts, bit counting |
| `IFloatingPoint<T>` | Rounding, truncation. Implemented by `decimal`, so it has no NaN or Infinity. |
| `IFloatingPointIeee754<T>` | `NaN`, `Infinity`, `Epsilon` (`float`, `double`, `Half` only) |
| `ISignedNumber<T>` | `NegativeOne` |
| `IUnsignedNumber<T>` | Marker for unsigned types |
| `IParsable<T>` | `T.Parse(string, IFormatProvider?)` |

**Runtime requirement: .NET 7+.** None of these interfaces exist in .NET Standard 2.1.

---

## 9. Runtime Features and Target Frameworks

Most C# features are compiler-only, and Silk can implement its equivalents on any runtime. The features below need runtime or BCL support, so they limit what a Silk program can use on each target.

| Feature | Introduced | Requires | Available on .NET Standard 2.1? | Relevant to Silk |
|---------|-----------|----------|:-------------------------------:|------------------|
| `Span<T>`, `Memory<T>`, `IsByRefLike`, `IsReadOnly` | C# 7.2 / .NET Core 2.1 | BCL and runtime | Yes | `local struct`, `stackalloc`, `readonly` |
| `unmanaged` constraint | C# 7.3 | Compiler (`modreq(UnmanagedType)`) | Yes | `stackalloc` of a generic `T` |
| Default interface methods | C# 8 / .NET Core 3.0 | Runtime | Yes | Interface default implementations (spec 4.4) |
| `IAsyncEnumerable<T>`, `Index`, `Range` | C# 8 / .NET Core 3.0 | BCL | Yes | Async streams, `^1` indexes |
| Covariant return types | C# 9 / .NET 5 | Runtime | No | Overrides that narrow the return type |
| Static abstract interface members (generic math) | C# 11 / .NET 7 | Runtime | No | `Numeric` constraints (11.9) |
| `ref` fields in ref structs, `scoped` | C# 11 / .NET 7 | Runtime | No | `local struct` with a pointer-like field (11.2) |
| `[InlineArray]` | C# 12 / .NET 8 | Runtime | No | Fixed-size buffers |
| `allows ref struct`, ref structs implementing interfaces | C# 13 / .NET 9 | Runtime | No | Generics over `local struct` |
| Extension members (`extension` blocks) | C# 14 / .NET 10 | Compiler only | Yes (as classic extension methods) | Silk extensions (spec 4.7) |

**Interop note on C# 14 extension blocks.** C# 14 still emits extension *methods* declared in `extension` blocks as classic `[Extension]` static methods, so every .NET language can call them. Silk extension functions should compile to the same shape so that C#, F#, and VB can consume them.

**Nullable reference types (C# 8)** are metadata only. They are described in section 10.4 because Silk must both read and write them.

---

## 10. Emitter Rules and Pitfalls

### 10.1 Evaluation Stack and Exception Regions

- At every branch merge point, the evaluation stack must have the same depth and compatible types on every incoming path. `if`, ternary and `when` expressions merge their branch values there; a ternary emits exactly like an `if` expression. When branches of different types merge into a value of an interface type, each branch stores its value in a local of that type, and the code after the merge loads it, because verification would otherwise merge the classes into `object`.
- `ret` requires a stack that holds only the return value, and a loop's exit and continue labels expect the depth the loop started at. A `return`, `break` or `continue` nested in an expression (`100 + if c { 1 } else { return -1 }`, `1 + (x ?? return -1)`) therefore first pops the operands that enclosing expressions have pushed. The emitter tracks that depth while it emits operands. A `throw` in the same place pops nothing, because it needs only the exception on top of the stack, and `rethrow` (10.8) not even that.
- Every branch target and every conditional fall-through must land on an instruction, even in code that never runs. A body whose end can be reached keeps such code, for example the `leave` after a `return` in a `try`. A body whose end cannot be reached (it ends in a `throw`, in an `if` whose branches all return, or in `do { } while true`) is emitted without the code that never runs, as C# does ([10.8](#108-exceptions-and-assembly-level-attributes) says why). So it has no `ret` after a `throw`, and nothing can fall off its end. Only the `ldnull; throw` after a call that never returns (10.5) stays. The end counts as reached where a `leave` goes to it, even if a `finally` that never completes runs first, because the `leave` needs an instruction to land on.
- **The stack must be empty when entering a `try` block**, and only `leave` (not `br` or `ret`) can exit a protected region. Silk's `try` is an expression, so its value must be stored in a local inside each block and loaded after the `leave` target (see [Appendix A](#try-expression)). Section [10.14](#1014-try-inside-an-expression) covers a `try` inside a larger expression.
- A `return` inside `try` becomes: store the value in a local, `leave` to a label outside the region, then load the local and `ret`.
- A `finally` block ends in `endfinally`, even where its end cannot be reached, unless the body is emitted without the code that never runs. Such a body has no region for an empty `finally` block either. A `try` with both `catch` and `finally` blocks has the regions of its `catch` blocks inside that of the `finally`, and inner regions are listed first. A `leave` to an instruction inside the region runs no `finally`, not even one to its first instruction, where a `continue` goes when the `try` is the first code in a `while true`. A `nop` before the region is there for the jump to land on.

### 10.2 Integer and Floating-Point Arithmetic

| Operation | IL | Behavior to know |
|-----------|----|------------------|
| `+ - *` | `add`, `sub`, `mul` | Wrap on overflow, which matches spec rule 5.5.1. (`add.ovf` and the other `.ovf` opcodes are the checked forms.) |
| `/ %` on integers | `div`, `rem` (`div.un`, `rem.un` for unsigned) | Throw `DivideByZeroException` when dividing by zero. **`MinValue / -1` and `MinValue % -1` throw `OverflowException`** for `Int32` and `Int64`, which is what spec rule 5.5.2 requires. |
| Narrow types (`Int8`…`UInt16`) | The evaluation stack only holds `int32`, `int64`, `native int`, and floating-point values | Results must be truncated explicitly with `conv.i1`, `conv.u1`, `conv.i2`, or `conv.u2` before they are stored as a narrow type (rules 3.1.2, 3.1.5). |
| Shifts | `shl`, `shr`, `shr.un` | ECMA-335 leaves the result unspecified when the count is at least the operand width. C# masks the count first (`& 31` or `& 63`), and Silk should do the same. |
| `<`, `>`, `<=`, `>=` on floats | `clt`/`cgt` and their `.un` forms | Emit `a >= b` as `clt.un` followed by a negation, not as `clt` followed by a negation. The `.un` form treats NaN as "unordered", so the result is `false` when either operand is NaN. The Silk emitter already does this. |
| Float → integer | `conv.i4` etc. | Out-of-range values saturate to the target type's `MinValue` or `MaxValue`, and NaN converts to 0 (spec rule 3.8.3). `conv.i4`, `conv.i8`, `conv.u4` and `conv.u8` do this on .NET 9 and later. The narrow conversions do not: C# turns `300.0` into the byte `44` and `1e20` into the sbyte `-1`. For `Int8`, `Int16`, `UInt8` and `UInt16`, the compiler clamps the value to the target's range before `conv.i1`, `conv.i2`, `conv.u1` or `conv.u2`. |

### 10.3 Calls on Value Types

- An instance method call on a struct needs the struct's **address** as `this`: `ldloca` for locals, `ldarga` for parameters, `ldflda` for fields, and `ldelema` for array elements. Calling through `ldloc` plus a temporary works, but any mutation then lands on the temporary.
- IL does not enforce read-only access. If a `let` local holds a .NET struct whose methods mutate (enumerators, builders), calling through `ldloca` mutates the `let` binding. Calling on a copy loses the mutation instead. Either way the choice is visible to the user, so the binder must make it deliberately. Silk calls it on a copy, as C# does for read-only locations (rule 4.4.3, [11.11](#1111-net-interop-and-mutability)).
- **When Silk copies.** A `var` local is passed as it is. So is a field that holds the struct where it may change: a writable field of an object, of a type, or of a struct that may change itself. A `let` local, a parameter, or a writable field of one is copied to a temporary first when the method may change it: the method belongs to the struct, and neither it nor the struct is `[IsReadOnly]`. A method that the struct inherits is assumed not to change it. In the body of a struct, the backing field of a `var` property without custom accessors is treated like a writable field of the struct, and that of a `let` property like a `let` local. A property with a custom accessor is called like one of any other type. A primitive type is never copied from any of these, because its methods do not change it, although not all of them are marked. Any other expression, a read-only or `volatile` .NET field included, is stored in a temporary, whose address is passed.
- **Inherited methods.** A virtual method that the struct inherits from `Object`, `ValueType` or `Enum` is called with `constrained.` and `callvirt` on the address. The IL has no `box`; the runtime boxes a copy only when the struct does not override the method. An inherited method that is not virtual, such as `GetType()`, needs the value boxed first.
- **Defaults of interfaces on a struct.** A member that the struct implements is called directly, without a `box`. A default that it does not override is called with `constrained.` and `callvirt` on the interface member, and on `super` with `box` and `call`. Both run on a boxed copy, so a change would be lost (spec rule 4.4.1.2). The copy is made after the arguments run (spec rule 4.4.2.1): an argument that may change the struct is stored in a local first, because without optimization the JIT of .NET 10 makes the copy of a `constrained.` call before it runs the arguments that IL pushes after the address.
- **Methods of classes and interfaces** are always called with `callvirt`, also when they are not virtual, so that a call on null throws `NullReferenceException` at the call, after the arguments ran. Only a call on `super` uses `call`: it runs the method of the nearest base class that has one, and no override of it (spec rule 5.5.9).
- **A method that several interfaces declare** (spec rule 4.17.6) is called on the interface whose declaration has the most specific type. Of several with that type it is the first that has the parameter names and default values that the call uses, in the order of the source, which the `InterfaceImpl` rows of another assembly have ([10.13](#1013-inheritance-and-interface-implementation)). An object can implement each declaration differently, so converting it to another of these interfaces can run another method. If only a declaration with a less specific type has the default values, the call passes these.
- **Fields of structs.** A field of a struct is read and assigned through the address of the variable that holds the struct, and so are the fields and methods of a struct in that field: `ldloca`, `ldflda`, then `ldfld`, `stfld` or `call`. The struct stays in place, also when a class object holds it. A `volatile` field is copied for a method call because the copy is read with `volatile.`, which a read through its address would not be.
- A struct returned from a call or property getter is not a variable. Assigning to one of its fields is meaningless (C#'s CS1612 case). For a call, or a property that cannot be assigned, it is an error. For a property that can be assigned, Silk writes the value back (see [11.5](#115-struct-property-mutability)).

### 10.4 Nullability Metadata

C#'s nullable reference types are metadata on otherwise unchanged signatures:

- `[NullableContext(n)]` on a method, type or module sets the default for everything inside it, and the innermost one counts. `[Nullable(n)]` or `[Nullable(byte[])]` on a parameter, return, field, or property overrides it, one byte per reference type or type parameter in a depth-first walk of the type (a non-generic value type and `Nullable<T>` itself take no byte; any other generic value type takes a 0 byte, followed by those of its type arguments, and so does a pointer, followed by those of the type it points to, or of what the function returns and takes). The values are 0 = oblivious, 1 = not nullable, and 2 = nullable. Silk's output must read back the same as C#'s, but it need not choose the same `[NullableContext]` values.
- `[Nullable]` on a type itself is for its base class, with a byte for that first and then those of its type arguments: a `class Lines : Feed<string?>` has `[Nullable({ 0, 2 })]`. The value of a type parameter in an inherited member may be null unless its own byte and that of its type argument are both 1.
- The return value of a getter has the annotation of its property, from a `[Nullable]` of its own or from the `[NullableContext]` that applies to the getter. A C# compiler repeats the `[MaybeNull]` and `[NotNull]` of a property on it. Silk reads whether the value itself may be null from the getter, and the bytes for the elements of an array from the property. `[AllowNull]` and `[DisallowNull]` are repeated on the parameter of the setter, where Silk reads them.
- **What Silk writes.** Every type gets the value that most of its members have as its `[NullableContext]`, unless they need none, and a method another one if most types in its signature differ from that. Only what still differs has a `[Nullable]`. One for a return value needs a `Param` row with the number 0. Backing fields, generated members, `$default` stubs and bridges are annotated too. A `String` is 1 and a `String?` 2. A reference type is never 0. A method that implements an interface member explicitly has the .NET type of that member (10.13), but whether it returns null is what it says itself. A bridge says what its member says. Base types and interfaces need no `[Nullable]` as long as none has a type argument that is a reference type.
- A library's types are read like those of any other .NET assembly, so a program sees each `?` that the library declares.
- The annotation of an array's elements is part of its type: a `string?[]` is an `Array<String?>`, and so is a `string[]` whose elements have no annotation. That and an `Array<String>` are the same type at run time, so the conversion of spec rule 10.1.4 emits nothing.
- A type parameter carries one byte. No bound (`Any?`) is 2 and `Any` is 1 (C#'s `notnull`), both without a constraint row or flag. `AnyObject` and `AnyObject?` are the `class` flag with 1 and 2. For any other bound, the bytes are on the constraint: `T : IDisposable` is a `GenericParamConstraint` row with 1, and `T : IDisposable?` one with 2. `[NullableContext]` applies as it does elsewhere.
- These attributes are public in recent BCLs, including .NET 10's `System.Runtime`. When targeting a framework without them, the compiler emits its own internal copies into the assembly, as C# does.
- **`String?` and `Int?` are different at runtime.** `String?` is a `string` plus an annotation, while `Int?` is the separate type `Nullable<int>`. For an unconstrained type parameter `T`, `T?` cannot mean both. C# 9 made unconstrained `T?` an annotation only ("may be `default`") and not `Nullable<T>`. Silk allows `T?` only when `T` is a reference type (spec rule 8.4.2).
- `[MaybeNull]`, `[NotNull]`, `[AllowNull]`, and `[NotNullWhen]` are flow-analysis attributes that refine the base annotation. They are not how C# encodes `string?`. Spec rule 10.1.1 says how Silk uses them.
- Silk reads oblivious (0) and missing annotations like a 2 (spec rule 7.16).

The full encoding is described in Roslyn's `docs/features/nullable-metadata.md`. Spec 10.6 gives the Silk-side mapping.

### 10.5 `Unit`, `Nothing`, and Singletons

- **`Unit`** maps to `void` in return position (spec 10.3). `void` cannot be the type of a parameter, a field or a local, nor a type argument, so `Unit` cannot be used there either: a `Unit` parameter is an error (spec rule 4.16), and so are a `Unit` local variable (spec rule 6.2.1) and a `Unit` type argument (spec rule 8.3.3).
- **`Nothing`** has no CLR type. A function that returns `Nothing` is emitted as `void` with `[DoesNotReturn]`, and so is its `$default` stub. A .NET `void` method with that attribute is read as returning `Nothing`. Every call of a `Nothing` function is followed by `ldnull; throw`, also as a statement, so that no path falls through the call: a method may end with it, and a branch that ends with it needs no value on the stack.
- **`object` declarations** (singletons, initialized lazily on first access per rule 4.12): emit a sealed class with a private constructor and a `static initonly` instance field set in `.cctor`. **Do not mark it `beforefieldinit`.** That flag lets the runtime run the type initializer earlier than first access.

### 10.6 Lowering `for`

| Iterated expression | Lowering |
|---------------------|----------|
| Range `a...b` / `a..<b` | Counter loop. **Watch the upper bound** (rule 6.16.3). `i <= b; i++` never terminates when `b == Int.MaxValue`, because `i` wraps. Test for `i == b` before incrementing instead. |
| Array | Index loop with `ldlen`/`ldelem` and no enumerator. The JIT removes the bounds checks for the canonical `i < a.Length` loop shape. |
| Anything else | The `GetEnumerator()`/`MoveNext()`/`Current` pattern, bound on the static type the way C# `foreach` is (not only through `IEnumerable<T>`), so struct enumerators such as `List<T>.Enumerator` are not boxed. Keep the enumerator in a local, call through its address, and `Dispose()` it in a `finally` if it implements `IDisposable`. |

### 10.7 Indexers

C# and VB recognize an indexer only when the declaring type has `[DefaultMember("Item")]` and an `Item` property with parameters. A Silk `subscript` must emit both, or C# callers see a plain `get_Item` method.

### 10.8 Exceptions and Assembly-Level Attributes

- The CLR allows throwing objects that do not derive from `Exception`. Emit `[assembly: RuntimeCompatibility(WrapNonExceptionThrows = true)]`, as C# does, so that `catch e: Exception` also catches them, wrapped in `RuntimeWrappedException`.
- IL also supports `filter` and `fault` handlers. Nothing in Silk needs them, so the compiler emits neither.
- `throw e` on a catch variable (rule 6.23.1) compiles to `rethrow` when `e` belongs to the innermost handler around it. A `try` block is no handler, so that includes a `try` nested in the `catch`. Inside a nested `catch` or `finally`, where `rethrow` would refer to another exception or is not allowed, it compiles to a call of `ExceptionDispatchInfo.Throw(e)`, followed by `ldnull; throw`. A plain `throw` instruction would reset the stack trace.
- The stack trace of an exception has no frame for a method that the JIT inlined. The JIT never inlines a method that it sees does not return, which is one whose IL is a single block that ends in `throw`. A `ret` after the `throw` would be a second block, so such a method is emitted without the code that never runs (10.1). The JIT may inline any other method that throws, as it does for C#.

### 10.9 Deterministic Output

The same source and module name always produce the same bytes. The module version ID (MVID) and the PE header timestamp are not random or clock-based: the emitter reserves the MVID, serializes the image, and then derives both from a SHA-256 hash of the image (`BlobContentId.FromHash`), patching the MVID in place. The timestamp's high bit is set, marking it as not a real time.

The bytes depend on the content of the reference assemblies (10.12) but not on the folder they are in or the order the file system lists them: the target's assemblies are ordered by file name.

### 10.10 Default Arguments

Silk represents default arguments the way Kotlin does on the JVM. The defaults live in the callee, so changing a default reaches existing callers without recompiling them.

- A function `F` with defaults is emitted unchanged.
- The method right after it is `F$default`. It has the same accessibility as `F` and carries `[CompilerGenerated]`. Its parameters are those of `F`, followed by one `int` mask per 32 parameters (`$mask0`, `$mask1`, …). Bit `i % 32` of mask `i / 32` is set when the caller omitted parameter `i`.
- The stub works through the parameters in order. For each parameter whose bit is set, it evaluates that parameter's default and stores the result into the parameter with `starg`. Then it calls `F` with all of its parameters.
- A default that refers to an earlier parameter loads it with `ldarg`. Because the stub stores each computed default before it moves on, the earlier parameter already holds its final value, whether the caller passed it or the stub computed it.
- A caller that omits an argument passes the arguments it has. In place of each omitted argument, it passes the zero value of that parameter's type: `ldnull` for a reference type, all bits zero otherwise. It then passes the masks and calls `F$default`. An omitted `vararg` parameter has no default: the caller passes an empty array for it and leaves its bit clear (section 10.16). A caller that omits no parameter with a default calls `F` directly, also when it omits the `vararg` one.
- For a parameter whose type is a type parameter or a struct, the zero value is a temporary local cleared with `initobj`. The zero value that `T()` creates (spec rule 10.12.1) is made the same way.
- When a named argument skips a parameter, the omitted parameter may sit anywhere in the list: `F(1, c: 5)` for `F(a, b = …, c = …)` passes `1`, the zero value for `b` and `5`, with only `b`'s bit set.
- Each overload of `F` that has defaults gets its own `F$default`, right after that overload. Like the overloads themselves, the stubs differ only in their parameters: the overload's parameters followed by the masks. Two stubs never clash: overloads with as many parameters take as many masks, so their stubs differ wherever the overloads' parameter types do, and overloads with more parameters have longer stubs. A call goes through the stub of the overload it resolves to.
- The stub of an instance method is an instance method. In a struct it has `[IsReadOnly]` exactly when `F` has.
- **Constructors.** A constructor with defaults gets a static method `init$default` instead of a stub, right after it, with the constructor's accessibility and `[CompilerGenerated]`. It takes the constructor's parameters, those with defaults by reference, and the masks, and returns nothing. It works through the parameters in order and stores the default of each omitted one into its reference. A caller that omits an argument keeps the arguments in locals, calls `init$default`, and passes the locals to the constructor. The local of an omitted argument needs no value, since `init$default` always stores one. Creation, and `self(...)` and `super(...)` in the header of a constructor, all work this way, because none of it needs an object. The parameterless constructor that .NET gets when every parameter has a default (spec rule 10.5.3) follows `init$default` and is marked `[CompilerGenerated]`. It calls `init$default` with every bit set, and then the primary constructor.
- **Methods that can be overridden.** An `open` or `abstract` method and an interface method with defaults get a static method `F$default` instead of a stub, beside the declaration that has the defaults, with its accessibility and `[CompilerGenerated]`. It takes the object as its first parameter, typed as the declaring class or interface, then the parameters of `F`, those with defaults by reference, and then the masks. It stores each omitted parameter's default into its reference and does not call `F`. A caller that omits an argument evaluates the receiver and the arguments once into locals, calls `F$default`, and then calls `F` with the locals as section 10.3 says. For a struct, the receiver passed to `F$default` is a boxed copy, while an `F` that the struct implements runs on the struct itself. A default that changes that copy would lose the change. If the call runs on the struct in an object ([10.13](#1013-inheritance-and-interface-implementation)), that object is passed. The binder therefore rejects a call on a struct that omits an argument when the default value uses a member on `self` that is or may reach a `mutating` implementation, or when it uses `self` in any other way than as the receiver of a member and the struct has a `mutating` implementation of a member of any of its interfaces (spec rule 4.4.1.2).
- **Overrides** have no `F$default` of their own. A caller uses the one of the declaration that has the defaults. So does a call on a class that implements an interface method with a method of its base class, or on a struct that implements one with a generated method, if that has no defaults itself. The parameters of an override repeat the `[opt]` flags and constants of the overridden method, so that C# sees the same optional parameters on both. When the overridden method comes from .NET, its constants are the defaults, and the caller passes them itself.
- The `$default` method of a generic function has the type parameters and bounds of that function. The `$default` method of a member of a generic type belongs to that type, so a call names it on the constructed type.

```
.method public static hidebysig string 'Greet$default'(string name, string greeting, int32 '$mask0')
    .custom instance void [System.Runtime]System.Runtime.CompilerServices.CompilerGeneratedAttribute::.ctor()
{
    ldarg.2
    ldc.i4.2              // bit 1: greeting omitted
    and
    brfalse GIVEN
    ldstr "Hello"
    starg.s greeting
GIVEN:
    ldarg.0
    ldarg.1
    call string Greet(string, string)
    ret
}
```

C# never calls `F$default`. Instead, `F` exposes its literal defaults (spec 10.5) in metadata, the way C# emits its own optional parameters:

- A parameter with a literal default has the `[opt]` flag (`Optional | HasDefault`) and a Constant row holding the value as the parameter's CLR type. A literal default is a literal, a negated numeric literal, or a literal converted implicitly to the parameter's numeric type, such as `'a'` for an `Int` or `1.5f` for a `Double`. `null` is stored as a null reference constant, and a literal for a `Nullable<T>` parameter as a constant of type `T`, as C# does.
- Any other default, such as an operator expression, a call or a reference to a parameter, leaves the parameter without `[opt]` or a constant. C# callers must pass that argument.
- `F$default`'s parameters are never optional.

A C# caller that omits an `[opt]` argument compiles the value into its own call. Changing a literal default therefore reaches C# callers only when they are recompiled, while Silk callers see it at once.

```
.method public static hidebysig string Greet(string name, [opt] string greeting)
{
    .param [2] = "Hello"
    ...
}
```

### 10.11 Named Arguments Out of Parameter Order

IL passes arguments in parameter order, but Silk evaluates them in source order (spec rule 4.17). A call whose named arguments are reordered stores some of them in compiler-generated locals first, as C# and Kotlin do, then passes every value in parameter order:

- An argument stays in place, evaluated where its parameter is passed, when every argument written before it has already run by then. These are the longest run of arguments at the end of the call, ignoring those without an effect to order, whose parameters are in order.
- Every other argument is evaluated in source order into a local of its parameter's type, before the call's first in-place argument. For a field or an array element marked with `&`, the local holds its address and is of type `T&` (10.12).
- A constant has no effect to order, so it always stays in place. It is a literal, or the default value of an omitted .NET argument (10.12). A local marked with `&` stays in place too, because only its address is loaded.
- The receiver of a method runs before every argument. When arguments are stored, a receiver that is passed as a reference or boxed is stored before them. One passed by its address is a variable already, or a temporary written before them. For a field of an object or an element of an array, the object, or the array and the index, are stored before the arguments. The struct is then read once and dropped, so that a null object or a bad index throws before the arguments run. A struct in a static field is read once too, so that the static constructor of the field's class runs before them.
- A `mutating` method called on a struct read from a property is the exception. What holds the property is evaluated first, then the arguments, and only then is the property read ([11.5](#115-struct-property-mutability)). So the arguments are stored also when they are in parameter order, except a constant, and a local or parameter that no stored argument follows.
- A parameter that no argument fills is passed as a zero value with its mask bit set (section 10.10), as its default value when the function is a .NET one, or as an empty array when it is `vararg`, between the arguments around it. It runs no code at the call site, so it does not change which arguments stay in place.
- An argument that branches does not stay in place if the call would push an address before it ([11.5](#115-struct-property-mutability)). This also applies to a call whose arguments are in parameter order. The receiver and the arguments before it are then stored as 11.5 describes, not as above.

`Pair(second: X(), first: Y())` stores `X()` and passes `Y()` in place:

```
call int32 X()
stloc.0               // second
call int32 Y()        // first
ldloc.0
call int32 Pair(int32, int32)
```

### 10.12 Reading .NET Metadata

The compiler reads types only from the target framework's reference assemblies and from extra references. It never loads them for execution, and never reads the implementation assemblies of the runtime it runs on: these would put references to `System.Private.CoreLib` into the output.

- **Location.** `<dotnet root>/packs/Microsoft.NETCore.App.Ref/<version>/ref/<tfm>/*.dll`. The dotnet root is the one the running runtime belongs to, then `DOTNET_ROOT`. The version is the highest installed patch of the target's major and minor version; previews are not used. When no pack is found, an assembly cannot be opened, or a type the compiler needs is missing or corrupt, the program is not bound, so only syntax errors are reported beside that error. A member that turns out to be corrupt when it is read later is reported with everything found until then.
- **References.** An output assembly references only the assemblies whose types it uses, each with the name, version and public key token of the reference assembly. A reference pack has several tokens and versions. A type forwarded to another assembly is the same type as the one it is forwarded to. Of two references with the same assembly name, the higher version is used, so an extra reference can replace one of the target's. Otherwise a type of the target comes before one with the same full name in an extra reference.
- **Types the compiler needs.** The .NET types that represent the primitive types, and those the emitted code uses even when the program names no .NET type, such as `Console`, `CultureInfo` and `EqualityComparer<T>`, are looked up in the same references. A missing one is an error, whether or not the program uses it.
- **Full names.** Metadata has no list of namespaces. A namespace exists when a referenced assembly declares a public type in it or in a namespace inside it.
- **Static classes.** Metadata has none: a class that is both `abstract` and `sealed` is one.
- **Attributes on use.** `[Obsolete]` and `[Experimental]` are read when a program uses the type or member (spec rule 10.4.5). `[Experimental]` on an assembly or module marks the types in it that are not nested. A C# compiler also puts an `[Obsolete]` that asks for an error on every `ref struct`, for compilers that do not know them. That one, known by its message, is ignored.
- **Laziness.** Assemblies are indexed by type name. The members of a type are read when it is first used.
- **Signature details.** The `MemberRef` of a .NET method has the signature of the reference assembly, with its custom modifiers, because the runtime compares all of it to find the method. Only the handles of the types in it change. An optional modifier that the compiler does not know is kept and otherwise ignored. A required one makes the member unusable (spec rule 10.4.3). The known ones are `modreq(IsVolatile)` on a field, `modreq(InAttribute)` on an `in` parameter and `modreq(IsExternalInit)` on a setter. A `[CompilerFeatureRequired]` on a member, a parameter, a type around them, the module or the assembly makes it unusable too, unless it is optional or names `RefStructs` or `RequiredMembers`.
- **Call kinds.** Every function symbol says how it is called: a method of this assembly (`MethodDef`), a method of another assembly (`MemberRef`), or an intrinsic that the lowerer replaces. The intrinsics are `Print` and the numeric conversion members (spec rule 3.8.3). One bound and lowered call node, with an optional receiver, serves all of them. A constructor is a method of its type that returns the new object and is called with `newobj`.
- **Conversions.** A value type converts to `Any`, a base type or an interface with `box` of its own type, and a reference type without any instruction. When the branches of a conditional have an interface type, each stores its value in a local of that type, because two different classes that meet on the stack give their common base class, which IL verification does not accept as the interface.
- **Text.** `Print`, templates, `+` and a `??` beside a `String` (spec rule 7.6.1) turn a value into its text (spec 3.8) in the lowerer, with ordinary calls:
  - A `Bool` chooses between two literals. A number or a `Char` goes through `Convert.ToString(value, CultureInfo.InvariantCulture)`.
  - A struct or an enum that implements `IFormattable` gets `ToString(null, CultureInfo.InvariantCulture)`, and any other `ToString()`, both with `constrained.`. The method runs on a copy unless the type is `readonly` or an enum. A .NET struct with an interface that is not referenced, which may extend `IFormattable`, is boxed and tested as an object.
  - A Silk struct that implements `IFormattable` gets the same call. If the body is that of a C# interface, the runtime boxes the struct. Whether it implements `IFormattable` is always known, because no type of a program can list an interface that extends one that is not referenced.
  - Any other Silk struct gets `call` of its `ToString()`, generated or not, on its address. The generated one concatenates the texts of the properties, each converted as above.
  - An object is tested for null first, then for a boxed `Bool` and for `IFormattable`, leaving out each test that its static type answers. `Convert.ToString(object)` is not used, because it prefers `IConvertible` to `IFormattable`.
  - A value of a nullable value type goes into a local. If `get_HasValue` is true, what `GetValueOrDefault` returns becomes text as a value of its own type does, and otherwise the text is `null`. The `?` adds no box. The literal `null` is the constant `null`.
  - A null `String` is replaced with `null`, and a null result of `ToString` with the empty string: `dup`, `brtrue`, `pop`, `ldstr`. A string that cannot be null, such as a literal, is not tested.
  - The argument of `Print` is not converted to `Any`, the type of the parameter, so a number is not boxed to become text. When the argument is a conditional or a `??` whose branches or operands have a common type, each of them is converted to that type first (spec rule 3.12.3). When they have none, each is turned into text on its own.
  - An operand of `??` that becomes text is converted after the test for null, on the path where it is chosen: `n ?? "x"` is `n.HasValue ? text(n.GetValueOrDefault()) : "x"`. A right operand that may be null is tested first, as the receiver of `?.` is, and a null one gives a null `String`.
- **Equality.** `==` on .NET values, Silk structs and class objects (spec rule 5.5.4) is `EqualityComparer<C>.Default.Equals(left, right)`, where `C` is the wider operand's type. The other operand is converted to `C` first, which boxes a value type that is compared as `Any` or an interface.
  - The comparer calls the `Equals` that the rule names, also when a type implements `IEquatable<C>` explicitly, and compares null without a call. A struct that implements `IEquatable<C>` is not boxed. `Object.Equals(left, right)` is not used, because it boxes structs, never uses `IEquatable<C>`, and does not call `Equals` when both operands are the same object.
  - The comparer is pushed before the operands, so they are evaluated in source order: `call get_Default`, the operands, `callvirt Equals`. The two methods are members of a `TypeSpec`, with the signatures of the generic definition.
  - Two values of an enum are compared with `ceq`, which gives what `Equals` does. `===` on two references is `ceq` too, without converting either.
  - A `String?`, `Shape?` or `Any?` is compared like a value of the type without the `?`, since `String.op_Equality` and the comparer handle null. An `Int?` that is compared with an `Any?` is boxed first, which makes a null one a null reference.
  - Operands of value types are stored in locals when one is a `Nullable<T>`. `a == b` is then `a.HasValue && a.GetValueOrDefault() == b` where only `a` is nullable, and `a.HasValue == b.HasValue && (!a.HasValue || a.GetValueOrDefault() == b.GetValueOrDefault())` where both are, with the comparison that the types have without the `?`. So a number is widened after it is taken out, two `NaN` differ, and no comparer of `Nullable<T>` is used.
  - `x == null` and `x === null` test the reference with `ldnull` and `cgt.un`, or a branch, and a `Nullable<T>` with `get_HasValue`. They call no `Equals`.
- **Native-sized integers.** C# stores a constant of type `nint` as an `int32` and one of type `nuint` as a `uint32`. Such a constant, and a zero value, are loaded as an `int32` followed by `conv.i` or `conv.u`.
- **Properties.** Reading one is a call of its getter, and assigning one a call of its setter. An override that declares only one of the two accessors inherits the other. `x.P op= e`, `++` and `--` store the object in a local when there is one, then call the getter, evaluate `e` and call the setter.
- **Indexers.** One is found through the `[DefaultMember]` of its type, whatever its name is, and is used like a property: its getter takes the arguments, and its setter the arguments and then the value. In `x[i] op= e`, `++` and `--`, the arguments are stored in locals as the object is, unless they are constants. Its name in metadata is not one that a program can use, so messages call it `subscript`.
- **Array elements.** An element is read with `ldelem` and assigned with `stelem`, in the form for its type: `ldelem.u1` and `stelem.i1` for a `Bool`, `.ref` for a reference type, and the one with a type token for a struct or an enum. A struct in an element is used through its address, `ldelema`.
- **Omitted arguments.** The default of an optional parameter is a constant in metadata, except for a `Decimal` (`[DecimalConstant]`) and a `DateTime` (`[DateTimeConstant]`), which the calling code creates with a constructor. A null constant for a struct is its zero value. A constant can have another type than the parameter, such as an `int32` for an `int64` or an `IComparable` in a C# `[DefaultParameterValue]`; it is converted as C# does. A parameter marked `[CallerFilePath]` takes its default value until V19.
- **Fields.** They are read with `ldfld` or `ldsfld` and assigned with `stfld` or `stsfld`, through a `MemberRef`. The `volatile.` prefix goes before the instruction when the field has `modreq(IsVolatile)`.
- **Constants.** A constant has no storage at run time, so its value is loaded inline and the output does not refer to the field. The same is true of the members of an enum. Its type stays that of the field: `Int.MaxValue` is an `Int`, not a literal, so it does not narrow implicitly and is not the constant of an optional parameter ([10.10](#1010-default-arguments)).
- **Overrides.** A method with `virtual` but not `newslot`, or with `[PreserveBaseOverrides]`, overrides one of a base type. It takes part in a call at the level of the first declaration (rule 4.17.6), but the call names the most derived override, whose parameter names and defaults it uses. When a program cannot use that override, because it is in a generic class or returns a generic type, the call names the most derived declaration that it can use, with the parameter names and defaults of the override, and `callvirt` still runs the override. A property does the same. A call on `super` would skip the override, so there it is an error that names what the override needs. An override of a property or indexer that leaves out an accessor has the most derived inherited one that a program can use. If there is none, only a use of that accessor is an error. To match an override in a type with a constructed base class, the type arguments are filled into the signatures of that class. A member with the same parameters that is not an override hides the inherited one only for the calls it fits (rule 4.17.6): the hidden one stays at the level of its own type, and a call leaves it out where the hiding member fits, whether that one is static, can be used or is of an interface at the same level. An error about a member with the parameters of an override names that override, whose names the call uses.
- **Read-only references.** An argument of an `in` parameter (`[IsReadOnly]`) or a `ref readonly` one (`[RequiresLocation]`) is passed as the address of its variable, field or array element, with the instructions below. Any other value is stored in a local first, whose address is passed. Three kinds of variable are copied too: a read-only field, a `volatile` field, which the method would read without `volatile.`, and an element of an array of objects. `ldelema` throws `ArrayTypeMismatchException` when such an array is one of a more derived type, and with the `readonly.` prefix, as C# writes it, its result cannot be verified as an argument. When named arguments are out of order (10.11), the object, or the array and the index, are stored, and the address is taken when the call runs. Before the next argument runs, a static field, a field of an object or an array element is read once and dropped, so that a static constructor, a null object or a bad index takes effect in its turn. This includes a field of a struct in one of these.
- **By-reference arguments.** An argument marked with `&` is emitted as `ldloca`, `ldflda`, `ldsflda` or `ldelema`. For an element that is itself an array, the type token of `ldelema` is a `TypeSpec`. No `volatile.` goes before the address of a `volatile` field. When named arguments are out of order (10.11), the address of a field or an array element goes into a local of type `T&`, and that of a local variable is loaded where the call passes it.

### 10.13 Inheritance and Interface Implementation

**Types.** A class that cannot be extended is `sealed`, an abstract class `abstract`, and an interface `interface abstract` with no base type. A type lists in its `InterfaceImpl` rows every interface it lists in the source and every interface these extend. Those that only its .NET base class has are not among them, and neither is a constructed one that a listed .NET interface extends.

**The order of the interfaces.** The `InterfaceImpl` rows of a type have the order of the source, each interface followed by those that it extends and that have not come yet. C# writes them in this order too. ECMA-335 (II.22.23) asks for rows sorted by the interface, but the CLR and ILVerify do not need that, and a program that uses the assembly would not see which interface comes first (spec rule 4.17.6). A row for an interface that the source does not list for the type is marked `[CompilerGenerated]` and comes after the others: one of a base class that the type implements again, or `IEquatable<T>` for a struct. Another Silk assembly takes the place of such an interface from the base class.

**Interface members that an abstract class leaves out.** C# makes the class declare an abstract member for each. In Silk they are members of the interface only (spec rule 4.10), so the compiler adds the abstract member itself, to every abstract class that another assembly can extend. It is a `public newslot abstract virtual` method, or a property with such accessors, marked `[CompilerGenerated]`. C# code overrides it like any other. So does a Silk program that cannot name the interface.

- **Several interfaces.** Those that declare the member with the same parameters share one method, which has the most specific type and all accessors. A bridge named `<Interface>.<Member>$left` leads from each of the others to it. The class also leaves out a member for which one interface has a default that another interface takes away (spec rule 4.11), and every member that a class can only implement together with it (spec rule 4.10.6). Their bridges lead to the abstract method and not to the default. A member that the class has only from a base class which is not from Silk is not left out for this reason, because such a class can implement each one apart. When a subclass leaves out a member with a more specific type or another accessor, it gets an abstract method of its own, which overrides that of the base class. When the base class has settled its own member with an explicit implementation or a default, the new method overrides nothing.
- **A member of a base class.** A base class can declare an `open` or `abstract` member that is not specific enough, such as `F(): Any` in `C0` for `F(): String`. An override in a subclass is one of both, but an explicit implementation or a default is only for the interface member. So the abstract method has a slot of its own, and a bridge named `<Class>.<Member>`, such as `C0.F`, leads from the one of the base class to it. When an explicit implementation or a default runs for the abstract method, that class gets such a bridge back to the member of the base class. If the member of the base class overrides one of another type itself, the slot of that one does not follow it to the bridge, so the class gets a bridge for each such slot, which calls the member. It has the return type of the member, because the CLR rejects a more general one there.
- **Without one.** The class gets none when a type in the signature is less visible than the class, when no one of the types fits all the interfaces, when another member of the class takes the name and signature, or when a class of the same assembly has the body for the member only from a C# interface, which no method can call. The same goes when the CLR would take the method for another member with such a body, in an interface of the class or of a subclass in the same assembly.
- **Over a hidden member.** The class can leave out an override because a base class implements the overridden interface member with a member of a .NET class that does not fit, and that another one hides (spec rule 4.10.3). An abstract method for the override would not replace the hidden one, so a `$left` bridge leads to it from the overridden member, too. If the hiding member fits, the class gets no abstract method, and the bridge leads to that member. So a subclass in C# runs the hiding member, or its override of that. A Silk subclass that has the interfaces must still implement the member itself.
- **Other members like it.** The CLR would also run the abstract method for other interface members with its name and signature: an accessor or method of the other kind (spec rule 4.10.7), such as the getter of `W` for the abstract method `get_W()`, or a member that has a default or that a base class implements explicitly. A `$left` bridge calls the default or the explicit implementation. It is named `$listed` if the class lists the interface itself. It is in the class with the abstract method, or in the subclass that gets the interface or another default. The subclass needs it also where a class between overrides the abstract method with one of a more specific type, because the CLR still finds the abstract one by its signature. The class gets no abstract method when no bridge can call what should run: a body that a C# interface gives to the member of another, a body of a member that Silk cannot declare, a default in an interface that is not visible, or an explicit implementation in another assembly. When a subclass in another assembly gets such a body, it is an error.
- **Subclasses.** The CLR takes a method of a class before any default of an interface, so what implements the interface member in a subclass must override the abstract method, too. A public member does so like any override, with a `MethodImpl` if its type is more specific. When a class in between already has a bridge for the method, the member of a more specific type gets a bridge instead: with `[PreserveBaseOverrides]`, the CLR would also put it in the slot of that bridge, and then throw a `TypeLoadException` for a class further down. For an explicit implementation, or a default that an interface of the subclass has, there is a bridge named `<Class>.<Member>`. If a subclass has different defaults for several interface members that share the method, a `$left` or `$listed` bridge calls the default of each of the others. The subclass also needs one for each member that a base class has such a bridge for, even when one default runs for all of them, because the CLR runs the bridge of the base class before any default.
- **In another Silk assembly.** A subclass has the interfaces of the class, as in one program. A call on a value of the abstract class calls the member of the interface, too. When several interfaces declare it with the same type, that is the first in the source, as in one program (spec rule 4.17.6). The compiler reports a subclass that lacks a member, because ILVerify does not, and the CLR would throw a `TypeLoadException`. A `$left` bridge tells it that the class does not implement the member. Nor does a class implement a member with one of a .NET base class whose type does not fit an override in another of its interfaces, although the CLR runs it. A class that is not from Silk but has that other interface is an exception, because its own compiler has checked it. That is not so for an `abstract` one below a class of Silk that has the interface too: an abstract member that this one leaves to it is enough for its compiler.
- **Below a class of another language.** Such a class between two of Silk hides the interfaces of the abstract class, except those with a member that is left out. If the abstract class implements one member of an interface and leaves out another, a subclass that does not list the interface keeps the first (spec rule 4.10.3). When it has an unrelated virtual method that the CLR would take for that member, it gets no `InterfaceImpl` row for the interface. Its other members still override the abstract methods. If the abstract class has none for one of them, the row is needed, and the subclass is an error. When a program uses a member on a value of such a subclass from a library, the compiler looks first in the interfaces that have a row in it. So the use can be one of another interface than the first in the source, or the member can be unknown, or be there although it is not in one program.

**Hidden interfaces.** A class or struct can list a nested interface that is less visible than itself. Code that does not see the interface can still extend the class, and the subclass then lists the interface again. It can also call the methods of the class or struct, whose default values are beside those of the interface ([10.10](#1010-default-arguments)), and on `super` the overrides in the interface, whose signature can show another hidden type. The interface, the types of its overrides, and the types around all these are then `nested assembly` instead of `nested private`, and `nested famorassem` instead of `nested family`, as far as they are less visible than the class or struct.

**Method flags.** They apply to accessors as well.

| Member | Flags |
|--------|-------|
| Not `open`, `abstract` or `override` | none (not virtual) |
| `open` | `newslot virtual` |
| `abstract`, and an interface member without a body or one that an abstract class leaves out | `newslot abstract virtual` |
| Interface member with a body | `newslot virtual`; not virtual when `private` |
| `override` of a base-class member | `virtual`, and `final` when marked so |
| `override` that only implements interface members | `newslot virtual final`; without `final` in a class that can be extended, unless marked `final` |
| `override` in an interface | `private virtual final` with a `MethodImpl` for the overridden member; also `abstract` without a body |
| Explicit implementation (`override func A.F()`) | `private newslot virtual final` with a `MethodImpl` for `A.F`; without `newslot` in an interface |

A setter that an override adds overrides nothing, so it has the flags of an `open` one. It is not virtual when the property is `final` or the setter `private`, because no subclass can override it then.

A virtual method that is `internal` and not `final` is also `strict`, as in C#, so that another assembly cannot override it by accident.

**Listing an interface again.** A class that declares a member that implements an interface member lists that interface in its own `InterfaceImpl` rows, even when a base class already does. Otherwise the CLR keeps the base class's implementation or the default, and the new member is never called through the interface. A class that only has a bridge for a member (see below) does not list the interface for it, because a `MethodImpl` needs no `InterfaceImpl` row when a base class has the interface. With the row, the CLR would also match the public methods of the class with the other members of the interface, although the class does not implement these. It would take such a method for a member that a C# base class implements explicitly, for example.

**Bridges.** The CLR needs a virtual method with exactly the interface member's signature. It takes the closest one, also when a method of a closer .NET class that is not such a method hides it (`new` in C#). When the implementation is an inherited method that is not virtual, or has a more specific return type, or is hidden by one whose array differs in the `?` of its elements (spec rule 10.1.4), or is kept from a base class beside an override of that one, or is inherited while the .NET base class has the interface too and the CLR would keep that class's implementation, the class or struct gets a `private virtual final` method named `<Interface>.<Member>$bridge`, marked `[CompilerGenerated]`, with that signature and a `MethodImpl`. It calls the real member, or, for one of a generic .NET base class, the method outside the generic class that it overrides. In a struct it has `[IsReadOnly]` exactly when that member has. The generated `Copy` and `Equals` of a struct are not virtual, so they implement an interface member in this way too.

**Overrides in an interface.** They have no slot of their own, because the CLR finds the most specific implementation of the slot that they override. `override func F()` in `Left` is emitted as:

- `F$super`, a `public` instance method that is not virtual and has the body. A call on `super` that runs this override calls it with `call`, and so do the methods below. Any other call names what it overrides. Without a body, it is `private`, only throws, and is never called. It is there to say what the signature of the override is.
- a `private virtual final` method `<Interface>.F`, marked `[CompilerGenerated]`, for each member that it overrides and that overrides nothing itself, with the signature of that member and a `MethodImpl` for it. It calls `F$super`, or is `abstract` without a body.

C# code sees only the overridden member, so none of these repeats its optional parameters (10.10).

An accessor is emitted the same way, and the property has no row in `Left`. A call of `F` on a `Left` calls the overridden member with `callvirt`, followed by `castclass` when the override has a more specific return type. A setter that the override adds overrides nothing, so it has a slot of its own.

**Explicit implementations.** `override func A.F()` (spec rule 4.10.6) is one method, as in C#. Its name is the full name of the interface and the name of the member, `Shapes.A.F` or `System.IDisposable.Dispose`, and it is `hidebysig`. It has the signature of the interface member that its `MethodImpl` names, so a more specific return type shows only in the body. An accessor is `Shapes.A.get_P`, its property `Shapes.A.P`, and the backing field `<Shapes.A.P>k__BackingField`. In a struct the method has `[IsReadOnly]` as any other has, and `ToString()` writes the property as the declaration does: `Shapes.A.P=1`. The parameters repeat no defaults, because C# sees only the member of the interface.

- **Several members.** The CLR has one implementation for a member and those that override it, in every type. The `MethodImpl` names the first of them that overrides nothing, and a bridge fills the slot of every other one, with a cast where the type of that one is more specific. The slot of a setter that an override in an interface adds is a separate one, too.
- **Subclasses.** They get nothing. The CLR keeps the implementation of the base class, also when the subclass lists the interface again. But it takes a `public virtual` method with the name and signature of the member, in the class that has the `InterfaceImpl` row, or in one between it and the implementation, for the new implementation. Below an `abstract` class it does so even without that row, if only an interface has an explicit implementation. When Silk does not mean the public method, the class gets a bridge, `<Interface>.<Member>$left`. The same goes for a default that a class inherits beside a `public virtual` method of a base class if only the `?` of a reference type tells the two apart (spec rule 4.17.1): the CLR does not see it, and would run the method with the null that the default takes. If only a base class that is not from Silk has the interface, no public method of the class is meant (spec rule 4.10.3), so below an `abstract` one the bridge can also run an override in an interface, or call the default itself with `call`. It cannot run a body that a C# interface gives to the member of another, so there the CLR takes the public method, as in C# (spec rule 10.5.4). It also gets a bridge when the interface that joins two members is one that the class with the implementation does not have. And it gets one to an explicit default when an `abstract` base class has a bridge to a public method that fits only one of the joined members, since the CLR would keep that. The same goes the other way round, when the subclass joins a member that its base class runs an explicit default for with one that a public method of the base class implements. That method is then for both members (spec rule 4.11), but the CLR would keep the default for the first, or find it ambiguous, though the method is virtual and has the right signature. A bridge cannot call a `private` method of another type, so the type of the explicit implementation gets a second method for it, `A.F$super`: a method that is not virtual, is `public`, marked `[CompilerGenerated]`, and calls the first. An interface and a class that can be extended always have it, because a type in another assembly may need it. It has the return type of the declaration, not that of the interface member.
- **Structs.** A struct gets such a bridge when an interface implements a method explicitly, and an accessor of the struct is named like it.

**Reading the overrides of another assembly.** To the CLR, the overrides and explicit implementations in an interface are not its members. For an interface of an assembly that Silk emitted (11.4), Silk puts them together again. The methods whose name ends with `$super`, which no name in Silk can, are not members themselves. Each gives the name and the signature of one, and the `MethodImpl` rows of the interface say which members it overrides. In an interface of any other assembly, a `MethodImpl` counts as an `override` of the inherited member, with a body or without (spec rule 10.5.4). No program can name it, so no code calls it directly: `super` cannot use it yet, and no bridge runs it. The order of the interfaces does not say which one overrides another, so only these rows say which of several overrides is the most derived one.

A class or struct of a Silk assembly has the interfaces and the defaults that it has in its own program (spec rule 4.10.3), so Silk reads its `MethodImpl` rows, too. The name of the method says what one means. `<Interface>.<Member>` is an explicit implementation. `$bridge` runs a member of the class, which implements the interface member: a public one, or an explicit implementation that the class declares for another interface. `$left` leads to an abstract member that the class leaves to its subclasses, to an explicit implementation or a default that it inherits, or to a member of a .NET base class that is there for one it leaves out, so it implements nothing itself. `$listed` is a `$left` that leads to an inherited default or explicit implementation, in a class that lists the interface itself and has an abstract member like it.

A class or struct can also list an interface of the library that the program cannot use: an `internal` one, or a nested one. .NET lets no other assembly list such an interface or call its members, but it lets a class implement a member whose interface a base class lists: a `MethodImpl` can name any method that is not `strict` (ECMA-335 II.23.1.10), and needs no `InterfaceImpl` row in the class. So Silk still reads what the interface overrides in others, and what .NET runs for its own members, and compares that with what the class has for them in one program. Where the two differ, the class gets a bridge. Such a class overrides, for example, a member of C# that hides the one with which the library implements the interface, or implements a setter that only the interface has.

A bridge cannot call a body in an interface that the class cannot use. These forms are therefore errors, reported as not supported yet:

- A class directly below an `abstract` one has a virtual member with the .NET name and signature of a member that has its body in such an interface. .NET would run the member of the class instead. It can also be of the other kind, such as the getter of `W` for the method `get_W()` (spec rule 4.10.7).
- A class lists an interface of the library again, whose member has its body in such an interface, and a base class has a public member like it but no bridge to the body itself, because a class above it has that. .NET would run the public member. Without the interface in its list, the class keeps the body.
- A member that a base class leaves out has the .NET name and signature of one whose body is in such an interface, and the class or its base class implements the first.
- A call on `super` would run an override in such an interface.

**More specific return types.** An override of a base-class method, or of a getter, with a more specific return type is `newslot virtual`, with a `MethodImpl` for the base method and `[PreserveBaseOverrides]`, as in C#. It needs .NET 5 (section 9).

**Overriding .NET members.** An override of a member of a .NET class, and an implementation of a member of a .NET interface, are emitted like those for a member of the program, and a `MethodImpl` names the .NET method with a MemberRef. An override of a `protected internal` member is `family`, as in C#. An override of a property gets a `MethodImpl` like one with a more specific return type when the .NET accessor has another name than its own.

**Methods named like accessors.** The CLR finds what a method without `newslot` overrides by name and signature, in the closest base class. A class between an override and the property it overrides may have a virtual method such as `get_Name()`, or the reverse. It may be a class of another assembly, and the method one that the program cannot use, or an abstract one that the compiler added for a member that the class leaves out. The override then gets the same flags, `MethodImpl` and attribute as one with a more specific return type, so that it overrides the right member.

It finds what implements an interface member in the same way, so the getter of `X` would implement a method `get_X()`, and replace its default. As in C# (CS0686 and CS0470), this is an error when nothing else implements the interface member (spec rule 4.10.7). When something else does, such as a method of a base class below which the property is declared, the class gets a bridge to that.

**Type tests and casts.** `is` is `isinst` compared with null, on a boxed copy if the operand is a value. `as` is `castclass` for a reference type and `unbox.any` for a value type. `castclass` lets null through, so a null test that throws `NullReferenceException` comes first. `unbox.any` accepts a boxed enum as its underlying integer type and the reverse, so a cast to an integer type, an enum or a type parameter that may be one of them tests with `isinst` first.

For nullable types, `x is T?` tests for null before `isinst`. `x as T?` is the same `castclass` or `unbox.any`, of `Nullable<T>` for a value type, without the test for null. `x as? T` is `isinst`, followed by `unbox.any` of `Nullable<T>` for a value type: `isinst` tells an enum from its underlying type, so nothing else comes first. When the type of `x` is nullable, `x as T` is `x as T?` and then a check that throws `NullReferenceException` with the message of spec rule 7.9.

A smart cast (spec section 7.3) is made at each read of the variable or property, which keeps its declared type. The type is known, so nothing is tested again: the read is followed by `castclass` for a more derived reference type and by `unbox.any` for a value type in an object, and by nothing where only null is ruled out. From a `Nullable<T>`, the value is read with `GetValueOrDefault`, without a box. That of a property is stored in a local first, so the property is read once.

A conversion of a smart-cast value to a reference type gives the object itself, because `unbox.any` followed by `box` would make another one, and lose what is changed through it (spec rule 7.12.2). The read is then followed by `castclass` if the type is not the declared one or `Any`. In a conditional or a block, each value it ends in is converted in this way. Where the value comes from a `??`, `?.` or `!!` that needs it in a local, the object is kept in a local of its own.

A member that such a value had before the test runs on the object too. A member that the struct declares is called directly: `unbox` gives the address of the struct in the object, which `call` takes as `this`. That keeps the parameters, defaults and result type of the struct's own member, and needs neither a box nor a call through the interface. ECMA-335 calls this address a controlled-mutability pointer. ILVerify accepts it for a call, but not for `stfld` and `ldflda`, so a stored property of the object is used through its accessors, also in the body of its struct. Where code must run between, the object is stored in a local, and not the address. A member that the struct inherits, such as a default of an interface, is called with `callvirt` on the object. Any other member runs on the copy that `unbox.any` makes.

### 10.14 `try` Inside an Expression

The evaluation stack must be empty when a `try` block starts (10.1). When a `try` is part of a larger expression, the lowerer moves it out, as section 10.11 does for reordered arguments:

- Every operand evaluated before the `try` is stored in a local, in source order. A literal stays in place, and so do the `self` of a class, which is always the same object, and the address of a local variable, such as an `&n` argument, because loading it has no effect to order. The address of a field or an array element is stored in a local of type `T&`.
- An assignment to an array element stores the array and the index, not the address of the element. `a[i] = v` fails for a bad index only after `v` has been evaluated, with or without a `try`.
- What the compiler itself pushes before the operands is pushed after they have been stored: the comparer of `==` on structs and objects, the array for `String.Concat`, and the zero value of a parameter that is left out ([10.10](#1010-default-arguments)).
- The value of the `try` is stored in a local. Each block converts its value to the type of the `try` before storing it.
- The rest of the expression reads these locals.
- A `try` in a part that is evaluated only sometimes (the right operand of `&&`, `||` or `??`, a branch of a ternary, `if` or `when`, a loop condition) stays inside that part.
- In a base constructor call, `this` is loaded after the arguments that contain a `try` have been stored.
- A `try` that already starts with an empty stack needs no local besides the one for its value.

### 10.15 Comparing Collections

`==` on collections and arrays (spec rule 5.5.5.1), and the generated `Equals` and `GetHashCode` of a struct with a property of such a type (spec rule 4.4.5), use three generic classes that the compiler adds to each assembly that needs them. They are `internal`, `sealed` and `[CompilerGenerated]`, in the namespace `Silk.Runtime.CompilerServices`:

| Class | Implements | Equal when | Hash code |
|-------|------------|------------|-----------|
| `ListComparer<T>` | `IEqualityComparer<IReadOnlyList<T>>` | same `Count`, and equal elements from first to last | the elements' hash codes in order, combined with `System.HashCode` |
| `SetComparer<T>` | `IEqualityComparer<IReadOnlySet<T>>` | same `Count`, and `left.SetEquals(right)` | the `Count` only |
| `MapComparer<K, V>` | `IEqualityComparer<IReadOnlyDictionary<K, V>>` | same `Count`, and `left.TryGetValue` finds an equal value for each entry of `right` | the `Count` only |

- `ListComparer` and `MapComparer` take the comparer for their elements or values in the constructor. It is `EqualityComparer<T>.Default`, or one of the three classes when the element's static type is itself a collection or an array. So `List<List<Int>>` uses `new ListComparer<IReadOnlyList<int>>(new ListComparer<int>(EqualityComparer<int>.Default))`. An array and a mutable collection use the comparer of their read-only interface, which fits because `IEqualityComparer<in T>` is contravariant.
- Each `Equals` returns `true` for the same reference and `false` when only one side is null, before anything else. The hash code of null is 0.
- `EqualityComparer<T>.Default` calls the `Equals` that `==` calls, compares `NaN` as equal to `NaN`, and does not box value types that implement `IEquatable<T>`, which every Silk struct does.
- The hash codes of set elements and map keys are not used. Two sets can be equal through a comparer that ignores case while the default hash codes of their elements differ, and equal values must have equal hash codes.
- A comparer whose type contains no type parameter is created once and kept in a static field of an internal class. One that contains a type parameter is created where it is used.
- A list loop is iterative, so the length of a list cannot overflow the stack. Data that contains itself, such as a list of structs one of which holds that list, does overflow it when its hash code is computed, as in C# records.

### 10.16 Vararg Parameters

A parameter `vararg name: T` (spec rules 4.18 to 4.19) is emitted as `T[]`. It has `ParamArrayAttribute` only when it is the last parameter, because C# has no `params` parameter anywhere else.

- **In the body**, the static type is `List<T>`, .NET's `IReadOnlyList<T>`. An array implements it, so nothing is converted or copied. The compiler knows that the object is an array, so `for` and `Count` on the parameter can use `ldlen` and `ldelem` instead of interface calls. `[i]` calls the interface: with a bad index it must throw `ArgumentOutOfRangeException` (spec rule 10.3.1.1), and `ldelem` throws `IndexOutOfRangeException`.
- **A call without a spread** creates an array of the known length with `newarr` and stores the converted arguments with `stelem`. A call without arguments passes `Array.Empty<T>()`. The arguments for the parameter are always next to each other, so for section 10.11 they are one argument, the array.
- **A call with a spread** passes the array itself. An `Array<String>` for a `vararg Any?` needs no conversion either, because .NET arrays of reference types are covariant. Silk code cannot store into it through the parameter, so the store check that covariance needs never fails there. A .NET method that stores into its `params` array can still throw `ArrayTypeMismatchException`, as when called from C#.
- **A `params ReadOnlySpan<T>` parameter** of a .NET method is marked with `ParamCollectionAttribute` instead of `ParamArrayAttribute`. It receives a span over the new array or the spread one. Placing separate arguments on the stack, as C# does, is an optimization.

---

## 11. Silk Design Decisions

Silk code below uses the grammar's syntax and the spec's PascalCase member naming. Where the grammar has not settled a syntax yet, the example says so.

### 11.1 Structs Carry Record Semantics

**Status: Specified** (spec 4.2). V5 implements equality, hashing, `ToString` and `Copy`. Destructuring belongs to V15.

Silk has no `record` keyword. Every struct gets generated value equality, `GetHashCode`, `ToString`, `Copy`, and destructuring. This resembles Kotlin's `data class`, except that a Silk struct is a value type.

```silk
struct Point(let X: Int, let Y: Int)

let p1 = Point(1, 2)
let p2 = Point(1, 2)
p1 == p2              // true
p1.Copy(Y: 5)         // Point(1, 5)
let (x, y) = p1       // destructuring (V15)
```

Primary-constructor parameters marked `let` or `var` become properties (spec 4.2), and so do `let` and `var` in the body. The generated members work on the backing fields of all of them, in source order, except that `ToString` calls a getter that the program writes (spec rule 3.12.2). `Copy` has a parameter only for those of the constructor. In `struct Point(x: Int)` without `let`/`var`, `x` is a constructor parameter only.

**Emit** (see [Appendix A](#struct-with-generated-members)): `IEquatable<T>`, `Equals(T)`, `Equals(object)`, `GetHashCode`, `op_Equality`, `op_Inequality`, `ToString`, `Copy`, and from V15 `Deconstruct` (C# deconstruction looks for `Deconstruct`). `Equals(T)` compares the backing fields with the instructions of `==`, except that `Float`, `Double` and nullable types, such as `String?` and `Int?`, are compared with `EqualityComparer<T>.Default` (spec rule 4.4.5). `Equals(object)` tests the type and then calls `Equals(T)`. If the program declares `Equals(object)` (spec rule 4.4.6), `Equals(T)` boxes its argument and calls that instead, so that `==`, C# and the generic collections agree with it. `GetHashCode` combines the backing fields with `System.HashCode`; its result may differ between runs. Every generated member is marked `[CompilerGenerated]`.

**Consequences:**

- C# has both `record` (a reference type) and `record struct` (a value type). Silk has only the value-type form. A type that needs reference semantics, inheritance, or recursion is a `class`, and a class gets no generated equality.
- A struct cannot inherit from a class (section 2), so a struct cannot be a case of a sealed class (spec rule 4.13.1).
- Because a zero default always exists (section 2), a struct with a non-nullable `String` property can still be observed holding `null` (spec rule 4.4.12). The generated members accept it.

### 11.2 `local struct` (Stack-Only Structs)

**Status: Specified** (spec 4.2 and grammar), implemented in V18.

```silk
struct Point(let X: Int, let Y: Int)   // can live anywhere
local struct Tokenizer(let Input: ReadOnlySpan<Char>, var Position: Int)   // holds a span, so it must be stack-only
```

`local struct` compiles to a C# `ref struct` ([section 5](#ref-structs-byref-like-types), [Appendix A](#local-struct)). Silk's restrictions mirror the CLR's:

- It cannot be boxed or converted to `Any` or to an interface type.
- It cannot be a field of a class or of a regular struct, a static field, or an array element.
- It cannot be captured by a closure or kept live across `await`.
- It cannot be a generic argument unless the type parameter permits ref structs (.NET 9).
- It can implement interfaces, but it is usable only through generics.

**Not yet specified:** spec 4.2's example `local struct Slice<T>(ptr: Ptr<T>, len: Int)` uses a `Ptr<T>` type that no chapter defines. A pointer-like field compiles to a `ref` field, which needs .NET 7+ and is unavailable on .NET Standard 2.1. Define `Ptr<T>` (or drop it) in V18.

### 11.3 Binding-Based Mutability

**Status: Specified** (spec 4.2, rules 4.4 to 4.4.3, 6.4 and 6.6).

For structs, `let` and `var` control both reassignment and whether `mutating` members can be called. For classes they control only reassignment.

```silk
struct Counter(var Count: Int) {
    mutating func Increment() { Count += 1 }
}

let a = Counter(0)
a.Increment()        // error: mutating call on a 'let' binding
var b = Counter(0)
b.Increment()        // OK
```

**For structs this is sound.** A struct value belongs to exactly one variable, so restricting the variable restricts the value. Swift uses the same model.

**For classes it would only restrict one reference.** Any other reference to the same object could still mutate it:

```silk
let frozen = Inventory()
var other = frozen
other.Add(item)      // allowed: 'other' is var, and 'frozen' sees the change
```

Rust makes the equivalent rule sound by forbidding this aliasing. Silk has no such rule, so on classes `let` cannot mean "immutable". Swift's `let` on a class reference only prevents reassignment.

**So Silk follows Swift: `mutating` is for structs only.** A class object can be changed through a `let` binding or a parameter, whether the class comes from Silk or .NET:

```silk
let list = MutableList<String>()
list.Add("hello")    // OK: 'let' only prevents reassigning 'list'
```

Enforcing `mutating` on classes was rejected because .NET metadata does not say which class methods mutate the object (11.11). Checking only Silk classes would make the keyword look like a guarantee it cannot give. `mutating` parameters (`x: mutating T`) were dropped for the same reason: for a class they could not be checked, and for a struct they would change only the callee's copy. A read-only type expresses the intent instead: Silk's `List<T>` is .NET's `IReadOnlyList<T>`, so C# callers see it too (11.12).

### 11.4 The `mutating` Keyword

**Status: Specified** (spec 4.2, rules 4.4 and 4.4.1). Struct members only.

Inside a struct, a `mutating` member (a method or a setter, including the generated setter of a `var` property), an initializer block or a constructor may assign properties and call `mutating` methods on `self`. Any other member may do neither. The compiler can check this completely for Silk-defined structs.

**`mutating` must be written into metadata.** Otherwise neither other Silk assemblies nor C# can see it. Emit every non-`mutating` method, getter and setter with `[IsReadOnly]` (a C# `readonly` member), generated ones included. As in C#, constructors and static methods, such as the operators, are not marked. A struct with no `mutating` member also gets `[IsReadOnly]` on the type (`readonly struct`, rule 4.5). This is the exact C# equivalent: C# callers then skip defensive copies, and a Silk compiler reading a Silk assembly recovers `mutating` as "a struct member without `[IsReadOnly]`".

That reading is wrong for a C# assembly, where an unmarked member may not mutate at all (11.11). Every assembly Silk emits therefore has `[assembly: AssemblyMetadata("Silk.MetadataVersion", "1")]`. In an assembly with that marker, a struct member without `[IsReadOnly]` is `mutating`.

A `mutating` member can implement an interface member (rule 4.4.1.1). The interface member itself carries no marker, because an interface value refers to an object.

### 11.5 Struct Property Mutability

**Status: Specified** (spec 4.2).

```silk
struct Point(let X: Int, let Y: Int)
var p = Point(1, 2)
p.X = 3              // error: 'X' is a 'let' property

struct Counter(var Count: Int)
let c1 = Counter(0)
c1.Count = 5         // error: 'c1' is a 'let' binding
var c2 = Counter(0)
c2.Count = 5         // OK: 'var' binding and 'var' property
```

A stored property compiles to a .NET property with a private backing field, in a struct as in a class. C# records do the same, and tools such as serializers and data binding look for properties, not fields.

Assigning a property of a struct requires a setter, in a struct that may change (rule 4.4). Follow the access path back from the property: every struct property on the way must be `var`, up to the first local, parameter, class object, or element of an array or `Span<T>`. A local or parameter there must be a `var` local or a `ref` parameter, and an element must not be one of a `ReadOnlySpan<T>`. The path stops there, so an array or class object may itself be held by a `let` binding.

A property or subscript on the path returns a copy, unless it returns a reference. When it could itself be assigned there, Silk writes the copy back through its setter (rule 4.4.2), as Swift does:

```silk
class Box(var Item: Counter)
let box = Box(Counter(0))
box.Item.Count = 5   // tmp = box.Item; tmp.Count = 5; box.Item = tmp
```

C# rejects this line (CS1612), and a mutating method call there compiles but loses the change (section 5). Silk can write back after a method call because `mutating` tells it which calls change the struct. Two effects are visible: the setter runs, and it overwrites any other change made to the property between the read and the write. To keep that window small, the assigned value and any arguments are evaluated before the copy is read (rule 4.4.2.1), which is also Swift's order. A built-in compound assignment reads the copy first, as in C#, because `+=` on a local already reads its left side first.

A .NET property is written back in the same way. A setter marked `[IsReadOnly]` does not change its struct, so what holds that struct is not written back. A getter on the path that is not marked `[IsReadOnly]` runs on a temporary copy of the copy, so what it changes is lost (rule 4.4.3).

**A field passed with `&`** works on the copy too: `F(&box.Item.X)` becomes `tmp = box.Item; F(&tmp.X); box.Item = tmp`. Two such arguments may be fields of one struct. With two copies, the one stored back last would overwrite the change of the other, so arguments that start with the same property of the same variable or object share a copy. In `F(&a.Item.X, &b.Item.Y)` only the running program knows whether `a` and `b` are one object. The copies are then elements of an array, and each object has the number of the first argument that starts at it:

```
n = a === b ? 0 : 1
tmp = new Counter[2]
tmp[0] = a.Item; if (n != 0) tmp[n] = b.Item
F(&tmp[0].X, &tmp[n].Y)
if (n != 0) b.Item = tmp[n]; a.Item = tmp[0]
```

Elements of arrays are compared by the array and the index. Two reads on one object are of one property in these cases:

- They name the same property, or an override and what it overrides.
- One is on a class of the program that cannot be extended, and the other on an interface that the class has. The public property that the class has under that name implements the one of the interface, unless the class implements that one explicitly, itself, in a base class or in an interface (spec rule 4.10.6). Then they are two properties.

A property used on `super` is another one than on the object if the class that the code is in overrides it, or if it is a default of an interface and the class has a member of a base class or of another interface instead.

Sometimes just the running program knows whether two reads are of one property, and then one call that changes both is not supported (SILK2015). A copy in a local variable says which change is made first:

- One read is on `super`, and a subclass can override the property.
- One read is on an interface, and the other on an interface or class that does not show how the object implements the first, with a property of the same name and type. A subclass may add the interface, or list it again and implement its property explicitly, and an object can have different properties for two interfaces. So this includes an `open` or `abstract` class that has the interface. A .NET class shows nothing even for an interface that it has: it may implement the property explicitly or hide it, and so may a subclass.

There is no error if the types show that no object has both. Properties with different names count as different ones. The compiler cannot see that two of them store the same value, or two values of a `readonly struct` that refer to one object, and then the copy stored back last wins.

**Inside the struct's body** there is no copy: a property without custom accessors is used through its backing field (rule 4.4.2.2). The difference shows in these cases:

- A compound assignment does not overwrite what its right side changed elsewhere in the nested struct.
- A method that is not `mutating` sees what its arguments changed in the nested struct. Outside, it runs on a copy that was read before them.
- An unmarked .NET struct method keeps its change (11.11).
- A `mutating` method that throws keeps the changes it had made. Outside, the copy is then not stored back.

**IL:** the backing field of a `let` property is `initonly`, and in a `readonly struct` also that of a `var` property, whose custom setter does not change it. Accessors and methods are called on the struct's address: `ldloca` (local), `ldarga` (parameter), `ldflda` (backing field, inside the struct, or a public .NET field), or `ldelema` (array element). When the struct comes from a getter there is no address, so the copy goes into a temporary local, is changed through `ldloca`, and is passed to the setter ([Appendix A](#changing-a-struct-inside-a-struct)).

**No branch while an address is on the stack.** `s.N = c ? 1 : 2` could push the address of `s`, then branch, and then store. That IL is valid, but the JIT of .NET 10 can compile it wrongly when it optimizes: with `DOTNET_TieredCompilation=0`, .NET 10.0.2 loses a change such as `A.X.N += true ? A.Y.Next() : 2`. Equivalent C# has the same problem. Silk therefore evaluates a value or an argument that branches into a local first, and pushes the address after it:

```
tmp = c ? 1 : 2; s.N = tmp
```

- This applies to every address that waits for a later operand: that of a struct whose property or field is assigned or whose method is called, of `self` in `self = ...`, and of a `ref`, `out` or `in` argument.
- Conditionals, `when`, `&&`, `||`, loops, conversions of floating-point numbers to 8- and 16-bit integers, and conversions of some values to text branch.
- The order of evaluation does not change. The receiver and the arguments before the one that branches go into locals too, except constants. The address of a local, a parameter or `self`, or of a field of a struct in one, never changes, so it is pushed when it is needed. Any other address goes into a local of type `T&` when its turn comes, so a null object, a bad index and a static constructor take effect when they would have.
- The compiler does this after flow analysis, which still sees the operands in source order.

### 11.6 Automatic Pass-by-Reference for Large Structs

**Status: Proposed. Not recommended as originally written.** No vertical owns it, and nothing should implement it before the spec adopts a revised form.

The original proposal was to pass every struct larger than 16 bytes as an `in` parameter automatically. Section 4 shows why that is not transparent:

1. **The semantics change.** An `in` parameter aliases the caller's location, so the callee can observe writes made during the call. A by-value parameter cannot.
2. **The public signature changes.** C# callers see `in LargeData`. Adding a field that pushes the struct past the threshold changes the signature of every method that takes it, which is a binary breaking change for every dependent assembly.
3. **No fixed threshold exists.** The size depends on the pointer width (references are 4 or 8 bytes), on generic instantiation, and on the layout of structs from other assemblies, which can change. The cheap by-value size also depends on the ABI (section 4).
4. **`in` parameters have restrictions** that ordinary parameters lack. They cannot be captured by lambdas or used in `async` methods or iterators.
5. **Defensive copies.** Calling a member without `[IsReadOnly]` on an `in` parameter copies the struct anyway (section 5).

If performance work later needs this, restrict it to non-public methods whose parameter is never captured and whose struct type is `readonly`, or make it an explicit opt-in.

**Mutating a caller's struct** uses an explicit `ref` parameter. The modifier goes after the colon (grammar `typeModifier`), and the grammar has no `inout`:

```silk
func Increment(counter: ref Counter) {
    counter.Count += 1
}
```

The call-site marker is `&`: `Increment(&x)` (spec rule 4.19.1).

### 11.7 Indexers Return References

**Status: Proposed for Silk-defined subscripts only.** The standard collections are .NET types whose indexers return values (spec 10.3). Settle it in V15 together with the subscript syntax. Subscripts that return a value are specified: they write back (rule 4.4.2).

The original proposal was for collection subscripts to return `ref T`, so that `points[0].X = 10` modifies the element in place.

**The original rationale was wrong.** C# does not silently ignore `list[0].X = 5`. It rejects it (CS1612). What C# silently loses is a *mutating method call* on the copy (section 5).

**Constraints:**

- **Among the common collections, only arrays and `Span<T>` can return references.** The indexers of .NET's `List<T>`, `IList<T>`, and `Dictionary<K,V>` return values. Spec 10.3 maps Silk's `MutableList<T>` to .NET's `List<T>`, so its subscript cannot return `ref T`.
- A reference into a .NET `List<T>`'s backing array goes stale when the list grows, and later writes go to the abandoned array.
- C# forbids a `set` accessor on a ref-returning indexer. Writes go through the returned reference instead.
- The grammar has no syntax for a `ref` return type (`subscript(i: Int) -> T` only).

**Write-back works with every .NET indexer** that has both `get` and `set`, and it is what Silk does when the subscript does not return a reference. `a[i].X = v` becomes:

```
tmp = a[i]; tmp.X = v; a[i] = tmp
```

`a` and `i` are evaluated once, and `v` before the copy is read (rule 4.4.2.1). Without a setter it is an error.

### 11.8 Stack Allocation Syntax

**Status: Specified in the grammar, but the syntax is still open** (plan: "`stackalloc` syntax" is decided in V18; the parser currently accepts `stackalloc T[n]`).

```silk
let buffer = stackalloc [100] Int      // grammar form; a Span<Int>
```

- The result is a `Span<T>`, and `T` must be unmanaged (section 7).
- Writing `buffer[0] = n` through a `let` binding writes through the span without changing the span itself. `Span<T>` is a `readonly struct`, so this does not count as mutating it (11.11), and V18's done-when program does exactly this.
- The grammar's single-value form `stackalloc LargeStruct(…)` has no clear purpose (a struct local is already on the stack) and no defined result type. Define it or drop it in V18.
- Escape analysis to put class instances on the stack automatically is a JIT concern. .NET 9 and later do this in limited cases, so the Silk compiler should not attempt it.

### 11.9 Generic Numeric Constraints

**Status: Specified** (spec 8.4, rule 8.4.3).

```silk
func Sum<T : Numeric>(values: List<T>): T {
    var result = T.Zero
    for v in values {
        result += v
    }
    return result
}
```

| Silk constraint | Maps to |
|-----------------|---------|
| `Numeric` | `INumber<T>` |
| `Integer` | `IBinaryInteger<T>` |
| `FloatingPoint` | `IFloatingPoint<T>` (includes `decimal`, no NaN) |
| `Signed` | `ISignedNumber<T>` |
| `Unsigned` | `IUnsignedNumber<T>` |

- `T : Numeric` is shorthand for the self-referencing `T : INumber<T>`.
- `T.Zero` and `+` compile to `constrained. !!T call` (section 8).
- **This requires .NET 7+.** A Silk library targeting .NET Standard 2.1 cannot use these constraints, and the compiler must report an error when it does.

### 11.10 Classes for Heap Allocation

**Status: Specified** (spec 4.3, 4.10).

```silk
class Node<T>(let Value: T, var Next: Node<T>?)   // recursive, so it must be a reference type

abstract class Shape {
    abstract func Area(): Double
}

class Circle(let Radius: Double) : Shape() {
    override func Area(): Double = Math.PI * Radius * Radius
}
```

| Prefer `struct` | Prefer `class` |
|-----------------|----------------|
| Small values (roughly 16 bytes or less, see section 4) | Larger aggregates that would be expensive to copy |
| Value semantics: copies are independent | Identity or shared mutable state |
| No inheritance | Inheritance, sealed hierarchies |
| Stored in arrays or other values in bulk | Recursive structures |
| Rarely converted to `Any` or an interface (each conversion boxes) | Frequently used through interfaces or `Any` |

### 11.11 .NET Interop and Mutability

**Status: Specified** (rules 4.4, 4.4.3 and 6.4).

- **.NET classes are unrestricted.** Metadata does not say which methods mutate the object. `[Pure]` exists but is applied sparsely.
- **.NET structs carry the information in part.** `[IsReadOnly]` on the type or member reliably marks non-mutating members (section 5), so they need no copy. A method or getter without it may or may not mutate, because older libraries do not always mark theirs.
- **An unmarked method or getter can always be called.** On a struct that may change and is not a copy, or part of a copy, that would need to be stored back (rule 4.4.3), it runs on the struct itself. On a smart-cast value that had the member before the test, it runs on the struct in the object ([10.13](#1013-inheritance-and-interface-implementation)). Anywhere else it runs on a copy, exactly as in C#, and nothing is written back.
- **An unmarked property or indexer setter counts as changing the struct**, so rules 4.4 and 4.4.2 apply to it. A marked one does not: `ArraySegment<T>` is a `readonly struct`, so its elements can be set through a `let` binding. A default setter of an interface is never marked. One of a C# interface counts as changing a struct unless that struct is `readonly`, which a struct of Silk without a `mutating` member is (rule 4.5). One of a Silk interface, which cannot be `mutating`, changes no struct.

Rejecting unmarked methods on read-only locations was considered. It would prevent a lost change, but most methods on .NET's own non-readonly structs are unmarked, so it would also reject harmless calls such as `SqlDateTime.ToString()` that work in C#. Writing back after every unmarked call would run setters for calls that only read.

An earlier proposal described mutating .NET members in annotation files and warned on every other call. It was rejected: it would warn on almost every line of interop code, and it needed annotations for every library.

### 11.12 Silk Standard Library

**Status: Specified** (spec 3.10 and 10.3).

Silk's collection types are names for .NET types, split into read-only and mutable as in Kotlin:

| Silk | .NET |
|------|------|
| `List<T>` / `MutableList<T>` | `IReadOnlyList<T>` / `List<T>` |
| `Set<T>` / `MutableSet<T>` | `IReadOnlySet<T>` / `HashSet<T>` |
| `Map<K,V>` / `MutableMap<K,V>` | `IReadOnlyDictionary<K,V>` / `Dictionary<K,V>` |

- **The mutable names are the concrete classes, not `IList<T>`, `ISet<T>` and `IDictionary<K,V>`.** Each class implements the matching read-only interface, so passing a mutable collection as a read-only one is an ordinary reference conversion. The mutable interfaces do not extend the read-only ones in .NET 10.
- **The cost** is at the mutable interfaces. An `IList<T>` from a .NET API must be copied to get a `MutableList<T>`, or cast when the object is a .NET `List<T>`. A read-only `List<T>` must be copied for a .NET parameter of type `List<T>`, `IList<T>` or `ICollection<T>`.
- **Read-only is a compile-time view.** The object may still be a mutable class, and a cast to `MutableList<T>` can then succeed, as in Kotlin.
- **`==` compares contents, but `Equals` and `GetHashCode` do not.** The compiler emits a content comparison when the static type is a collection (rule 5.5.5.1, section 10.15). .NET's own `Equals` compares references, so a list used as a map key is still looked up by reference. A struct with a list property is looked up by the list's contents, so do not change the list while the struct is a key.
- **Variance is the CLR's.** `IReadOnlyList<out T>` is covariant for reference types only. `IReadOnlySet<T>` and `IReadOnlyDictionary<K,V>` are invariant.

Two alternatives were rejected. Silk's own collection classes would have to wrap or copy every list that comes from .NET, against principle 2 ("every .NET type is usable from Silk without wrappers"). One list type whose changing methods are allowed only through `var` is Swift's model, and it is sound there because a Swift array is a value. A .NET list is a shared object, so `let a = xs; var b = a; b.Add(1)` would change `a` (11.3). Making the list a value would need Swift's check for whether its storage is shared, and .NET keeps no reference counts to answer that.

Iteration should follow the .NET `GetEnumerator` pattern (section 10.6), not a Kotlin-style `iterator()` method.

### 11.13 `AnyObject`

**Status: Specified** (spec 3.1, 8.4 and 10.11).

`AnyObject` is the root of the reference types. The CLR has no such type, so it has two representations:

- **As a constraint** it is the `class` constraint (`GenericParameterAttributes.ReferenceTypeConstraint`), which the CLR enforces. Nullability is metadata only (10.4): `[Nullable(1)]` for `AnyObject` and `[Nullable(2)]` for `AnyObject?`, as C# writes `class` and `class?`. With this constraint `T?` is a plain reference with an annotation, never `Nullable<T>`.
- **As a type** it is `System.Object`. The compiler checks conversions to it, and another Silk assembly needs a marker on the signature to tell it from `Any`. The marker is `[Silk.Runtime.CompilerServices.AnyObject]`, an internal attribute that the compiler adds to each assembly that needs it, as C# does for `[Nullable]`. Without arguments, it marks a type that is itself `AnyObject`. For a type that contains it, such as `List<AnyObject>`, it takes a `bool[]` in the order of C#'s `[Dynamic]`: one flag for each type in a depth-first walk. It goes on the parameter, return value, field, property, type or generic parameter constraint whose type it describes. The compiler looks it up by name when it reads an assembly. The constraint `T : AnyObject` needs no marker, since the `class` flag is enough.

`value is AnyObject` compiles to a test that the object is not null and not a `System.ValueType`. `===` compiles to `ceq`. Converting a value of a type parameter to `AnyObject` or `Any` needs `box !!T` to pass verification. It does nothing for a reference type.

C# allows an interface as the argument for a `class` constraint, and common APIs rely on it, such as `AddSingleton<TService, TImplementation>` in dependency injection. That is why interface types count as `AnyObject` in Silk, although a value of an interface type can be a boxed struct.

### 11.14 Summary

| Topic | C# | Silk | Status |
|-------|----|------|--------|
| Record semantics | `record` / `record struct` | Every struct (11.1) | Specified |
| Stack-only types | `ref struct` | `local struct` (11.2) | Specified |
| Mutability of structs | Type-based (`readonly`) | Binding-based (`let`/`var`) + `mutating` (11.3, 11.4) | Specified |
| Mutability of classes | None | None: `let` prevents only reassignment (11.3) | Specified |
| Large struct passing | By value, `in` opt-in | Automatic `in` (11.6) | Proposed, not recommended |
| Constructor parameters of a struct | Properties in a `record struct` | `let` and `var` parameters become properties (11.5) | Specified |
| Struct read from a property or subscript | Changing a field is an error | Written back through the setter (11.5) | Specified |
| Subscript returns | Value (ref opt-in) | Value; `ref T` for Silk-defined subscripts (11.7) | `ref T` proposed |
| Stack allocation | `stackalloc T[n]` | `stackalloc [n] T` (11.8) | Syntax open (V18) |
| Reference types only | `where T : class` | `AnyObject`, as a constraint or a type (11.13) | Specified |
| Generic numerics | `INumber<T>` etc. | `Numeric` etc. (11.9) | Specified |
| .NET mutability | — | Classes unrestricted, structs follow `[IsReadOnly]`, unmarked methods as in C# (11.11) | Specified |
| Collections | BCL types | Read-only and mutable names for BCL types (11.12) | Specified |
| Comparing collections | `==` compares references | `==` compares contents (10.15, 11.12) | Specified |
| Passing a variable by reference | `ref x`, `out x` | `&x` (11.6) | Specified |

---

## 12. Open Questions

| Question | Owner |
|----------|-------|
| Can Silk-defined subscripts return references (11.7)? Also the subscript return syntax. | V15 |
| `Ptr<T>`; the single-value `stackalloc` form (11.2, 11.8). | V18 |
| Is an `enum class`, which can have fields and methods, a .NET class or a value type, and so is it an `AnyObject` (11.13)? | V12 |
| Can a companion object implement static abstract interface members, such as those of `IParsable<T>` (section 8)? | V12 |
| What does `Set<T>` compile to in a .NET Standard 2.1 library, which has no `IReadOnlySet<T>` (11.12)? | V17 |

---

## Appendix A: IL Patterns

The listings are abbreviated ILAsm. `[rt]` stands for `[System.Runtime]`, and attribute arguments are shown as comments. Types and functions are shown as if they were marked `public`; without a modifier, a top-level declaration is `internal` (spec rule 4.5.1).

### Struct with Generated Members

```silk
struct Point(let X: Int, let Y: Int)
```

```il
.class public sequential ansi sealed beforefieldinit Point
       extends [rt]System.ValueType
       implements class [rt]System.IEquatable`1<valuetype Point>
{
  .custom instance void [rt]System.Runtime.CompilerServices.IsReadOnlyAttribute::.ctor()  // no 'mutating' member

  // Both fields: [CompilerGenerated]
  .field private initonly int32 '<X>k__BackingField'
  .field private initonly int32 '<Y>k__BackingField'

  .property instance int32 X() { .get instance int32 Point::get_X() }
  .property instance int32 Y() { .get instance int32 Point::get_Y() }

  // Constructors
  .method public hidebysig specialname rtspecialname instance void .ctor(int32 X, int32 Y)
  .method private hidebysig specialname rtspecialname instance void .ctor(
      [in] valuetype Point& modreq([rt]System.Runtime.InteropServices.InAttribute) source,
      int32 X, int32 Y)                                                    // [CompilerGenerated], called by Copy

  // All members below: [CompilerGenerated]. The instance members also have [IsReadOnly].
  .method public hidebysig specialname instance int32 get_X()
  .method public hidebysig specialname instance int32 get_Y()
  .method public hidebysig newslot virtual final instance bool Equals(valuetype Point other)
  .method public hidebysig virtual instance bool Equals(object obj)
  .method public hidebysig virtual instance int32 GetHashCode()
  .method public hidebysig virtual instance string ToString()
  .method public hidebysig specialname static bool op_Equality(valuetype Point left, valuetype Point right)
  .method public hidebysig specialname static bool op_Inequality(valuetype Point left, valuetype Point right)
  .method public hidebysig instance valuetype Point Copy(int32 X, int32 Y)
  .method public hidebysig instance valuetype Point 'Copy$default'(int32 X, int32 Y, int32 '$mask0')
  .method public hidebysig instance void Deconstruct([out] int32& X, [out] int32& Y)   // V15
}
```

`Copy` cannot assign the `initonly` fields of a copy, so it calls a private constructor, which copies `source` into `self` and then stores the new values. The `modreq` keeps its signature different from any constructor a program can declare. A struct whose primary constructor has no `let` or `var` parameter has neither this constructor nor `Copy$default`; its `Copy()` returns `self`.

### Non-mutating Member of a Mutable Struct

```silk
struct Counter(var Count: Int) {
    mutating func Increment() { Count += 1 }
    func Get(): Int = Count
}
```

```il
.field private int32 '<Count>k__BackingField'

.property instance int32 Count()
{
  .get instance int32 Counter::get_Count()        // [IsReadOnly], [CompilerGenerated]
  .set instance void Counter::set_Count(int32)    // parameter 'value'; [CompilerGenerated], not [IsReadOnly]
}

// Increment: plain instance method ('this' is a writable managed pointer)
.method public hidebysig instance void Increment()

// Get: C# 'readonly' member, so C# callers skip defensive copies
.method public hidebysig instance int32 Get()
{
  .custom instance void [rt]System.Runtime.CompilerServices.IsReadOnlyAttribute::.ctor()
  ...
}
```

### Changing a Struct Inside a Struct

```silk
struct Pair(var A: Counter) {
    mutating func Reset() { A.Count = 0 }
}

pair.A.Count = 5     // 'pair' is a 'var' local
```

```il
// pair.A.Count = 5, outside Pair: the copy is changed and stored back
ldloca.s pair
call instance valuetype Counter Pair::get_A()
stloc.s tmp
ldloca.s tmp
ldc.i4.5
call instance void Counter::set_Count(int32)
ldloca.s pair
ldloc.s tmp
call instance void Pair::set_A(valuetype Counter)

// A.Count = 0, inside Pair: in place
ldarg.0
ldflda valuetype Counter Pair::'<A>k__BackingField'
ldc.i4.0
call instance void Counter::set_Count(int32)
```

When the right side is not a constant or a local, it is evaluated into a temporary before `get_A` is called (spec rule 4.4.2.1).

### Class with Properties

```silk
class Person(let Name: String, var Age: Int) {
    var IsAdult: Bool
        get() = Age >= 18
}
```

```il
.class public auto ansi sealed beforefieldinit Person extends [rt]System.Object
{
  .field private initonly string '<Name>k__BackingField'   // both fields: [CompilerGenerated]
  .field private int32 '<Age>k__BackingField'

  .method public hidebysig specialname rtspecialname instance void .ctor(string Name, int32 Age)
  .method public hidebysig specialname instance string get_Name()      // generated accessors: [CompilerGenerated]
  .method public hidebysig specialname instance int32 get_Age()
  .method public hidebysig specialname instance void set_Age(int32 'value')
  .method public hidebysig specialname instance bool get_IsAdult()

  .property instance string Name()     { .get instance string Person::get_Name() }
  .property instance int32 Age()       { .get instance int32 Person::get_Age()
                                         .set instance void Person::set_Age(int32) }
  .property instance bool IsAdult()    { .get instance bool Person::get_IsAdult() }
}
```

A `private` property has the same shape with private accessors. A property without a backing field has no field. Accessors and methods of classes are called with `callvirt`, also on `self`, and with `call` on `super`. In a struct the shape is the same, and getters and setters that do not change the struct have `[IsReadOnly]`.

A constructor of a class without `: self(...)` in its header stores the properties that it declares, calls a constructor of the base class, runs the property initializers and `init` blocks, and then its own body (spec rule 4.7.3). The stores before the call of the base constructor are verifiable, because the fields belong to the class itself. The call is the one in the header of the class, the `super(...)` in the header of the constructor, or, where that is left out, a call of the base constructor that needs no arguments. A class without a base class calls that of `System.Object`.

### local struct

```silk
local struct Tokenizer(let Input: ReadOnlySpan<Char>, var Position: Int)
```

```il
.class public sequential ansi sealed beforefieldinit Tokenizer
       extends [rt]System.ValueType
{
  .custom instance void [rt]System.Runtime.CompilerServices.IsByRefLikeAttribute::.ctor()
  .custom instance void [rt]System.ObsoleteAttribute::.ctor(string, bool)
      // ("Types with embedded references are not supported in this version of your compiler.", true)
  .custom instance void [rt]System.Runtime.CompilerServices.CompilerFeatureRequiredAttribute::.ctor(string)
      // ("RefStructs")

  .field private initonly valuetype [rt]System.ReadOnlySpan`1<char> '<Input>k__BackingField'
  .field private int32 '<Position>k__BackingField'
  // Input and Position are properties, as in the patterns above
}
```

### ref Parameter

```silk
func Bump(x: ref Int) { x += 1 }
// caller: var n = 1; Bump(&n)
```

```il
.method public hidebysig static void Bump(int32& x)
{
  ldarg.0
  ldarg.0
  ldind.i4
  ldc.i4.1
  add
  stind.i4
  ret
}

// call site
ldloca.s n
call void Program::Bump(int32&)
```

If `in` parameters are ever emitted (11.6), the signature is `[in] valuetype T&` with `[IsReadOnly]` on the parameter, plus `modreq([rt]System.Runtime.InteropServices.InAttribute)` on the parameter type when the method is virtual or abstract.

### Subscript

```silk
class Grid(let Cols: Int) {
    subscript(row: Int, col: Int) -> Int {
        get() = …
        set(value) { … }
    }
}
```

```il
.class public auto ansi sealed beforefieldinit Grid extends [rt]System.Object
{
  .custom instance void [rt]System.Reflection.DefaultMemberAttribute::.ctor(string)  // ("Item")

  .method public hidebysig specialname instance int32 get_Item(int32 row, int32 col)
  .method public hidebysig specialname instance void set_Item(int32 row, int32 col, int32 'value')
  .property instance int32 Item(int32, int32)
  {
    .get instance int32 Grid::get_Item(int32, int32)
    .set instance void Grid::set_Item(int32, int32, int32)
  }
}
```

### Top-Level Properties

```silk
let Version = "1.0"
var Calls: Int = 0
func Main() { Calls = 1 }
```

`Program` has a static constructor when a property has an initializer, and is then not marked `beforefieldinit`. The runtime therefore runs the initializers before `Main`, also when nothing uses the properties (spec rule 4.22.7).

```il
.class private abstract auto ansi sealed Program extends [rt]System.Object   // no beforefieldinit
{
  .field private static initonly string '<Version>k__BackingField'          // [CompilerGenerated]
  .field private static int32 '<Calls>k__BackingField'                      // [CompilerGenerated]

  .method private hidebysig specialname rtspecialname static void .cctor()
  {
    ldstr "1.0"
    stsfld string Program::'<Version>k__BackingField'
    ldc.i4.0
    stsfld int32 Program::'<Calls>k__BackingField'
    ret
  }
  .method assembly hidebysig specialname static string get_Version()          // [CompilerGenerated]
  .method assembly hidebysig specialname static int32 get_Calls()             // [CompilerGenerated]
  .method assembly hidebysig specialname static void set_Calls(int32 'value') // [CompilerGenerated]
  .method assembly hidebysig static void Main()
  {
    ldc.i4.1
    call void Program::set_Calls(int32)
    ret
  }

  .property string Version()
  {
    .get string Program::get_Version()
  }
  .property int32 Calls()
  {
    .get int32 Program::get_Calls()
    .set void Program::set_Calls(int32)
  }
}
```

### object Declaration

```silk
object Registry {
    func Count(): Int = 0
}
```

```il
.class public auto ansi sealed Registry extends [rt]System.Object   // no beforefieldinit
{
  .field public static initonly class Registry Instance

  .method private hidebysig specialname rtspecialname instance void .ctor()
  .method private hidebysig specialname rtspecialname static void .cctor()
  {
    newobj instance void Registry::.ctor()
    stsfld class Registry Registry::Instance
    ret
  }
}

// Registry.Count()
ldsfld class Registry Registry::Instance
callvirt instance int32 Registry::Count()
```

### Null Operators

`s?.Length` with `s: String?` is an `Int?`. The receiver is stored in a temporary and tested once. For a member of a reference type, the value of the member and `ldnull` meet at `END`.

```il
ldarg.0
stloc.0
ldloc.0
brfalse.s NULL
ldloc.0
callvirt instance int32 [rt]System.String::get_Length()
newobj instance void valuetype [rt]System.Nullable`1<int32>::.ctor(!0)
br.s END
NULL:
ldloca.s empty
initobj valuetype [rt]System.Nullable`1<int32>
ldloc.s empty
END:
```

`s ?? "none"`:

```il
ldarg.0
stloc.0
ldloc.0
brfalse.s NULL
ldloc.0
br.s END
NULL:
ldstr "none"
END:
```

`s!!` for a reference type:

```il
ldarg.0
dup
brtrue.s PRESENT
pop
ldstr "A value expected to be non-null was null."
newobj instance void [rt]System.NullReferenceException::.ctor(string)
throw
PRESENT:
```

A call of `ToString()` has the check of `s!!` after it, because an override may return null (spec section 3.1). It is left out for the primitive types, enums and structs with the generated method, which never do, and in text conversion, which replaces the null.

`n!!` and `n ?? 0` with `n: Int?` need the address of the `Nullable<int32>`. `!!` uses that of a variable, and stores any other value in a temporary first. `??` and `?.` always use a temporary. All test `get_HasValue` and then read `GetValueOrDefault`. `?.` stores that in another temporary and calls the member on its address, without a box. `!!` does not call `get_Value`, which throws `InvalidOperationException`. This is `n ?? 0`:

```il
ldarg.0
stloc.0
ldloca.s 0
call instance bool valuetype [rt]System.Nullable`1<int32>::get_HasValue()
brfalse.s NULL
ldloca.s 0
call instance !0 valuetype [rt]System.Nullable`1<int32>::GetValueOrDefault()
stloc.1
ldloc.1
br.s END
NULL:
ldc.i4.0
END:
```

### try Expression

```silk
let n = try { Int.Parse(s) } catch e: FormatException { 0 }
```

```il
.locals init (int32 V_result, int32 n)

.try
{
  ldarg.0
  call int32 [rt]System.Int32::Parse(string)
  stloc V_result          // the stack must be empty at 'leave'
  leave.s END
}
catch [rt]System.FormatException
{
  pop                     // or stloc e
  ldc.i4.0
  stloc V_result
  leave.s END
}
END:
ldloc V_result
stloc n
```
