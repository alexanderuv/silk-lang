# Milestone 12: Generics Foundation

**Duration**: Weeks 23-24
**Status**: Not Started
**Dependencies**: M11 (Extensions)

## Objectives

1. Implement generic class declarations
2. Add generic function support
3. Implement type parameter constraints
4. Add variance annotations (in/out)

## Tasks

### Week 23: Generic Declarations

- [ ] Parse generic syntax
  - [ ] `class Box<T>` - type parameters
  - [ ] `fun <T> identity(x: T): T` - generic functions
  - [ ] Multiple type parameters: `<K, V>`
  - [ ] Nested generics: `Map<String, List<Int>>`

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

### Week 24: Constraints & Variance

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

```kotlin
// Generic class
class Box<T>(val value: T) {
    fun get(): T = value

    fun <R> map(transform: (T) -> R): Box<R> {
        return Box(transform(value))
    }
}

fun main() {
    val intBox = Box(42)
    val stringBox = intBox.map { it.toString() }
    println(stringBox.get())  // "42"
}

// Generic function
fun <T> identity(value: T): T = value

func<T> SingletonList(item: T): List<T> = [item]

func<K, V> SingletonMap(key: K, value: V): Map<K, V> = [key: value]

// Type inference
fun main() {
    val x = identity(42)        // T inferred as Int
    val y = identity("hello")   // T inferred as String
    val list = singletonList(1) // T inferred as Int
}

// Upper bound constraint
fun <T : Comparable<T>> max(a: T, b: T): T {
    return if (a > b) a else b
}

fun <T : Number> double(value: T): Double {
    return value.toDouble() * 2
}

// Multiple constraints
fun <T> process(value: T) where T : Comparable<T>, T : Serializable {
    // T must implement both
}

// Covariance (out)
interface Producer<out T> {
    fun produce(): T
}

class AnimalProducer : Producer<Animal> {
    override fun produce(): Animal = Animal()
}

fun useProducer(producer: Producer<Animal>) {
    val animal = producer.produce()
}

fun main() {
    val dogProducer: Producer<Dog> = DogProducer()
    useProducer(dogProducer)  // OK: Producer<Dog> is Producer<Animal>
}

// Contravariance (in)
interface Consumer<in T> {
    fun consume(item: T)
}

class AnyConsumer : Consumer<Any> {
    override fun consume(item: Any) { println(item) }
}

fun feedDog(consumer: Consumer<Dog>) {
    consumer.consume(Dog())
}

fun main() {
    val anyConsumer: Consumer<Any> = AnyConsumer()
    feedDog(anyConsumer)  // OK: Consumer<Any> is Consumer<Dog>
}

// Use-site variance (projections)
func Copy(from: List<out Any>, to: mutating List<in Any>) {
    for item in from {
        to.Add(item)
    }
}

// Generic constraints with multiple bounds
interface Persistable {
    fun save()
}

fun <T> persist(item: T) where T : Comparable<T>, T : Persistable {
    item.save()
}
```

## Type Argument Inference

```kotlin
// From argument types
fun <T> listOf(vararg items: T): List<T>
listOf(1, 2, 3)  // T = Int

// From expected type
fun <T> emptyList(): List<T>
val strings: List<String> = emptyList()  // T = String

// From multiple sources
fun <T> combine(a: T, b: T): List<T>
combine(1, 2)      // T = Int
combine(1, "x")    // T = Any (common supertype)
```

## Variance Rules

| Modifier | Meaning | Allowed Positions |
|----------|---------|-------------------|
| (none) | Invariant | Anywhere |
| `out` | Covariant | Return types, val properties |
| `in` | Contravariant | Parameter types |

```kotlin
interface Container<out T> {
    fun get(): T          // OK: T in out position
    // fun set(t: T)      // Error: T in in position
}

interface Sink<in T> {
    fun put(t: T)         // OK: T in in position
    // fun get(): T       // Error: T in out position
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
        class Box<T>(val value: T)
        fun main() {
            val box = Box(42)
            println(box.value)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("42\n", output);
}

[Fact]
public void Generic_Function_InfersType()
{
    var source = @"
        fun <T> identity(x: T): T = x
        fun main() {
            println(identity(""hello""))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("hello\n", output);
}

[Fact]
public void Generic_Constraint_EnforcedAtCallSite()
{
    var source = @"
        fun <T : Comparable<T>> max(a: T, b: T): T = if (a > b) a else b
        class NoCompare
        fun main() { max(NoCompare(), NoCompare()) }
    ";
    var result = Compile(source);
    Assert.Contains(result.Diagnostics, d => d.Code == "E0090");
}

[Fact]
public void Covariance_AllowsSubtype()
{
    var source = @"
        interface Producer<out T> { fun produce(): T }
        open class Animal
        class Dog : Animal()
        class DogProducer : Producer<Dog> { override fun produce() = Dog() }

        fun useAnimal(p: Producer<Animal>) { p.produce() }
        fun main() { useAnimal(DogProducer()) }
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
 5 |     max(NoCompare(), NoCompare())
   |         ^^^^^^^^^^^
   |
   = note: 'max' requires T : Comparable<T>

error[E0091]: Type parameter 'T' is declared as 'out' but used in 'in' position
  --> src/main.silk:2:15
   |
 2 |     fun set(t: T)
   |               ^
   |
   = note: 'out' type parameters can only appear in return types

error[E0092]: Cannot use 'Animal' as type argument: expected subtype of 'Dog'
  --> src/main.silk:8:20
   |
 8 |     val x: List<Dog> = animalList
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
