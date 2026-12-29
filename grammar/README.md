# Silk Grammar

[`silk.ebnf`](silk.ebnf) is the authoritative grammar of Silk. The parser implements it, except for some features that are not built yet. [Chapter 2](../docs/lang-spec/02-grammar.md) of the specification says how to read it.

## Changing the Grammar

A change to the grammar changes the language, so it needs [the approval of the owner](../docs/agents/pull-requests.md).

1. Change `silk.ebnf` first.
2. Change the parser and its tests.
3. Change the chapter of the [specification](../docs/lang-spec/README.md) if a decision in it changed.

`GrammarFileTests` checks that the grammar defines every name it uses, and defines it once.
