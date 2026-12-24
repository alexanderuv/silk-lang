# Appendix A: Operator Precedence

This appendix provides the complete operator precedence table for Silk, from highest to lowest precedence.

## Precedence Table

| Level | Category | Operators | Associativity | Notes |
|-------|----------|-----------|---------------|-------|
| 16 | Postfix | `++` `--` | Left | Postfix increment/decrement |
| 16 | Postfix | `!!` | Left | Not-null assertion |
| 16 | Member access | `.` `?.` | Left | Member, safe call |
| 16 | Call/Index | `()` `[]` `?[]` | Left | Function call, indexing, safe index |
| 15 | (reserved) | | | |
| 14 | Prefix | `+` `-` `!` | Right | Unary plus, minus, not |
| 14 | Prefix | `++` `--` | Right | Prefix increment/decrement |
| 13 | Type cast | `as` `as?` | Left | Unsafe and safe cast |
| 12 | Multiplicative | `*` `/` `%` | Left | Multiply, divide, remainder |
| 11 | Additive | `+` `-` | Left | Add, subtract |
| 10 | Range | `...` `..<` | Left | Inclusive, exclusive range |
| 9 | Null coalescing | `??` | Right | Left side, or the right side when the left is null |
| 8 | Infix | `in` `!in` | Left | Containment check |
| 8 | Infix | names of user-defined infix functions | Left | Infix function call |
| 7 | Type check | `is` `!is` | Left | Type checking |
| 6 | Comparison | `<` `>` `<=` `>=` | Left | Relational operators |
| 5 | Equality | `==` `!=` `===` `!==` | Left | Structural, referential |
| 4 | Conjunction | `&&` | Left | Logical AND |
| 3 | Disjunction | `\|\|` | Left | Logical OR |
| 2 | Ternary | `? :` | Right | Conditional value |
| 1 | Assignment | `=` `+=` `-=` `*=` `/=` `%=` | None | Statements, not expressions ([rule 6.9.1](06-statements.md)), so `a = b = c` is an error |

## Detailed Descriptions

### Level 16: Postfix and Member Access (Highest)

These operators bind most tightly:

```silk
a.b.c           // ((a.b).c)
a?.b?.c         // ((a?.b)?.c)
a[i][j]         // ((a[i])[j])
a!!.b           // ((a!!).b)
a++             // Evaluated after using value
```

### Level 14: Prefix Unary

```silk
-a              // Negation
!flag           // Logical not
++count         // Pre-increment
```

### Level 13: Type Cast

```silk
value as String      // Unsafe cast
value as? String     // Safe cast (returns null on failure)
```

### Level 12: Multiplicative

```silk
a * b / c       // ((a * b) / c)
a % b           // Remainder
```

### Level 11: Additive

```silk
a + b - c       // ((a + b) - c)
```

### Level 10: Range

```silk
1...10          // Inclusive range (1, 2, 3, ..., 10)
1..<10          // Exclusive end (1, 2, 3, ..., 9)
```

### Level 9: Null Coalescing

```silk
a ?? b          // b only evaluated if a is null
x ?? return     // Early return if null
```

### Level 8: Infix

```silk
x in list       // Containment check
x !in list      // Negated containment
x in 1...10     // Range containment
a f b           // Call of a user-defined infix function f
```

### Level 7: Type Check (is)

```silk
value is String    // Type check
value !is String   // Negated type check
```

### Level 6: Comparison

```silk
a < b           // Less than
a >= b          // Greater or equal
```

### Level 5: Equality

```silk
a == b          // Structural equality (calls Equals)
a === b         // Referential equality (same object)
```

### Level 4: Logical AND

```silk
a && b          // Short-circuit: b only evaluated if a is true
```

### Level 3: Logical OR

```silk
a || b          // Short-circuit: b only evaluated if a is false
```

### Level 2: Ternary

```silk
c ? a : b       // Only the selected branch is evaluated
n <= 1 ? 1 : n * f(n - 1)   // (n <= 1) ? 1 : (n * f(n - 1))
```

### Level 1: Assignment (Lowest)

```silk
x = y           // Simple assignment
x += y          // Compound assignment
```

## Associativity

**Left-to-right (left associative):**
```silk
a - b - c       // Parsed as ((a - b) - c)
a / b / c       // Parsed as ((a / b) / c)
```

**Right-to-left (right associative):**
```silk
a ?? b ?? c     // Parsed as (a ?? (b ?? c))
a ? b : c ? d : e   // Parsed as (a ? b : (c ? d : e))
```

## Precedence Examples

```silk
// Multiplication before addition
1 + 2 * 3           // 1 + (2 * 3) = 7

// Range before containment
x in 1...10         // x in (1...10)

// Comparison before equality
a < b == c < d      // (a < b) == (c < d)

// AND before OR
a || b && c         // a || (b && c)

// Range before null coalescing
a ?? b...c          // a ?? (b...c)

// Containment before type check
x in list is Bool   // (x in list) is Bool

// Null coalescing before containment, comparison, equality and logic
a ?? b in r         // (a ?? b) in r
count ?? 0 > 5      // (count ?? 0) > 5
a ?? b == c         // (a ?? b) == c
a ?? b || c         // (a ?? b) || c

// Null coalescing before ternary, ternary before assignment
x = c ? y ?? z : w  // x = (c ? (y ?? z) : w)

// Safe call chains
a?.b?.c?.d          // ((((a)?.b)?.c)?.d)

// Member access with not-null assertion
a!!.b               // (a!!).b

// Complex expression
a + b * c < d && e || f ?? g
// Parsed as:
// (((a + (b * c)) < d) && e) || (f ?? g)
```

## Forcing Precedence

Use parentheses to override default precedence:

```silk
(1 + 2) * 3         // 9 instead of 7
(a || b) && c       // OR before AND
(a ?? b).Length     // Null coalescing before member access
```
