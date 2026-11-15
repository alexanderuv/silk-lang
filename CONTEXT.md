# Silk Compiler

The Silk compiler — lexer, parser, binder, and emitter for the Silk language. The authoritative grammar lives in `grammar/silk.ebnf`.

## Language

**Expression position**:
The parser's notion of where in the token stream we are while parsing an expression, expressed as the value type `ExpressionContext`. Knowing the expression position determines whether suppression rules (soft terminator, trailing lambda) currently apply. Threaded as an `in` parameter through expression-side parser methods; never stored as parser field state.
_Avoid_: parser state, parsing mode

**Soft terminator**:
A newline that acts as a statement terminator at the top level of expression parsing. Suppressed inside `(` or `[` (a new line does not end the statement there) so multi-line argument lists and array literals work. Encoded by `ExpressionContext.IsSoftTerminatorSuppressed`. After a function type's missing `->` (types have no `ExpressionContext`), suppression is read from the innermost **awaited closer** being `)` or `]`. A line that starts with a lone `?` or with `:` continues a ternary instead, since no statement starts with either.
_Avoid_: implicit semicolon, line break terminator

**Trailing-lambda suppression**:
The rule that a `{` after a callable in a top-level condition expression (`if` / `while` / `for` / `when`) is the construct's body, not a Swift-style trailing-lambda call. Suppression is lifted inside brackets, where the enclosing `(` already disambiguates the construct's body. Encoded by `ExpressionContext.IsTrailingLambdaSuppressed`.
_Avoid_: brace stop, body brace

**Condition position**:
The expression-position state in effect while parsing the controlling expression of `if` / `while` / `for` / `when`. Set by `ExpressionContext.AsCondition()`; consulted (with bracket depth) by `IsTrailingLambdaSuppressed`.
_Avoid_: header expression, control-flow header

**Bracket depth**:
The number of currently open expression brackets (`(` or `[`) surrounding the parse position. Incremented by `ExpressionContext.EnteringBrackets()`. Applies soft-terminator suppression and lifts trailing-lambda suppression once positive.
_Avoid_: paren count, nesting level

**Missing token**:
A zero-width token the parser synthesizes where the grammar requires a token the source lacks, at the end of the previous token, marked `Token.IsMissing`. It is reported there at most once, and not at all when a diagnostic already sits there; a missing opener makes its closer missing too.
_Avoid_: fake token, placeholder token

**Awaited closer**:
A `)`, `]`, `}`, string end or interpolation end that an open delimiter is waiting for. The parser keeps them as a stack; a construct never consumes an awaited closer it did not open, and a closer nothing awaits is skipped as an error. A string or an interpolation is a closed world: a delimiter opened outside it is not awaited inside it.
_Avoid_: expected closer, sync token

**Paired delimiter**:
An opener and the closer the source gives it, found once over the source: a closer pairs with the innermost open opener of its kind, closing the openers inside it, never across a string or interpolation boundary. A string or interpolation the lexer leaves open runs to the end of the file. An opener with no closer delimits nothing.
_Avoid_: matched bracket, balanced pair

**Recovery set**:
The tokens at which a construct stops skipping: the end of the file, the awaited closers, and the starts of what can follow inside the construct (a declaration at top level, a member in a type body, the end of a statement in a block). A delimited list or expression that ends early is skipped to its closer when it is a **paired delimiter**; otherwise nothing is skipped, its closer is missing, and the enclosing construct's recovery set applies. Tokens outside it are skipped as one **skipped run**.
_Avoid_: sync set, follow set

**Skipped run**:
The tokens a construct skips up to its **recovery set**, kept as one error node with one diagnostic over the whole run unless one already sits at its first token (a label's run joins the label's error, reported at its first token). A **paired delimiter** the run opens is skipped whole, through its closer; an unpaired opener opens nothing.
_Avoid_: junk, garbage tokens

## Relationships

- The **parser** carries an **ExpressionContext** by `in` parameter through every expression-side method. Mutation is via `AsCondition()` / `EnteringBrackets()`, both of which return a new value; the original is never modified.
- **Soft terminator** suppression and **trailing-lambda** suppression are both decided by **brackets**: entering them applies soft-terminator suppression and lifts trailing-lambda suppression.
- Each source token has one owner: a node, or the error node of a **skipped run**. No token gets two diagnostics, so a **missing token** reported at a token that already has one adds no second.
- **Condition position** alone never suppresses **soft terminators**; only **bracket depth** does. Conversely, **bracket depth** alone never suppresses **trailing lambdas**; **condition position** plus zero **bracket depth** does.

## Example dialogue

> **Reviewer:** "Why does `if foo(bar.filter { it + 1 }) { body }` parse the inner `{ ... }` as a trailing lambda but the outer `{ ... }` as the if-body?"
> **Maintainer:** "The `if` puts us in **condition position**. **Trailing-lambda suppression** fires only at top-level **bracket depth**, so when we enter `foo(...)` the depth becomes 1 and suppression lifts — the inner `{ ... }` after `bar.filter` is a trailing lambda. We come back out of the parens to depth 0 still in condition position, so the outer `{ ... }` is suppressed and read as the if-body."

## Flagged ambiguities

- "context" appears in both `ExpressionContext` (parser positioning) and the broader sense of "compilation context." The former is parser-internal; reserve the unqualified word for the latter when discussing the compiler at large.
