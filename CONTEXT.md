# Silk Compiler

The Silk compiler — lexer, parser, binder, and emitter for the Silk language. The authoritative grammar lives in `grammar/silk.ebnf`.

## Language

**Expression position**:
The parser's notion of where in the token stream we are while parsing an expression, expressed as the value type `ExpressionContext`. Knowing the expression position determines whether suppression rules (soft terminator, trailing lambda) currently apply. Threaded as an `in` parameter through expression-side parser methods; never stored as parser field state.
_Avoid_: parser state, parsing mode

**Soft terminator**:
A newline that acts as a statement terminator at the top level of expression parsing. Suppression is lifted inside `(` or `[` so multi-line argument lists and array literals work. Encoded by `ExpressionContext.IsSoftTerminatorSuppressed`. A line that starts with `.`, `?.`, `??`, a lone `?` or `:` continues the expression instead, since no statement starts with any of them.
_Avoid_: implicit semicolon, line break terminator

**Trailing-lambda suppression**:
The rule that a `{` after a callable in a top-level condition expression (`if` / `while` / `for` / `when`), or after the delegate of a base type (`class C : I by f() { }`), is the construct's body, not a Swift-style trailing-lambda call. Suppression is lifted inside brackets, where the enclosing `(` already disambiguates the construct's body. Encoded by `ExpressionContext.IsTrailingLambdaSuppressed`.
_Avoid_: brace stop, body brace

**Condition position**:
The expression-position state in effect while parsing the controlling expression of `if` / `while` / `for` / `when`, or the delegate of a base type. Set by `ExpressionContext.AsCondition()`; consulted (with bracket depth) by `IsTrailingLambdaSuppressed`.
_Avoid_: header expression, control-flow header

**Bracket depth**:
The number of currently open expression brackets (`(` or `[`) surrounding the parse position. Incremented by `ExpressionContext.EnteringBrackets()`. Lifts soft-terminator suppression and trailing-lambda suppression once positive.
_Avoid_: paren count, nesting level

**Abandoned construct**:
A statement, declaration or type member whose parse failed. Its first error is reported once and ends it; it becomes one error node holding the tokens it consumed and the tokens skipped to its **recovery point**. The parser recovers nowhere else: an error inside an expression, list, type or string abandons the construct around it. Unexpected text on the line that a declaration, member or local ends on abandons that declaration too, because the text may be the rest of it. It does not when the text starts a declaration, when the declaration ended with the `}` of its own body (a property has none, only its accessors do), or when a type's header is followed by a `;` or `}`. Text on a later line is a broken declaration of its own. Unexpected text right after a `return` without a value, on its line, as in `return )`, is its broken value and abandons the statement too. Two errors abandon the whole top-level declaration around them instead: code that nests too deeply, so that it is reported once, and an error at the end of the file, where no enclosing body is closed either. The binder still binds the rest of the file, and one rule decides what an abandoned construct contributes: if it reached a declared name, it still declares that name, typed `Error` (unless the name is already declared there; an `extension` declares no name; a call of the name of an abandoned function reports nothing, whatever else has the name; so does a call of the name of an abandoned type, unless a function further in accepts it; an abandoned `Main` may be the entry point, and so may one in a body that has no `}` before the end of the file, so `Main` is not missing then and another one with parameters is not checked as such; a keyword written where the name is due, as in `let class: Int`, is the name, unless a name follows it, as in `let private X`); everything else from it contributes nothing, but an `init` or `subscript` that it starts with, or has later outside any braces, as in `func init()` (but not as a name, with a `:` or `=` after it), may be a constructor or a subscript of the type, so nothing that depends on there being none is reported, the type is not taken to have the constructor without parameters of a type that declares none, and a call that no known constructor accepts does not go on to a function of that name beside the type or further out. Flow analysis follows one rule for it too: an abandoned statement ends its path with an unknown outcome, so after it nothing reads as unassigned and the function's end is not reached through it; the outcome may be a `break`, so it also reaches the exit of every enclosing loop; and, unlike after a jump, the code after it, or after a loop it may have left, is not reported unreachable. Text that cannot start a statement, as the `)` in `break )`, is never reported unreachable itself: when the code before the text ends in a jump, the first statement after the text is reported instead. A `when` over a value of an unknown type may cover every value, so it needs no `else`, and what it does when no entry matches has an unknown outcome too, except that it leaves no loop.
_Avoid_: partial node, error production

