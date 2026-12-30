---
name: code-comments
description: "Read before writing, changing or reviewing any code, every time, including one-line edits. Carries the guidance for comments, XML documentation, names and error messages."
---

# Code comments

A comment is written for the next person who reads the code, and an error message for the person whose program just failed. Each earns its place by being **short**, **readable** and **relevant**. Everything below is those three words applied; where a case isn't covered, judge it by them.

## Short

A comment is quick reference: one line by default, and two short sentences at most. An example in a code block of its own sits outside that. It says what the thing is or does, plus the one reason a reader needs to use or change it safely. A method's doc names what it does in a few words; the cases it handles stay in its body and its tests.

XML documentation is a comment too, and the limit holds for each of its tags:

- **`<summary>`** is the comment. One line fits on one line: `/// <summary>Finds the overload that a call means.</summary>`.
- **`<param>`, `<returns>` and the like** are written only for what the name and the type don't say, such as what `null` means. None is written to complete the set.
- **`<remarks>`** is only for a public API whose users need more than the summary.

## Readable

A comment reads as plain English at first glance. Write it the way a careful engineer would explain the code to a colleague: everyday words, ordinary sentence order, one idea at a time, in complete sentences. If a sentence needs a second reading, rewrite it; two short sentences beat one dense one.

Use the precise technical term where it is the right word, and everyday words everywhere else.

- **Words about the things themselves.** Say what happens to the things the code works on: the class, the call, the argument. Name a parameter, or any exact thing, in inline code or a `cref` only where that helps the reader find it. A sentence built mostly of code is decoded, not read.
- **Examples for what's hard.** Give an example only for an important or complex case, in a code block of its own. Something simple is said in words alone.

A method's doc in that spirit:

```csharp
/// <summary>
/// Checks an assignment, or a compound assignment such as <c>+=</c>. The value is checked even when the target
/// can't be assigned, so mistakes in it are still reported.
/// </summary>
```

Names follow the same aim: spelled out in full, and named for what they hold or do. A method's name says what it does, and nothing it doesn't.

## Relevant

A comment tells the reader something they need and the code doesn't already show.

- **Above a type**, it says what the thing is and what it holds, so a reader new to the code knows both from the doc alone. It doesn't retell how the type works. When its name and its members already say all that, write none.
- **Above a method, property or field**, it says what a caller can't see from the name and the signature. When those already say it, write none.
- **In a body**, it explains what the lines can't show: why it's done this way, an ordering that matters, a trap. It sits above the first line it explains. A comment that only restates the line is noise.
- **Code that confuses** is made clearer before a comment is reached for: a better name, a smaller method, a tighter type, a condition that says what it tests. A comment is for what remains.
- **A comment stays true.** A comment in code you change is yours too: update it, or delete it if it no longer helps.

## Error messages

An error message says what is wrong, directly, in the fewest plain words, the way a person would say it out loud. It gives a reason only where the reader would otherwise not know how to fix the mistake.

## Code is its own source of truth

Comments and names describe the code as it is, in the present tense, and state any reason in place. They cite no issue, bug, pull request, spec section, ADR, plan or other document, review finding or milestone, and say nothing of what the code used to do or will do: a reason worth citing is worth writing out where it has to hold. A test or file is named for what it covers.

## Before you open a pull request

Audit every comment, name and error message you added or changed, and every comment on or in a member you changed. Code that only moved doesn't count.

- Each comment, or each tag of an XML doc, is at most two short sentences and reads at first glance.
- It is true of the code as it stands, and tells the reader something the code doesn't.
- It cites no issue, document or other record, and says nothing of the past or the future.
- Each name is spelled out and says what the thing holds or does, and nothing it doesn't.
- Each error message says what is wrong in the fewest plain words.

A reviewer audits the same, and a comment that fails the audit is a finding.
