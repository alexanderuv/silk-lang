# Chapter 1: Lexical Structure

This chapter defines the lexical grammar of Silk: how source text is divided into tokens.

## 1.1 Source Encoding

Silk source files use UTF-8 encoding. The file extension is `.silk`.

```ebnf
sourceFile = { sourceElement } EOF ;
sourceElement = whitespace | comment | token ;
```

## 1.2 Whitespace

Whitespace separates tokens and is otherwise insignificant, with few exceptions: a newline can end a statement ([rule 6.27](06-statements.md#67-statement-termination)) and keeps a hard keyword after it from being a member name ([rule 5.5.8](05-expressions.md#member-access-precedence-16)), and the `?` of a nullable type ([rule 5.9.7](05-expressions.md#ternary-expression)) and the `<` of type arguments in an expression ([rule 5.5.12](05-expressions.md#function-call-precedence-16)) must follow without a space. Whitespace characters are:

| Character | Name | Unicode |
|-----------|------|---------|
| Space | SPACE | U+0020 |
| Tab | HORIZONTAL TAB | U+0009 |
| Newline | LINE FEED | U+000A |
| Carriage Return | CARRIAGE RETURN | U+000D |

```ebnf
whitespace = { " " | "\t" | "\n" | "\r" } ;
```

Silk is not whitespace-sensitive for structure (unlike Python). Semicolons are optional; newlines can act as statement terminators in most contexts.

## 1.3 Comments

Silk supports two comment forms:

### Line Comments

Line comments begin with `//` and extend to the end of the line:

```silk
// This is a line comment
let x = 10  // This is also a comment
```

### Block Comments

Block comments begin with `/*` and end with `*/`. They may span multiple lines and may be nested. The exception is a block comment inside an interpolation of a regular string, which stays on one line like its string ([String Literals](#string-literals)):

```silk
/* This is a block comment */

/*
 * Multi-line block comment
 * with conventional asterisks
 */

/* Outer /* nested */ comment */
```

```ebnf
lineComment = "//" { any character except newline } newline ;
blockComment = "/*" { any character | blockComment } "*/" ;
comment = lineComment | blockComment ;
```

## 1.4 Identifiers

Identifiers name entities such as variables, functions, classes, and properties.

```ebnf
identifier = nameText (* that is not a hard keyword *) | "`" ( nameText | keyword ) "`" ;
nameText = ( letter | "_" ) { letter | digit | "_" } ;
letter = "a"..."z" | "A"..."Z" | unicodeLetter ;
digit = "0"..."9" ;
unicodeLetter = (* Unicode categories Lu, Ll, Lt, Lm, Lo, Nl *) ;
```

**Rules:**
1. Identifiers must begin with a letter (including Unicode letters) or an underscore
2. Subsequent characters may be letters, digits, or underscores
3. Identifiers are case-sensitive
4. Hard keywords cannot be used as identifiers (see [1.5](#15-keywords)), except as a member name after `.` or `?.` on the same line

**Examples:**
```silk
name
_private
camelCase
PascalCase
日本語  // Unicode identifiers allowed
```

### Escaped Identifiers

To use a hard keyword as an identifier, surround it with backticks:

```silk
let `class` = "reserved word as identifier"
func `func`() { }
```

The text between the backticks follows the rules for identifiers and keywords: spaces, punctuation and a leading digit are errors, and so is leaving it empty. The closing backtick must be on the same line. An escaped name never acts as a keyword, and `` `count` `` and `count` are the same name.

In a string, `$name` takes neither backticks nor a hard keyword other than `self`, so an escaped keyword needs [braces](#string-interpolation): ``"${`class`}"``.

A member name after `.` or `?.` on the same line needs no backticks, because only a name can appear there ([rule 5.5.8](05-expressions.md#member-access-precedence-16)):

```silk
token.class
person?.in
\Token.class
```

## 1.5 Keywords

Keywords are words with special meaning. Hard keywords have it everywhere, soft keywords only in certain contexts.

### Hard Keywords

Hard keywords are always reserved. They cannot be used as identifiers without [escaping](#escaped-identifiers), except as member names after `.` or `?.` on the same line:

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

**Notes:**
- `struct` denotes value types; `local struct` denotes stack-only types
- `namespace` specifies the namespace for declarations
- Type aliases use `import X.Y.Z as Alias` syntax
- Classes and members are final by default; use `open` to allow extending or overriding. A member marked `override` stays open unless it is also `final`
- `mutating` marks struct methods and setters that modify the struct
- `self` refers to the current instance (not `this`)

### Soft Keywords

Soft keywords have special meaning only in their own context. Anywhere else, each is an ordinary identifier and needs no backticks:

| Keyword | Context | Meaning |
|---------|---------|---------|
| `by` | After a base type of a class or object, or after a property's type, on the same line or the next | Delegation |
| `extension` | At the start of an extension declaration | Extension block |
| `field` | Inside a property accessor | The property's backing field |
| `infix` | As a modifier before `func` | Function that can be called with infix notation |
| `it` | Inside a lambda without a parameter list | The lambda's implicit parameter |
| `vararg` | As a modifier before a parameter's name | Parameter that takes a variable number of arguments |

```silk
func Twice(by: Int): Int = by * 2
func Count(vararg: Int): Int = vararg   // An ordinary parameter named 'vararg'

let it = 7
Twice(by: it)                           // 14
```

A statement can start with a name, so what follows the keyword decides there:

- `extension` starts a declaration when the extended type follows on the same line, after any type parameters. `extension Person { }` is a declaration, and so is `extension And b`, which is not a call of an infix function `And`. In `extension = 1` and `extension(2)` it is a name. The same holds at the start of a line that the line before it leaves incomplete, as `let x =` or `s.` does, except before the `by` of a delegation, where `extension` names the base type or the property's type.
- `infix` is a modifier when a `func` follows, on the same line or the next. At the start of a line that the line before it leaves incomplete, as `let x =` or `s.` does, it is one only when the declaration follows on its line.
- `by` is a name, except that directly after a base type of a class or object, or after a property's type, it always delegates, on the next line too, because a declaration's header continues over lines ([rule 4.3.7](04-declarations.md#separating-declarations)). A statement there that starts with a variable named `by` needs a `;` before it or backticks: `` `by` = 2 ``.

## 1.6 Operators and Punctuation

### Operators

```
+    -    *    /    %           // Arithmetic
=    ==   !=   ===  !==         // Assignment and equality
<    >    <=   >=               // Comparison
&&   ||   !                     // Logical
?.   ??   ?[   !!   ?           // Null safety
?    :                          // Ternary (c ? a : b)
++   --                         // Increment/decrement
+=   -=   *=   /=   %=          // Compound assignment
->   ...  ..<                   // Special operators
&                               // By-reference argument, several type bounds, bitwise (via functions)
|    ^    ~    <<   >>          // Bitwise (via functions)
\                               // KeyPath prefix
```

`?.`, `??` and `?[` are single tokens, formed by maximal munch: a `?` directly followed by `.`, `?` or `[` is read as one token with it, so `a?.b` holds `?.` and `a ? .b` holds `?` and `.`, and `x as Int?? 0` is `(x as Int) ?? 0`. A `?` followed by `:` is two tokens: in `c ? x as Int?: y`, the `?` ends the type and the `:` belongs to the ternary. In the receiver of a function type, a `?.` token is the nullable marker followed by `.` (`String?.() -> Int`). Any other `?` is a token of its own: the nullable marker when it touches the type before it, or the start of a ternary in an expression ([rules 5.9.6 and 5.9.7](05-expressions.md#ternary-expression)).

### Punctuation

```
(  )      // Parentheses - grouping, function calls
{  }      // Braces - blocks, lambdas
[  ]      // Brackets - indexing, list and map literals
,         // Comma - separator
.         // Dot - member access
:         // Colon - type annotation, inheritance
;         // Semicolon - ends a statement, declaration or member, like a newline
@         // At - annotations
$         // Dollar - string interpolation
```

## 1.7 Literals

### Integer Literals

```ebnf
integerLiteral = decimalLiteral | hexLiteral | binaryLiteral ;
decimalLiteral = digit { digit | "_" } [ "L" ] ;
hexLiteral = "0" ( "x" | "X" ) hexDigit { hexDigit | "_" } [ "L" ] ;
binaryLiteral = "0" ( "b" | "B" ) binaryDigit { binaryDigit | "_" } [ "L" ] ;
hexDigit = digit | "a"..."f" | "A"..."F" ;
binaryDigit = "0" | "1" ;
```

**Examples:**
```silk
123         // Int
123L        // Long
0xFF        // Int (hex)
0xCAFE_BABE // Long (does not fit in Int)
0b1010      // Int (binary)
1_000_000   // Int with underscores for readability
```

**Rules:**
1. Without suffix, integer literals are `Int` if they fit, otherwise `Long`
2. The `L` suffix forces `Long` type
3. Underscores may appear between digits for readability, but not at the end
4. Hexadecimal and binary digits give the value's magnitude: `0xFFFFFFFF` is 4294967295, a `Long`
5. A literal above `Long.MaxValue` is an error (there are no unsigned suffixes)

### Floating-Point Literals

```ebnf
floatLiteral = decimalLiteral "." decimalLiteral [ exponent ] [ floatSuffix ]
             | decimalLiteral exponent [ floatSuffix ]
             | decimalLiteral floatSuffix ;
exponent = ( "e" | "E" ) [ "+" | "-" ] decimalLiteral ;
floatSuffix = "f" | "F" ;
```

**Examples:**
```silk
3.14        // Double
3.14f       // Float
1e10        // Double (scientific)
1.5e-3      // Double (0.0015)
2.5E+6f     // Float (2500000.0)
```

**Rules:**
1. Without suffix, floating-point literals are `Double`
2. The `f` or `F` suffix forces `Float` type

### Bool Literals

```ebnf
booleanLiteral = "true" | "false" ;
```

### Character Literals

```ebnf
characterLiteral = "'" ( character | escapeSequence ) "'" ;
escapeSequence = "\" ( "t" | "n" | "r" | "\" | "'" | "\"" | "$" | unicodeEscape ) ;
unicodeEscape = "u" hexDigit hexDigit hexDigit hexDigit ;
```

**Examples:**
```silk
'a'         // Character
'\n'        // Newline
'\t'        // Tab
'\u0041'    // Unicode 'A'
```

A Unicode escape `\u` is followed by exactly four hexadecimal digits giving a UTF-16 code unit; fewer digits are a compile-time error. Unicode escapes work in character and string literals.

### String Literals

#### Regular Strings

```ebnf
stringLiteral = '"' { stringCharacter | escapeSequence | interpolation } '"' ;
stringCharacter = (* any character except ", \ and a line break *) ;
```

A `$` followed by a name, `self` or `{` begins an [interpolation](#string-interpolation); any other `$` is an ordinary character. Write a literal `$` before one as `\$`.

A regular string stays on one line: no line break may appear in it, not even inside an interpolation `${ … }`, including in a comment there. The only exception is a raw string nested in an interpolation, which may span lines as raw strings do. A string still open at the end of its line is reported unterminated and ends there, along with any interpolation or comment still open in it. When strings nested in one another end at the same place this way, only the innermost is reported. Use a raw string for text, or an interpolated expression, that spans lines.

**Examples:**
```silk
"Hello, World!"
"Line 1\nLine 2"
"Tab\there"
"Quote: \"Hi\""
```

#### Raw Strings

Raw strings are delimited by triple quotes and preserve whitespace and special characters:

```ebnf
rawStringLiteral = '"""' { rawStringCharacter | interpolation } '"""' ;
rawStringCharacter = (* any character except """ sequence *) ;
```

**Examples:**
```silk
"""
    This is a raw string.
    It preserves whitespace
    and "quotes" without escaping.
"""

let json = """
    {
        "name": "Silk",
        "version": "1.0"
    }
""".TrimIndent()
```

Raw strings process no escape sequences: a backslash is an ordinary character. They support string templates like regular strings do. A `$` that is not followed by a name, `self` or `{` is literal; to write a literal `$` before one, interpolate it as a string: `${"$"}`.

```silk
let name = "Silk"
"""Hello, $name! Sum: ${1 + 2}"""     // Hello, Silk! Sum: 3
"""Costs $5, written ${"$"}price"""    // Costs $5, written $price
```

### String Interpolation

String templates embed expressions within strings:

```ebnf
interpolation = "$" nameText (* that is not a hard keyword *) | "$" "self" | "$" "{" expression "}" ;
```

**Examples:**
```silk
let name = "World"
"Hello, $name!"              // Simple variable
"Sum: ${1 + 2}"              // Expression
"Length: ${name.Length}"     // Member access
"Object: $self"              // The same as ${self}
"Escaped: \$notVariable"     // Literal $
"Nested: ${"inner $name"}"   // Templates can nest
"Escaped name: ${`class`}"   // $class and $`class` are plain text
```

**Rules:**
1. `$name` inserts the value of the name, which has no backticks and is not a hard keyword. `$self` inserts the object, as `${self}` does
2. `${expression}` evaluates the expression and inserts its string representation
3. `\$` produces a literal dollar sign

### Null Literal

```ebnf
nullLiteral = "null" ;
```

The `null` literal represents the absence of a value. Its type is `Nothing?`, which is a subtype of all nullable types.

## 1.8 Tokens

The lexer produces the following token categories:

| Category | Examples |
|----------|----------|
| Keywords | `func`, `class`, `let`, `var` |
| Identifiers | `name`, `MyClass`, `_private` |
| Integer literals | `123`, `0xFF`, `0b1010` |
| Float literals | `3.14`, `1e10`, `2.5f` |
| Character literals | `'a'`, `'\n'` |
| String literals | `"hello"`, `"""raw"""` |
| Operators | `+`, `==`, `?.` |
| Punctuation | `(`, `)`, `{`, `}` |

## 1.9 Trivia

*Trivia* consists of whitespace and comments. Trivia is attached to tokens:

- *Leading trivia* appears before a token
- *Trailing trivia* appears after a token, on the same line

Trivia is preserved in the syntax tree for tooling (formatters, IDE support) but does not affect program semantics.

## 1.10 Naming Conventions

Silk follows .NET naming conventions to ensure consistency and interoperability.

### PascalCase

All symbols use PascalCase except private fields and local variables:

| Symbol Kind | Convention | Examples |
|-------------|------------|----------|
| Types (class, struct, interface, enum) | PascalCase | `Person`, `Counter`, `IDrawable`, `Direction` |
| Enum members | PascalCase | `North`, `South`, `Red`, `Green` |
| Methods and functions | PascalCase | `GetName()`, `Calculate()`, `ToString()` |
| Properties | PascalCase | `Name`, `Count`, `IsValid` |
| Type parameters | PascalCase | `T`, `TKey`, `TValue` |
| Namespaces | PascalCase | `System.Collections`, `MyApp.Models` |

### camelCase

| Symbol Kind | Convention | Examples |
|-------------|------------|----------|
| Private fields | camelCase | `name`, `count`, `isInitialized` |
| Local variables | camelCase | `result`, `index`, `tempValue` |
| Parameters | camelCase | `name: String`, `count: Int` |

### Special Identifiers

| Identifier | Purpose |
|------------|---------|
| `self` | Reference to current instance |
| `it` | Implicit lambda parameter |
| `field` | Backing field in property accessors |

> **Rule 1.7:** Enum members follow PascalCase to align with .NET conventions.
