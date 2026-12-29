#!/usr/bin/env python3
"""Checks that the docs stay short enough to read, as docs/agents/specs.md asks.

usage: scripts/check-docs.py
"""
import re
import sys
from pathlib import Path

MAX_LINES = 300
MAX_WORDS = 80
"""The most words in a paragraph, a list item or a table row."""

ROOT = Path(__file__).resolve().parent.parent
DOCS = ["docs/**/*.md", "CONTEXT.md", "plan/README.md", "grammar/README.md"]

NOT_REWRITTEN = {
    "CONTEXT.md": 4913,
    "docs/dotnet-runtime-semantics.md": 21866,
    "docs/lang-spec/01-lexical-structure.md": 2587,
    "docs/lang-spec/02-grammar.md": 2622,
    "docs/lang-spec/03-types.md": 6154,
    "docs/lang-spec/04-declarations.md": 19825,
    "docs/lang-spec/05-expressions.md": 6892,
    "docs/lang-spec/06-statements.md": 5470,
    "docs/lang-spec/07-null-safety.md": 4565,
    "docs/lang-spec/08-generics.md": 3322,
    "docs/lang-spec/09-operator-overloading.md": 1621,
    "docs/lang-spec/10-interoperability.md": 5407,
    "docs/lang-spec/appendix-a-precedence.md": 1044,
    "docs/lang-spec/appendix-b-keywords.md": 886,
    "docs/lang-spec/appendix-c-stdlib.md": 847,
    "plan/README.md": 6280,
}
"""The docs from before the limits, with the most words each may have. A rewrite takes its doc off this list."""

STARTS_BLOCK = re.compile(r"\s*(?:[-*+] |\d+[.)] |\||#)")
RULE_NUMBER = re.compile(r"\brules? \[?\d+\.\d+", re.I)


def blocks(lines):
    """Yields the first line number and the text of each paragraph, list item, table row and heading outside code."""
    start, text, in_code = 0, [], False
    for number, line in enumerate(lines, 1):
        line = re.sub(r"^\s*(?:> ?)+", "", line)
        fence = line.lstrip().startswith("```")
        if text and (fence or not line.strip() or STARTS_BLOCK.match(line)):
            yield start, " ".join(text)
            text = []
        if fence:
            in_code = not in_code
        elif not in_code and line.strip():
            start = start if text else number
            text.append(line)
    if text:
        yield start, " ".join(text)


def problems(name, content):
    if name in NOT_REWRITTEN:
        words = len(content.split())
        if words > NOT_REWRITTEN[name]:
            yield f"{name}: grew from {NOT_REWRITTEN[name]} to {words} words, and waits to be rewritten shorter"
        return
    lines = content.splitlines()
    if len(lines) > MAX_LINES:
        yield f"{name}: {len(lines)} lines, at most {MAX_LINES}"
    for number, text in blocks(lines):
        if len(text.split()) > MAX_WORDS:
            yield f"{name}:{number}: a paragraph of {len(text.split())} words, at most {MAX_WORDS}"
        if RULE_NUMBER.search(text):
            yield f"{name}:{number}: a rule number"


def main():
    docs = {path.relative_to(ROOT).as_posix(): path for pattern in DOCS for path in ROOT.glob(pattern)}
    found = [f"{name}: is on the list but does not exist" for name in NOT_REWRITTEN if name not in docs]
    for name, path in sorted(docs.items()):
        found += problems(name, path.read_text(encoding="utf-8"))
    if found:
        print("\n".join(found))
        sys.exit("The docs give direction and don't retell the code. See docs/agents/specs.md.")
    print(f"{len(docs)} docs are within the limits, {len(NOT_REWRITTEN)} of them still to be rewritten.")


if __name__ == "__main__":
    main()
