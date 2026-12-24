# Appendix B: Keywords

This appendix lists all keywords in Silk, organized by category.

## Hard Keywords

Hard keywords are always reserved and cannot be used as identifiers without [escaping](#using-keywords-as-identifiers), except as member names after `.` or `?.` on the same line.

### Declaration Keywords

| Keyword | Description |
|---------|-------------|
| `class` | Declares a class (reference type) |
| `struct` | Declares a struct (value type) |
| `interface` | Declares an interface |
| `object` | Declares a singleton object |
| `func` | Declares a function |
| `let` | Declares an immutable variable or property |
| `var` | Declares a mutable variable or property |
| `enum` | Declares an enumeration |
| `subscript` | Declares indexed access (like array brackets) |
| `namespace` | Declares the namespace |
| `import` | Imports a type, or the types of a namespace |

### Class Modifier Keywords

| Keyword | Description |
|---------|-------------|
| `abstract` | Cannot be instantiated; may have abstract members |
| `open` | Can be extended or overridden |
| `final` | Cannot be extended, or overridden again (the default, except for an `override` member) |
| `sealed` | Can only be extended in the same file |
| `local` | Stack-only struct (cannot escape to heap) |

### Member Modifier Keywords

| Keyword | Description |
|---------|-------------|
| `override` | Overrides a base class member, or implements an interface member |
| `const` | Compile-time constant |
| `mutating` | Struct method or setter modifies the struct |
| `operator` | Defines operator overload |

### Visibility Keywords

| Keyword | Description |
|---------|-------------|
| `public` | Visible everywhere |
| `private` | Visible in the file or the declaring type |
| `protected` | Visible in the class, its subclasses and the types nested in them |
| `internal` | Visible in the same assembly |

### Parameter Modifier Keywords

| Keyword | Description |
|---------|-------------|
| `ref` | Pass by reference (read-write) |

### Control Flow Keywords

| Keyword | Description |
|---------|-------------|
| `if` | Conditional expression/statement |
| `else` | Alternative branch |
| `when` | Pattern matching expression |
| `for` | Iteration loop |
| `while` | Condition loop |
| `do` | Do-while loop |
| `return` | Return from function |
| `break` | Exit loop |
| `continue` | Skip to next iteration |
| `try` | Exception handling block |
| `catch` | Exception handler |
| `finally` | Cleanup when control leaves a `try` |
| `throw` | Throw exception |

### Type Keywords

| Keyword | Description |
|---------|-------------|
| `as` | Unsafe type cast |
| `is` | Type check |
| `in` | Containment check; contravariant modifier |
| `out` | Covariant modifier |
| `where` | Generic constraints |

### Object Keywords

| Keyword | Description |
|---------|-------------|
| `self` | Current instance |
| `super` | Access to an inherited member |

### Literal Keywords

| Keyword | Description |
|---------|-------------|
| `true` | Bool true |
| `false` | Bool false |
| `null` | Null reference |

### Other Keywords

| Keyword | Description |
|---------|-------------|
| `init` | Initializer block or additional constructor |
| `get` | Property getter |
| `set` | Property setter |
| `stackalloc` | Stack allocation |

## Soft Keywords

Soft keywords have special meaning only in their own context. Anywhere else, each is an ordinary identifier and needs no backticks ([section 1.5](01-lexical-structure.md#soft-keywords)).

| Keyword | Context | Description |
|---------|---------|-------------|
| `by` | After a base type of a class or object, or after a property's type, on the same line or the next | Delegation |
| `extension` | At the start of an extension declaration | Extension block for code partitioning (like C# partial class) |
| `field` | Inside a property accessor | Backing field reference |
| `infix` | As a modifier before `func` | Function that can be called with infix notation |
| `it` | Inside a lambda without a parameter list | Implicit single parameter |
| `vararg` | As a modifier before a parameter's name | Variable number of arguments |

## Complete Alphabetical List

### Hard Keywords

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

### Soft Keywords

```
by         extension  field      infix      it         vararg
```

## Using Keywords as Identifiers

To use a hard keyword as an identifier, enclose it in backticks:

```silk
let `class` = "not a class declaration"
let `func` = "not a function declaration"
func `is`(value: Any) = value.ToString()

// Usage
Print(`class`)
Print(`func`)
Print(`is`(42))
```

The backticks hold one identifier or keyword and nothing else, and are not part of the name ([section 1.4](01-lexical-structure.md#escaped-identifiers)). A member name after `.` or `?.` on the same line needs none: `token.class` ([rule 5.5.8](05-expressions.md)).

## Reserved for Future Use

The following identifiers are reserved for potential future language features:

```
async      await      yield      module     export
```

These should be avoided as identifiers to ensure forward compatibility.
