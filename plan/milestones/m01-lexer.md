# Milestone 1: Project Structure & Lexer

**Duration**: Weeks 1-2
**Status**: Not Started
**Dependencies**: None

## Objectives

1. Establish project structure and build configuration
2. Implement complete lexer for Silk language
3. Create diagnostic infrastructure for error reporting
4. Achieve >95% test coverage on lexer

## Tasks

### Week 1: Project Setup & Core Infrastructure

- [ ] Create solution structure
  - [ ] `Silk.sln` at repository root
  - [ ] `src/Silk.Compiler/` - main compiler library
  - [ ] `src/Silk.Cli/` - command-line tool
  - [ ] `tests/Silk.Compiler.Tests/` - unit tests
  - [ ] `tests/Silk.Integration.Tests/` - end-to-end tests
  - [ ] `samples/` - example Silk files

- [ ] Configure build
  - [ ] Target .NET 8.0
  - [ ] Enable nullable reference types
  - [ ] Configure code analysis (IDE0xxx rules)
  - [ ] Set up test runner

- [ ] Implement `SourceText` class
  - [ ] Immutable source representation
  - [ ] Line/column tracking
  - [ ] Substring extraction
  - [ ] Source file path tracking

- [ ] Implement `TextSpan` struct
  - [ ] Start position
  - [ ] Length
  - [ ] End position (computed)

- [ ] Implement `Diagnostic` infrastructure
  - [ ] `DiagnosticSeverity` enum (Error, Warning, Info)
  - [ ] `DiagnosticDescriptor` for error definitions
  - [ ] `Diagnostic` class with span, message, code
  - [ ] `DiagnosticBag` for collecting diagnostics

### Week 2: Lexer Implementation

- [ ] Implement `TokenKind` enum
  - [ ] Keywords (50+)
  - [ ] Operators (30+)
  - [ ] Punctuation (15+)
  - [ ] Literals (identifiers, numbers, strings)
  - [ ] Trivia (whitespace, comments)

- [ ] Implement `Token` struct
  - [ ] Kind
  - [ ] Text span
  - [ ] Value (for literals)
  - [ ] Leading/trailing trivia

- [ ] Implement `Lexer` class
  - [ ] Character-by-character scanning
  - [ ] Keyword recognition
  - [ ] Number literal parsing (int, long, float, double, hex, binary)
  - [ ] String literal parsing (regular, raw, multiline)
  - [ ] String interpolation tokenization
  - [ ] Operator recognition (including multi-char)
  - [ ] Comment handling (line, block, nested)
  - [ ] Unicode identifier support
  - [ ] Error recovery (invalid characters)

- [ ] Implement lexer tests
  - [ ] Keyword tests (all keywords)
  - [ ] Operator tests (all operators)
  - [ ] Number literal tests (edge cases)
  - [ ] String literal tests (escapes, interpolation)
  - [ ] Comment tests
  - [ ] Error tests (invalid tokens)
  - [ ] Position tracking tests

## Token Reference

### Hard Keywords
```
abstract   as         break      by         catch      class
const      continue   deinit     do         else       enum
false      final      finally    for        func       get
if         import     in         init       interface  internal
is         let        local      mutating   namespace  null
object     open       operator   out        override   private
protected  public     ref        return     sealed     self
set        stackalloc struct     subscript  super      throw
true       try        var        vararg     when       where
while
```

### Soft Keywords
```
extension  field      infix      it
```

### Operators
```
+    -    *    /    %    =    ==   !=   ===  !==
<    >    <=   >=   &&   ||   !    ?.   ?:   !!
?    ++   --   +=   -=   *=   /=   %=   ->   ...
..<  &    |    ^    ~    <<   >>   \
```

### Punctuation
```
(  )  {  }  [  ]  ,  .  :  ;  @  $
```

## Acceptance Criteria

- [ ] All 50+ keywords recognized correctly
- [ ] All operators including compound operators work
- [ ] Number literals: `123`, `123L`, `0xFF`, `0b1010`, `3.14`, `3.14f`, `1e10`
- [ ] String literals: `"hello"`, `"""multiline"""`, `"$var"`, `"${expr}"`
- [ ] Comments: `// line`, `/* block */`, `/* nested /* block */ */`
- [ ] Position tracking accurate to character
- [ ] Invalid character produces diagnostic, doesn't crash
- [ ] >95% code coverage on lexer module

## Test Plan

```csharp
[Fact]
public void Lexer_Keywords_AllRecognized()
{
    var keywords = new[] { "func", "let", "var", "class", "struct", /* ... */ };
    foreach (var kw in keywords)
    {
        var tokens = Lex(kw);
        Assert.Single(tokens);
        Assert.Equal(GetKeywordKind(kw), tokens[0].Kind);
    }
}

[Fact]
public void Lexer_StringInterpolation_SimpleVariable()
{
    var tokens = Lex("\"Hello, $name!\"");
    // STRING_START, STRING_PART, INTERPOLATION_START, IDENTIFIER,
    // INTERPOLATION_END, STRING_PART, STRING_END
}

[Fact]
public void Lexer_Numbers_AllFormats()
{
    Assert.Equal(123, Lex("123")[0].Value);
    Assert.Equal(123L, Lex("123L")[0].Value);
    Assert.Equal(0xFF, Lex("0xFF")[0].Value);
    Assert.Equal(3.14, Lex("3.14")[0].Value);
}

[Fact]
public void Lexer_SelfKeyword_Recognized()
{
    var tokens = Lex("self.Name");
    Assert.Equal(TokenKind.Self, tokens[0].Kind);
    Assert.Equal(TokenKind.Dot, tokens[1].Kind);
    Assert.Equal(TokenKind.Identifier, tokens[2].Kind);
}
```

## Deliverables

1. `Silk.Compiler.dll` with working lexer
2. `Silk.Compiler.Tests.dll` with lexer tests
3. Test coverage report showing >95%
4. Sample `.silk` files demonstrating all token types

## Notes

- String interpolation requires careful token design for parser
- Consider `SyntaxTrivia` for whitespace/comments (Roslyn pattern)
- Lexer should be allocation-efficient (reusable buffer)
- `self` is used instead of `this` per lang-spec
- Block comments can be nested
