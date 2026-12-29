# Specs and Other Docs

The code and its tests say what Silk does. The docs give direction: what was decided, and why. They are for people to read, and nobody should need them to know what the compiler does in a corner case.

These rules are about the language specification, `docs/dotnet-runtime-semantics.md`, `CONTEXT.md` and `plan/README.md`. The [limits](#limits) hold for everything else in `docs/` and for `grammar/README.md` as well.

## What goes into a doc

- **A decision** that somebody who writes Silk notices, in a sentence or two.
- **Its reason,** when it isn't obvious. That is the one thing the code can't show.
- **One example,** when it says more than the sentence does.

## What stays out

- **How the compiler works:** the steps of an algorithm, the IL it emits, or how it recovers from an error. A reason that somebody who changes the code needs is a comment in the code. The runtime document says which .NET construct stands for each Silk construct, and why, and no more.
- **Corner cases.** Each one is a test. A fix for one changes no doc, unless it changes a decision.
- **Copies** of the grammar, of the lexer's tables or of another doc. Link to them.
- **Rule numbers.** They invite a rule for every case, and make the code point to the docs for its meaning. Code and tests don't cite the docs.
- **The details of what isn't built.** They are in the issue of its vertical, which is closed when the code exists. The doc has the decision, marked "Not built yet".

A review finding never asks for a corner case in a doc. It asks for a test.

## Limits

`scripts/check-docs.py` runs in CI. A doc has at most 300 lines and 3,000 words, and a paragraph, list item or table row at most 80 words. When a doc is too long, cut it. Split it only when it is about two subjects.

The script lists the docs that were written before these rules, with their size in words. They must not grow: to add something, cut as much from the same doc. A pull request that rewrites one takes it off the list, and nothing is ever added to it.

## Rewriting a doc on the list

One pull request rewrites one doc. For everything that it cuts:

- **It is built:** a test has to show it. Add the test when there is none.
- **It isn't built:** move it to the issue of its vertical first, because the doc is the only record.
- **It has a reason** that is nowhere else: keep the reason in the doc if it is about the language, and in a comment if it is about the code.
- **Another doc links to it:** fix the link in the same pull request.
