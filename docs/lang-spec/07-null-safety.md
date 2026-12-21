# Chapter 7: Null Safety

This chapter specifies Silk's null safety system, which prevents null pointer exceptions at compile time.

## 7.1 Nullable vs Non-Nullable Types

Every type in Silk exists in two variants:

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

> **Rule 7.2:** `T` is a subtype of `T?` (non-nullable is assignable to nullable).

> **Rule 7.3:** `T?` is NOT a subtype of `T` (nullable cannot be assigned to non-nullable without handling).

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
```

> **Rule 7.4:** `a?.b` has type `B?` where `B` is the type of `b`.

> **Rule 7.5:** If `a` is `null`, `a?.b` returns `null` without evaluating `b`.

### Elvis Operator (`?:`)

Provides a default value when the left operand is null:

```silk
let name: String = person?.Name ?: "Unknown"
let length: Int = text?.Length ?: 0
```

Elvis with throw:

```silk
let value = GetValue() ?: throw IllegalStateException("Value required")
```

Elvis with return:

```silk
func Process(input: String?) {
    let value = input ?: return
    // input is smart-cast to String here
    Print(value.Length)
}
```

> **Rule 7.6:** `a ?: b` has type that is the common supertype of non-null `A` and `B`.

> **Rule 7.7:** `b` is evaluated only if `a` is `null`.

### Not-Null Assertion Operator (`!!`)

Asserts that a value is not null, throwing `NullReferenceException` if it is:

```silk
let name: String = nullableName!!

// Throws NullReferenceException if nullableName is null
```

> **Rule 7.8:** `a!!` has type `T` where `a` has type `T?`.

> **Rule 7.9:** If `a` is `null`, `a!!` throws `NullReferenceException`.

**Warning:** Use `!!` sparingly. Prefer safe calls or null checks.

### Safe Cast Operator (`as?`)

Casts to a type, returning `null` if the cast fails:

```silk
let str: String? = value as? String

// Equivalent to:
let str: String? = if value is String { value } else { null }
```

> **Rule 7.10:** `a as? T` has type `T?`.

> **Rule 7.11:** If `a` is not of type `T`, `a as? T` returns `null` (doesn't throw).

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

if x == null || x.IsEmpty() {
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
    Result.Loading -> "Loading..."
}
```

### Smart Cast Rules

| Condition | Smart Cast |
|-----------|------------|
| `x != null` | `x` is non-nullable in then-branch |
| `x == null` | `x` is non-nullable after (if returns/throws) |
| `x is T` | `x` is `T` in then-branch |
| `x !is T` | `x` is `T` after (if returns/throws) |
| `x != null && expr` | `x` is non-nullable during `expr` evaluation |
| `x == null \|\| return` | `x` is non-nullable after |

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

> **Rule 7.12:** Smart casts apply to `let` local variables and parameters.

> **Rule 7.13:** Smart casts do NOT apply to `var` variables (could be modified).

> **Rule 7.14:** Smart casts do NOT apply to properties with custom getters (could return different values).

> **Rule 7.15:** Smart casts do NOT apply to open properties (could be overridden).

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
    Print(Uppercase())    // 'this' is non-null String
}

// Apply for configuration
person?.Apply {
    name = "Updated"
    age = 30
}
```

## 7.5 Platform Types

When calling .NET code that lacks nullability annotations, Silk uses *platform types*.

### Platform Type Notation

Platform types are written as `T!` in error messages (not valid syntax):

```silk
// .NET method: string GetName()  -- no nullability annotation
let name = obj.GetName()  // Type is String! (platform type)
```

### Platform Type Behavior

Platform types are flexible: they can be used as either nullable or non-nullable:

```silk
let netResult = dotNetObject.GetValue()  // Platform type

// Both are allowed:
let nonNull: String = netResult   // OK, but may throw at runtime
let nullable: String? = netResult // OK, safe
```

> **Rule 7.16:** Platform types can be assigned to both `T` and `T?` without error.

> **Rule 7.17:** Using a platform type as non-nullable may throw at runtime if the value is actually null.

### Reading .NET Nullability Annotations

Silk respects .NET nullability attributes:

| .NET Attribute | Silk Type |
|----------------|-----------|
| `[NotNull]` | Non-nullable `T` |
| `[MaybeNull]` | Nullable `T?` |
| `[AllowNull]` | Accepts nullable |
| None | Platform type `T!` |

### Warning on Platform Types

```
warning[W0010]: Platform type 'String!' used implicitly
  --> src/main.silk:5:12
   |
 5 |     return list.Get(0)
   |            ^^^^^^^^^^^
   |
   = help: add explicit type annotation: String or String?
```

## 7.6 Nullability in Collections

### Collections of Nullable Elements

```silk
let names: List<String?> = ["Alice", null, "Bob"]

for name in names {
    // name is String? here
    Print(name ?: "(unknown)")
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
func Process<T>(value: T?) {
    // T could be nullable or non-nullable
    // value is always nullable here
}

func ProcessNonNull<T : Any>(value: T) {
    // T is constrained to non-nullable
    // value is non-null
}
```

### Generic Constraints

```silk
func RequireNonNull<T : Any>(value: T?): T {
    return value ?: throw IllegalArgumentException("null value")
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

### Use Safe Calls and Elvis

```silk
// Good
let length = name?.Length ?: 0

// Avoid !! unless you're certain
let length = name!!.Length  // Can throw
```

### Early Return for Null Checks

```silk
func Process(input: String?): Result {
    let value = input ?: return Result.Error("Input required")
    // value is non-null here
    return Result.Success(value.Process())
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
