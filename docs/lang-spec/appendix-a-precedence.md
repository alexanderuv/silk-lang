# Appendix A: Operator Precedence

An operator that is higher in this table binds tighter. `*` is above `+`, so `1 + 2 * 3` is `1 + (2 * 3)`.

| Level | Operators | Meaning | Groups from the |
|-------|-----------|---------|-----------------|
| 16 | `.` `?.` `()` `[]` `?[]` `!!`, and `++` `--` after a value | Members, calls, elements | left |
| 14 | `+` `-` `!` `++` `--` before a value | Signs, not | right |
| 13 | `as` `as?` | Casts | left |
| 12 | `*` `/` `%` | | left |
| 11 | `+` `-` | | left |
| 10 | `...` `..<` | Ranges | left |
| 9 | `??` | Another value for null | right |
| 8 | `in` `!in`, and infix functions | Containment | left |
| 7 | `is` `!is` | Type tests | left |
| 6 | `<` `>` `<=` `>=` | | left |
| 5 | `==` `!=` `===` `!==` | Equality, same object | left |
| 4 | `&&` | | left |
| 3 | `\|\|` | | left |
| 2 | `? :` | Ternary | right |
| 1 | `=` `+=` `-=` `*=` `/=` `%=` | Assignment, a statement without a value | |

Not built yet: `in` outside a `for` and a `when` with a subject ([V14](https://github.com/alexanderuv/silk-lang/issues/15)), and infix functions ([V15](https://github.com/alexanderuv/silk-lang/issues/16)). Infix functions will also do what `&`, `|` and `<<` do in C#. Silk has no such operators.

## Differences from C#

Most operators are in the order of C#. These are not:

```silk
count ?? 0 > 5       // (count ?? 0) > 5     C#: count ?? (0 > 5)
0...n - 1            // 0...(n - 1)          C#: (0..n) - 1
total + x as Int     // total + (x as Int)   C#: (total + x) as int?
```

- **`??`** binds tighter than comparisons, `is`, `&&` and `||`. This will change: `count ?? 0 > 5` will be an error that asks for parentheses, because the reader can't see which order holds. Not built yet ([#988](https://github.com/alexanderuv/silk-lang/issues/988)).
- **Ranges** bind looser than arithmetic, as in Kotlin and Swift. A bound can then be a sum without parentheses.
- **`as`** binds tighter than arithmetic, as in Kotlin. C# has it on one level with `is` and the comparisons. In Silk, `is` has a level of its own above them.
