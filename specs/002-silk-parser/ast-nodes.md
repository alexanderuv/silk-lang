# AST Node Specification: Silk Parser

**Feature**: 002-silk-parser
**Date**: 2026-02-05
**Source**: Derived from `/grammar/silk.ebnf`

This document specifies all AST node types for the Silk parser. Each node includes its properties, the grammar rule it represents, and example source code.

---

## Base Types

### SyntaxNode

Abstract base class for all AST nodes.

```csharp
public abstract class SyntaxNode
{
    public abstract TextSpan Span { get; }
    public abstract IEnumerable<SyntaxNode> Children { get; }
    public abstract void Accept(SyntaxNodeVisitor visitor);
    public abstract T Accept<T>(SyntaxNodeVisitor<T> visitor);
}
```

---

## Compilation Unit

### CompilationUnit

Represents an entire source file.

**Grammar**: `compilationUnit = [ namespaceDirective ] { importDirective } { declaration } EOF`

```csharp
public sealed class CompilationUnit : SyntaxNode
{
    public NamespaceDirective? Namespace { get; }
    public ImmutableArray<ImportDirective> Imports { get; }
    public ImmutableArray<Declaration> Declarations { get; }
    public Token EndOfFile { get; }
}
```

**Example**:
```silk
namespace MyApp

import System.Collections.Generic

class Program { }
```

---

### NamespaceDirective

Declares the namespace for the file.

**Grammar**: `namespaceDirective = "namespace" qualifiedName`

```csharp
public sealed class NamespaceDirective : SyntaxNode
{
    public Token NamespaceKeyword { get; }
    public QualifiedName Name { get; }
}
```

---

### ImportDirective

Imports a namespace or type.

**Grammar**: `importDirective = "import" qualifiedName [ "as" IDENTIFIER ]`

```csharp
public sealed class ImportDirective : SyntaxNode
{
    public Token ImportKeyword { get; }
    public QualifiedName Name { get; }
    public Token? AsKeyword { get; }
    public Token? Alias { get; }
}
```

---

### QualifiedName

A dot-separated sequence of identifiers.

**Grammar**: `qualifiedName = IDENTIFIER { "." IDENTIFIER }`

```csharp
public sealed class QualifiedName : SyntaxNode
{
    public ImmutableArray<Token> Parts { get; }  // Identifiers only
    public ImmutableArray<Token> Dots { get; }   // Separators
}
```

---

## Declarations

### Declaration (abstract base)

```csharp
public abstract class Declaration : SyntaxNode { }
```

---

### FunctionDeclaration

**Grammar**: `functionDeclaration = modifiers "func" IDENTIFIER [ typeParameters ] "(" [ parameters ] ")" [ ":" type ] [ typeConstraints ] [ functionBody ]`

```csharp
public sealed class FunctionDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token FuncKeyword { get; }
    public Token Name { get; }
    public TypeParameterList? TypeParameters { get; }
    public Token OpenParen { get; }
    public SeparatedList<Parameter> Parameters { get; }
    public Token CloseParen { get; }
    public Token? Colon { get; }
    public TypeSyntax? ReturnType { get; }
    public TypeConstraintClause? Constraints { get; }
    public FunctionBody? Body { get; }
}
```

**Example**:
```silk
public func Add<T: Numeric>(a: T, b: T): T = a + b
```

---

### PropertyDeclaration

**Grammar**: `propertyDeclaration = modifiers ( "let" | "var" ) IDENTIFIER [ ":" type ] [ "=" expression ] [ propertyAccessors ]`

```csharp
public sealed class PropertyDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token LetOrVarKeyword { get; }
    public Token Name { get; }
    public Token? Colon { get; }
    public TypeSyntax? Type { get; }
    public Token? Equals { get; }
    public Expression? Initializer { get; }
    public PropertyAccessorList? Accessors { get; }
}
```

---

### ClassDeclaration

**Grammar**: `classDeclaration = modifiers "class" IDENTIFIER [ typeParameters ] [ primaryConstructor ] [ ":" delegationSpecifiers ] [ typeConstraints ] [ classBody ]`

```csharp
public sealed class ClassDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token ClassKeyword { get; }
    public Token Name { get; }
    public TypeParameterList? TypeParameters { get; }
    public PrimaryConstructor? PrimaryConstructor { get; }
    public Token? Colon { get; }
    public SeparatedList<DelegationSpecifier>? DelegationSpecifiers { get; }
    public TypeConstraintClause? Constraints { get; }
    public ClassBody? Body { get; }
}
```

