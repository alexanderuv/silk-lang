# Appendix B: Keywords

## Hard Keywords

These words are names only [in backticks](01-lexical-structure.md#escaped-identifiers), or after a dot:

```
abstract   as         break      catch      class      const
continue   do         else       enum       false      final
finally    for        func       get        if         import
in         init       interface  internal   is         let
local      mutating   namespace  null       object     open
operator   out        override   private    protected  public
ref        return     sealed     self       set        stackalloc
struct     subscript  super      throw      true       try
var        when       where      while
```

## Soft Keywords

These words are keywords only in one place, and ordinary names everywhere else:

| Keyword | Where | Meaning |
|---------|-------|---------|
| `by` | After a base type, or the type of a property | Delegation |
| `extension` | At the start of an extension | Adds members to a type |
| `field` | In the accessor of a property | The value that the property stores |
| `infix` | Before `func` | The function can be called as `a f b` |
| `it` | In a lambda without a parameter list | Its parameter |
| `vararg` | Before the name of a parameter | It takes any number of arguments |

Not built yet: `by` ([V16](https://github.com/alexanderuv/silk-lang/issues/17)), `extension` ([V13](https://github.com/alexanderuv/silk-lang/issues/14)), `infix` ([V15](https://github.com/alexanderuv/silk-lang/issues/16)), `it` ([V11](https://github.com/alexanderuv/silk-lang/issues/12)) and `vararg` ([V14](https://github.com/alexanderuv/silk-lang/issues/15)).

All other words are ordinary names, also `async`, `await` and `yield`.
