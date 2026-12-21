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
| 9 | Infix | `in` `!in` | Left | Containment check |
| 8 | Type check | `is` `!is` | Left | Type checking |
| 7 | Comparison | `<` `>` `<=` `>=` | Left | Relational operators |
| 6 | Equality | `==` `!=` `===` `!==` | Left | Structural, referential |
| 5 | Conjunction | `&&` | Left | Logical AND |
| 4 | Disjunction | `\|\|` | Left | Logical OR |
| 3 | Elvis | `?:` | Right | Null coalescing |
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

### Level 9: Containment (in)

```silk
x in list       // Containment check
x !in list      // Negated containment
x in 1...10     // Range containment
```

### Level 8: Type Check (is)

```silk
value is String    // Type check
value !is String   // Negated type check
```

### Level 7: Comparison

```silk
a < b           // Less than
a >= b          // Greater or equal
```

### Level 6: Equality

```silk
a == b          // Structural equality (calls equals)
a === b         // Referential equality (same object)
```

### Level 5: Logical AND

```silk
a && b          // Short-circuit: b only evaluated if a is true
```

### Level 4: Logical OR

```silk
a || b          // Short-circuit: b only evaluated if a is false
```

### Level 3: Elvis

```silk
a ?: b          // b only evaluated if a is null
x ?: return     // Early return if null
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
a ?: b ?: c     // Parsed as (a ?: (b ?: c))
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

// Elvis before assignment
x = y ?: z          // x = (y ?: z)

// Elvis before ternary, ternary before assignment
x = c ? y ?: z : w  // x = (c ? (y ?: z) : w)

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
