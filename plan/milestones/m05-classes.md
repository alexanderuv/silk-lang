# Milestone 5: Classes & Objects

**Duration**: Weeks 9-10
**Status**: Not Started
**Dependencies**: M4 (Type System)

## Objectives

1. Implement class declarations
2. Support properties (val/var)
3. Implement constructors (primary + secondary)
4. Enable object instantiation and member access

## Tasks

### Week 9: Class Foundations

- [ ] Extend symbol system
  - [ ] `ClassSymbol`
  - [ ] `PropertySymbol`
  - [ ] `ConstructorSymbol`
  - [ ] Member lookup in class scope

- [ ] Implement class binding
  - [ ] Parse class declarations
  - [ ] Bind class body
  - [ ] Create class scope with members
  - [ ] Handle `this` reference

- [ ] Implement property binding
  - [ ] `val` properties (read-only)
  - [ ] `var` properties (mutable)
  - [ ] Property type inference from initializer
  - [ ] Custom getters (basic)
  - [ ] Custom setters (basic)

- [ ] Implement primary constructor
  - [ ] Parameters in class header
  - [ ] `val`/`var` parameter promotion to properties
  - [ ] Parameter without val/var (constructor-only)
  - [ ] Default parameter values

- [ ] Implement init blocks
  - [ ] Multiple init blocks in order
  - [ ] Access to constructor parameters
  - [ ] Access to properties

### Week 10: Instantiation & Members

- [ ] Implement secondary constructors
  - [ ] `constructor` keyword
  - [ ] Delegation to primary constructor
  - [ ] Delegation to other secondary constructors

- [ ] Implement object instantiation
  - [ ] `ClassName(args)` syntax
  - [ ] Constructor overload resolution
  - [ ] Bind constructor arguments

- [ ] Implement member access
  - [ ] Property read: `obj.property`
  - [ ] Property write: `obj.property = value`
  - [ ] Method call: `obj.method(args)`
  - [ ] Check visibility (public/private/internal)

- [ ] Implement `this` reference
  - [ ] Implicit `this` for member access
  - [ ] Explicit `this.member`
  - [ ] `this` type resolution

- [ ] Update IL emitter
  - [ ] Emit class definitions
  - [ ] Emit fields for properties
  - [ ] Emit property get/set methods
  - [ ] Emit constructors
  - [ ] Emit `newobj` for instantiation
  - [ ] Emit `ldfld`/`stfld` for field access
  - [ ] Emit `call`/`callvirt` for methods

## Supported Syntax (This Milestone)

```kotlin
class Person(val name: String, var age: Int) {
    val isAdult: Boolean
        get() = age >= 18

    init {
        require(age >= 0) { "Age cannot be negative" }
    }

    fun greet(): String {
        return "Hello, I'm $name and I'm $age years old"
    }

    fun haveBirthday() {
        age = age + 1
    }
}

class Employee(name: String, age: Int, val department: String) : Person(name, age) {
    // Note: inheritance deferred to M8, but syntax shown for context
}

// Secondary constructor example
class Rectangle {
    val width: Int
    val height: Int

    constructor(width: Int, height: Int) {
        this.width = width
        this.height = height
    }

    constructor(size: Int) : this(size, size)

    fun area(): Int = width * height
}

fun main() {
    val person = Person("Alice", 30)
    println(person.name)          // Alice
    println(person.isAdult)       // true
    println(person.greet())

    person.haveBirthday()
    println(person.age)           // 31

    val rect = Rectangle(10, 20)
    println(rect.area())          // 200
}
```

## IL Emission for Classes

```il
// class Person(val name: String, var age: Int)
.class public Person extends [System.Runtime]System.Object
{
    .field private string '<name>k__BackingField'
    .field private int32 '<age>k__BackingField'

    .property instance string name()
    {
        .get instance string Person::get_name()
    }

    .property instance int32 age()
    {
        .get instance int32 Person::get_age()
        .set instance void Person::set_age(int32)
    }

    .method public hidebysig specialname instance string get_name() { ... }
    .method public hidebysig specialname instance int32 get_age() { ... }
    .method public hidebysig specialname instance void set_age(int32 value) { ... }

    .method public hidebysig specialname rtspecialname
        instance void .ctor(string name, int32 age)
    {
        ldarg.0
        call instance void [System.Runtime]System.Object::.ctor()
        ldarg.0
        ldarg.1
        stfld string Person::'<name>k__BackingField'
        ldarg.0
        ldarg.2
        stfld int32 Person::'<age>k__BackingField'
        ret
    }
}
```

## Member Resolution Order

1. Check current class members
2. Check superclass members (M8)
3. Check extension functions (M11)

## Acceptance Criteria

- [ ] Classes compile to valid .NET types
- [ ] Properties work (read and write)
- [ ] Primary constructor initializes properties
- [ ] Secondary constructors work
- [ ] Init blocks execute in order
- [ ] Methods can be called on instances
- [ ] Silk classes usable from C#
- [ ] C# can instantiate Silk classes

## Test Plan

```csharp
[Fact]
public void Class_PrimaryConstructor_InitializesProperties()
{
    var source = @"
        class Point(val x: Int, val y: Int)
        fun main() {
            val p = Point(10, 20)
            println(p.x)
            println(p.y)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("10\n20\n", output);
}

[Fact]
public void Class_VarProperty_CanBeModified()
{
    var source = @"
        class Counter(var count: Int) {
            fun increment() { count = count + 1 }
        }
        fun main() {
            val c = Counter(0)
            c.increment()
            c.increment()
            println(c.count)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("2\n", output);
}

[Fact]
public void Class_InitBlock_Executes()
{
    var source = @"
        class Validated(val value: Int) {
            init {
                if (value < 0) {
                    throw IllegalArgumentException(""negative"")
                }
            }
        }
        fun main() {
            val v = Validated(10)
            println(v.value)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("10\n", output);
}

[Fact]
public void Class_InteropWithCSharp()
{
    // Compile Silk class
    var silkSource = @"class Greeter(val name: String) { fun greet(): String = ""Hi, "" + name }";
    var assembly = CompileSilk(silkSource);

    // Use from C#
    dynamic greeter = Activator.CreateInstance(assembly.GetType("Greeter"), "World");
    Assert.Equal("Hi, World", greeter.greet());
}
```

## Error Messages

```
error[E0020]: Property 'name' is read-only (val)
  --> src/main.silk:5:5
   |
 5 |     person.name = "Bob"
   |     ^^^^^^^^^^^^^^^^^^^ cannot assign to val

error[E0021]: No matching constructor for Person(Int)
  --> src/main.silk:3:15
   |
 3 |     val p = Person(42)
   |             ^^^^^^^^^^
   |
   = note: available constructors:
           Person(name: String, age: Int)

error[E0022]: Cannot access private member 'secret' from outside class
  --> src/main.silk:8:10
   |
 8 |     obj.secret
   |         ^^^^^^
```

## Deliverables

1. Class declarations with properties
2. Primary and secondary constructors
3. Init blocks
4. Object instantiation
5. Member access (properties and methods)
6. Interoperability tests with C#

## Notes

- Properties emit as fields + accessors for .NET interop
- Consider `[CompilerGenerated]` attribute on backing fields
- Init blocks merge into constructor body
- Secondary constructor chains must call primary
- Visibility: default is public for now (adjust in M8)
