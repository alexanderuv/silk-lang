# Technical Research: Silk Parser Foundation

**Feature**: 002-silk-parser
**Date**: 2026-02-05

## Overview

This document captures the technical research and design decisions for implementing the Silk parser. All NEEDS CLARIFICATION items from the planning phase are resolved here.

---

## 1. Parser Architecture

### Decision: Recursive Descent + Pratt Parser Hybrid

**Chosen approach**: Use recursive descent for declarations and statements, Pratt parsing for expressions.

**Rationale**:
- Recursive descent is easy to understand, debug, and extend
- Pratt parsing handles operator precedence elegantly without deep nesting
- This hybrid is used by many successful language implementations (Rust, Swift, TypeScript)

**Alternatives considered**:
- **LL(k) parser generator** (ANTLR): Rejected due to external dependency, harder to customize error recovery
- **LR parser generator** (LALR): Rejected due to poor error messages, harder to debug
- **Pure Pratt parser**: Rejected because declarations don't fit the operator precedence model well
- **Packrat/PEG parser**: Rejected due to memory overhead for memoization

---

## 2. Operator Precedence Implementation

### Decision: Precedence Enum with Binding Power

Based on the Silk grammar specification, the operator precedence table (15 levels) maps to binding powers:

```csharp
public enum Precedence
{
    None = 0,
    Assignment = 10,      // = += -= *= /= %= (right-associative)
    Elvis = 20,           // ?: (right-associative)
    Disjunction = 30,     // || (left-associative)
    Conjunction = 40,     // && (left-associative)
    Equality = 50,        // == != === !== (left-associative)
    Comparison = 60,      // < > <= >= (left-associative)
    TypeCheck = 70,       // is !is (left-associative)
    Containment = 80,     // in !in (left-associative)
    Range = 90,           // ... ..< (left-associative)
    Additive = 100,       // + - (left-associative)
    Multiplicative = 110, // * / % (left-associative)
    TypeCast = 120,       // as as? (left-associative)
    Prefix = 130,         // + - ! ++ -- (right-associative)
    Postfix = 140,        // ++ -- !! (left-associative)
    Call = 150,           // () [] . ?. (left-associative)
}
```

**Rationale**: Gaps between levels (10s) allow future insertion without renumbering.

**Associativity handling**:
- Left-associative: Use `precedence + 1` as minimum for right operand
- Right-associative: Use `precedence` as minimum for right operand

---

## 3. Multi-character Operator Formation

### Decision: Parser-level Combination

The lexer emits single-character tokens. The parser combines them into compound operators.

**Implementation**:

```csharp
// Check for compound operators
private bool TryMatchCompound(params TokenKind[] kinds)
{
    for (int i = 0; i < kinds.Length; i++)
    {
        if (Peek(i).Kind != kinds[i]) return false;
    }
    return true;
}

// Example usage
if (TryMatchCompound(TokenKind.Equals, TokenKind.Equals))
{
    Advance(); Advance();
    return new BinaryOperator(BinaryOperatorKind.Equals, span);
}
```

**Compound operators formed by parser**:

| Tokens | Compound Operator | Notes |
|--------|-------------------|-------|
| `=` `=` | `==` | Equality |
| `!` `=` | `!=` | Not equal |
| `=` `=` `=` | `===` | Reference equality |
| `!` `=` `=` | `!==` | Reference not equal |
| `<` `=` | `<=` | Less or equal |
| `>` `=` | `>=` | Greater or equal |
| `&` `&` | `&&` | Logical AND |
| `|` `|` | `\|\|` | Logical OR |
| `?` `:` | `?:` | Elvis |
| `?` `.` | `?.` | Safe call |
| `-` `>` | `->` | Arrow |
| `.` `.` `.` | `...` | Inclusive range |
| `.` `.` `<` | `..<` | Exclusive range |
| `+` `=` | `+=` | Add-assign |
| `-` `=` | `-=` | Sub-assign |
| `*` `=` | `*=` | Mul-assign |
| `/` `=` | `/=` | Div-assign |
| `%` `=` | `%=` | Mod-assign |
| `+` `+` | `++` | Increment |
| `-` `-` | `--` | Decrement |
| `!` `!` | `!!` | Not-null assertion |
| `!` `in` | `!in` | Not in |
| `!` `is` | `!is` | Not is |
| `as` `?` | `as?` | Safe cast |