**Example**:
```silk
public class Person(let name: String, var age: Int) : Named, Comparable<Person> {
    override func CompareTo(other: Person): Int = age - other.age
}
```

---

### StructDeclaration

**Grammar**: `structDeclaration = modifiers [ "local" ] "struct" IDENTIFIER [ typeParameters ] [ primaryConstructor ] [ ":" interfaceTypes ] [ typeConstraints ] [ structBody ]`

```csharp
public sealed class StructDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token? LocalKeyword { get; }
    public Token StructKeyword { get; }
    public Token Name { get; }
    public TypeParameterList? TypeParameters { get; }
    public PrimaryConstructor? PrimaryConstructor { get; }
    public Token? Colon { get; }
    public SeparatedList<TypeSyntax>? Interfaces { get; }
    public TypeConstraintClause? Constraints { get; }
    public StructBody? Body { get; }
}
```

---

### InterfaceDeclaration

**Grammar**: `interfaceDeclaration = modifiers "interface" IDENTIFIER [ typeParameters ] [ ":" interfaceTypes ] [ typeConstraints ] [ interfaceBody ]`

```csharp
public sealed class InterfaceDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token InterfaceKeyword { get; }
    public Token Name { get; }
    public TypeParameterList? TypeParameters { get; }
    public Token? Colon { get; }
    public SeparatedList<TypeSyntax>? BaseInterfaces { get; }
    public TypeConstraintClause? Constraints { get; }
    public InterfaceBody? Body { get; }
}
```

---

### ObjectDeclaration

**Grammar**: `objectDeclaration = modifiers "object" IDENTIFIER [ ":" delegationSpecifiers ] [ classBody ]`

```csharp
public sealed class ObjectDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token ObjectKeyword { get; }
    public Token Name { get; }
    public Token? Colon { get; }
    public SeparatedList<DelegationSpecifier>? DelegationSpecifiers { get; }
    public ClassBody? Body { get; }
}
```

---

### ExtensionDeclaration

**Grammar**: `extensionDeclaration = "extension" [ typeParameters ] qualifiedType [ ":" interfaceTypes ] [ typeConstraints ] extensionBody`

```csharp
public sealed class ExtensionDeclaration : Declaration
{
    public Token ExtensionKeyword { get; }
    public TypeParameterList? TypeParameters { get; }
    public TypeSyntax ExtendedType { get; }
    public Token? Colon { get; }
    public SeparatedList<TypeSyntax>? Interfaces { get; }
    public TypeConstraintClause? Constraints { get; }
    public ExtensionBody Body { get; }
}
```

---

### EnumDeclaration

**Grammar**: `enumDeclaration = modifiers "enum" "class" IDENTIFIER [ typeParameters ] [ ":" interfaceTypes ] [ enumBody ]`

```csharp
public sealed class EnumDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token EnumKeyword { get; }
    public Token ClassKeyword { get; }
    public Token Name { get; }
    public TypeParameterList? TypeParameters { get; }
    public Token? Colon { get; }
    public SeparatedList<TypeSyntax>? Interfaces { get; }
    public EnumBody? Body { get; }
}
```

---

### SubscriptDeclaration

**Grammar**: `subscriptDeclaration = modifiers "subscript" [ typeParameters ] "(" [ parameters ] ")" "->" type [ typeConstraints ] ( subscriptBody | "=" expression )`

```csharp
public sealed class SubscriptDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token SubscriptKeyword { get; }
    public TypeParameterList? TypeParameters { get; }
    public Token OpenParen { get; }
    public SeparatedList<Parameter> Parameters { get; }
    public Token CloseParen { get; }
    public Token Arrow { get; }
    public TypeSyntax ReturnType { get; }
    public TypeConstraintClause? Constraints { get; }
    public SubscriptBody? Body { get; }
    public Expression? ExpressionBody { get; }
}
```

---

### InitializerDeclaration

**Grammar**: `initializer = modifiers "init" "(" [ parameters ] ")" block`

```csharp
public sealed class InitializerDeclaration : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token InitKeyword { get; }
    public Token OpenParen { get; }
    public SeparatedList<Parameter> Parameters { get; }
    public Token CloseParen { get; }
    public Block Body { get; }
}
```

