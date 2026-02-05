# Milestone 8: Classes

**Duration**: Weeks 15-16
**Status**: Not Started
**Dependencies**: M7 (Advanced Functions)

## Objectives

1. Implement class declarations with primary constructors
2. Support reference type semantics
3. Implement `init` blocks
4. Add computed properties

## Rationale

Classes are implemented after structs (M5) because they build on the same foundations but add:
- Reference semantics (heap allocation, identity)
- `init` blocks for validation
- Foundation for inheritance (M9)
- No auto-generated equality (must override explicitly)

## Tasks

### Week 15: Class Foundations

- [ ] Extend symbol system
  - [ ] `ClassSymbol`
  - [ ] `FieldSymbol` (for class fields)
  - [ ] `PropertySymbol` with backing field
  - [ ] Member lookup in class scope

- [ ] Implement class binding
  - [ ] Parse class declarations
  - [ ] Bind class body
  - [ ] Create class scope with members
  - [ ] Handle `self` reference

- [ ] Implement primary constructor
  - [ ] Parameters in class header
  - [ ] `let`/`var` parameter promotion to properties
  - [ ] Default parameter values
  - [ ] Bind constructor body (implicit)

- [ ] Implement `init` blocks
  - [ ] Parse `init() { }` syntax
  - [ ] Execute after field initialization
  - [ ] Multiple init blocks (in order)
  - [ ] `Require` for validation

- [ ] Implement reference type semantics
  - [ ] Heap allocation
  - [ ] Reference assignment (not copy)
  - [ ] Identity comparison (`===`)
  - [ ] `null` as valid value

### Week 16: Methods & Properties

- [ ] Implement class methods
  - [ ] Regular methods (access to self)
  - [ ] Single-expression methods
  - [ ] Method with `self` implicit receiver

- [ ] Implement properties
  - [ ] `let` properties (read-only after init)
  - [ ] `var` properties (mutable)
  - [ ] Computed properties with custom getter/setter
  - [ ] Property type inference from initializer

- [ ] Implement class instantiation
  - [ ] `ClassName(args)` syntax
  - [ ] Constructor argument matching
  - [ ] Type checking for arguments

- [ ] Implement member access
  - [ ] Property read: `obj.Property`
  - [ ] Property write: `obj.Property = value`
  - [ ] Method call: `obj.Method(args)`

- [ ] Update IL emitter
  - [ ] Emit class definitions (reference type)
  - [ ] Emit fields with `readonly` for `let`
  - [ ] Emit constructor with init blocks
  - [ ] Emit methods
  - [ ] Emit property accessors

## Supported Syntax (This Milestone)

```silk
// Simple class with primary constructor
class Person(let Name: String, var Age: Int)

// Class with init block for validation
class User(let Name: String, let Email: String) {
    init() {
        Require(Name.Length > 0) { "Name cannot be empty" }
        Require(Email.Contains("@")) { "Invalid email format" }
    }
}

// Class with methods
class Counter(var Count: Int = 0) {
    func Increment() {
        Count += 1
    }

    func Add(amount: Int) {
        Count += amount
    }

    func Get(): Int = Count

    func Reset() {
        Count = 0
    }
}

// Class with computed properties
class Rectangle(let Width: Int, let Height: Int) {
    var Area: Int
        get() = Width * Height

    var Perimeter: Int
        get() = 2 * (Width + Height)

    func Describe(): String = "Rectangle: $Width x $Height (area: $Area)"
}

// Class with private members
class BankAccount(private var balance: Int = 0) {
    func Deposit(amount: Int) {
        Require(amount > 0) { "Deposit amount must be positive" }
        balance += amount
    }

    func Withdraw(amount: Int): Boolean {
        if amount > balance {
            return false
        }
        balance -= amount
        return true
    }

    func GetBalance(): Int = balance
}

// Using classes
func Main() {
    // Reference type instantiation
    let person = Person("Alice", 30)
    Print(person.Name)           // "Alice"
    person.Age = 31              // OK: Age is var
    Print(person.Age)            // 31

    // Reference semantics
    let p1 = Person("Bob", 25)
    let p2 = p1                  // p2 refers to same object
    p2.Age = 26
    Print(p1.Age)                // 26 (same object!)

    // Identity comparison
    Print(p1 === p2)             // true (same reference)

    let p3 = Person("Bob", 26)
    Print(p1 === p3)             // false (different objects)

    // Init block validation
    // let invalid = User("", "bad")  // Throws: Name cannot be empty

    // Counter usage
    let counter = Counter()
    counter.Increment()
    counter.Increment()
    counter.Add(5)
    Print(counter.Get())         // 7

    // Computed properties
    let rect = Rectangle(10, 5)
    Print(rect.Area)             // 50
    Print(rect.Perimeter)        // 30
}
```

## IL Emission for Classes

```il
// class Person(let Name: String, var Age: Int)
.class public auto ansi Person
    extends [System.Runtime]System.Object
{
    .field public initonly string Name
    .field public int32 Age

    // Constructor
    .method public hidebysig specialname rtspecialname
        instance void .ctor(string name, int32 age) cil managed
    {
        ldarg.0
        call instance void [System.Runtime]System.Object::.ctor()
        ldarg.0
        ldarg.1
        stfld string Person::Name
        ldarg.0
        ldarg.2
        stfld int32 Person::Age
        ret
    }
}
```

