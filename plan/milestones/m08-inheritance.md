# Milestone 8: Inheritance & Interfaces

**Duration**: Weeks 15-16
**Status**: Not Started
**Dependencies**: M7 (Functions)

## Objectives

1. Implement class inheritance
2. Add interface support
3. Implement method overriding
4. Support abstract classes and methods

## Tasks

### Week 15: Inheritance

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

### Week 16: Interfaces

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

```kotlin
// Open class for inheritance
open class Animal(val name: String) {
    open fun speak(): String = "..."

    fun describe(): String = "$name says ${speak()}"
}

class Dog(name: String) : Animal(name) {
    override fun speak(): String = "Woof!"
}

class Cat(name: String) : Animal(name) {
    override fun speak(): String = "Meow!"
}

// Abstract class
abstract class Shape {
    abstract fun area(): Double
    abstract fun perimeter(): Double

    fun describe(): String = "Area: ${area()}, Perimeter: ${perimeter()}"
}

class Rectangle(val width: Double, val height: Double) : Shape() {
    override fun area() = width * height
    override fun perimeter() = 2 * (width + height)
}

// Interfaces
interface Drawable {
    fun draw()

    // Default implementation
    fun getColor(): String = "black"
}

interface Clickable {
    fun onClick()
}

class Button(val label: String) : Drawable, Clickable {
    override fun draw() {
        println("Drawing button: $label")
    }

    override fun onClick() {
        println("Button clicked: $label")
    }
}

// Interface with property
interface Named {
    val name: String
}

class Person(override val name: String) : Named

// Visibility
open class Parent {
    public val publicVal = 1
    protected val protectedVal = 2
    private val privateVal = 3
    internal val internalVal = 4

    protected open fun protectedMethod() { }
}

class Child : Parent() {
    fun test() {
        println(publicVal)     // OK
        println(protectedVal)  // OK - subclass
        // println(privateVal) // Error - private
        println(internalVal)   // OK - same module
    }

    override fun protectedMethod() { } // OK
}

// Super calls
open class Base {
    open fun greet() = "Hello from Base"
}

class Derived : Base() {
    override fun greet() = super.greet() + " and Derived"
}

// Diamond problem resolution
interface A {
    fun test(): String = "A"
}

interface B {
    fun test(): String = "B"
}

class C : A, B {
    override fun test(): String = super<A>.test() + super<B>.test()
}
```

## IL Emission

### Inheritance
```il
// class Dog(name: String) : Animal(name)
.class public Dog extends Animal
{
    .method public hidebysig specialname rtspecialname
        instance void .ctor(string name) cil managed
    {
        ldarg.0
        ldarg.1
        call instance void Animal::.ctor(string)
        ret
    }

    .method public hidebysig virtual
        instance string speak() cil managed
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
        instance void draw() cil managed { }

    .method public hidebysig newslot virtual
        instance string getColor() cil managed
    {
        ldstr "black"
        ret
    }
}
```

### Virtual Dispatch
```il
// animal.speak() - virtual call
ldloc.0                    // load animal reference
callvirt instance string Animal::speak()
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
        open class Animal { open fun speak() = ""..."" }
        class Dog : Animal() { override fun speak() = ""Woof"" }
        fun main() {
            val animal: Animal = Dog()
            println(animal.speak())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Woof\n", output);
}

[Fact]
public void Interface_Implementation()
{
    var source = @"
        interface Greeter { fun greet(): String }
        class HelloGreeter : Greeter {
            override fun greet() = ""Hello""
        }
        fun main() {
            val g: Greeter = HelloGreeter()
            println(g.greet())
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("Hello\n", output);
}

[Fact]
public void Abstract_CannotInstantiate()
{
    var source = @"
        abstract class Shape { abstract fun area(): Int }
        fun main() { val s = Shape() }
    ";
    var result = Compile(source);
    Assert.Contains(result.Diagnostics, d => d.Code == "E0050");
}

[Fact]
public void Override_RequiresOpenBase()
{
    var source = @"
        class Base { fun test() {} }
        class Derived : Base() { override fun test() {} }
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
 3 |     val s = Shape()
   |             ^^^^^^^

error[E0051]: Cannot override 'test': base method is not open
  --> src/main.silk:4:5
   |
 4 |     override fun test() { }
   |     ^^^^^^^^
   |
   = help: mark base method as 'open' to allow overriding

error[E0052]: Method 'draw' must be marked 'override'
  --> src/main.silk:5:5
   |
 5 |     fun draw() { }
   |     ^^^
   |
   = help: add 'override' modifier: override fun draw()

error[E0053]: Class 'Button' must implement 'onClick' from Clickable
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
- Consider `sealed` modifier (used in M10 for sealed classes)
