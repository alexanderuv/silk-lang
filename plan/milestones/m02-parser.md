# Milestone 2: Parser Foundation

**Duration**: Weeks 3-4
**Status**: Not Started
**Dependencies**: M1 (Lexer)

## Objectives

1. Define complete AST node hierarchy
2. Implement recursive descent parser for declarations
3. Implement Pratt parser for expressions
4. Create AST pretty-printer for debugging

## Tasks

### Week 3: AST Definition

- [ ] Define base AST types
  - [ ] `SyntaxNode` - base for all nodes
  - [ ] `SyntaxToken` - terminal wrapper
  - [ ] `SyntaxTrivia` - whitespace/comments

- [ ] Define expression nodes
  - [ ] `LiteralExpression` (int, float, string, bool, null)
  - [ ] `IdentifierExpression`
  - [ ] `BinaryExpression` (a + b, a && b, etc.)
  - [ ] `UnaryExpression` (!a, -a, ++a, a!!)
  - [ ] `CallExpression` (foo(a, b))
  - [ ] `MemberAccessExpression` (a.b)
  - [ ] `SafeCallExpression` (a?.b)
  - [ ] `IndexExpression` (a[i])
  - [ ] `IfExpression` (if ... else)
  - [ ] `WhenExpression` (when { ... })
  - [ ] `LambdaExpression` ({ x -> x + 1 })
  - [ ] `ThisExpression`
  - [ ] `SuperExpression`
  - [ ] `AsExpression` (a as Type)
  - [ ] `IsExpression` (a is Type)
  - [ ] `ElvisExpression` (a ?: b)
  - [ ] `StringTemplateExpression`
  - [ ] `ObjectCreationExpression` (Type(args))
  - [ ] `ParenthesizedExpression`

- [ ] Define statement nodes
  - [ ] `ExpressionStatement`
  - [ ] `ReturnStatement`
  - [ ] `ThrowStatement`
  - [ ] `WhileStatement`
  - [ ] `ForStatement`
  - [ ] `BreakStatement`
  - [ ] `ContinueStatement`
  - [ ] `ValDeclarationStatement`
  - [ ] `VarDeclarationStatement`
  - [ ] `AssignmentStatement`

- [ ] Define declaration nodes
  - [ ] `FunctionDeclaration`
  - [ ] `ClassDeclaration`
  - [ ] `InterfaceDeclaration`
  - [ ] `ObjectDeclaration`
  - [ ] `PropertyDeclaration`
  - [ ] `ParameterDeclaration`
  - [ ] `TypeParameterDeclaration`
  - [ ] `CompanionObjectDeclaration`
  - [ ] `InitBlockDeclaration`
  - [ ] `ConstructorDeclaration`

- [ ] Define type nodes
  - [ ] `NamedType`
  - [ ] `NullableType`
  - [ ] `FunctionType`
  - [ ] `GenericType`

- [ ] Define compilation unit
  - [ ] `CompilationUnit` (package, imports, declarations)
  - [ ] `ImportDirective`
  - [ ] `PackageDirective`

### Week 4: Parser Implementation

- [ ] Implement parser infrastructure
  - [ ] `Parser` class with token stream
  - [ ] Lookahead mechanism (2 tokens)
  - [ ] Match/Expect helper methods
  - [ ] Error recovery strategy

- [ ] Implement expression parser (Pratt)
  - [ ] Operator precedence table
  - [ ] Prefix parselets (literals, unary, grouping)
  - [ ] Infix parselets (binary, call, member access)
  - [ ] Postfix parselets (increment, not-null)

- [ ] Implement statement parser
  - [ ] Statement dispatch by leading token
  - [ ] Block parsing ({ ... })
  - [ ] Loop statement parsing
  - [ ] Control flow parsing

- [ ] Implement declaration parser
  - [ ] Modifier parsing (public, private, etc.)
  - [ ] Function parsing
  - [ ] Class parsing
  - [ ] Interface parsing
  - [ ] Property parsing

