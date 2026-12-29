# Design rules of the compiler

What the principles of the `system-design` skill mean in this repo. Engineers follow them, and reviewers check them.

- **Partial classes organize the files of one responsibility.** They separate nothing: all parts share all fields. A new responsibility gets a class of its own, never another partial file.
- **Resolving answers, checking reports.** Finding out what a name, type or member is returns a result that says found, missing or unknown. Only a check turns it into an error. [Kotlin](https://github.com/JetBrains/kotlin/blob/master/docs/fir/fir-basics.md) separates the two the same way.
- **Nothing is reported and then taken back.** Work out first whether something is an error. Don't look into the collected errors to learn what happened, and don't remove any.
- **Broken code is never interpreted.** The parser contains a mistake, and no phase guesses what was meant. Where something is unknown, later phases stay silent about it.
- **Trying something out leaves no trace.** A trial has state of its own, which is dropped with it.
- **Results don't change once a phase is done.** A phase works in its own terms and carries no data that only a later one needs.
- **Silk and .NET symbols answer the same questions** through the same members.
- **A new kind of node, symbol or member is pointed out** by the C# compiler or a test in every place that must handle it.

When a design is in question, check how Kotlin and C# solve it. Following them is not a goal in itself.

Some code breaks these rules today. It is changed step by step, and nothing new is added to it.
