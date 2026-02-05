# Milestone 5: Structs

**Duration**: Weeks 9-10
**Status**: Not Started
**Dependencies**: M4 (Type System)

## Objectives

1. Implement struct declarations
2. Support value type semantics
3. Implement auto-generated members (equals, hashCode, toString)
4. Add `mutating` keyword support

## Rationale

Structs are implemented before classes because they are simpler:
- Value types with copy semantics
- No inheritance hierarchy
- Auto-generated equality/hashCode/toString
- `mutating` keyword is straightforward
- No `init` blocks or deinit

## Tasks

### Week 9: Struct Foundations

- [ ] Extend symbol system
  - [ ] `StructSymbol`
  - [ ] `FieldSymbol` (for struct fields)
  - [ ] `PropertySymbol`
  - [ ] Member lookup in struct scope

- [ ] Implement struct binding
  - [ ] Parse struct declarations
  - [ ] Bind struct body
  - [ ] Create struct scope with members
  - [ ] Handle `self` reference

- [ ] Implement property binding
  - [ ] `let` properties (read-only)
  - [ ] `var` properties (mutable)
  - [ ] Property type inference from initializer

- [ ] Implement primary constructor
  - [ ] Parameters in struct header
  - [ ] `let`/`var` parameter promotion to properties
  - [ ] Default parameter values

- [ ] Implement value type semantics
  - [ ] Copy on assignment
  - [ ] Pass by value to functions
  - [ ] `var` binding required for mutation

### Week 10: Methods & Generation

- [ ] Implement struct methods
  - [ ] Regular methods (read-only access to self)
  - [ ] `mutating` methods (can modify self)
  - [ ] Single-expression methods

- [ ] Enforce mutating rules
  - [ ] `mutating` methods can only be called on `var` bindings
  - [ ] Cannot call mutating methods on `let` bindings
  - [ ] Error messages for violations

- [ ] Auto-generate members
  - [ ] `Equals(other: Any?): Boolean`
  - [ ] `GetHashCode(): Int`
  - [ ] `ToString(): String`

- [ ] Implement struct instantiation
  - [ ] `StructName(args)` syntax
  - [ ] Constructor argument matching
  - [ ] Type checking for arguments

- [ ] Implement member access
  - [ ] Property read: `s.Property`
  - [ ] Property write: `s.Property = value` (only if `var`)
  - [ ] Method call: `s.Method(args)`

- [ ] Update IL emitter
  - [ ] Emit struct definitions (value type)
  - [ ] Emit fields with `initonly` for `let`
  - [ ] Emit constructor
  - [ ] Emit methods
  - [ ] Emit generated members

## Supported Syntax (This Milestone)

```silk
// Simple struct with read-only fields
struct Point(let X: Int, let Y: Int)

// Struct with mutable field
struct Counter(var Count: Int) {
    mutating func Increment() {
        Count += 1
    }

    mutating func Add(amount: Int) {
        Count += amount
    }

    func Get(): Int = Count

    func IsZero(): Boolean = Count == 0
}

// Struct with computed property
struct Rectangle(let Width: Int, let Height: Int) {
    var Area: Int
        get() = Width * Height

    func Describe(): String = "Rectangle: $Width x $Height"
}

// Using structs
func Main() {
    // Immutable struct
    let p = Point(10, 20)
    Print(p.X)           // 10
    Print(p.Y)           // 20
    Print(p)             // Point(X=10, Y=20)

    // Mutable struct
    var c = Counter(0)
    c.Increment()
    c.Increment()
    Print(c.Get())       // 2

    // Cannot call mutating method on let binding
    let c2 = Counter(5)
    // c2.Increment()    // ERROR: cannot call mutating method on let

    // Struct equality (auto-generated)
    let p1 = Point(1, 2)
    let p2 = Point(1, 2)
    let p3 = Point(3, 4)
    Print(p1 == p2)      // true
    Print(p1 == p3)      // false

    // Copy semantics
    var a = Counter(10)
    var b = a            // b is a copy
    b.Increment()
    Print(a.Get())       // 10 (unchanged)
    Print(b.Get())       // 11
}
```

## IL Emission for Structs

```il
// struct Point(let X: Int, let Y: Int)
.class public sequential ansi sealed beforefieldinit Point
    extends [System.Runtime]System.ValueType
{
    .field public initonly int32 X
    .field public initonly int32 Y

    // Constructor
    .method public hidebysig specialname rtspecialname
        instance void .ctor(int32 x, int32 y) cil managed
    {
        ldarg.0
        ldarg.1
        stfld int32 Point::X
        ldarg.0
        ldarg.2
        stfld int32 Point::Y
        ret
    }

    // Generated Equals
    .method public hidebysig virtual
        instance bool Equals(object obj) cil managed
    {
        ldarg.1
        isinst Point
        brfalse.s IL_FALSE
        ldarg.0
        ldfld int32 Point::X
        ldarg.1
        unbox.any Point
        ldfld int32 Point::X
        bne.un.s IL_FALSE
        ldarg.0
        ldfld int32 Point::Y
        ldarg.1
        unbox.any Point
        ldfld int32 Point::Y
        ceq
        ret
    IL_FALSE:
        ldc.i4.0
        ret
    }

    // Generated GetHashCode
    .method public hidebysig virtual
        instance int32 GetHashCode() cil managed
    {
        ldarg.0
        ldfld int32 Point::X
        ldc.i4 397
        mul
        ldarg.0
        ldfld int32 Point::Y
        xor
        ret
    }

    // Generated ToString
    .method public hidebysig virtual
        instance string ToString() cil managed
    {
        ldstr "Point(X={0}, Y={1})"
        ldarg.0
        ldfld int32 Point::X
        box int32
        ldarg.0
        ldfld int32 Point::Y
        box int32
        call string [System.Runtime]System.String::Format(string, object, object)
        ret
    }
}
```

