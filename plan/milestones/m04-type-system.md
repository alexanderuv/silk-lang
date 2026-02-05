# Milestone 4: Primitive Types & Type Checking

**Duration**: Weeks 7-8
**Status**: Not Started
**Dependencies**: M3 (Minimal E2E)

## Objectives

1. Implement all primitive types
2. Build type checking infrastructure
3. Implement type inference for local variables
4. Add operator type checking

## Tasks

### Week 7: Type System Foundation

- [ ] Expand `TypeSymbol` hierarchy
  - [ ] `PrimitiveTypeSymbol` (Int, Long, Float, Double, Boolean, Char, String, Unit)
  - [ ] `AnyTypeSymbol` (top type)
  - [ ] `NothingTypeSymbol` (bottom type)
  - [ ] `ErrorTypeSymbol` (for recovery)

- [ ] Implement type representation
  - [ ] Type equality comparison
  - [ ] Type compatibility (subtyping)
  - [ ] Type display names

- [ ] Map to .NET types
  - [ ] Create type reference resolution
  - [ ] Int → System.Int32
  - [ ] Long → System.Int64
  - [ ] Float → System.Single
  - [ ] Double → System.Double
  - [ ] Boolean → System.Boolean
  - [ ] Char → System.Char
  - [ ] String → System.String
  - [ ] Unit → System.Void
  - [ ] Any → System.Object
  - [ ] Nothing → (special handling)

- [ ] Implement literal typing
  - [ ] Integer literals → Int (or Long if `L` suffix)
  - [ ] Float literals → Double (or Float if `f` suffix)
  - [ ] Boolean literals → Boolean
  - [ ] String literals → String
  - [ ] Char literals → Char
  - [ ] Null literal → Nothing

### Week 8: Type Checking & Inference

- [ ] Implement expression type checking
  - [ ] Binary operators (arithmetic, comparison, logical)
  - [ ] Unary operators
  - [ ] Function call return types
  - [ ] Member access (deferred to M5)

- [ ] Define operator rules
  - [ ] Arithmetic: numeric × numeric → numeric (promotion)
  - [ ] Comparison: comparable × comparable → Boolean
  - [ ] Equality: any × any → Boolean
  - [ ] Logical: Boolean × Boolean → Boolean
  - [ ] String concatenation: String + any → String

- [ ] Implement numeric promotion
  - [ ] Int + Long → Long
  - [ ] Int + Double → Double
  - [ ] Float + Double → Double
  - [ ] Emit conversion IL when needed

- [ ] Implement type inference
  - [ ] Infer from initializer: `val x = 42` → x: Int
  - [ ] Infer function return from body (single expression)
  - [ ] Require explicit type when ambiguous

- [ ] Implement type checking in binder
  - [ ] Check argument types vs parameter types
  - [ ] Check return type vs declared type
  - [ ] Check assignment compatibility
  - [ ] Generate type mismatch errors

- [ ] Update IL emitter for types
  - [ ] Emit correct IL for each primitive
  - [ ] Emit conversion instructions (conv.i8, conv.r8, etc.)
  - [ ] Emit correct method signatures

## Type Compatibility Rules

```
Int    <: Long  <: Float <: Double  (numeric promotion)
Char   <: Int   (character to integer)
T      <: T?    (nullable widening - future)
Nothing <: T    (bottom type)
T      <: Any   (top type)
```

## Operator Type Rules

| Operator | Left | Right | Result |
|----------|------|-------|--------|
| `+` `-` `*` `/` | Numeric | Numeric | Wider numeric |
| `%` | Int/Long | Int/Long | Same |
| `+` | String | Any | String |
| `<` `>` `<=` `>=` | Comparable | Comparable | Boolean |
| `==` `!=` | Any | Any | Boolean |
| `&&` `\|\|` | Boolean | Boolean | Boolean |
| `!` | Boolean | - | Boolean |
| `-` (unary) | Numeric | - | Same |

## Supported Syntax (This Milestone)

```kotlin
fun arithmetic(): Int {
    val a = 10
    val b = 20
    return a + b * 2
}

fun withTypes(): Double {
    val x: Int = 42
    val y: Double = 3.14
    return x + y  // Int promoted to Double
}

fun comparison(): Boolean {
    val a = 10
    val b = 20
    return a < b && b > 0
}

fun stringConcat(): String {
    val name = "World"
    val count = 42
    return "Hello, " + name + "! Count: " + count
}

fun main() {
    println(arithmetic())    // 50
    println(withTypes())     // 45.14
    println(comparison())    // true
    println(stringConcat())  // Hello, World! Count: 42
}
```

## Error Messages

```
error[E0010]: Type mismatch
  --> src/main.silk:3:12
   |
 3 |     val x: String = 42
   |            ^^^^^^   ^^ found Int
   |            |
   |            expected String

error[E0011]: Operator '+' cannot be applied to Boolean and Int
  --> src/main.silk:5:15
   |
 5 |     val x = true + 1
   |             ^^^^   ^ Int
   |             |
   |             Boolean

error[E0012]: Cannot infer type for 'x', please add explicit type annotation
  --> src/main.silk:2:5
   |
 2 |     val x
   |         ^
```

## Acceptance Criteria

- [ ] All primitive types work in declarations
- [ ] Arithmetic operators type-check correctly
- [ ] Numeric promotion works (Int + Double → Double)
- [ ] Type inference works for initialized variables
- [ ] Type mismatch produces clear error
- [ ] Generated IL uses correct types

## Test Plan

```csharp
[Fact]
public void TypeChecker_IntPlusDouble_ProducesDouble()
{
    var source = @"fun test(): Double { return 1 + 2.0 }";
    var bound = Bind(source);

    var returnExpr = GetReturnExpression(bound);
    Assert.Equal(TypeSymbol.Double, returnExpr.Type);
}

[Fact]
public void TypeChecker_TypeMismatch_ReportsError()
{
    var source = @"fun test(): String { return 42 }";
    var result = Compile(source);

    Assert.Contains(result.Diagnostics,
        d => d.Code == "E0010");
}

[Fact]
public void TypeChecker_Inference_InfersFromInitializer()
{
    var source = @"fun test() { val x = 42; val y: Int = x }";
    var result = Compile(source);

    Assert.True(result.Success);
}

[Fact]
public void Integration_NumericPromotion_EmitsConversion()
{
    var source = @"
        fun main() {
            val x: Int = 10
            val y: Double = 3.14
            println(x + y)
        }
    ";
    var output = CompileAndRun(source);
    Assert.Equal("13.14\n", output);
}
```

## IL Notes

Integer addition:
```il
ldloc.0      // load int
ldloc.1      // load int
add          // int + int
```

Mixed addition (Int + Double):
```il
ldloc.0      // load int
conv.r8      // convert to double
ldloc.1      // load double
add          // double + double
```

## Deliverables

1. Complete primitive type support
2. Type checking for all expressions
3. Type inference for local variables
4. Numeric promotion with IL conversions
5. Clear type error messages

## Notes

- Consider keeping type info on BoundExpression nodes
- `Nothing` is the return type of `throw` and infinite loops
- String concatenation may need `String.Concat` for efficiency
- Char literals use single quotes: `'a'`
