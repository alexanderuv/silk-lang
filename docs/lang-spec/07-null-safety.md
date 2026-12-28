# Chapter 7: Null Safety

This chapter specifies Silk's null safety system, which prevents null pointer exceptions at compile time.

## 7.1 Nullable vs Non-Nullable Types

Every type except `Unit`, `Nothing` and some type parameters ([rule 8.4.2](08-generics.md#reference-type-constraint)) exists in two variants:

| Type | Description | Can hold null |
|------|-------------|---------------|
| `T` | Non-nullable | No |
| `T?` | Nullable | Yes |

```silk
let name: String = "Alice"     // Cannot be null
let nickname: String? = null   // Can be null

// Compile error:
// let error: String = null    // Non-nullable cannot hold null
```

> **Rule 7.1:** Non-nullable types cannot hold the value `null`.

In a few cases a value of a non-nullable type can still be `null` at run time:

- a property of a struct that .NET creates with every field zero ([rule 4.4.12](04-declarations.md#recursion-zero-values-and-readonly))
- a property that is read before its initializer has run ([rule 4.7.4](04-declarations.md#calling-the-base-constructor) and [rule 4.22.7](04-declarations.md#top-level-properties))
- a value of a .NET member that returns null although its annotations say that it does not
- a value that a .NET method says is not null after a call ([rule 10.1.1](10-interoperability.md#reading-net-nullability-annotations)), where an override in Silk runs that does not keep that promise
- a property in Silk that overrides or implements a .NET property with `[AllowNull]`, when null is assigned through the .NET type ([rule 10.1.1](10-interoperability.md#reading-net-nullability-annotations))
- an element of an array that .NET code writes a null into. It can when the array was passed or assigned to a .NET member, also as an `Array<T?>` ([rule 10.1.4](10-interoperability.md#nullability-of-array-elements)), because it is the same array: `System.Array.Clear(words)`. It also can through the members of the array itself, as with `words.SetValue(null, 0)`, and through an interface that the array was converted to, as with `(words as IList)[0] = null`.
- an element of an array from .NET that has null elements although its annotations say that it does not
- a property of an object that .NET creates without running a constructor, as `RuntimeHelpers.GetUninitializedObject` does
- an argument from a .NET caller that ignores the annotations ([rule 10.1.2](10-interoperability.md#emitting-nullability))
- a smart-cast property of a struct that is replaced while one of its members runs (rule 7.12)
- a value that only the arguments of a safe call test, or a local that only they assign, where the call does not run because its receiver is `null` in one of these cases, or its value is `null` although a .NET method that it is passed to says otherwise ([rule 6.7.1](06-statements.md#var-declarations-mutable-binding))
- a value that a comparison narrows because it equals another one, where that one is `null` in one of these cases although its type has no `?` ([rule 7.12.1](#smart-cast-rules))

> **Rule 7.2:** `T` is a subtype of `T?` (non-nullable is assignable to nullable).

> **Rule 7.3:** `T?` is NOT a subtype of `T` (nullable cannot be assigned to non-nullable without handling).

> **Rule 7.3.1:** A nullable value has no members of its own, not even those of `Any`: use `?.`, `!!` or a check for `null`. The members of .NET's `Nullable<T>`, such as `HasValue` and `Value`, cannot be used. If the member itself makes the use an error on a value that is not null too, the error says that, because no check for `null` would help: the type does not have the member, or it is static, a type, not accessible or not yet supported, or it cannot be read, assigned or called as it is there. The same goes for an element, `a[i]`. For `n.Value` it adds that `n!!` gets the value.

## 7.2 Null Safety Operators

### Safe Call Operator (`?.`)

Returns `null` if the receiver is null, otherwise calls the member:

```silk
let name: String? = person?.Name

// Equivalent to:
let name: String? = if person != null { person.Name } else { null }
```

Chaining safe calls:

```silk
let city: String? = person?.Address?.City?.Name

let city = person?.Address.City   // error: person?.Address may be null
```

> **Rule 7.4:** `a?.b` has type `B?` where `B` is the type of `b`, or `B` when that is already nullable. If `b` is a call that returns `Unit` or `Nothing`, `a?.b` has type `Unit`. The rest of a chain is not skipped: `a?.b.c` is an error, because `a?.b` is nullable. Write `a?.b?.c`.

> **Rule 7.5:** `a` is evaluated once. If it is `null`, `a?.b` is `null`, and the arguments of `b` are not evaluated.

`a?[i]` reads an element in the same way: it is `null` when `a` is null, and `i` is then not evaluated. A safe call can also be assigned to, as in `person?.Age = 30` ([rule 6.9.3.1](06-statements.md#compound-assignment)).

### Null Coalescing Operator (`??`)

Provides a default value when the left operand is null:

```silk
let name: String = person?.Name ?? "Unknown"
let length: Int = text?.Length ?? 0
```

With `throw`:

```silk
let value = GetValue() ?? throw InvalidOperationException("Value required")
```

With `return`:

```silk
func Process(input: String?) {
    let value = input ?? return
    // value is a String, and input is smart-cast to String here
    Print(value.Length)
}
```

> **Rule 7.6:** Except where rule 7.6.1 applies, the type of `a ?? b` is found as for the branches of an `if` ([rule 5.9.2](05-expressions.md#if-expression)), from the non-nullable type of `a` and the type of `b`. It is nullable only if `b` is. An expected type applies to both operands, and `b` may have type `Nothing`.

> **Rule 7.6.1:** When one operand is a `String` or `String?` and the other a value of any other type, the other one is converted to its text form ([3.8](03-types.md#38-conversion-to-string)), and `a ?? b` is a `String`, or a `String?` if `b` may be null.
>
> - Null does not become the text `null`: when both operands are null, so is the result. An operand is converted only when it is the one that is chosen.
> - An expected type other than `String` and `String?` applies to the operands as they are: after `let x: Any = age ?? "unknown"`, `x` holds an `Int` or a `String`, and `let d: Double = age ?? "unknown"` is an error. The argument of `Print` keeps its operands too ([rule 3.12.3](03-types.md#38-conversion-to-string)).
> - A call converts an operand only when no overload accepts the operands as they are: with `Show(Any)` and `Show(String)`, `Show(age ?? "unknown")` calls `Show(Any)`.
> - Only `??` converts its operands. `c ? 1 : "x"` is still an error ([rule 5.9.2](05-expressions.md#if-expression)).

```silk
func Describe(age: Int?, name: String?, any: Any?) {
    Print("Age: ${age ?? "unknown"}")
    let label = age ?? "unknown"    // String
    let either = name ?? age        // String?
    let text = any ?? "none"        // String
}
```

> **Rule 7.7:** `b` is evaluated only if `a` is `null`.

### Not-Null Assertion Operator (`!!`)

Asserts that a value is not null, throwing `NullReferenceException` if it is:

```silk
let name: String = nullableName!!

// Throws NullReferenceException if nullableName is null
```

> **Rule 7.8:** `a!!` has type `T` where `a` has type `T?`.

> **Rule 7.9:** If `a` is `null`, `a!!` throws `System.NullReferenceException` with the message `A value expected to be non-null was null.`

**Warning:** Use `!!` sparingly. Prefer safe calls or null checks.

### Safe Cast Operator (`as?`)

Casts to a type, returning `null` if the cast fails:

```silk
let str: String? = value as? String

// Equivalent to:
let str: String? = if value is String { value } else { null }
```

> **Rule 7.10:** `a as? T` has type `T?`. `a as? T?` has the same type.

> **Rule 7.11:** If `a` is not of type `T`, `a as? T` returns `null` (doesn't throw).

### Null Operators on Non-Null Values

> **Rule 7.11.1:** Using `?.`, `?[`, `??` or `!!` on a value whose type is not nullable, or comparing it with `null`, is a warning. The type is the one after smart casts. The operator keeps its usual meaning.

```silk
let name: String = "Ann"
let length = name?.Length    // warning: name is never null
```

## 7.3 Smart Casts

Silk automatically narrows (smart casts) types based on control flow analysis.

### After Null Checks

```silk
func Process(name: String?) {
    if name != null {
        // name is smart-cast to String here
        Print(name.Length)
    }
}
```

A comparison with a value that can't be null does the same where it is true:

```silk
func Kind(op: String?): Int {
    if op != "+" && op != "-" { return 0 }
    // op is smart-cast to String after this point
    return op.Length
}
```

### After Type Checks

```silk
func Describe(value: Any) {
    if value is String {
        // value is smart-cast to String here
        Print("String of length ${value.Length}")
    }
}
```

### Early Return Pattern

```silk
func Process(input: String?) {
    if input == null { return }
    // input is smart-cast to String after this point
    Print(input.ToUpper())
}
```

### With Logical Operators

```silk
if x != null && x.Length > 5 {
    // x is String in the condition after &&
}

if x == null || x.Length == 0 {
    // x is String? here (might be null)
} else {
    // x is String here (not null and not empty)
}
```

### In When Expressions

```silk
func Process(value: Any?) = when {
    value == null -> "null"
    value is String -> "String: ${value.ToUpper()}"  // Smart cast
    value is Int -> "Int: ${value + 1}"              // Smart cast
    else -> "Unknown"
}

func ProcessSealed(result: Result<String>) = when result {
    is Result.Success -> result.Value.ToUpper()      // Smart cast
    is Result.Error -> "Error: ${result.Message}"      // Smart cast
    is Result.Loading -> "Loading..."
}
```

### Smart Cast Rules

| Condition | Smart Cast |
|-----------|------------|
| `x != null` | `x` is non-nullable in then-branch |
| `x == null` | `x` is non-nullable in else-branch, and after (if returns/throws) |
| `x == v`, with a `v` that can't be null | `x` is non-nullable in then-branch |
| `x != v`, with a `v` that can't be null | `x` is non-nullable in else-branch, and after (if returns/throws) |
| `x is T` | `x` is `T` in then-branch |
| `x !is T` | `x` is `T` in else-branch, and after (if returns/throws) |
| `x != null && expr` | `x` is non-nullable during `expr` evaluation |
| `x == null \|\| expr` | `x` is non-nullable during `expr` evaluation |
| `x ?? return` | `x` is non-nullable after |
| `x!!` | `x` is non-nullable after |
| `x as T` | `x` is `T` after |

### Smart Cast Limitations

Smart casts only apply to values that cannot change between the check and the use:

```silk
class Example {
    var Name: String? = null

    func Test() {
        if Name != null {
            // Cannot smart cast: 'Name' is a mutable property
            // that could have been changed by another thread
            Print(Name?.Length)  // Must use safe call
        }

        // Instead, capture in local let:
        let localName = Name
        if localName != null {
            Print(localName.Length)  // Smart cast works
        }
    }
}
```

> **Rule 7.12:** Smart casts apply to values that cannot change:
>
> - `let` locals, parameters that are not `ref`, and loop variables
> - `self`, except in a `mutating` member, an initializer block or a constructor of a struct. In other members of a struct, this assumes that the variable holding the struct is not replaced while the member runs. If it is, for example by an assignment to the array element the method was called on, a smart-cast property can be null or have another type.
> - stored `let` properties. The property must have no custom getter, must not be delegated, `open`, `abstract`, `override` or declared in an interface, must be declared in the same assembly, and must be reached through a value that smart casts apply to, as in `person.Address.City`. One at the top level belongs to no value. A struct is held as an object where a test narrows a value of a reference type, such as an interface or `Any`, to it. If it can be replaced there, neither its properties nor those that are reached through them, as in `r.Inner.Name`, are smart-cast. It can be if it has a `mutating` method that implements one of an interface, or a property or subscript with a `mutating` setter that has a body and implements a setter of an interface. These may assign `self` ([rule 4.4.4](04-declarations.md#replacing-a-whole-struct)), and whether they do makes no difference. The value itself is smart-cast, and so are the properties of a copy, as in `let b = r`. A property of an object that is still being created can be smart-cast before it is assigned, when `self` got out of the constructor, for example because that of the base class stored it. Its value then changes from null to the assigned one, which can have another type than the one that was tested.

> **Rule 7.12.1:** A test of `x` is one of these, and tests can be combined with `!`, `&&`, `||` and parentheses:
>
> - `x == null` or `x != null`, in either order and also with `===` and `!==`
> - `x == v` or `x != v`, in either order and also with `===` and `!==`, where the type of `v`, after smart casts, has no `?`. Where the two are equal, `x` is not null, and where they are not, nothing is proved. `v` can be any expression. The test proves no type of `v`: with `x: Any?`, `x == "a"` narrows `x` to `Any`. This holds for every `Equals`, because null equals only null, and no `Equals` is called for it ([rule 5.5.4](05-expressions.md#equality-operators-precedence-5)). A `v` whose type is a type parameter with a nullable bound may be null ([rule 8.2.1](08-generics.md#upper-bound-constraints)), so the comparison counts only where a test has ruled that out. A value condition of a `when` with a subject is such a comparison of the subject and the value, so the entry `"a", "b" ->` narrows the subject, and `"a", null ->` doesn't.
> - `x is T` or `x !is T`. Where `x is T?` is false, `x` is not null.
> - a call described in [rule 10.1.1](10-interoperability.md#reading-net-nullability-annotations)
>
> `x` is narrowed wherever every path that reaches the code has passed a test that proves the narrower type: in the right operand of `&&` and `||`, in the branches of `if`, ternaries and `when`, in later `when` entries, in loop bodies, and after a branch or loop where every other path ends in an expression of type `Nothing` (`return`, `break`, `continue`, `throw`, or a call of a function that returns `Nothing`) or in a loop that never exits. The literals `true` and `false`, as a condition or an operand of `!`, `&&` or `||` in one, never have the other value ([rule 6.7.1](06-statements.md#var-declarations-mutable-binding)), so no path needs the test there: `x` is not null where `x == null && true` is false, and what a test, a jump or `x!!` proves in the body of an `if true` holds after it too. Only the literals themselves count, not `true == true`, `true as Bool`, `true!!`, or a conditional with literals as its branches.
>
> A test proves the type that it names, and that is all that counts where several paths meet: no common base type is looked for. With `x: Any?`, `x is Shape || x is Square` narrows `x` to `Shape`, but `x is Square || x is Circle` only to `Any`, because both tests prove that `x` is not null.
>
> `x!!`, `x as T`, and `x ?? e` with `e` of type `Nothing` narrow `x` in everything that runs after them, also later in the same expression. A property that is reached through `x!!` or `x as T` is that of `x`: `x!!.Nick != null` narrows `x.Nick`. A call that proves its argument whatever it returns narrows it in the same way ([rule 10.1.1](10-interoperability.md#reading-net-nullability-annotations)). The arguments of a safe call may not run. What they prove holds where [rule 6.7.1](06-statements.md#var-declarations-mutable-binding) counts what they assign: in the rest of the chain, after `a?.F(x!!) ?? return`, where `a?.F(x!!) != null` is true, where a .NET method says that its argument `a?.F(x!!)` is not null, and after a call on a receiver that is never null, but not after `a?.F(x!!)` alone. Such a condition is combined with others as a test is. Nothing else narrows: `a?.B != null` and `a?.B == v` do not narrow `a`, and neither does a test whose result is stored in a variable or compared, as in `(x != null) == true`, or that is a branch of a conditional used as a condition, as in `if c ? x != null : false`.
>
> While an object is created, what is proved holds inside one property initializer or one `init` block, and from the call in the header of an `init(...)` into its body, but not from one initializer or `init` block, or from the header of the class, into another: with `class P(name: String?)`, each initializer that needs it writes `name!!`.

> **Rule 7.12.2:** Several tests add up: the value converts to every type proved for it and has the members of all of them. Where two of the types offer the same member, the type tested last with `is` is used, then the declared type, and then those that only `x as T` proves, so an `as` changes no member that `x` had before, unless `T` derives from the type that `x` had. Where several paths meet, a test on only one of them does not count as the last. The inferred type of the value, as in `let y = x`, is the first type in this order that none of the others derives from, and its members come before those of the other types. With `v: Any`, `let y = v` is a `Named` after `v is Shape && v is Named`, and a `Square` after `v is Square && v is Shape` if `Square` derives from `Shape`.
>
> - A method that does not take the arguments gives way to one of the next type that does. An overload that takes the value as one of its types is chosen in the same order ([rule 4.17.2](04-declarations.md#overload-resolution)).
> - `==` and `===` also take what they would take for another of the types, but not for one that the inferred type derives from: a value declared as an `Animal` that is known to be a `Dog` cannot be compared with a `Cat`.
> - A test proves nothing more for a struct in a variable of its own type, which would have to be boxed.
> - A test never changes which object a value is. With `c: Counted` and a struct `Counter`, after `c is Counter` a conversion of `c` to `Counted`, another interface or `Any` gives the object that `c` holds, also in a branch of a conditional or an operand of `??`, and that object gives the text form of `c`. `===` and `!==` compare that object, wherever they can without the test.
> - What a value of a reference type can do before a test for a struct, it can do after it, with the same effect. A member of `Counter` that implements or overrides one of `Counted`, or of another reference type proved for `c`, runs on the object that `c` holds, as a call through that type does. That includes `mutating` members, getters, setters and indexers, and `ToString`, `Equals` and `GetHashCode`. So does every default member that `Counter` takes from an interface ([rule 4.4.1.2](04-declarations.md#structs-and-interfaces)).
> - Anything else uses `c` as the struct, which is a copy: a member that only `Counter` has, also one of a name that `Counted` has too but that does not implement it, `let k = c` and `c as Counter`. A `mutating` member that only `Counter` has is an error on `c`, because the change would be lost.
> - A test does change what the static type of the value decides: which member of a name, overload and parameter names are chosen, and `==` between numbers. With `1` in `a: Any` and `1L` in `b: Any`, `a == b` is `false`, and `true` once `a is Int` and `b is Long` are tested ([rule 5.5.4](05-expressions.md#equality-operators-precedence-5)).

```silk
struct Counter(var N: Int) : Counted {
    override mutating func Inc(): Int { N += 1; return N }
    mutating func Clear() { N = 0 }
}

func Use(c: Counted) {
    if c is Counter {
        c.Inc()               // changes the object, as without the test
        c.Clear()             // ERROR: only Counter has Clear, so it would change a copy
        var copy = c          // copies the struct out of the object
        copy.Clear()
    }
}
```

> **Rule 7.13:** Smart casts do NOT apply to `var` variables and properties, even when they are never reassigned.

> **Rule 7.14:** Smart casts do NOT apply to properties with custom getters (could return different values).

> **Rule 7.15:** Smart casts do NOT apply to properties that are `open`, `abstract` or `override`, or that an interface declares (another type may compute them).

> **Rule 7.15.1:** A smart cast from before a `try` holds in all its blocks and after it. One made inside the `try` block does not hold in a `catch` or `finally` block, because the exception may have come before the check. After the `try` it holds only if it holds at the end of every `try` and `catch` block that can complete. One that holds at the end of the `finally` block holds after the `try` too. The variable of a `catch` is smart-cast like a `let` local.

```silk
import System.IO.IOException

func Measure(text: String?): Int {
    try {
        if text == null {
            throw ArgumentNullException("text")
        }
        Log(text)
    } catch e: IOException {
        Print(text.Length)    // ERROR: the exception may have come before the check
        return -1
    }
    return text.Length        // the 'catch' does not get here
}
```

> **Rule 7.15.2:** Where a test would have made a use valid if smart casts applied to the value, the error of the use does not advise a check, but says at the test why they do not: `'person.Name' is not smart-cast because 'Name' is declared with 'var'; copy it into a 'let' local and check the copy`. In a property initializer, a default value and the arguments of another constructor, where no local can be declared, it ends after the reason. For a value that is reached through `?.` or `?[`, as in `person?.Name` and `person?.Address!!.City`, the reason is always `it is a safe call`, because a safe call is never smart-cast. An error of a conditional or a `??` has these notes for each branch, or right operand, that it may give, as if that value stood there alone.

## 7.4 Nullable Type Operations

### Let Function

`let` is useful for executing code only when a value is non-null:

```silk
let name: String? = GetName()

name?.Let {
    // 'it' is non-null String here
    Print(it.ToUpper())
}

// Equivalent to:
name?.Let { value ->
    Print(value.ToUpper())
}
```

### Also, Run, Apply

These scope functions are helpful with nullable types:

```silk
// Run block with non-null receiver
name?.Run {
    Print(ToUpper())      // 'self' is non-null String
}

// Apply for configuration
person?.Apply {
    Name = "Updated"
    Age = 30
}
```

## 7.5 .NET Values Without Annotations

C# records in metadata which references may be null, and Silk reads that: see [10.6](10-interoperability.md#106-nullability-interop). Code compiled without nullable reference types has no such annotations, so its `string` says nothing about null.

> **Rule 7.16:** A value of a .NET reference type without a nullability annotation may be null. A C# `string` without annotations is a `String?` as a return value, property, field, parameter and variable passed by reference. The same goes for the types inside a type: a `string[]` is an `Array<String?>?`, and a `List<string>` a `MutableList<String?>?`. The value of a constant says whether it is null, so a `const string` with a text is a `String`. There is no other kind of type for such values: every rule for `T?` applies, and a type inferred from one is `T?`.

```silk
// C# without annotations: static string Find(string key)
let title = Legacy.Find("title")        // String?
// title.Length                         // Error: 'title' may be null
Legacy.Find(null)                       // OK: the parameter is a String?
```

The C# declaration shows no `?`, so an error that such a value may be null also names the .NET member that says nothing about it. It does so for a value that comes straight from the member, or from a `let` without a written type that holds it.

Kotlin instead takes such a value from Java as either type and does not check it, so a null shows up later, far from where it came from. In Silk, the program says where it is ruled out:

- `??` gives another value: `Legacy.Find("title") ?? "Untitled"`.
- A check with an early exit, `if title == null { return }`, makes a `let` a `String` after it.
- `!!` says that the member never returns null, and throws there if it does.
- A function around the member declares the types once for the whole program:

```silk
func FindTitle(key: String): String = Legacy.Find(key) ?? "Untitled"
```

Nearly all members of .NET's own libraries have annotations. One that people meet without any is `System.Collections.IEnumerator.Current`, which is an `Any?`.

## 7.6 Nullability in Collections

### Collections of Nullable Elements

```silk
let names: List<String?> = ["Alice", null, "Bob"]

for name in names {
    // name is String? here
    Print(name ?? "(unknown)")
}
```

### Nullable Collections

```silk
let maybeList: List<String>? = GetList()

maybeList?.ForEach { item ->
    Print(item)
}
```

### Filter Nulls

```silk
let names: List<String?> = ["Alice", null, "Bob"]
let nonNullNames: List<String> = names.FilterNotNull()
```

## 7.7 Nullability and Generics

### Nullable Type Parameters

```silk
func Process<T : AnyObject>(value: T?) {
    // value may be null
}

func ProcessNonNull<T : Any>(value: T) {
    // T is constrained to non-nullable
    // value is non-null
}
```

`T?` needs a `T` that is a reference type ([rule 8.4.2](08-generics.md#reference-type-constraint)).

### Generic Constraints

```silk
func RequireNonNull<T : AnyObject>(value: T?): T {
    return value ?? throw ArgumentException("null value")
}
```

## 7.8 Best Practices

### Prefer Non-Nullable Types

```silk
// Preferred
class User(let Name: String)

// Only use nullable when necessary
class User(let Name: String, let Nickname: String?)
```

### Use Safe Calls and `??`

```silk
// Good
let length = name?.Length ?? 0

// Avoid !! unless you're certain
let length = name!!.Length  // Can throw
```

### Early Return for Null Checks

```silk
func Process(input: String?): Result<String> {
    let value = input ?? return Result.Error("Input required")
    // value is non-null here
    return Result.Success(value.ToUpper())
}
```

### Let for Nullable Transformation

```silk
let result = nullableValue?.Let { Transform(it) }
```

## 7.9 Type Hierarchy with Nullability

```
            Any?
           /    \
        Any      Nothing?
       /   \         |
  value   AnyObject  |
  types      |      null
       \     |      /
          Nothing
```

| Type | Description |
|------|-------------|
| `Any?` | Root of all types |
| `Any` | Root of non-nullable types |
| `AnyObject` | Root of non-nullable reference types |
| `Nothing?` | Type of `null` literal, subtype of all nullable types |
| `Nothing` | Bottom type, subtype of all types |