---

### DeinitializerDeclaration

**Grammar**: `deinitializer = "deinit" block`

```csharp
public sealed class DeinitializerDeclaration : Declaration
{
    public Token DeinitKeyword { get; }
    public Block Body { get; }
}
```

---

## Expressions

### Expression (abstract base)

```csharp
public abstract class Expression : SyntaxNode { }
```

---

### LiteralExpression

Represents all literal values.

```csharp
public sealed class LiteralExpression : Expression
{
    public Token Literal { get; }
    public LiteralKind Kind { get; }
    public object? Value { get; }  // Parsed value from token
}

public enum LiteralKind
{
    Integer,
    Long,
    Float,
    Double,
    Character,
    String,
    True,
    False,
    Null
}
```

---

### IdentifierExpression

A simple name reference.

```csharp
public sealed class IdentifierExpression : Expression
{
    public Token Identifier { get; }
}
```

---

### BinaryExpression

**Grammar**: Various binary operators at different precedence levels.

```csharp
public sealed class BinaryExpression : Expression
{
    public Expression Left { get; }
    public BinaryOperator Operator { get; }
    public Expression Right { get; }
}

public sealed class BinaryOperator : SyntaxNode
{
    public BinaryOperatorKind Kind { get; }
    public ImmutableArray<Token> Tokens { get; }  // 1-3 tokens forming the operator
}

public enum BinaryOperatorKind
{
    // Arithmetic
    Add, Subtract, Multiply, Divide, Modulo,
    // Comparison
    LessThan, GreaterThan, LessOrEqual, GreaterOrEqual,
    // Equality
    Equals, NotEquals, ReferenceEquals, ReferenceNotEquals,
    // Logical
    And, Or,
    // Null
    Elvis,
    // Range
    InclusiveRange, ExclusiveRange,
    // Containment
    In, NotIn,
    // Assignment
    Assign, AddAssign, SubtractAssign, MultiplyAssign, DivideAssign, ModuloAssign,
}
```

---

### UnaryExpression

**Grammar**: `prefixUnaryExpression` and `postfixUnaryExpression`

```csharp
public sealed class UnaryExpression : Expression
{
    public UnaryOperator Operator { get; }
    public Expression Operand { get; }
    public bool IsPrefix { get; }
}

public enum UnaryOperatorKind
{
    // Prefix
    Plus, Minus, Not, PreIncrement, PreDecrement,
    // Postfix
    PostIncrement, PostDecrement, NotNull
}
```

---

### ParenthesizedExpression

```csharp
public sealed class ParenthesizedExpression : Expression
{
    public Token OpenParen { get; }
    public Expression Expression { get; }
    public Token CloseParen { get; }
}
```

---

### IfExpression

**Grammar**: `ifExpression = "if" expression block [ "else" ( ifExpression | block ) ]`

```csharp
public sealed class IfExpression : Expression
{
    public Token IfKeyword { get; }
    public Expression Condition { get; }
    public Block ThenBlock { get; }
    public Token? ElseKeyword { get; }
    public SyntaxNode? ElseClause { get; }  // Block or IfExpression
}
```

---

### WhenExpression

**Grammar**: `whenExpression = "when" [ expression ] "{" { whenEntry } "}"`

```csharp
public sealed class WhenExpression : Expression
{
    public Token WhenKeyword { get; }
    public Expression? Subject { get; }
    public Token OpenBrace { get; }
    public ImmutableArray<WhenEntry> Entries { get; }
    public Token CloseBrace { get; }
}

public sealed class WhenEntry : SyntaxNode
{
    public SeparatedList<WhenCondition>? Conditions { get; }  // null for else
    public Token? ElseKeyword { get; }  // non-null for else
    public Token Arrow { get; }
    public SyntaxNode Body { get; }  // Expression or Block
}

public abstract class WhenCondition : SyntaxNode { }

public sealed class ExpressionWhenCondition : WhenCondition
{
    public Expression Expression { get; }
}

public sealed class InWhenCondition : WhenCondition
{
    public Token? NotToken { get; }
    public Token InKeyword { get; }
    public Expression Range { get; }
}

public sealed class IsWhenCondition : WhenCondition
{
    public Token? NotToken { get; }
    public Token IsKeyword { get; }
    public TypeSyntax Type { get; }
}
```