- [ ] Implement type parser
  - [ ] Named types with generics
  - [ ] Nullable type suffix
  - [ ] Function types

- [ ] Implement pretty-printer
  - [ ] AST → Silk source conversion
  - [ ] Configurable indentation
  - [ ] Round-trip validation tests

- [ ] Write parser tests
  - [ ] Expression precedence tests
  - [ ] Statement parsing tests
  - [ ] Declaration parsing tests
  - [ ] Error recovery tests

## Operator Precedence (Highest to Lowest)

| Precedence | Operators | Associativity |
|------------|-----------|---------------|
| 15 | `()` `[]` `.` `?.` `!!` | Left |
| 14 | `++` `--` (postfix) | Left |
| 13 | `!` `-` `+` (unary) `++` `--` (prefix) | Right |
| 12 | `as` `as?` | Left |
| 11 | `*` `/` `%` | Left |
| 10 | `+` `-` | Left |
| 9 | `..` `..<` | Left |
| 8 | `in` `!in` | Left |
| 7 | `is` `!is` | Left |
| 6 | `<` `>` `<=` `>=` | Left |
| 5 | `==` `!=` `===` `!==` | Left |
| 4 | `&&` | Left |
| 3 | `\|\|` | Left |
| 2 | `?:` | Right |
| 1 | `=` `+=` `-=` etc. | Right |

## Grammar Snippets

```ebnf
compilationUnit = packageDirective? importDirective* declaration*

declaration = functionDeclaration
            | classDeclaration
            | interfaceDeclaration
            | objectDeclaration
            | propertyDeclaration

functionDeclaration = modifiers "fun" typeParameters? identifier
                     "(" parameters ")" (":" type)? functionBody?

classDeclaration = modifiers "class" identifier typeParameters?
                   primaryConstructor? (":" delegationSpecifiers)?
                   classBody?

expression = assignment

assignment = disjunction (assignmentOp disjunction)*

disjunction = conjunction ("||" conjunction)*

conjunction = equality ("&&" equality)*

// ... etc following precedence table
```

## Acceptance Criteria

- [ ] All expression types parse correctly
- [ ] Operator precedence matches Kotlin
- [ ] Class/interface/function declarations parse
- [ ] Trailing lambda syntax works
- [ ] String interpolation parses into template expression
- [ ] Parse errors have meaningful messages
- [ ] Pretty-printer produces valid Silk
- [ ] >90% test coverage on parser

## Test Plan

```csharp
[Fact]
public void Parser_Precedence_MultiplicationBeforeAddition()
{
    var ast = Parse("1 + 2 * 3");
    // Should be: Binary(+, 1, Binary(*, 2, 3))
    Assert.IsType<BinaryExpression>(ast);
    var bin = (BinaryExpression)ast;
    Assert.Equal("+", bin.Operator);
    Assert.IsType<BinaryExpression>(bin.Right);
}

[Fact]
public void Parser_TrailingLambda_CallWithLambdaArg()
{
    var ast = Parse("list.map { it * 2 }");
    // Should parse as: Call(MemberAccess(list, map), [Lambda])
}

[Fact]
public void Parser_Class_WithPrimaryConstructor()
{
    var ast = Parse("class Person(val name: String, var age: Int)");
    var cls = Assert.IsType<ClassDeclaration>(ast);
    Assert.Equal("Person", cls.Name);
    Assert.Equal(2, cls.PrimaryConstructor.Parameters.Count);
}
```

## Deliverables

1. Complete AST node hierarchy
2. Working parser for all Silk constructs
3. Pretty-printer for debugging
4. Parser test suite

## Notes

- Consider visitor pattern for AST traversal
- Keep syntax nodes immutable
- Store parent references for navigation (optional, can compute)
- Error recovery: skip to next statement/declaration boundary
