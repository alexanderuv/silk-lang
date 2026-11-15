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
A closing token (`)`, `]`, `}`, a string end or an interpolation end) that a delimiter consumed so far still waits for. The parser keeps them on a stack, `_awaitedClosers`, pushed as each opener is consumed and popped when the construct that opened it takes its closer, real or missing. No construct consumes a closer it did not open: every **recovery set** holds every awaited closer, so a construct stops at an enclosing construct's closer and leaves it there.
_Avoid_: expected closer, open bracket

**Stray closer**:
A closer that no open delimiter awaits. Recovery skips it as part of a **skipped run**.
_Avoid_: extra bracket, unmatched closer

**Missing token**:
A zero-width token (`Token.IsMissing`) at the end of the previous token, standing for one the source lacks and reported there. A construct whose opener is missing opened nothing, so its contents are empty and its closer is missing too.
_Avoid_: synthetic token, fake token

**Recovery set**:
The tokens a construct stops skipping at: the end of the file, every **awaited closer**, and the tokens that start what can follow inside the construct (a declaration, a type member, a statement, a `when` entry or a string part). A delimited list or expression (in parentheses, brackets, an enum body, property accessors or an interpolation) ends only at a closer, so its set is the end of the file and the awaited closers. `Parser.Recovery.cs` defines the set of each construct.
_Avoid_: sync tokens, follow set

**Skipped run**:
The tokens a construct skips up to its **recovery set**, gathered into one error node with one diagnostic. Delimiters the run opens are skipped whole: inside them the recovery set does not apply, and a closer an enclosing construct awaits ends the run.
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