**Rationale**: This approach avoids the `>>` ambiguity with nested generics like `List<Map<K, V>>`.

---

## 4. Generic vs Comparison Disambiguation

### Decision: Context-sensitive Lookahead Heuristic

When seeing `identifier <`, determine whether `<` starts type arguments or is a comparison.

**Heuristic algorithm**:

```
1. After identifier, if `<` appears:
2. Try to parse as type arguments with speculative lookahead
3. Type arguments are valid if:
   a. Followed by valid type pattern (identifier, nullable, function type)
   b. Properly closed by `>` (possibly multiple for nested)
   c. NOT followed by binary operator that would make comparison more likely
4. If type arguments parse succeeds AND makes contextual sense:
   - Accept as type arguments
5. Otherwise:
   - Treat as comparison operator
```

**Contextual hints favoring type arguments**:
- Followed by `(` (constructor/function call)
- Followed by `.` (member access)
- Followed by `{` (potential trailing lambda)
- In declaration context (function, class, etc.)

**Contextual hints favoring comparison**:
- Right operand is numeric literal
- In expression context without call suffix
- Right operand starts with unary operator

---

## 5. Error Recovery Strategy

### Decision: Error Node Insertion with Synchronization

**Approach**: When encountering unexpected tokens, create error nodes and skip to synchronization points.

**Synchronization tokens by context**:

| Context | Sync Tokens |
|---------|-------------|
| Compilation unit | `func`, `class`, `struct`, `interface`, `object`, `extension`, `enum`, `let`, `var` |
| Class/struct body | `func`, `let`, `var`, `init`, `deinit`, `subscript`, `}` |
| Block | `;`, `}`, `let`, `var`, `for`, `while`, `if`, `when`, `return`, `break`, `continue` |
| Expression | `)`, `]`, `}`, `,`, `;` |

**Error node structure**:

```csharp
public sealed class ErrorNode : SyntaxNode
{
    public TextSpan Span { get; }
    public string Message { get; }
    public ImmutableArray<SyntaxNode> PartialChildren { get; }
    public ImmutableArray<Token> SkippedTokens { get; }
}
```

**Recovery algorithm**:

```
On unexpected token:
  1. Report diagnostic: "Unexpected '{actual}', expected '{expected}'"
  2. Capture any successfully parsed children
  3. Skip tokens until synchronization point or EOF
  4. Create ErrorNode with span, message, children, skipped tokens
  5. Resume parsing at synchronization point
```

---

## 6. AST Node Design

### Decision: Sealed Classes with Readonly Properties

**Approach**: Each AST node is a sealed class with immutable properties.

**Base class design**:

```csharp
public abstract class SyntaxNode
{
    /// <summary>
    /// The span of source text this node covers.
    /// </summary>
    public abstract TextSpan Span { get; }

    /// <summary>
    /// The children of this node (for traversal).
    /// </summary>
    public abstract IEnumerable<SyntaxNode> Children { get; }

    /// <summary>
    /// Accepts a visitor for the visitor pattern.
    /// </summary>
    public abstract void Accept(SyntaxNodeVisitor visitor);

    /// <summary>
    /// Accepts a visitor that returns a value.
    /// </summary>
    public abstract T Accept<T>(SyntaxNodeVisitor<T> visitor);
}
```

**Key node patterns**:

```csharp
// Expression nodes
public sealed class BinaryExpression : Expression
{
    public Expression Left { get; }
    public BinaryOperatorKind Operator { get; }
    public Expression Right { get; }
    public override TextSpan Span => TextSpan.FromBounds(Left.Span.Start, Right.Span.End);
}

// Declaration nodes
public sealed class FunctionDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token FuncKeyword { get; }
    public Token Name { get; }
    public ImmutableArray<TypeParameter> TypeParameters { get; }
    public ImmutableArray<Parameter> Parameters { get; }
    public TypeSyntax? ReturnType { get; }
    public ImmutableArray<TypeConstraint> Constraints { get; }
    public FunctionBody? Body { get; }
}
```