---

### TryExpression

**Grammar**: `tryExpression = "try" block { catchClause } [ finallyClause ]`
**Grammar**: `catchClause = "catch" [ identifier ":" type ] block`

```csharp
public sealed class TryExpression : Expression
{
    public Token TryKeyword { get; }
    public Block TryBlock { get; }
    public ImmutableArray<CatchClause> CatchClauses { get; }
    public FinallyClause? FinallyClause { get; }
}

public sealed class CatchClause : SyntaxNode
{
    public Token CatchKeyword { get; }
    public Token? ParameterName { get; }  // null for catch-all
    public Token? Colon { get; }
    public TypeSyntax? ExceptionType { get; }
    public Block Body { get; }
}

public sealed class FinallyClause : SyntaxNode
{
    public Token FinallyKeyword { get; }
    public Block Body { get; }
}
```

---

### CallExpression

**Grammar**: `callSuffix = [ typeArguments ] "(" [ arguments ] ")" [ lambdaLiteral ] | lambdaLiteral`

```csharp
public sealed class CallExpression : Expression
{
    public Expression Callee { get; }
    public TypeArgumentList? TypeArguments { get; }
    public Token OpenParen { get; }
    public SeparatedList<Argument> Arguments { get; }
    public Token CloseParen { get; }
    public LambdaExpression? TrailingLambda { get; }
}

public sealed class Argument : SyntaxNode
{
    public Token? Label { get; }
    public Token? Colon { get; }
    public Expression Value { get; }
}
```

---

### MemberAccessExpression

**Grammar**: `navigationSuffix = memberAccessOperator IDENTIFIER`

```csharp
public sealed class MemberAccessExpression : Expression
{
    public Expression Target { get; }
    public Token Operator { get; }  // . or ?.
    public Token Member { get; }
    public bool IsSafeAccess { get; }
}
```

---

### IndexExpression

**Grammar**: `indexingSuffix = "[" expression { "," expression } "]"`

```csharp
public sealed class IndexExpression : Expression
{
    public Expression Target { get; }
    public Token OpenBracket { get; }
    public SeparatedList<Expression> Indices { get; }
    public Token CloseBracket { get; }
}
```

---

### AsExpression

**Grammar**: `asExpression = prefixUnaryExpression { asOperator type }`

```csharp
public sealed class AsExpression : Expression
{
    public Expression Expression { get; }
    public Token AsKeyword { get; }
    public Token? QuestionToken { get; }  // for as?
    public TypeSyntax TargetType { get; }
    public bool IsSafe { get; }  // as vs as?
}
```

---

### IsExpression

**Grammar**: Part of `infixOperator = "is" | "!is"`

```csharp
public sealed class IsExpression : Expression
{
    public Expression Expression { get; }
    public Token? NotToken { get; }
    public Token IsKeyword { get; }
    public TypeSyntax TargetType { get; }
    public bool IsNegated { get; }
}
```

---

### InExpression

**Grammar**: Part of `infixOperator = "in" | "!in"`

```csharp
public sealed class InExpression : Expression
{
    public Expression Element { get; }
    public Token? NotToken { get; }
    public Token InKeyword { get; }
    public Expression Collection { get; }
    public bool IsNegated { get; }
}
```

---

### RangeExpression

**Grammar**: `rangeExpression = additiveExpression { rangeOperator additiveExpression }`

```csharp
public sealed class RangeExpression : Expression
{
    public Expression Start { get; }
    public Token Operator { get; }  // ... or ..<
    public Expression End { get; }
    public bool IsInclusive { get; }  // ... vs ..<
}
```

---

### LambdaExpression

**Grammar**: `lambdaLiteral = "{" [ lambdaParameters "->" ] statements "}"`

```csharp
public sealed class LambdaExpression : Expression
{
    public Token OpenBrace { get; }
    public SeparatedList<LambdaParameter>? Parameters { get; }
    public Token? Arrow { get; }
    public ImmutableArray<Statement> Statements { get; }
    public Token CloseBrace { get; }
}

public sealed class LambdaParameter : SyntaxNode
{
    public Token Name { get; }
    public Token? Colon { get; }
    public TypeSyntax? Type { get; }
}
```

---

### AssignmentExpression

