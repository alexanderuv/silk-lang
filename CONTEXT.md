# Silk Compiler

The Silk compiler — lexer, parser, binder, and emitter for the Silk language. The authoritative grammar lives in `grammar/silk.ebnf`.

## Language

**Expression position**:
The parser's notion of where in the token stream we are while parsing an expression, expressed as the value type `ExpressionContext`. Knowing the expression position determines whether suppression rules (soft terminator, trailing lambda) currently apply. Threaded as an `in` parameter through expression-side parser methods; never stored as parser field state.
_Avoid_: parser state, parsing mode

**Soft terminator**:
A newline that acts as a statement terminator at the top level of expression parsing. Suppression is lifted inside `(` or `[` so multi-line argument lists and array literals work. Encoded by `ExpressionContext.IsSoftTerminatorSuppressed`. A line that starts with a lone `?` or with `:` continues a ternary instead, since no statement starts with either.
_Avoid_: implicit semicolon, line break terminator

**Trailing-lambda suppression**:
The rule that a `{` after a callable in a top-level condition expression (`if` / `while` / `for` / `when`) is the construct's body, not a Swift-style trailing-lambda call. Suppression is lifted inside brackets, where the enclosing `(` already disambiguates the construct's body. Encoded by `ExpressionContext.IsTrailingLambdaSuppressed`.
_Avoid_: brace stop, body brace

**Condition position**:
The expression-position state in effect while parsing the controlling expression of `if` / `while` / `for` / `when`. Set by `ExpressionContext.AsCondition()`; consulted (with bracket depth) by `IsTrailingLambdaSuppressed`.
_Avoid_: header expression, control-flow header

**Bracket depth**:
The number of currently open expression brackets (`(` or `[`) surrounding the parse position. Incremented by `ExpressionContext.EnteringBrackets()`, which also leaves any **ternary first branch**. Lifts soft-terminator suppression and trailing-lambda suppression once positive.
_Avoid_: paren count, nesting level

**Ternary first branch**:
The expression-position state in effect while parsing the branch between a ternary's `?` and `:`, where a `:` may close the branch. Counted by `ExpressionContext.OpenTernaryFirstBranches`: `InTernaryFirstBranch()` enters one, `LeavingTernaryFirstBranch()` leaves one, `ToTopLevel()` keeps the count for the operand of `return` or `throw` and the condition of `do … while`, and `EnteringBrackets()` clears it. Consulted when a `?` after the type of `is` or `as` could be read either as the nullable marker or as the start of a ternary: each open first branch is closed by one of the `:` tokens that follow, so the ternary reading must close them all and still parse.
_Avoid_: true branch flag, then-branch mode

## Relationships

- The **parser** carries an **ExpressionContext** by `in` parameter through every expression-side method. Mutation is via `AsCondition()` / `EnteringBrackets()` / `InTernaryFirstBranch()` / `LeavingTernaryFirstBranch()` / `ToTopLevel()`, each of which returns a new value; the original is never modified.
- **Soft terminator** suppression and **trailing-lambda** suppression are two instances of the same shape: a top-level expression-position rule lifted by entering **brackets**.
- **Condition position** alone never suppresses **soft terminators**; only **bracket depth** does. Conversely, **bracket depth** alone never suppresses **trailing lambdas**; **condition position** plus zero **bracket depth** does.

## Example dialogue

> **Reviewer:** "Why does `if foo(bar.filter { it + 1 }) { body }` parse the inner `{ ... }` as a trailing lambda but the outer `{ ... }` as the if-body?"
> **Maintainer:** "The `if` puts us in **condition position**. **Trailing-lambda suppression** fires only at top-level **bracket depth**, so when we enter `foo(...)` the depth becomes 1 and suppression lifts — the inner `{ ... }` after `bar.filter` is a trailing lambda. We come back out of the parens to depth 0 still in condition position, so the outer `{ ... }` is suppressed and read as the if-body."

## Flagged ambiguities

- "context" appears in both `ExpressionContext` (parser positioning) and the broader sense of "compilation context." The former is parser-internal; reserve the unqualified word for the latter when discussing the compiler at large.
