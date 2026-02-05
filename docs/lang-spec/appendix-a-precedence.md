# Appendix A: Operator Precedence

This appendix provides the complete operator precedence table for Silk, from highest to lowest precedence.

## Precedence Table

| Level | Category | Operators | Associativity | Notes |
|-------|----------|-----------|---------------|-------|
| 15 | Postfix | `++` `--` | Left | Postfix increment/decrement |
| 15 | Postfix | `!!` | Left | Not-null assertion |
| 15 | Member access | `.` `?.` | Left | Member, safe call |
| 15 | Call/Index | `()` `[]` | Left | Function call, indexing |
| 14 | (reserved) | | | |
| 13 | Prefix | `+` `-` `!` | Right | Unary plus, minus, not |
| 13 | Prefix | `++` `--` | Right | Prefix increment/decrement |
| 12 | Type cast | `as` `as?` | Left | Unsafe and safe cast |
| 11 | Multiplicative | `*` `/` `%` | Left | Multiply, divide, remainder |
| 10 | Additive | `+` `-` | Left | Add, subtract |
| 9 | Range | `...` `..<` | Left | Inclusive, exclusive range |
| 8 | Infix | `in` `!in` | Left | Containment check |
| 7 | Type check | `is` `!is` | Left | Type checking |
| 6 | Comparison | `<` `>` `<=` `>=` | Left | Relational operators |
| 5 | Equality | `==` `!=` `===` `!==` | Left | Structural, referential |
| 4 | Conjunction | `&&` | Left | Logical AND |
| 3 | Disjunction | `\|\|` | Left | Logical OR |
| 2 | Elvis | `?:` | Right | Null coalescing |
| 1 | Assignment | `=` `+=` `-=` `*=` `/=` `%=` | Right | Assignment operators |

## Detailed Descriptions

### Level 15: Postfix and Member Access (Highest)

These operators bind most tightly:

```silk
a.b.c           // ((a.b).c)
a?.b?.c         // ((a?.b)?.c)
a[i][j]         // ((a[i])[j])
a!!.b           // ((a!!).b)
a++             // Evaluated after using value
```

### Level 13: Prefix Unary

```silk
-a              // Negation
!flag           // Logical not
++count         // Pre-increment
```

### Level 12: Type Cast

```silk
value as String      // Unsafe cast
value as? String     // Safe cast (returns null on failure)
```

### Level 11: Multiplicative

```silk
a * b / c       // ((a * b) / c)
a % b           // Remainder
```

### Level 10: Additive

```silk
a + b - c       // ((a + b) - c)
```

### Level 9: Range

```silk
1...10          // Inclusive range (1, 2, 3, ..., 10)
1..<10          // Exclusive end (1, 2, 3, ..., 9)
```

### Level 8: Containment (in)

```silk
x in list       // Containment check
x !in list      // Negated containment
x in 1...10     // Range containment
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
a == b          // Structural equality (calls equals)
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

### Level 2: Elvis

```silk
a ?: b          // b only evaluated if a is null
x ?: return     // Early return if null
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
a = b = c       // Parsed as (a = (b = c))
a ?: b ?: c     // Parsed as (a ?: (b ?: c))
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

// Elvis before assignment
x = y ?: z          // x = (y ?: z)

// Safe call chains
a?.b?.c?.d          // ((((a)?.b)?.c)?.d)

// Member access with not-null assertion
a!!.b               // (a!!).b

// Complex expression
a + b * c < d && e || f ?: g
// Parsed as:
// ((a + (b * c)) < d) && e) || (f ?: g)
```

## Forcing Precedence

Use parentheses to override default precedence:

```silk
(1 + 2) * 3         // 9 instead of 7
(a || b) && c       // OR before AND
(a ?: b).Length     // Elvis before member access
```