**Rationale**:
- Sealed classes prevent invalid inheritance
- Readonly properties ensure immutability (important for caching, analysis)
- Span computed from children avoids redundant storage

---

## 7. Trivia Handling

### Decision: Preserve Trivia on Tokens (from Lexer)

The lexer already attaches leading and trailing trivia to tokens. The parser preserves this by storing tokens in the AST where syntactically significant.

**Strategy**:
- Structural tokens (keywords, operators) are stored in AST nodes
- Trivia travels with those tokens
- Pretty-printer uses trivia to preserve formatting

Example for `func`:
```csharp
public sealed class FunctionDeclaration : Declaration
{
    public Token FuncKeyword { get; }  // Carries leading trivia (comments, whitespace)
    // ...
}
```

---

## 8. Lambda Parsing

### Decision: Unified Block/Lambda Parsing

Parsing `{` can start either:
- A block (statements)
- A lambda expression (parameters + statements)

**Disambiguation algorithm**:

```
On seeing `{`:
1. If followed by `}` → empty block
2. If followed by identifier + `:` → lambda with typed parameter
3. If followed by identifier(s) + `->` → lambda with inferred parameters
4. Otherwise → block
```

The implicit `it` parameter is handled semantically (later phase), not syntactically.

---

## 9. Trailing Lambda Syntax

### Decision: Parse Trailing Lambda After Call Parentheses

```silk
list.Map { x -> x * 2 }     // Trailing lambda
list.Map({ x -> x * 2 })    // Regular argument
```

**Implementation**:

```csharp
// After parsing call arguments
if (Current.Kind == TokenKind.OpenBrace)
{
    // Could be trailing lambda
    var lambda = ParseLambdaExpression();
    call = call.WithTrailingLambda(lambda);
}
```

This is done unconditionally at parse time. Semantic analysis validates whether the callee accepts a trailing lambda.

---

## 10. Type Syntax Parsing

### Decision: Separate TypeSyntax Hierarchy

Type syntax nodes are distinct from value expressions:

```csharp
public abstract class TypeSyntax : SyntaxNode { }

public sealed class SimpleTypeSyntax : TypeSyntax
{
    public Token Name { get; }
    public ImmutableArray<TypeSyntax> TypeArguments { get; }
}

public sealed class NullableTypeSyntax : TypeSyntax
{
    public TypeSyntax ElementType { get; }
    public Token QuestionToken { get; }
}

public sealed class FunctionTypeSyntax : TypeSyntax
{
    public TypeSyntax? ReceiverType { get; }
    public ImmutableArray<TypeSyntax> ParameterTypes { get; }
    public TypeSyntax ReturnType { get; }
}
```

**Rationale**: Types and expressions have different semantics. Separating them:
- Makes the AST more type-safe
- Simplifies visitor implementation
- Enables targeted type validation

---

## 11. Visitor Pattern Design

### Decision: Dual Visitor Interfaces

```csharp
// Void visitor (for traversal, printing)
public abstract class SyntaxNodeVisitor
{
    public virtual void DefaultVisit(SyntaxNode node) { }
    public virtual void VisitBinaryExpression(BinaryExpression node) => DefaultVisit(node);
    public virtual void VisitFunctionDeclaration(FunctionDeclaration node) => DefaultVisit(node);
    // ... one method per node type
}

// Returning visitor (for transformation, analysis)
public abstract class SyntaxNodeVisitor<T>
{
    public virtual T DefaultVisit(SyntaxNode node) => default!;
    public virtual T VisitBinaryExpression(BinaryExpression node) => DefaultVisit(node);
    public virtual T VisitFunctionDeclaration(FunctionDeclaration node) => DefaultVisit(node);
    // ... one method per node type
}
```

**Rationale**:
- Void visitor is simpler for traversal operations
- Generic visitor enables transformations and queries
- Virtual default methods allow partial visitor implementations

---

## 12. Pretty Printer Design

### Decision: Visitor-based Recursive Printer

