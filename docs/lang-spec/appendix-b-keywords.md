# Appendix B: Keywords

This appendix lists all keywords in Silk, organized by category.

## Hard Keywords

Hard keywords are always reserved and cannot be used as identifiers without [escaping](#using-keywords-as-identifiers), except as member names after `.` or `?.`.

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
| `import` | Imports declarations from other namespaces |

### Class Modifier Keywords

| Keyword | Description |
|---------|-------------|
| `abstract` | Cannot be instantiated; may have abstract members |
| `open` | Can be extended or overridden |
| `final` | Cannot be extended or overridden (default) |
| `sealed` | Can only be extended in the same file |
| `local` | Stack-only struct (cannot escape to heap) |

### Member Modifier Keywords

| Keyword | Description |
|---------|-------------|
| `override` | Overrides a base class member |
| `const` | Compile-time constant |
| `mutating` | Struct method or setter modifies the struct |
| `operator` | Defines operator overload |
| `infix` | Can be called with infix notation |

### Visibility Keywords

| Keyword | Description |
|---------|-------------|
| `public` | Visible everywhere |
| `private` | Visible only in declaring scope |
| `protected` | Visible in class and subclasses |
| `internal` | Visible within the module |

### Parameter Modifier Keywords

| Keyword | Description |
|---------|-------------|
| `vararg` | Variable number of arguments |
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
| `finally` | Always-executed cleanup |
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
| `super` | Superclass instance |

### Literal Keywords

| Keyword | Description |
|---------|-------------|
| `true` | Bool true |
| `false` | Bool false |
| `null` | Null reference |

### Other Keywords

| Keyword | Description |
|---------|-------------|
| `by` | Delegation |
| `init` | Initializer |
| `deinit` | Deinitializer |
| `get` | Property getter |
| `set` | Property setter |
| `stackalloc` | Stack allocation |

## Soft Keywords

Soft keywords have special meaning only in certain contexts. Outside those contexts, they can be used as identifiers.

| Keyword | Context | Description |
|---------|---------|-------------|
| `field` | Property accessor | Backing field reference |
| `it` | Lambda | Implicit single parameter |
| `extension` | Declaration | Extension block for code partitioning (like C# partial class) |

## Complete Alphabetical List

### Hard Keywords

```
abstract   as         break      by         catch      class
const      continue   deinit     do         else       enum
false      final      finally    for        func       get
if         import     in         init       interface  internal
is         let        local      mutating   namespace  null
object     open       operator   out        override   private
protected  public     ref        return     sealed     self
set        stackalloc struct     subscript  super      throw
true       try        var        vararg     when       where
while
```

### Soft Keywords

```
extension  field      infix      it
```

## Using Keywords as Identifiers

To use a keyword as an identifier, enclose it in backticks:

```silk
let `class` = "not a class declaration"
let `func` = "not a function declaration"
func `is`(value: Any) = value.ToString()

// Usage
Print(`class`)
Print(`func`)
Print(`is`(42))
```

A member name after `.` or `?.` needs no backticks: `token.class` ([rule 5.5.8](05-expressions.md)).

## Reserved for Future Use

The following identifiers are reserved for potential future language features:

```
async      await      yield      module     export
```

These should be avoided as identifiers to ensure forward compatibility.
