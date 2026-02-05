# Milestone 9: Inheritance & Interfaces

**Duration**: Weeks 17-18
**Status**: Not Started
**Dependencies**: M8 (Classes)

## Objectives

1. Implement class inheritance
2. Add interface support
3. Implement method overriding
4. Support abstract classes and methods

## Tasks

### Week 17: Inheritance

- [ ] Implement class inheritance
  - [ ] Parse `: SuperClass()` syntax
  - [ ] Single class inheritance only
  - [ ] Bind superclass reference
  - [ ] Super constructor call validation

- [ ] Implement inheritance modifiers
  - [ ] `open` - class/method can be extended/overridden
  - [ ] `final` - cannot be extended/overridden (default for classes)
  - [ ] `override` - explicitly overrides base member
  - [ ] `abstract` - must be overridden

- [ ] Implement method overriding
  - [ ] Match signature of base method
  - [ ] Validate `override` modifier present
  - [ ] Validate base method is `open` or `abstract`
  - [ ] Covariant return types

- [ ] Implement `super` calls
  - [ ] `super.method()` for calling base
  - [ ] `super()` in secondary constructors
  - [ ] Bind super reference to base class

- [ ] Implement visibility modifiers
  - [ ] `public` - accessible everywhere
  - [ ] `private` - class only
  - [ ] `protected` - class + subclasses
  - [ ] `internal` - module only (default)

- [ ] Update member resolution
  - [ ] Check visibility
  - [ ] Walk inheritance chain
  - [ ] Handle shadowing

### Week 18: Interfaces

- [ ] Implement interface declarations
  - [ ] Parse interface syntax
  - [ ] Abstract methods (no body)
  - [ ] Default implementations
  - [ ] Properties in interfaces

- [ ] Implement interface implementation
  - [ ] `: Interface1, Interface2` syntax
  - [ ] Multiple interface inheritance
  - [ ] Validate all members implemented
  - [ ] `override` for interface members

- [ ] Implement abstract classes
  - [ ] Parse `abstract class` syntax
  - [ ] Cannot instantiate directly
  - [ ] Can have abstract members
  - [ ] Can have concrete members

- [ ] Handle diamond problem
  - [ ] Multiple interfaces with same member
  - [ ] Explicit override required
  - [ ] `super<Interface>.method()` syntax

- [ ] Update IL emitter
  - [ ] Emit class inheritance chain
  - [ ] Emit interface implementations
  - [ ] Emit virtual/override flags
  - [ ] Emit abstract methods
  - [ ] Emit `callvirt` for virtual calls

## Supported Syntax (This Milestone)

```silk
// Open class for inheritance
open class Animal(let Name: String) {
    open func Speak(): String = "..."

    func Describe(): String = "$Name says ${Speak()}"
}

class Dog(Name: String) : Animal(Name) {
    override func Speak(): String = "Woof!"
}

class Cat(Name: String) : Animal(Name) {
    override func Speak(): String = "Meow!"
}

// Abstract class
abstract class Shape {
    abstract func Area(): Double
    abstract func Perimeter(): Double

    func Describe(): String = "Area: ${Area()}, Perimeter: ${Perimeter()}"
}

class Rectangle(let Width: Double, let Height: Double) : Shape() {
    override func Area() = Width * Height
    override func Perimeter() = 2 * (Width + Height)
}

// Interfaces
interface Drawable {
    func Draw()

    // Default implementation
    func GetColor(): String = "black"
}

interface Clickable {
    func OnClick()
}

class Button(let Label: String) : Drawable, Clickable {
    override func Draw() {
        Print("Drawing button: $Label")
    }

    override func OnClick() {
        Print("Button clicked: $Label")
    }
}

// Interface with property
interface Named {
    let Name: String
}

class Person(override let Name: String) : Named

// Visibility
open class Parent {
    public let PublicVal = 1
    protected let ProtectedVal = 2
    private let PrivateVal = 3
    internal let InternalVal = 4

    protected open func ProtectedMethod() { }
}

class Child : Parent() {
    func Test() {
        Print(PublicVal)     // OK
        Print(ProtectedVal)  // OK - subclass
        // Print(PrivateVal) // Error - private
        Print(InternalVal)   // OK - same module
    }

    override func ProtectedMethod() { } // OK
}

// Super calls
open class Base {
    open func Greet() = "Hello from Base"
}

class Derived : Base() {
    override func Greet() = super.Greet() + " and Derived"
}

// Diamond problem resolution
interface A {
    func Test(): String = "A"
}

interface B {
    func Test(): String = "B"
}

class C : A, B {
    override func Test(): String = super<A>.Test() + super<B>.Test()
}

func Main() {
    let animal: Animal = Dog(Name: "Buddy")
    Print(animal.Speak())     // "Woof!" (virtual dispatch)
    Print(animal.Describe())  // "Buddy says Woof!"

    let button = Button(Label: "Submit")
    button.Draw()
    button.OnClick()
}
```

