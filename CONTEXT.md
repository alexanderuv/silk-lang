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
The number of currently open expression brackets (`(` or `[`) surrounding the parse position. Incremented by `ExpressionContext.EnteringBrackets()`. Lifts soft-terminator suppression and trailing-lambda suppression once positive.
_Avoid_: paren count, nesting level

**Awaited closer**:
A closing token (`)`, `]`, `}`, a string end or an interpolation end) that some delimiter consumed so far still waits for. The parser keeps them on a stack, `_awaitedClosers`, pushed as each opener is consumed and popped when the construct takes its closer, real or missing. Error recovery does not consume an awaited closer, so the construct that opened the delimiter still finds it, except that a block, `when` or type body with a real `{` skips every closer but `}` up to its own `}`, a parsed body whose `{` is missing takes the next `}` as its own, and a **skipped run** takes the closers of the delimiters it opened and every closer inside a brace or string it opened. A closer the innermost open delimiter does not await is a **stray closer**.
_Avoid_: expected closer, open bracket

**Stray closer**:
A closer that no open delimiter awaits innermost. Recovery skips it, reporting it as unexpected unless it already has an error or belongs to a **skipped run**.
_Avoid_: extra bracket, unmatched closer

**Missing token**:
A zero-width token (`Token.IsMissing`) at the end of the previous token, standing for one the source lacks. The error for it is reported there, unless another error already stands for it, such as one at the next token; each closer missing at the end of the file is reported.
_Avoid_: synthetic token, fake token

**Skipped run**:
A run of consecutive tokens that recovery skips as one unit, with one diagnostic over the run. In a type body, a run becomes one `ErrorNode`; brackets, braces and strings inside it are skipped whole.
_Avoid_: garbage tokens, junk

## Relationships

- The **parser** carries an **ExpressionContext** by `in` parameter through every expression-side method. Mutation is via `AsCondition()` / `EnteringBrackets()`, both of which return a new value; the original is never modified.
- **Soft terminator** suppression and **trailing-lambda** suppression are two instances of the same shape: a top-level expression-position rule lifted by entering **brackets**.
- **Condition position** alone never suppresses **soft terminators**; only **bracket depth** does. Conversely, **bracket depth** alone never suppresses **trailing lambdas**; **condition position** plus zero **bracket depth** does.

## Example dialogue

> **Reviewer:** "Why does `if foo(bar.filter { it + 1 }) { body }` parse the inner `{ ... }` as a trailing lambda but the outer `{ ... }` as the if-body?"
> **Maintainer:** "The `if` puts us in **condition position**. **Trailing-lambda suppression** fires only at top-level **bracket depth**, so when we enter `foo(...)` the depth becomes 1 and suppression lifts — the inner `{ ... }` after `bar.filter` is a trailing lambda. We come back out of the parens to depth 0 still in condition position, so the outer `{ ... }` is suppressed and read as the if-body."

## Flagged ambiguities

- **Awaited closers** and **bracket depth** both track open brackets but are different mechanisms. Bracket depth is counted in `ExpressionContext` and steers how expressions parse; awaited closers sit on a stack in the parser, cover every delimiter kind, and steer error recovery only.
- "context" appears in both `ExpressionContext` (parser positioning) and the broader sense of "compilation context." The former is parser-internal; reserve the unqualified word for the latter when discussing the compiler at large.
