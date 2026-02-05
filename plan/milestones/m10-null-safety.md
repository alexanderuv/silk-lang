# Milestone 10: Null Safety

**Duration**: Weeks 19-20
**Status**: Not Started
**Dependencies**: M9 (Inheritance & Interfaces)

## Objectives

1. Implement nullable types (`Type?`)
2. Add safe call and elvis operators
3. Implement smart casts
4. Handle .NET interop with platform types

## Tasks

### Week 19: Nullable Types & Operators

- [ ] Implement nullable type syntax
  - [ ] Parse `Type?` as nullable
  - [ ] `NullableTypeSymbol` wrapping inner type
  - [ ] Null literal has type `Nothing?`
  - [ ] Non-null assertion with `!!`

- [ ] Implement type compatibility rules
  - [ ] `T` is subtype of `T?`
  - [ ] `T?` is NOT subtype of `T`
  - [ ] `Nothing?` is subtype of all nullable types

- [ ] Implement safe call operator (`?.`)
  - [ ] Parse `a?.b` syntax
  - [ ] Return `null` if receiver is null
  - [ ] Result type is nullable
  - [ ] Chain multiple: `a?.b?.c`

- [ ] Implement elvis operator (`?:`)
  - [ ] Parse `a ?: b` syntax
  - [ ] Return `b` if `a` is null
  - [ ] Type is common supertype of both sides
  - [ ] Short-circuit evaluation

- [ ] Implement not-null assertion (`!!`)
  - [ ] Parse `a!!` syntax
  - [ ] Throw if value is null
  - [ ] Result type is non-nullable

- [ ] Update binder for nullability
  - [ ] Track nullable vs non-null types
  - [ ] Error on nullable dereference
  - [ ] Error on assigning null to non-null

### Week 20: Smart Casts & Platform Types

- [ ] Implement flow analysis
  - [ ] Track known types per variable per code path
  - [ ] Update after null checks
  - [ ] Update after type checks (`is`)
  - [ ] Handle branches (if/when)

- [ ] Implement smart casts
  - [ ] After `if (x != null)` → x is non-null in then-branch
  - [ ] After `if (x == null) return` → x is non-null after
  - [ ] After `is` check → x has checked type
  - [ ] Invalidate on reassignment

- [ ] Smart cast limitations
  - [ ] Only for val (immutable)
  - [ ] Not for var (could change)
  - [ ] Not for properties (could have custom getter)
  - [ ] Mark when smart cast not applicable

- [ ] Implement platform types
  - [ ] .NET types without nullability → `Type!`
  - [ ] Flexible: can use as `Type` or `Type?`
  - [ ] Warning on unsafe usage
  - [ ] Read .NET nullability annotations

- [ ] Integrate with .NET nullability
  - [ ] `[NotNull]` → non-nullable
  - [ ] `[MaybeNull]` → nullable
  - [ ] Generic nullability annotations
  - [ ] Emit annotations on Silk types

- [ ] Update IL emitter
  - [ ] Emit null checks for `!!`
  - [ ] Emit short-circuit for `?.`
  - [ ] Emit nullability attributes

## Supported Syntax (This Milestone)

```kotlin
// Nullable types
fun process(name: String?) {
    // Error: name might be null
    // println(name.length)

    // Safe call - returns Int?
    val length: Int? = name?.length

    // Elvis - provides default
    val safeLength: Int = name?.length ?: 0

    // Not-null assertion - throws if null
    val forcedLength: Int = name!!.length

    // Null check enables smart cast
    if (name != null) {
        // name is String here (smart cast)
        println(name.length)
    }

    // Early return pattern
    if (name == null) return
    // name is String here
    println(name.uppercase())
}

// Safe call chains
fun getCity(person: Person?): String? {
    return person?.address?.city?.name
}

// Elvis with throw
fun requireName(name: String?): String {
    return name ?: throw IllegalArgumentException("Name required")
}

// When with smart casts
fun describe(obj: Any?): String {
    return when {
        obj == null -> "null"
        obj is String -> "String of length ${obj.length}"
        obj is Int -> "Int: $obj"
        else -> "Unknown"
    }
}

// Safe cast
fun asString(obj: Any): String? {
    return obj as? String  // null if cast fails
}

// Let for null handling
fun processNullable(value: String?) {
    value?.let {
        // 'it' is non-null String here
        println(it.uppercase())
    }
}

// Collection null safety
fun processItems(items: List<String>?) {
    items?.forEach { item ->
        println(item)
    }
}
```

## IL Emission

