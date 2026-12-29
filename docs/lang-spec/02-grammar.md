# Chapter 2: Grammar

The grammar of Silk is in [`grammar/silk.ebnf`](../../grammar/silk.ebnf). It covers everything from a whole file down to the characters of a name or a number.

The notation is explained at its top. Names in capitals, such as `IDENTIFIER`, are tokens, and their definitions are in the last part. Comments say what the notation can't, such as when a line goes on with the one before it. [Section 6.7](06-statements.md#67-statement-termination) has the short version of that.

Text that fits the grammar can still be wrong, because types and names are checked later. The grammar also has syntax for features that are not built yet. The [roadmap](../../plan/README.md) says which those are.