**Grammar**: `assignment = assignableExpression assignmentOperator expression`

```csharp
public sealed class AssignmentExpression : Expression
{
    public Expression Target { get; }
    public AssignmentOperator Operator { get; }
    public Expression Value { get; }
}

public enum AssignmentOperatorKind
{
    Assign, AddAssign, SubtractAssign, MultiplyAssign, DivideAssign, ModuloAssign
}
```

---

### JumpExpression

**Grammar**: `jumpExpression = "return" | "break" | "continue" | "throw"`

```csharp
public sealed class ReturnExpression : Expression
{
    public Token ReturnKeyword { get; }
    public Token? AtToken { get; }
    public Token? Label { get; }
    public Expression? Value { get; }
}

public sealed class BreakExpression : Expression
{
    public Token BreakKeyword { get; }
    public Token? AtToken { get; }
    public Token? Label { get; }
}

public sealed class ContinueExpression : Expression
{
    public Token ContinueKeyword { get; }
    public Token? AtToken { get; }
    public Token? Label { get; }
}

public sealed class ThrowExpression : Expression
{
    public Token ThrowKeyword { get; }
    public Expression Exception { get; }
}
```

---

### SelfExpression

**Grammar**: `selfExpression = "self" [ "@" IDENTIFIER ]`

```csharp
public sealed class SelfExpression : Expression
{
    public Token SelfKeyword { get; }
    public Token? AtToken { get; }
    public Token? Label { get; }
}
```

---

### SuperExpression

**Grammar**: `superExpression = "super" [ "<" type ">" ] [ "@" IDENTIFIER ]`

```csharp
public sealed class SuperExpression : Expression
{
    public Token SuperKeyword { get; }
    public TypeArgumentList? TypeSpecifier { get; }
    public Token? AtToken { get; }
    public Token? Label { get; }
}
```

---

### ObjectLiteralExpression

**Grammar**: `objectLiteral = "object" [ ":" delegationSpecifiers ] classBody`

```csharp
public sealed class ObjectLiteralExpression : Expression
{
    public Token ObjectKeyword { get; }
    public Token? Colon { get; }
    public SeparatedList<DelegationSpecifier>? DelegationSpecifiers { get; }
    public ClassBody Body { get; }
}
```

---

### KeyPathExpression

**Grammar**: `keyPathExpression = "\" type "." IDENTIFIER { "." IDENTIFIER }`

```csharp
public sealed class KeyPathExpression : Expression
{
    public Token Backslash { get; }
    public TypeSyntax RootType { get; }
    public ImmutableArray<Token> Dots { get; }
    public ImmutableArray<Token> Members { get; }
}
```

---

### StackallocExpression

**Grammar**: `stackallocExpression = "stackalloc" "[" expression "]" type | "stackalloc" type "(" [ arguments ] ")"`

```csharp
public sealed class StackallocExpression : Expression
{
    public Token StackallocKeyword { get; }
    // Array form
    public Token? OpenBracket { get; }
    public Expression? Count { get; }
    public Token? CloseBracket { get; }
    // Shared
    public TypeSyntax ElementType { get; }
    // Single form
    public Token? OpenParen { get; }
    public SeparatedList<Argument>? Arguments { get; }
    public Token? CloseParen { get; }
    public bool IsArray { get; }
}
```

---

### InterpolatedStringExpression

```csharp
public sealed class InterpolatedStringExpression : Expression
{
    public Token StringStart { get; }
    public ImmutableArray<InterpolatedStringPart> Parts { get; }
    public Token StringEnd { get; }
}

public abstract class InterpolatedStringPart : SyntaxNode { }

public sealed class InterpolatedStringText : InterpolatedStringPart
{
    public Token Content { get; }
    public string Text { get; }
}

public sealed class InterpolatedStringInterpolation : InterpolatedStringPart
{
    public Token? InterpolationStart { get; }  // ${
    public Expression Expression { get; }
    public Token? InterpolationEnd { get; }    // }
}
```

---

### ErrorExpression

Placeholder for malformed expressions.

```csharp
public sealed class ErrorExpression : Expression
{
    public ImmutableArray<Token> SkippedTokens { get; }
    public string Message { get; }
}
```

---

## Statements

### Statement (abstract base)

```csharp
public abstract class Statement : SyntaxNode { }
```

---

### ExpressionStatement