### Safe Call (`?.`)
```il
// name?.length
ldloc.0               // load name
dup
brtrue.s IL_NOTNULL
pop
ldc.i4.0              // or ldnull for reference types
br.s IL_END
IL_NOTNULL:
call instance int32 string::get_Length()
IL_END:
// result on stack (nullable)
```

### Elvis (`?:`)
```il
// name ?: "default"
ldloc.0               // load name
dup
brtrue.s IL_NOTNULL
pop
ldstr "default"
br.s IL_END
IL_NOTNULL:
// name already on stack
IL_END:
```

### Not-null assertion (`!!`)
```il
// name!!
ldloc.0               // load name
dup
brtrue.s IL_OK
ldstr "Value was null"
newobj instance void [System.Runtime]System.NullReferenceException::.ctor(string)
throw
IL_OK:
// non-null value on stack
```

## Smart Cast Rules

| Condition | Smart Cast |
|-----------|------------|
| `x != null` | `x` is non-nullable in then-branch |
| `x == null` | `x` is non-nullable after (if returns/throws) |
| `x is T` | `x` is `T` in then-branch |
| `x !is T` | `x` is `T` after (if returns/throws) |
| `x != null && x.foo` | `x` is non-nullable for `x.foo` |
| `x == null \|\| return` | `x` is non-nullable after |

## Platform Types

```kotlin
// Java/C# interop
val list = ArrayList<String>()  // ArrayList<String!>!

// Explicit handling
val item: String = list.get(0)   // OK, but might throw at runtime
val item: String? = list.get(0)  // OK, safe

// Warning on implicit platform type
fun test(): String {
    return list.get(0)  // Warning: platform type String!
}
```

## Acceptance Criteria

- [ ] Nullable types prevent null dereference
- [ ] Safe call returns null for null receiver
- [ ] Elvis provides fallback value
- [ ] Not-null assertion throws on null
- [ ] Smart casts narrow types after checks
- [ ] Platform types work with .NET libraries
- [ ] .NET nullability attributes respected

## Test Plan

```csharp
[Fact]
public void NullSafety_PreventsDereference()
{
    var source = @"
        fun test(s: String?) {
            println(s.length)
        }
    ";
    var result = Compile(source);
    Assert.Contains(result.Diagnostics, d => d.Code == "E0060");
}

[Fact]
public void SafeCall_ReturnsNullForNull()
{
    var source = @"
        fun test(s: String?): Int? = s?.length
        fun main() {
            println(test(null))
            println(test(""hello""))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("null\n5\n", output);
}

[Fact]
public void Elvis_ProvidesDefault()
{
    var source = @"
        fun test(s: String?): Int = s?.length ?: -1
        fun main() {
            println(test(null))
            println(test(""hi""))
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("-1\n2\n", output);
}

[Fact]
public void SmartCast_AfterNullCheck()
{
    var source = @"
        fun test(s: String?) {
            if (s == null) return
            println(s.length)  // s is String here
        }
        fun main() { test(""hello"") }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("5\n", output);
}

[Fact]
public void NotNull_ThrowsOnNull()
{
    var source = @"
        fun test(s: String?) {
            println(s!!.length)
        }
        fun main() { test(null) }
    ";
    Assert.Throws<NullReferenceException>(() => CompileAndRun(source));
}
```

## Error Messages

```
error[E0060]: Cannot call 'length' on nullable type 'String?'
  --> src/main.silk:3:15
   |
 3 |     println(s.length)
   |               ^^^^^^
   |
   = help: use safe call: s?.length
           or assert non-null: s!!.length
           or check for null first

error[E0061]: Cannot assign null to non-nullable type 'String'
  --> src/main.silk:2:16
   |
 2 |     val s: String = null
   |            ^^^^^^   ^^^^ null
   |
   = help: use nullable type: String?

warning[W0010]: Platform type 'String!' used implicitly
  --> src/main.silk:5:12
   |
 5 |     return list.get(0)
   |            ^^^^^^^^^^^
   |
   = help: add explicit type annotation: String or String?
```

## Deliverables

1. Nullable types (`T?`)
2. Safe call operator (`?.`)
3. Elvis operator (`?:`)
4. Not-null assertion (`!!`)
5. Smart casts after null/type checks
6. Platform types for .NET interop
7. .NET nullability annotation support

## Notes

- Smart cast state: use data flow analysis framework
- Platform types: flexible but emit warnings
- Consider `lateinit var` for deferred init (optional)
- `as?` returns null on failed cast (safe cast)