## Mutating Method Rules

| Binding | Regular Method | Mutating Method |
|---------|----------------|-----------------|
| `let s = Struct()` | ✓ Allowed | ✗ Error |
| `var s = Struct()` | ✓ Allowed | ✓ Allowed |

```silk
struct Counter(var Count: Int) {
    mutating func Increment() { Count += 1 }
    func Get(): Int = Count
}

func Main() {
    let c1 = Counter(0)
    Print(c1.Get())      // ✓ OK
    // c1.Increment()    // ✗ Error: cannot call mutating method

    var c2 = Counter(0)
    Print(c2.Get())      // ✓ OK
    c2.Increment()       // ✓ OK
}
```

## Acceptance Criteria

- [ ] Structs compile to .NET value types
- [ ] Properties work (read and write for var)
- [ ] Primary constructor initializes fields
- [ ] Methods can access struct state via `self`
- [ ] `mutating` methods enforce var binding
- [ ] Auto-generated Equals/GetHashCode/ToString work
- [ ] Copy semantics on assignment
- [ ] Silk structs usable from C#

## Test Plan

```csharp
[Fact]
public void Struct_PrimaryConstructor_InitializesFields()
{
    var source = @"
        struct Point(let X: Int, let Y: Int)
        func Main() {
            let p = Point(10, 20)
            Print(p.X)
            Print(p.Y)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("10\n20\n", output);
}

[Fact]
public void Struct_MutatingMethod_RequiresVarBinding()
{
    var source = @"
        struct Counter(var Count: Int) {
            mutating func Increment() { Count += 1 }
        }
        func Main() {
            let c = Counter(0)
            c.Increment()  // Should error
        }
    ";
    var result = Compile(source);
    Assert.Contains(result.Diagnostics,
        d => d.Message.Contains("mutating") && d.Message.Contains("let"));
}

[Fact]
public void Struct_AutoGeneratedEquals_Works()
{
    var source = @"
        struct Point(let X: Int, let Y: Int)
        func Main() {
            let p1 = Point(1, 2)
            let p2 = Point(1, 2)
            let p3 = Point(3, 4)
            Print(p1 == p2)
            Print(p1 == p3)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("true\nfalse\n", output);
}

[Fact]
public void Struct_CopySemantics_IndependentCopies()
{
    var source = @"
        struct Counter(var Count: Int) {
            mutating func Increment() { Count += 1 }
            func Get(): Int = Count
        }
        func Main() {
            var a = Counter(10)
            var b = a
            b.Increment()
            Print(a.Get())
            Print(b.Get())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("10\n11\n", output);
}

[Fact]
public void Struct_InteropWithCSharp()
{
    var silkSource = @"struct Point(let X: Int, let Y: Int)";
    var assembly = CompileSilk(silkSource);

    var type = assembly.GetType("Point");
    Assert.True(type.IsValueType);

    dynamic point = Activator.CreateInstance(type, 5, 10);
    Assert.Equal(5, point.X);
    Assert.Equal(10, point.Y);
}
```

## Error Messages

```
error[E0020]: Cannot call mutating method 'Increment' on immutable binding 'c'
  --> src/main.silk:5:5
   |
 4 |     let c = Counter(0)
   |     --- 'c' is declared with 'let' here
 5 |     c.Increment()
   |     ^^^^^^^^^^^^^
   |
   = help: change 'let c' to 'var c' to allow mutation

error[E0021]: Cannot assign to property 'X' of immutable struct
  --> src/main.silk:3:5
   |
 2 |     let p = Point(1, 2)
   |     --- 'p' is declared with 'let' here
 3 |     p.X = 10
   |     ^^^^^^^^
   |
   = note: struct properties declared with 'let' cannot be modified

error[E0022]: Mutating method 'Increment' must be called on a variable binding
  --> src/main.silk:8:5
   |
 8 |     GetCounter().Increment()
   |     ^^^^^^^^^^^^^^^^^^^^^^^^
   |
   = help: assign result to a 'var' first: var c = GetCounter(); c.Increment()
```

## Deliverables

1. Struct declarations with primary constructors
2. Value type semantics (copy on assign)
3. `mutating` method support
4. Auto-generated Equals/GetHashCode/ToString
5. Proper IL emission as .NET value types
6. Interoperability tests with C#

## Notes

- Structs emit as `sealed` .NET structs (value types)
- `let` fields emit with `initonly` modifier
- Consider `[CompilerGenerated]` attribute on generated members
- `mutating` is compile-time only; no runtime representation
- Default visibility is public for struct members
