# Milestone 13: Generics

**Duration**: Weeks 25-26
**Status**: Not Started
**Dependencies**: M12 (Extensions)

## Objectives

1. Implement generic class declarations
2. Add generic function support
3. Implement type parameter constraints
4. Add variance annotations (in/out)

## Tasks

### Week 25: Generic Declarations

- [ ] Parse generic syntax
  - [ ] `class Box<T>` - type parameters
  - [ ] `func <T> Identity(x: T): T` - generic functions
  - [ ] Multiple type parameters: `<K, V>`
  - [ ] Nested generics: `Dictionary<String, List<Int>>`

- [ ] Implement type parameter symbols
  - [ ] `TypeParameterSymbol`
  - [ ] Track bounds/constraints
  - [ ] Handle in scope of declaration

- [ ] Implement generic class binding
  - [ ] Bind type parameters
  - [ ] Substitute in member types
  - [ ] Create instantiated types

- [ ] Implement generic function binding
  - [ ] Bind type parameters
  - [ ] Use in parameter/return types
  - [ ] Type inference at call site

- [ ] Implement type argument inference
  - [ ] Infer from arguments
  - [ ] Infer from expected return type
  - [ ] Handle multiple inference sites

### Week 26: Constraints & Variance

- [ ] Implement type constraints
  - [ ] Upper bound: `<T : SomeType>`
  - [ ] Multiple bounds: `<T> where T : A, T : B`
  - [ ] Constraint checking at use sites

- [ ] Implement variance annotations
  - [ ] `out T` - covariant (producer)
  - [ ] `in T` - contravariant (consumer)
  - [ ] Invariant (default)
  - [ ] Variance checking rules

- [ ] Declaration-site variance
  - [ ] Check usage positions
  - [ ] `out` only in return positions
  - [ ] `in` only in parameter positions

- [ ] Use-site variance (projections)
  - [ ] `List<out Animal>` - covariant projection
  - [ ] `Comparable<in T>` - contravariant projection

- [ ] Update IL emitter
  - [ ] Emit generic type definitions
  - [ ] Emit generic method definitions
  - [ ] Emit constraints
  - [ ] Emit variance flags

- [ ] Interop with .NET generics
  - [ ] Use .NET generic types
  - [ ] Expose Silk generics to C#
  - [ ] Map constraints

## Supported Syntax (This Milestone)

```silk
// Generic class
class Box<T>(let Value: T) {
    func Get(): T = Value

    func <R> Map(transform: (T) -> R): Box<R> {
        return Box(transform(Value))
    }
}

func Main() {
    let intBox = Box(42)
    let stringBox = intBox.Map { it.ToString() }
    Print(stringBox.Get())  // "42"
}

// Generic function
func <T> Identity(value: T): T = value

func <T> SingletonList(item: T): List<T> = ListOf(item)

func <K, V> SingletonDictionary(key: K, value: V): Dictionary<K, V> = [key: value]

// Type inference
func Main() {
    let x = Identity(42)        // T inferred as Int
    let y = Identity("hello")   // T inferred as String
    let list = SingletonList(1) // T inferred as Int
}

// Upper bound constraint
func <T : Comparable<T>> Max(a: T, b: T): T {
    return if (a > b) a else b
}

func <T : Number> Double(value: T): Double {
    return value.ToDouble() * 2
}

// Multiple constraints
func <T> Process(value: T) where T : Comparable<T>, T : Serializable {
    // T must implement both
}

// Covariance (out)
interface Producer<out T> {
    func Produce(): T
}

class AnimalProducer : Producer<Animal> {
    override func Produce(): Animal = Animal()
}

func UseProducer(producer: Producer<Animal>) {
    let animal = producer.Produce()
}

func Main() {
    let dogProducer: Producer<Dog> = DogProducer()
    UseProducer(dogProducer)  // OK: Producer<Dog> is Producer<Animal>
}

// Contravariance (in)
interface Consumer<in T> {
    func Consume(item: T)
}

class AnyConsumer : Consumer<Any> {
    override func Consume(item: Any) { Print(item) }
}

func FeedDog(consumer: Consumer<Dog>) {
    consumer.Consume(Dog())
}

func Main() {
    let anyConsumer: Consumer<Any> = AnyConsumer()
    FeedDog(anyConsumer)  // OK: Consumer<Any> is Consumer<Dog>
}

// Use-site variance (projections)
func Copy(from: List<out Any>, to: mutating List<in Any>) {
    for item in from {
        to.Add(item)
    }
}

// Generic constraints with multiple bounds
interface Persistable {
    func Save()
}

func <T> Persist(item: T) where T : Comparable<T>, T : Persistable {
    item.Save()
}
```