```csharp
public sealed class ExpressionStatement : Statement
{
    public Expression Expression { get; }
}
```

---

### ForStatement

**Grammar**: `forStatement = "for" variableDeclaration "in" expression block`

```csharp
public sealed class ForStatement : Statement
{
    public Token? Label { get; }
    public Token? AtToken { get; }
    public Token ForKeyword { get; }
    public VariableDeclaration Variable { get; }
    public Token InKeyword { get; }
    public Expression Iterable { get; }
    public Block Body { get; }
}
```

---

### WhileStatement

**Grammar**: `whileStatement = "while" expression block`

```csharp
public sealed class WhileStatement : Statement
{
    public Token? Label { get; }
    public Token? AtToken { get; }
    public Token WhileKeyword { get; }
    public Expression Condition { get; }
    public Block Body { get; }
}
```

---

### DoWhileStatement

**Grammar**: `doWhileStatement = "do" block "while" expression`

```csharp
public sealed class DoWhileStatement : Statement
{
    public Token? Label { get; }
    public Token? AtToken { get; }
    public Token DoKeyword { get; }
    public Block Body { get; }
    public Token WhileKeyword { get; }
    public Expression Condition { get; }
}
```

---

### Block

**Grammar**: `block = "{" { statement } "}"`

```csharp
public sealed class Block : SyntaxNode
{
    public Token OpenBrace { get; }
    public ImmutableArray<Statement> Statements { get; }
    public Token CloseBrace { get; }
}
```

---

## Type Syntax

### TypeSyntax (abstract base)

```csharp
public abstract class TypeSyntax : SyntaxNode { }
```

---

### SimpleTypeSyntax

**Grammar**: `simpleType = IDENTIFIER [ typeArguments ]`

```csharp
public sealed class SimpleTypeSyntax : TypeSyntax
{
    public Token Name { get; }
    public TypeArgumentList? TypeArguments { get; }
}
```

---

### QualifiedTypeSyntax

**Grammar**: `qualifiedType = simpleType { "." simpleType }`

```csharp
public sealed class QualifiedTypeSyntax : TypeSyntax
{
    public TypeSyntax Left { get; }
    public Token Dot { get; }
    public SimpleTypeSyntax Right { get; }
}
```

---

### NullableTypeSyntax

**Grammar**: `nullableType = typeReference "?"`

```csharp
public sealed class NullableTypeSyntax : TypeSyntax
{
    public TypeSyntax ElementType { get; }
    public Token QuestionToken { get; }
}
```

---

### FunctionTypeSyntax

**Grammar**: `functionType = [ receiverType "." ] "(" [ parameterTypes ] ")" "->" type`

```csharp
public sealed class FunctionTypeSyntax : TypeSyntax
{
    public TypeSyntax? ReceiverType { get; }
    public Token? ReceiverDot { get; }
    public Token OpenParen { get; }
    public SeparatedList<TypeSyntax> ParameterTypes { get; }
    public Token CloseParen { get; }
    public Token Arrow { get; }
    public TypeSyntax ReturnType { get; }
}
```

---

### ParenthesizedTypeSyntax

**Grammar**: `parenthesizedType = "(" type ")"`

```csharp
public sealed class ParenthesizedTypeSyntax : TypeSyntax
{
    public Token OpenParen { get; }
    public TypeSyntax Type { get; }
    public Token CloseParen { get; }
}
```

---

### ErrorTypeSyntax

Placeholder for malformed types.

```csharp
public sealed class ErrorTypeSyntax : TypeSyntax
{
    public ImmutableArray<Token> SkippedTokens { get; }
    public string Message { get; }
}
```

---

## Supporting Nodes

### Parameter

**Grammar**: `parameter = [ parameterModifier ] [ parameterLabel ] IDENTIFIER ":" [ typeModifier ] type [ "=" expression ]`

```csharp
public sealed class Parameter : SyntaxNode
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token? Label { get; }  // External label or _
    public Token Name { get; }    // Internal name
    public Token Colon { get; }
    public Token? TypeModifier { get; }  // ref or mutating
    public TypeSyntax Type { get; }
    public Token? Equals { get; }
    public Expression? DefaultValue { get; }
}
```

---

### TypeParameter

**Grammar**: `typeParameter = [ varianceModifier ] IDENTIFIER [ ":" typeBound ]`

