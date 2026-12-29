---
name: system-design
description: "The design standard for this repo: the principles that decide where code belongs, what a module owns and when a design has to change before a feature is added. Use before writing or changing production code, when planning a refactoring, and when reviewing a pull request."
---

# System design

The engineer and the reviewer follow the same standard. Working code with a wrong design is not done.

The words **module**, **interface**, **depth** and **seam** mean what `/codebase-design` says. For C# itself, use `/modern-csharp`.

## Before you write code

Read the module you are about to change, not only the lines. Then answer these, and put the answers in the pull request under **Design** in a few sentences:

1. **Owner.** Which module owns this knowledge or decision? If none does, which new one should?
2. **Reason to change.** Does the change fit the one reason that module has to change? If not, it goes elsewhere.
3. **Existing rule.** Is the rule, or a part of it, already written somewhere? Search for it. Use it or move it; don't write it again.
4. **State.** Which mutable state does this add, who owns it, and when does it end? Can a parameter, a result or a new type replace it?
5. **Deletion.** What does the change make unnecessary? Delete it in the same change.

A change that only fixes a typo, a text or a test needs no Design section.

## Change the design first

Stop and change the design, or hand back with the question, when:

- the fix is a special case, a flag or an exception for one caller;
- the fix repairs an earlier fix in the same place;
- the module already has another reason to change, and this adds one more;
- you must know what another module does inside to get it right;
- the same change is needed in more than two places;
- you save, change and restore a field, or need calls to happen in an order that nothing enforces.

Say what is wrong with the design, what it should be, what it costs, and how Kotlin and C# solve it. Never patch around it, and never leave it for later without saying so.

## Principles

### Responsibilities
- **Single responsibility.** A module has one reason to change. Reasons come from what the program is asked to do, not from bug fixes.
- **Cohesion.** Parts are together because they do one task, not because they run at the same time or are of the same kind.
- **Common closure.** What changes together lives together; what changes for different reasons lives apart.
- **Information expert.** Behavior goes where the data is.
- **Information hiding.** A module hides one decision that may change. Don't split by the order in which things run: that spreads one decision over many modules.
- **Protected variations.** A stable interface goes around what is known to vary.

### Interfaces
- **Deep modules.** Much behavior behind a small interface. A simple interface matters more than a simple implementation.
- **Interface segregation.** A caller sees only what it needs.
- **Explicit dependencies.** What a module needs is in its constructor or parameters.
- **Law of Demeter; tell, don't ask.** Don't reach through one object into another. Ask the object to act instead of deciding on its state from outside.
- **Command-query separation.** A method changes something or answers a question. A question never reports an error.

### Dependencies
- **Acyclic and stable.** Dependencies point one way, toward what changes less.
- **Dependency inversion.** Rules don't depend on details such as a file format.
- **Different layer, different abstraction.** A phase works in its own terms and carries nothing that only a later one needs.
- **Connascence.** If a change in one place forces a change in another, the two are coupled. The stronger the coupling, the closer they must be. Order and shared values are strong; a shared name is weak.
- **Temporal coupling.** If B must run after A, let B need a result that only A can produce.

### Types and state
- **Liskov substitution.** A caller doesn't ask which subtype it has. Type tests on a base type mean that a fact is missing on the base type.
- **Composition over inheritance.**
- **Open to extension** where a second variation exists. Before that, it is over-engineering.
- **Illegal states can't be represented.** No flag beside a value that says whether it is valid, and no field that is valid only at certain times.
- **Parse, don't validate.** A check returns a type that proves it was done, so nobody checks again.
- **Immutable results.** State that must change has one owner and a short life. Rules are functions from values to values.

### Simplicity
- **Beck's four rules,** in this order: the tests pass, the code shows its intention, nothing is duplicated, there is nothing extra.
- **Don't repeat yourself** is about knowledge. One rule written in two ways is duplication. Two rules that look alike but change for different reasons are not.
- **The wrong abstraction** costs more than duplication. Shared code that collects flags and special cases goes back into its callers, and is then extracted anew.
- **You aren't gonna need it.** No code without a user today.

### Best practices
- Use the smells that `/code-review` lists. Also watch for **temporary fields** (set only during some calls) and **long parameter lists**.
- **Test features, not code.** Tests go through a module's interface, so that a refactoring doesn't break them.
- **A new case is pointed out.** When a node, symbol or member kind is added, the C# compiler or a test names every place that must handle it.
- **Guard the design.** A rule that a small test can check, such as an allowed dependency, gets that test.

## In this compiler

- **Partial classes organize the files of one responsibility.** They separate nothing: all parts share all fields. A new responsibility gets a class of its own, never another partial file.
- **Length alone is no fault,** and splitting a class only to make it shorter helps nobody. Length together with several reasons to change is the fault.
- **Resolving answers, checking reports.** Finding out what a name, type or member is returns a result that says found, missing or unknown. Only a check turns it into an error.
- **Nothing is reported and then taken back.** Work out first whether something is an error. Don't look into the collected errors to learn what happened, and don't remove any.
- **Broken code is never interpreted.** The parser contains a mistake, and no phase guesses what was meant. Where something is unknown, later phases stay silent about it.
- **Trying something out leaves no trace.** A trial has state of its own, which is dropped with it.
- **Silk and .NET symbols answer the same questions** through the same members.

Some code breaks these rules today. Don't add to it, and don't copy its style. Where your change touches it, improve what you touch if that stays small, and name the rest in the pull request.

## Reviewing

Review the design before the details, and against the whole module, not only the diff: a pull request can look fine and still be the fiftieth file of a class that does too much.

1. Read the **Design** section and check it against the code. If it is missing or wrong, that is a finding.
2. Go through "Change the design first". A change that meets one of its points is a finding, unless the pull request changes the design.
3. Search for the rule that the change implements. If it already exists elsewhere, that is a finding.
4. Name the principle, show the lines, say what it costs, and say what the design should be. Without a cost or a better design, leave it out.

A design finding blocks the merge like a bug does. "It works", "it is only a small addition" and "the code around it is like that" don't settle one. If fixing it does not fit into the pull request, the redesign is done first, in one of its own.

## Reviewing a whole codebase

- Start where the code is both complex and often changed: `git log` shows how often, and which files change together.
- Trace a real coming change through the code and count the places it touches.
- Before a large refactoring, record what the code does now, so that you can compare it after every step.
- Split a class that does too much in steps: give a responsibility its own class with its own state, move the callers, delete the old code. A split that must pass half of the old class along is worse than none.

[SOURCES.md](SOURCES.md) says where the principles come from.
