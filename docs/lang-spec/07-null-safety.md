# Chapter 7: Null Safety

A `String` is never `null`, and a `String?` may be and has to be checked before it is used. A missing check is an error, where C# only warns about reference types. This chapter is about when a check counts, what Silk assumes about values from .NET, and where it differs from C#.

## 7.1 Nullable vs Non-Nullable Types

```silk
let name: String = "Alice"
let nickname: String? = null
let error: String = null      // ERROR: only a nullable type can hold null
nickname.Length               // ERROR: it may be null
```

A `T` converts to a `T?`, but not the other way around. An `Int?` works like a `String?`. `Unit` and `Nothing` have no nullable type.

A nullable value has no members of its own, not even `ToString()` or those of .NET's `Nullable<T>`: write `n != null` and `n!!` instead of `n.HasValue` and `n.Value`.

### Where Null Still Gets In

Silk trusts what .NET code says about null, and a function doesn't check its arguments ([10.6](10-interoperability.md#emitting-nullability)). So a value whose type has no `?` can still be null:

- **.NET code breaks its promise.** A member returns null although its annotations say that it doesn't, or a method such as `System.Array.Clear(words)` puts nulls into an `Array<String>`.
- **A value is used before it is complete.** .NET can create a struct with [every field zero](04-declarations.md#recursion-zero-values-and-readonly), and code can read a property [before its initializer has run](04-declarations.md#calling-the-base-constructor).
- **A struct is replaced while one of its members runs.** Smart casts in a member that is not `mutating` assume that this doesn't happen.

## 7.2 Null Safety Operators

### Safe Call Operator (`?.`)

`person?.Name` and `list?[0]` are `null` if the value before the `?` is, and the arguments are then not evaluated. A safe call can also be [assigned to](06-statements.md#63-assignments).

A chain needs its own `?.` at every step that may be null. In C#, the first one skips the rest of the chain.

```silk
let city = person?.Address?.City?.Name
let zip = person?.Address.Zip       // ERROR: person?.Address may be null
```

### Null Coalescing Operator (`??`)

The right side runs only when the left one is null. It can also leave:

```silk
let length: Int = text?.Length ?? 0
let value = GetValue() ?? throw InvalidOperationException("Value required")
let line = input ?? return          // 'input' is a String from here on, too
```

The two sides get a common type as the branches of an `if` do ([5.4](05-expressions.md#if-expression)). The result may be null only if the right side may be.

Beside a `String`, a value of any other type becomes its [text](03-types.md#38-conversion-to-string), because programs often need `"Age: ${age ?? "unknown"}"`. Null never becomes the text `null`. A conditional doesn't do this: `c ? 1 : "x"` is an error.

```silk
func Show(age: Int?, name: String?) {
    let label = age ?? "unknown"         // String
    let either = name ?? age             // String?, null when both are
    let value: Any = age ?? "unknown"    // an Int or a String, because an Any is expected
}
```

### Not-Null Assertion Operator (`!!`)

`name!!` is a `String`, and throws a `NullReferenceException` for null. The `!` of C# checks nothing. Prefer a check or `??`.

### Safe Cast Operator (`as?`)

`value as? String` is a `String?`. It is `null` where `value as String` would throw, so it is the `as` of C#.

### Null Operators on Non-Null Values

`?.`, `??`, `!!` and a comparison with `null` are a warning on a value that is never null, also after a smart cast. They keep their meaning: for a `name` of type `String`, `name?.Length` is still an `Int?`.

## 7.3 Smart Casts

After a test, a value has the type that the test proves. After a type test, C# needs a second variable for that, as in `value is string s`:

```silk
func Describe(value: Any?): String {
    if value == null { return "nothing" }
    if value is String && value.Length > 5 { return "a long text" }    // a String after the '&&'
    return when {
        value is Int -> "the number before ${value + 1}"               // an Int
        else -> value.ToString()                                       // an Any
    }
}
```

### Smart Cast Rules

| Test | What it proves |
|------|----------------|
| `x != null`, `x is T` | Where it is true, `x` is not null, or is a `T` |
| `x == null`, `x !is T` | The same where it is false: in the `else` branch, or after `if x == null { return }` |
| `x == v`, for a `v` that is never null | Where it is true, `x` is not null |
| `x!!`, `x as T`, `x ?? return` | `x` is not null, or is a `T`, in everything that runs after it |
| `String.IsNullOrEmpty(x)` and other .NET methods | What their [annotations](10-interoperability.md#reading-net-nullability-annotations) say |

Tests can be combined with `!`, `&&` and `||`, and the conditions of a `when` with a subject are tests of the subject. A test counts wherever code can only run once it has proved something. That is the same idea as for a local that has to be [assigned before it is read](06-statements.md#62-variable-declarations).

A test that is stored in a variable proves nothing. Neither does `a?.B != null` about `a`, unlike in C#.

Tests add up. After `v is Shape && v is Named`, `v` has the members of both, and if both have the same one, that of the type tested last with `is` is used. Where several paths meet, only what each of them proves is left, and no common base type is looked for: after `v is Square || v is Circle`, `v` is only known not to be null.

### Smart Cast Limitations

Smart casts are only for values that can't change between the test and the use: `let` locals, parameters, `self`, and stored `let` properties, at the top level or reached through such a value, as in `person.Address.City`. So they are not for:

- **A `var`,** neither a local nor a property, even if nothing assigns it again. C# follows the assignments instead.
- **A property that code may compute.** It has a custom getter, is `open`, `abstract` or `override`, or is declared in an interface. Each read could give another value.
- **A property of another assembly.**
- **A property of a struct that can be replaced meanwhile,** because a `mutating` member can assign `self`. That is so inside such a member, while the struct is created, and for a struct held as an interface or `Any` if a `mutating` member implements one of an interface.

A copy in a `let` always works, and the error says so:

```silk
class Example(var Name: String?) {
    func Test() {
        if Name != null { Print(Name.Length) }    // ERROR: 'Name' is a 'var'
        let name = Name
        if name != null { Print(name.Length) }
    }
}
```

What a `try` block proves doesn't hold in its `catch` and `finally` blocks, because the exception may have come before the test:

```silk
func Measure(text: String?): Int {
    try {
        if text == null { return 0 }
        Save(text)
    } catch {
        return text.Length    // ERROR: 'text' may be null
    }
    return text.Length        // every path to here has tested it
}
```

### Structs Held as Objects

A struct that is held as an interface or `Any` is in an object ([6.2](06-statements.md#62-variable-declarations)), and a test never changes which object a value is. The members that the value had before the test still run on that object. What only the struct has runs on a copy, so a `mutating` member of that kind is an error, because its change would be lost.

```silk
interface Counted { func Inc() }

struct Counter(var N: Int) : Counted {
    override mutating func Inc() { N += 1 }
    mutating func Clear() { N = 0 }
}

func Use(c: Counted) {
    if c is Counter {
        c.Inc()         // changes the object, as without the test
        c.Clear()       // ERROR: only Counter has it
        var copy = c    // a Counter of its own
        copy.Clear()
    }
}
```

## 7.4 Nullable Type Operations

Not built yet ([V14](https://github.com/alexanderuv/silk-lang/issues/15)). After a `?.`, a function such as `Let` runs a block only for a value that is not null. `FilterNotNull` leaves the nulls out of a list:

```silk
name?.Let { Print(it.ToUpper()) }                      // 'it' is a String
let present: List<String> = names.FilterNotNull()      // 'names' is a List<String?>
```

## 7.5 .NET Values Without Annotations

C# records in metadata which references may be null, and Silk reads that ([10.6](10-interoperability.md#106-nullability-interop)). Code compiled without nullable reference types says nothing about it. Silk then assumes that a reference may be null:

```silk
// C# without annotations: static string Find(string key)
let title = Legacy.Find("title")    // String?
title.Length                        // ERROR: it may be null
Legacy.Find(null)                   // allowed
```

C# takes such a value without a warning, so a null shows up later, far from where it came from. In Silk, the program has to say where it rules null out. A function around the member does that once for the whole program:

```silk
func FindTitle(key: String): String = Legacy.Find(key) ?? "Untitled"
```

Nearly all members of .NET's own libraries have annotations. One that people meet without any is `System.Collections.IEnumerator.Current`, which is an `Any?`.

## 7.6 Nullability in Collections

A `List<String?>` can hold nulls, and a `List<String>?` can itself be null. Such types can't be written yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)), but .NET members already return arrays of both kinds ([10.6](10-interoperability.md#nullability-of-array-elements)).

## 7.7 Nullability and Generics

Not built yet ([V10](https://github.com/alexanderuv/silk-lang/issues/11)). `T?` needs a `T` that is a [reference type](08-generics.md#reference-type-constraint):

```silk
func Require<T : AnyObject>(value: T?): T = value ?? throw ArgumentException("null value")
```