```csharp
public sealed class TypeParameter : SyntaxNode
{
    public Token? VarianceModifier { get; }  // in or out
    public Token Name { get; }
    public Token? Colon { get; }
    public SeparatedList<TypeSyntax>? Bounds { get; }  // & separated
}
```

---

### TypeParameterList

**Grammar**: `typeParameters = "<" typeParameter { "," typeParameter } ">"`

```csharp
public sealed class TypeParameterList : SyntaxNode
{
    public Token LessThan { get; }
    public SeparatedList<TypeParameter> Parameters { get; }
    public Token GreaterThan { get; }
}
```

---

### TypeArgumentList

**Grammar**: `typeArguments = "<" typeArgument { "," typeArgument } ">"`

```csharp
public sealed class TypeArgumentList : SyntaxNode
{
    public Token LessThan { get; }
    public SeparatedList<TypeSyntax> Arguments { get; }
    public Token GreaterThan { get; }
}
```

---

### TypeConstraintClause

**Grammar**: `typeConstraints = "where" typeConstraint { "," typeConstraint }`

```csharp
public sealed class TypeConstraintClause : SyntaxNode
{
    public Token WhereKeyword { get; }
    public SeparatedList<TypeConstraint> Constraints { get; }
}

public sealed class TypeConstraint : SyntaxNode
{
    public Token TypeParameter { get; }
    public Token Colon { get; }
    public SeparatedList<TypeSyntax> Bounds { get; }  // & separated
}
```

---

### Modifier

```csharp
public sealed class Modifier : SyntaxNode
{
    public Token Token { get; }
    public ModifierKind Kind { get; }
}

public enum ModifierKind
{
    // Visibility
    Public, Private, Protected, Internal,
    // Inheritance
    Open, Final, Abstract, Override,
    // Class
    Sealed,
    // Member
    Const,
    // Function
    Operator, Infix, Mutating,
    // Parameter
    Vararg
}
```

---

### PrimaryConstructor

**Grammar**: `primaryConstructor = "(" [ structParameters | classParameters ] ")"`

```csharp
public sealed class PrimaryConstructor : SyntaxNode
{
    public Token OpenParen { get; }
    public SeparatedList<PrimaryConstructorParameter> Parameters { get; }
    public Token CloseParen { get; }
}

public sealed class PrimaryConstructorParameter : SyntaxNode
{
    public ImmutableArray<Modifier> Modifiers { get; }
    public Token? LetOrVar { get; }
    public Token? Label { get; }
    public Token Name { get; }
    public Token Colon { get; }
    public TypeSyntax Type { get; }
    public Token? Equals { get; }
    public Expression? DefaultValue { get; }
}
```

---

### DelegationSpecifier

**Grammar**: `delegationSpecifier = constructorInvocation | qualifiedType [ "by" expression ]`

```csharp
public abstract class DelegationSpecifier : SyntaxNode { }

public sealed class ConstructorDelegation : DelegationSpecifier
{
    public TypeSyntax Type { get; }
    public Token OpenParen { get; }
    public SeparatedList<Argument> Arguments { get; }
    public Token CloseParen { get; }
}

public sealed class InterfaceDelegation : DelegationSpecifier
{
    public TypeSyntax Type { get; }
    public Token? ByKeyword { get; }
    public Expression? Delegate { get; }
}
```

---

### FunctionBody

**Grammar**: `functionBody = block | "=" expression`

```csharp
public abstract class FunctionBody : SyntaxNode { }

public sealed class BlockFunctionBody : FunctionBody
{
    public Block Block { get; }
}

public sealed class ExpressionFunctionBody : FunctionBody
{
    public Token Equals { get; }
    public Expression Expression { get; }
}
```

---

### SeparatedList<T>

Helper type for comma-separated lists.

```csharp
public readonly struct SeparatedList<T> where T : SyntaxNode
{
    public ImmutableArray<T> Items { get; }
    public ImmutableArray<Token> Separators { get; }  // Commas
    public int Count => Items.Length;
    public T this[int index] => Items[index];
}
```

---

### ErrorNode

Generic error placeholder.

```csharp
public sealed class ErrorNode : SyntaxNode
{
    public ImmutableArray<Token> SkippedTokens { get; }
    public ImmutableArray<SyntaxNode> PartialChildren { get; }
    public string Message { get; }
}
```
