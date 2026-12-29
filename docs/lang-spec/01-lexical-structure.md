# Chapter 1: Lexical Structure

Comments, names and literals look mostly as in C# and Kotlin. This chapter shows how to write them, and what is different in Silk. The exact definitions are in the last part of the [grammar](../../grammar/silk.ebnf).

## 1.1 Source Encoding

Source files are encoded in UTF-8, and their names end in `.silk`.

## 1.2 Whitespace

Indentation has no meaning. A line break ends a statement, unless the statement is clearly unfinished ([6.7](06-statements.md#67-statement-termination)).

## 1.3 Comments

```silk
// up to the end of the line
/* up to the end of the comment /* and it can contain others */ */
```

Unlike in C#, block comments nest, so code that contains one can be commented out.

## 1.4 Identifiers

A name consists of letters, digits and underscores, and doesn't start with a digit. The letters aren't limited to A to Z. `count` and `Count` are different names.

### Escaped Identifiers

In backticks, a keyword is an ordinary name, like `@class` in C#. Some .NET libraries make that necessary, for example with a parameter named `object`.

```silk
let `class` = "economy"
Print(`class`)
```

The backticks are not part of the name, so `` `count` `` and `count` are the same variable. Unlike in Kotlin, they can't contain spaces or punctuation.

After a dot no backticks are needed, because only a name can be there: `token.class`. The keyword must be on the same line as the dot. Otherwise, an unfinished line such as `let n = s.` would take the first word of the next statement as its member.

## 1.5 Keywords

[Appendix B](appendix-b-keywords.md) lists the keywords. Most of them are hard keywords, which are names only in backticks or after a dot.

### Soft Keywords

A soft keyword has its meaning only in its own place, such as `field` in the accessor of a property. Everywhere else it is an ordinary name:

```silk
func Twice(by: Int): Int = by * 2

let it = 7
Twice(by: it)    // 14
```

## 1.6 Operators and Punctuation

[Appendix A](appendix-a-precedence.md) lists the operators. Written together, `?.`, `??` and `?[` are always one operator, and a `?` that touches a type makes it nullable. So a ternary may need a space:

```silk
let day: DayOfWeek = c ? .Monday : .Friday    // 'c ?.Monday' would be a safe call
let size = x is Int ? 4 : 8                   // 'x is Int?' would test for a nullable type
```

## 1.7 Literals

### Integer Literals

```silk
123              // Int
123L             // Long
3_000_000_000    // Long, because it doesn't fit into an Int
0xFF             // 255
0b1010           // 10
0xFFFFFFFF       // the Long 4294967295, where C# has a uint
```

There are no suffixes for the other integer types. A literal without a suffix takes the type that is expected of it, if it fits ([5.1](05-expressions.md#51-literals)).

Underscores can separate digits, but a number can't end in one.

### Floating-Point Literals

```silk
3.14      // Double
3.14f     // Float
1.5e-3    // Double, 0.0015
```

A decimal point has a digit on both sides. `.5` is not a number, unlike in C#.

### Character Literals

A character such as `'a'` is one UTF-16 code unit, as in C#. An emoji such as 😀 is two, so it only fits into a string.

Characters and strings have the usual escapes, such as `\n`, `\t`, `\\` and `\"`. `\u0041` gives a character by its code, always with four digits. `\$` is a dollar sign.

### String Literals

#### Regular Strings

A string in double quotes ends on its line. This also holds for the code in a `${ }`, unlike in C#. A forgotten quote therefore breaks only one line.

#### Raw Strings

A string in triple quotes can span lines, and a backslash in it is just a backslash:

```silk
let json = """
    { "name": "$name", "path": "C:\temp" }
"""
```

Everything between the quotes belongs to the string. C# would drop the first and the last line break, and as much indentation as the closing quotes have. `TrimIndent()` will remove the indentation. It is not built yet ([V14](https://github.com/alexanderuv/silk-lang/issues/15)).

### String Interpolation

```silk
"Hello, $name!"              // the value of a variable
"${name.Length} letters"     // the value of an expression
"I am $self"                 // the current object
"$self.Name"                 // the object, and then the text '.Name'
"It costs $5"                // text, because no name follows
"\$name"                     // the text '$name'
```

This works in raw strings too. They have no escapes, so there the text `$name` is written `${"$"}name`.

`self` is the only hard keyword that can follow a `$`: `"$class"` is text. A variable of that name needs braces and backticks, as in ``"${`class`}"``.

## 1.8 Naming Conventions

Silk uses the conventions of .NET, so that its code and that of .NET libraries fit together. The compiler doesn't check them.

- **PascalCase** is for types, type parameters, functions, properties, enum members and namespaces.
- **camelCase** is for local variables, parameters and private fields.

A constructor parameter with `let` or `var` is a property, so its name is in PascalCase:

```silk
class Person(let Name: String) {
    func Greet(greeting: String): String {
        let text = "$greeting, $Name!"
        return text
    }
}
```
