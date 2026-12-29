# Chapter 0: Introduction

Silk is a statically typed language for .NET. Its syntax takes much from Kotlin and Swift. What a program does follows .NET, so if you know C#, you know most of it already.

These chapters are about the rest: where Silk differs from C#, had to choose, or may surprise you. The exact behaviour is in the compiler and its tests.

The goals of the language, what is in scope and what isn't are in the [language principles](../language-principles.md). Silk is not finished: the [roadmap](../../plan/README.md) says what works today.

## Reading the Examples

Most examples leave out the `Main` function around them. A comment says what a line gives or prints, and `ERROR` marks a line that the compiler rejects:

```silk
let count = 10
Print(count + 1)     // 11
count = 20           // ERROR: a 'let' can't be assigned again
```

"Not built yet" marks what is decided but doesn't work yet, with a link to the issue that will build it.