**Recovery point**:
Where skipping after an **abandoned construct** stops, outside any bracket opened while skipping and outside the parentheses of a primary constructor that the error is in (when their `)` is missing, at the next declaration that starts a line, has a name and is not a `let` or `var`; or, once the skipping has passed the `{ ... }` body of the type, as after any other text, since nothing after it is a parameter; braces with a `,` after them, or with the `)` of the list later, before the enclosing body ends or a declaration that is no `let` or `var` starts, are a default value and no body) or any other brackets that a member or declaration opened before its error (unless their closers are missing: the body or file ends first, or another member or declaration starts, but not a `let`, `var`, modifier or keyword with a `:` after it where a parameter starts): for a statement, a `;` or a new line outside the brackets it opened, unless that line continues the statement (it continues the expression, see **soft terminator**, or starts with `else`, `catch` or `finally`), or the `}` that closes its block, except that a token at the start of a new line that the error was reported at and that starts no statement is kept in the statement; for a declaration or member, the next declaration or member start (a keyword after a `.` or `?.` on its line is a member name and starts nothing, as in `: self.init(1)`, and neither does a declaration keyword after a modifier there, as in `a.private let X`; in a constructor, or a member meant as one, as `func init(s: String)`, an `init` later on the line of its error starts nothing either, as in `init(s: String): init(1) { }`, unless it comes right after a `;` or `}`; when its error was reported at a declaration keyword on the line of the code before it, that keyword starts nothing if it was used as a name, as in `func init() { }`; if a name follows it, as in `let a: let b: Int`, what it starts is abandoned with nothing more reported), or at the top level the next `namespace` or `import` that starts a line or follows a `;` or stray modifiers (any of these that starts a line also counts inside a `(` or `[` opened while skipping that never closes, outside any braces and strings), the `}` that closes the enclosing type body, or just past the `}` that closes its own body if it opened one. A construct inside an interpolation also stops at that interpolation's end; where that end cuts off an open body, that string or one inside it is already reported as unterminated, so the body's missing `}` is not. A diagnostic at a position that already has one is not reported again.
_Avoid_: sync point, resync token

## Relationships

- The **parser** carries an **ExpressionContext** by `in` parameter through every expression-side method. Mutation is via `AsCondition()` / `EnteringBrackets()`, both of which return a new value; the original is never modified.
- **Soft terminator** suppression and **trailing-lambda** suppression are two instances of the same shape: a top-level expression-position rule lifted by entering **brackets**.
- **Condition position** alone never suppresses **soft terminators**; only **bracket depth** does. Conversely, **bracket depth** alone never suppresses **trailing lambdas**; **condition position** plus zero **bracket depth** does.

## Example dialogue

> **Reviewer:** "Why does `if foo(bar.filter { it + 1 }) { body }` parse the inner `{ ... }` as a trailing lambda but the outer `{ ... }` as the if-body?"
> **Maintainer:** "The `if` puts us in **condition position**. **Trailing-lambda suppression** fires only at top-level **bracket depth**, so when we enter `foo(...)` the depth becomes 1 and suppression lifts — the inner `{ ... }` after `bar.filter` is a trailing lambda. We come back out of the parens to depth 0 still in condition position, so the outer `{ ... }` is suppressed and read as the if-body."

## Flagged ambiguities

- "context" appears in both `ExpressionContext` (parser positioning) and the broader sense of "compilation context." The former is parser-internal; reserve the unqualified word for the latter when discussing the compiler at large.
