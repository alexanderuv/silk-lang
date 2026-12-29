# Chapter 9: Operator Overloading

Not built yet ([V15](https://github.com/alexanderuv/silk-lang/issues/16)), except for [`==`](#equality-operators). The operators that .NET types define, such as the `+` of `TimeSpan`, can't be used until then either.

A type's operators will be those of .NET ([9.9](#99-net-interoperability)). The chapter only has what is settled. The issue lists the open questions, such as how a type declares `<`, and whether a range, a call or `in` can be an operator of a type at all.

## 9.1 Operator Modifier

An operator is a function whose name is its symbol. `self` is the left operand:

```silk
struct Vector(let X: Double, let Y: Double) {
    operator func+(other: Vector): Vector = Vector(X + other.X, Y + other.Y)
    operator func*(factor: Double): Vector = Vector(X * factor, Y * factor)
    operator func-(): Vector = Vector(-X, -Y)
}

let v = Vector(1.0, 2.0) + Vector(3.0, 4.0)    // Vector(4.0, 6.0)
```

It can also be an extension function, so that a type can get operators from outside.

## 9.2 Unary Operators

`+`, `-` and `!` are functions without a parameter. So are `++` and `--`, which return the new value and change nothing themselves. As in C#, the compiler assigns the result, so one function is enough for `c++` and `++c`. It returns the type that it belongs to:

```silk
struct Counter(let Value: Int) {
    operator func++(): Counter = Counter(Value + 1)
}

var c = Counter(0)
c++                  // c is Counter(1)
```

## 9.3 Binary Operators

`+`, `-`, `*`, `/` and `%` take the right operand as their parameter. It can have any type.

## 9.4 Indexed Access Operators

`a[i]` is not an operator function. As in C#, where it is an indexer, a type declares a member for it, the [subscript](04-declarations.md).

## 9.5 Invoke Operator

To be settled. .NET has no operator for calling an object like a function.

## 9.6 Comparison Operators

### Comparison via IComparable

To be settled. In .NET, `<` is an operator that a type declares, and `IComparable<T>` doesn't give it one.

A class `Version` that implements `IComparable<Version>` declares `CompareTo(other: Version?)`, because .NET gives the parameter the type `T?`. For a struct, that is the type itself, without a `?`.

### Equality Operators

Two values of a Silk struct are equal if their properties are. A struct can define this itself by overriding `Equals`. It then overrides `GetHashCode` too, because equal values need equal hash codes:

```silk
struct Tag(let Name: String) {
    override func Equals(other: Any?): Bool = other is Tag && other.Name.ToLower() == Name.ToLower()
    override func GetHashCode(): Int = Name.ToLower().GetHashCode()
}

Tag("a") == Tag("A")     // true
```

For classes and the types of .NET, `==` calls `Equals` today, even if they declare a `==` of their own. This will [change](https://github.com/alexanderuv/silk-lang/issues/975): `==` will be the operator of the type if it has one, as .NET intends. For a class without one, .NET leaves the choice to the language, and Silk will compare references, as C# does.

`===` always compares references and can't be overloaded. [Section 5.3](05-expressions.md#53-operators) says which operands both take.

## 9.7 Augmented Assignment Operators

`a += b` means `a = a + b`, so a type with a `+` needs nothing more. A class that changes itself can define `+=`, and then nothing is assigned:

```silk
class Total(var Value: Int) {
    operator func+=(amount: Int) { Value += amount }
}
```

The same goes for `-=`, `*=`, `/=` and `%=`.

## 9.8 Destructuring Declarations

Every struct can be taken apart, in a declaration and in a `for` loop ([6.2](06-statements.md#62-variable-declarations)):

```silk
struct Point(let X: Int, let Y: Int)

let (x, y) = Point(1, 2)
```

How another type supports this is to be settled. C# looks for a method `Deconstruct`.

## 9.9 .NET Interoperability

Operators become those of .NET, such as `op_Addition`, and subscripts become indexers. So C# code can use them like its own.