## Type Argument Inference

```silk
// From argument types
func <T> ListOf(vararg items: T): List<T>
ListOf(1, 2, 3)  // T = Int

// From expected type
func <T> EmptyList(): List<T>
let strings: List<String> = EmptyList()  // T = String

// From multiple sources
func <T> Combine(a: T, b: T): List<T>
Combine(1, 2)      // T = Int
Combine(1, "x")    // T = Any (common supertype)
```

## Variance Rules

| Modifier | Meaning | Allowed Positions |
|----------|---------|-------------------|
| (none) | Invariant | Anywhere |
| `out` | Covariant | Return types, let properties |
| `in` | Contravariant | Parameter types |

```silk
interface Container<out T> {
    func Get(): T          // OK: T in out position
    // func Set(t: T)      // Error: T in in position
}

interface Sink<in T> {
    func Put(t: T)         // OK: T in in position
    // func Get(): T       // Error: T in out position
}
```

## IL Emission

### Generic Class
```il
.class public Box`1<T> extends [System.Runtime]System.Object
{
    .field private !T 'value'

    .method public instance !T get_value() { ... }

    .method public instance class Box`1<!!R> map<R>(
        class [System.Runtime]System.Func`2<!T, !!R> transform)
    {
        // body
    }
}
```

### Constraints
```il
.method public static !!T max<T>(!!T a, !!T b)
    where T : class [System.Runtime]System.IComparable`1<!!T>
{
    // body
}
```

### Variance
```il
.class interface public abstract Producer`1<+ T>  // + is covariant (out)
.class interface public abstract Consumer`1<- T>  // - is contravariant (in)
```

## Acceptance Criteria

- [ ] Generic classes work with type parameters
- [ ] Generic functions with type inference
- [ ] Upper bound constraints enforced
- [ ] Multiple constraints work
- [ ] Covariance (out) allows subtype substitution
- [ ] Contravariance (in) allows supertype substitution
- [ ] .NET generic interop works

## Test Plan

```csharp
[Fact]
public void Generic_Class_HoldsTypedValue()
{
    var source = @"
        class Box<T>(let Value: T)
        func Main() {
            let box = Box(42)
            Print(box.Value)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("42\n", output);
}

[Fact]
public void Generic_Function_InfersType()
{
    var source = @"
        func <T> Identity(x: T): T = x
        func Main() {
            Print(Identity(""hello""))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("hello\n", output);
}

[Fact]
public void Generic_Constraint_EnforcedAtCallSite()
{
    var source = @"
        func <T : Comparable<T>> Max(a: T, b: T): T = if (a > b) a else b
        class NoCompare
        func Main() { Max(NoCompare(), NoCompare()) }
    ";
    var result = Compile(source);
    Assert.Contains(result.Diagnostics, d => d.Code == "E0090");
}

[Fact]
public void Covariance_AllowsSubtype()
{
    var source = @"
        interface Producer<out T> { func Produce(): T }
        open class Animal
        class Dog : Animal()
        class DogProducer : Producer<Dog> { override func Produce() = Dog() }

        func UseAnimal(p: Producer<Animal>) { p.Produce() }
        func Main() { UseAnimal(DogProducer()) }
    ";
    var result = Compile(source);
    Assert.True(result.Success);
}
```

## Error Messages

```
error[E0090]: Type argument 'NoCompare' does not satisfy constraint 'Comparable<NoCompare>'
  --> src/main.silk:5:10
   |
 5 |     Max(NoCompare(), NoCompare())
   |         ^^^^^^^^^^^
   |
   = note: 'Max' requires T : Comparable<T>

error[E0091]: Type parameter 'T' is declared as 'out' but used in 'in' position
  --> src/main.silk:2:15
   |
 2 |     func Set(t: T)
   |                 ^
   |
   = note: 'out' type parameters can only appear in return types

error[E0092]: Cannot use 'Animal' as type argument: expected subtype of 'Dog'
  --> src/main.silk:8:20
   |
 8 |     let x: List<Dog> = animalList
   |                        ^^^^^^^^^^
   |
   = note: List is invariant in T
```

## Deliverables

1. Generic class declarations
2. Generic function declarations
3. Type argument inference
4. Upper bound constraints
5. Variance annotations (in/out)
6. Use-site variance (projections)

## Notes

- .NET generics are reified (available at runtime)
- Variance: declaration-site preferred, use-site for flexibility
- Type erasure not needed (unlike JVM)
- Consider recursive bounds: `<T : Comparable<T>>`