### Init Block Emission

```il
// class User(let Name: String) { init() { Require(Name.Length > 0) } }
.method public hidebysig specialname rtspecialname
    instance void .ctor(string name) cil managed
{
    ldarg.0
    call instance void [System.Runtime]System.Object::.ctor()
    ldarg.0
    ldarg.1
    stfld string User::Name

    // Init block: Require(Name.Length > 0)
    ldarg.0
    ldfld string User::Name
    call instance int32 string::get_Length()
    ldc.i4.0
    bgt.s IL_OK
    ldstr "Name cannot be empty"
    newobj instance void [System.Runtime]System.ArgumentException::.ctor(string)
    throw
IL_OK:
    ret
}
```

## Class vs Struct Comparison

| Feature | Struct (M5) | Class (M8) |
|---------|-------------|------------|
| Semantics | Value type | Reference type |
| Assignment | Copy | Reference share |
| `mutating` | Required for mutation | Not needed |
| Auto-generated `Equals` | Yes | No (must override) |
| `init` blocks | No | Yes |
| Inheritance | No | Yes (M9) |
| Nullable | `Struct?` | Can be `null` by default |

## Acceptance Criteria

- [ ] Classes compile to .NET reference types
- [ ] Primary constructor initializes fields
- [ ] `init` blocks execute after field initialization
- [ ] `Require` throws on validation failure
- [ ] Properties work (read and write for var)
- [ ] Methods can access class state via `self`
- [ ] Reference semantics (assignment shares reference)
- [ ] Identity comparison (`===`) works
- [ ] Silk classes usable from C#

## Test Plan

```csharp
[Fact]
public void Class_PrimaryConstructor_InitializesFields()
{
    var source = @"
        class Person(let Name: String, var Age: Int)
        func Main() {
            let p = Person(""Alice"", 30)
            Print(p.Name)
            Print(p.Age)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Alice\n30\n", output);
}

[Fact]
public void Class_ReferenceSemantics_SharesObject()
{
    var source = @"
        class Counter(var Count: Int)
        func Main() {
            let a = Counter(10)
            let b = a          // Same reference
            b.Count = 20
            Print(a.Count)     // 20 (shared)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("20\n", output);
}

[Fact]
public void Class_InitBlock_ValidatesOnConstruction()
{
    var source = @"
        class Positive(let Value: Int) {
            init() {
                Require(Value > 0) { ""Value must be positive"" }
            }
        }
        func Main() {
            let p = Positive(-5)
        }
    ";
    Assert.Throws<ArgumentException>(() => CompileAndRun(source));
}

[Fact]
public void Class_IdentityComparison_Works()
{
    var source = @"
        class Point(let X: Int, let Y: Int)
        func Main() {
            let p1 = Point(1, 2)
            let p2 = p1
            let p3 = Point(1, 2)
            Print(p1 === p2)   // true
            Print(p1 === p3)   // false
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("true\nfalse\n", output);
}

[Fact]
public void Class_ComputedProperty_Works()
{
    var source = @"
        class Circle(let Radius: Int) {
            var Diameter: Int
                get() = Radius * 2
        }
        func Main() {
            let c = Circle(5)
            Print(c.Diameter)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("10\n", output);
}

[Fact]
public void Class_InteropWithCSharp()
{
    var silkSource = @"class Person(let Name: String, var Age: Int)";
    var assembly = CompileSilk(silkSource);

    var type = assembly.GetType("Person");
    Assert.True(type.IsClass);
    Assert.False(type.IsValueType);

    dynamic person = Activator.CreateInstance(type, "Bob", 25);
    Assert.Equal("Bob", person.Name);
    Assert.Equal(25, person.Age);
}
```

## Error Messages

```
error[E0025]: init block cannot contain 'return' with value
  --> src/main.silk:4:9
   |
 4 |         return 42
   |         ^^^^^^^^^
   |
   = help: init blocks initialize the object; use a method to return values

error[E0026]: Cannot assign to property 'Name' declared with 'let'
  --> src/main.silk:5:5
   |
 2 |     class Person(let Name: String)
   |                  --- 'Name' is declared with 'let' here
 5 |     p.Name = "New"
   |     ^^^^^^^^^^^^^^

error[E0027]: Require condition must be a Boolean expression
  --> src/main.silk:3:17
   |
 3 |         Require("not a bool")
   |                 ^^^^^^^^^^^^
   |
   = note: expected Boolean, found String

error[E0028]: Cannot access private member 'balance' outside class 'BankAccount'
  --> src/main.silk:8:10
   |
 8 |     Print(account.balance)
   |                   ^^^^^^^
```

## Deliverables

1. Class declarations with primary constructors
2. Reference type semantics
3. `init` blocks with validation
4. Computed properties with custom getters/setters
5. Private members
6. Identity comparison (`===`)
7. Proper IL emission as .NET classes
8. Interoperability tests with C#

## Notes

- Classes emit as .NET reference types (not `sealed` by default)
- `let` fields emit with `readonly` modifier
- `Require` maps to `ArgumentException` or custom validation exception
- Identity comparison (`===`) uses `Object.ReferenceEquals`
- Default visibility is public for class members
- Classes are final by default (cannot be inherited); use `open` modifier in M9
