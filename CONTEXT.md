# Silk Compiler

The words that the parser's code, its tests and its issues use in a sense of their own. The grammar is in `grammar/silk.ebnf`, and how the parser treats each kind of broken code is in its tests.

## Language

### Parsing expressions

**Expression position**:
Where the parser is within an expression, which decides whether a newline ends the expression and whether a `{` starts a trailing lambda. The code calls it `ExpressionContext`.
_Avoid_: parser state, parsing mode

**Soft terminator**:
A newline that ends an expression, and the statement or declaration with it.
_Avoid_: implicit semicolon, line break terminator

**Trailing-lambda suppression**:
The rule that a `{` after a condition opens the body of the construct, and is no lambda for the call before it.
_Avoid_: brace stop, body brace

**Condition position**:
The expression position between a keyword such as `if` or `while` and the body that follows. The delegate of a base type, as in `class C : I by Make() { }`, has it too.
_Avoid_: header expression, control-flow header

**Bracket depth**:
The number of `(` and `[` that are open around an expression position, counted from the start of the expression.
_Avoid_: paren count, nesting level

### Recovering from errors

**Abandoned construct**:
A statement, declaration or type member that the parser gave up on at its first error. It becomes one error node, which says only that something is broken there, and nothing that follows from the mistake is reported.
_Avoid_: partial node, error production

**Recovery point**:
The place after an abandoned construct where the parser starts to read code again, such as the next line or the next member.
_Avoid_: sync point, resync token

## Relationships

- **Bracket depth** and **condition position** are the two parts of an **expression position**.
- A newline is a **soft terminator** only at **bracket depth** zero, in a condition or not.
- **Trailing-lambda suppression** needs both: **condition position**, and **bracket depth** zero.
- An **abandoned construct** ends at its **recovery point**.

## Example dialogue

> **Reviewer:** "In `if foo(bar.filter { it + 1 }) { Print(1) }`, why is the first `{` a trailing lambda, and the second one the body?"
>
> **Maintainer:** "Both are in **condition position**, but the first is inside the parentheses of `foo`. **Bracket depth** is one there, so **trailing-lambda suppression** doesn't apply. After the `)` it is zero again, and the `{` opens the body."

## Flagged ambiguities

- "Context" alone means the context of the compilation. The parser's `ExpressionContext` is an **expression position**.