```csharp
public sealed class PrettyPrinter : SyntaxNodeVisitor
{
    private readonly StringBuilder _output = new();
    private int _indentLevel = 0;

    public string Print(SyntaxNode node)
    {
        node.Accept(this);
        return _output.ToString();
    }

    public override void VisitBinaryExpression(BinaryExpression node)
    {
        var needsParens = /* precedence check */;
        if (needsParens) Append("(");
        node.Left.Accept(this);
        Append($" {GetOperatorText(node.Operator)} ");
        node.Right.Accept(this);
        if (needsParens) Append(")");
    }

    // ... other visit methods
}
```

**Minimal parentheses**: The printer inserts parentheses only when needed to preserve semantics (when child precedence is lower than parent).

---

## 13. Performance Considerations

### Decision: Lazy Token Stream with Lookahead Buffer

**Approach**: Don't materialize all tokens upfront. Use a small lookahead buffer.

```csharp
public sealed class Parser
{
    private readonly Lexer _lexer;
    private readonly List<Token> _buffer = new(4);  // Small lookahead buffer
    private int _position;

    private Token Current => Peek(0);

    private Token Peek(int offset)
    {
        while (_position + offset >= _buffer.Count)
        {
            _buffer.Add(_lexer.NextToken());
        }
        return _buffer[_position + offset];
    }

    private void Advance()
    {
        _position++;
        // Optionally trim buffer when it gets too large
    }
}
```

**Rationale**:
- Minimal memory for lexer-to-parser interface
- Most parsing needs only 1-3 token lookahead
- Generic disambiguation may need more, but temporarily

---

## 14. String Interpolation AST

### Decision: Decomposed String Representation

The lexer provides multi-token representation:
- `StringStart` (opening quote)
- `StringContent` (literal portions)
- `InterpolatedIdentifier` or `InterpolationStart`/`InterpolationEnd` (interpolated parts)
- `StringEnd` (closing quote)

The parser assembles these into:

```csharp
public sealed class InterpolatedStringExpression : Expression
{
    public ImmutableArray<InterpolatedStringPart> Parts { get; }
}

public abstract class InterpolatedStringPart : SyntaxNode { }

public sealed class InterpolatedStringText : InterpolatedStringPart
{
    public string Text { get; }
}

public sealed class InterpolatedStringInterpolation : InterpolatedStringPart
{
    public Expression Expression { get; }
}
```

---

## 15. When Expression Parsing

### Decision: Statement-like Entries with Pattern Conditions

```csharp
public sealed class WhenExpression : Expression
{
    public Expression? Subject { get; }
    public ImmutableArray<WhenEntry> Entries { get; }
}

public sealed class WhenEntry : SyntaxNode
{
    public ImmutableArray<WhenCondition> Conditions { get; }
    public SyntaxNode Body { get; }  // Expression or Block
    public bool IsElse { get; }
}

public abstract class WhenCondition : SyntaxNode { }

public sealed class ExpressionWhenCondition : WhenCondition
{
    public Expression Expression { get; }
}

public sealed class InWhenCondition : WhenCondition
{
    public bool Negated { get; }
    public Expression Range { get; }
}

public sealed class IsWhenCondition : WhenCondition
{
    public bool Negated { get; }
    public TypeSyntax Type { get; }
}
```

---

## Summary of Key Decisions

| Area | Decision | Rationale |
|------|----------|-----------|
| Parser architecture | Recursive descent + Pratt | Best of both worlds |
| Operator formation | Parser-level combination | Avoids `>>` ambiguity |
| Generic disambiguation | Context-sensitive lookahead | Handles all cases correctly |
| Error recovery | Error node insertion + sync | Multiple errors per file |
| AST nodes | Sealed classes, immutable | Type safety, caching |
| Trivia | Preserved on tokens | Formatting preservation |
| Lambda parsing | Unified with blocks | Single entry point |
| Type syntax | Separate hierarchy | Type safety in AST |
| Visitor | Dual interfaces | Flexibility |
| Pretty printer | Visitor-based | Composable, extensible |
| Performance | Lazy token buffer | Memory efficient |