## IL Emission

### Inheritance
```il
// class Dog(Name: String) : Animal(Name)
.class public Dog extends Animal
{
    .method public hidebysig specialname rtspecialname
        instance void .ctor(string Name) cil managed
    {
        ldarg.0
        ldarg.1
        call instance void Animal::.ctor(string)
        ret
    }

    .method public hidebysig virtual
        instance string Speak() cil managed
    {
        ldstr "Woof!"
        ret
    }
}
```

### Interface
```il
.class interface public abstract auto ansi Drawable
{
    .method public hidebysig newslot abstract virtual
        instance void Draw() cil managed { }

    .method public hidebysig newslot virtual
        instance string GetColor() cil managed
    {
        ldstr "black"
        ret
    }
}
```

### Virtual Dispatch
```il
// animal.Speak() - virtual call
ldloc.0                    // load animal reference
callvirt instance string Animal::Speak()
```

## Modifier Rules

| Modifier | Class | Method | Property |
|----------|-------|--------|----------|
| `open` | Can be extended | Can be overridden | Can be overridden |
| `final` | Cannot be extended (default) | Cannot be overridden | Cannot be overridden |
| `abstract` | Cannot instantiate | Must be overridden | Must be overridden |
| `override` | N/A | Overrides base | Overrides base |

## Acceptance Criteria

- [ ] Classes can extend other classes
- [ ] `override` required for overriding
- [ ] `open` required for base method
- [ ] Interfaces with default methods work
- [ ] Multiple interface implementation works
- [ ] Abstract classes cannot be instantiated
- [ ] Visibility is enforced correctly
- [ ] Diamond problem resolved with explicit super

## Test Plan

```csharp
[Fact]
public void Inheritance_VirtualDispatch()
{
    var source = @"
        open class Animal { open func Speak() = ""..."" }
        class Dog : Animal() { override func Speak() = ""Woof"" }
        func Main() {
            let animal: Animal = Dog()
            Print(animal.Speak())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Woof\n", output);
}

[Fact]
public void Interface_Implementation()
{
    var source = @"
        interface Greeter { func Greet(): String }
        class HelloGreeter : Greeter {
            override func Greet() = ""Hello""
        }
        func Main() {
            let g: Greeter = HelloGreeter()
            Print(g.Greet())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Hello\n", output);
}

[Fact]
public void Abstract_CannotInstantiate()
{
    var source = @"
        abstract class Shape { abstract func Area(): Int }
        func Main() { let s = Shape() }
    ";
    var result = Compile(source);
    Assert.Contains(result.Diagnostics, d => d.Code == "E0050");
}

[Fact]
public void Override_RequiresOpenBase()
{
    var source = @"
        class Base { func Test() {} }
        class Derived : Base() { override func Test() {} }
    ";
    var result = Compile(source);
    Assert.Contains(result.Diagnostics, d => d.Code == "E0051");
}
```

## Error Messages

```
error[E0050]: Cannot instantiate abstract class 'Shape'
  --> src/main.silk:3:10
   |
 3 |     let s = Shape()
   |             ^^^^^^^

error[E0051]: Cannot override 'Test': base method is not open
  --> src/main.silk:4:5
   |
 4 |     override func Test() { }
   |     ^^^^^^^^
   |
   = help: mark base method as 'open' to allow overriding

error[E0052]: Method 'Draw' must be marked 'override'
  --> src/main.silk:5:5
   |
 5 |     func Draw() { }
   |     ^^^
   |
   = help: add 'override' modifier: override func Draw()

error[E0053]: Class 'Button' must implement 'OnClick' from Clickable
  --> src/main.silk:2:1
   |
 2 | class Button : Drawable, Clickable { }
   | ^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^
```

## Deliverables

1. Class inheritance with `open`/`override`/`final`
2. Interface declarations and implementations
3. Abstract classes and methods
4. Visibility modifiers (public/private/protected/internal)
5. Super calls
6. Diamond problem resolution

## Notes

- Default: classes are `final`, methods are `final`
- Interface default methods: consider .NET 8+ default interface methods
- Protected: also visible in same file (Kotlin behavior)
- `sealed` modifier used in M11 for sealed classes
