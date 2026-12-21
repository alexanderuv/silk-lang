# Chapter 2: Grammar

This chapter defines the syntactic grammar of Silk in EBNF notation.

> **Note:** The authoritative grammar is in `grammar/silk.ebnf`. This chapter provides a summary with explanations.

## 2.1 Notation

This specification uses Extended Backus-Naur Form (EBNF):

| Notation | Meaning |
|----------|---------|
| `=` | Definition |
| `\|` | Alternative |
| `( )` | Grouping |
| `[ ]` | Optional (0 or 1) |
| `{ }` | Repetition (0 or more) |
| `" "` | Terminal string |
| `UPPER` | Token from lexer |

## 2.2 Compilation Unit

A Silk source file is a *compilation unit*:

```ebnf
compilationUnit = [ namespaceDirective ] { importDirective } { declaration } EOF ;

namespaceDirective = "namespace" qualifiedName ;

importDirective = "import" qualifiedName [ "as" IDENTIFIER ] ;

qualifiedName = IDENTIFIER { "." IDENTIFIER } ;
```

**Example:**
```silk
namespace com.example.myapp

import System.Collections.Generic.List
import System.Text.StringBuilder as SB

class MyClass { }

func Main() { }
```

## 2.3 Declarations

```ebnf
declaration = classDeclaration
            | structDeclaration
            | interfaceDeclaration
            | objectDeclaration
            | extensionDeclaration
            | functionDeclaration
            | propertyDeclaration
            | enumDeclaration ;

modifiers = { modifier } ;

modifier = visibilityModifier
         | inheritanceModifier
         | classModifier
         | memberModifier
         | functionModifier ;

visibilityModifier = "public" | "private" | "protected" | "internal" ;
inheritanceModifier = "open" | "final" | "abstract" | "override" ;
classModifier = "sealed" ;
memberModifier = "const" ;
functionModifier = "operator" | "infix" | "mutating" ;
parameterModifier = "vararg" ;
```

### Struct Declaration

Structs are value types with automatic value equality, GetHashCode, and ToString.

```ebnf
structDeclaration = modifiers [ "local" ] "struct" IDENTIFIER
                    [ typeParameters ]
                    [ primaryConstructor ]
                    [ ":" interfaceTypes ]
                    [ typeConstraints ]
                    [ structBody ] ;

primaryConstructor = "(" [ structParameters ] ")" ;

structParameters = structParameter { "," structParameter } ;

structParameter = [ modifiers ] [ parameterModifier ] [ "let" | "var" ] IDENTIFIER ":" type [ "=" expression ] ;

interfaceTypes = qualifiedType { "," qualifiedType } ;

structBody = "{" { structMember } "}" ;

structMember = functionDeclaration
             | propertyDeclaration
             | initializer ;
```

**`local struct`** creates a stack-only type (maps to `ref struct` in IL) that cannot escape to the heap. Used for types containing interior pointers like `Span<T>`.

### Class Declaration

Classes are reference types allocated on the heap.

```ebnf
classDeclaration = modifiers "class" IDENTIFIER
                   [ typeParameters ]
                   [ primaryConstructor ]
                   [ ":" delegationSpecifiers ]
                   [ typeConstraints ]
                   [ classBody ] ;

primaryConstructor = "(" [ classParameters ] ")" ;

classParameters = classParameter { "," classParameter } ;

classParameter = [ modifiers ] [ parameterModifier ] [ "let" | "var" ] IDENTIFIER ":" type [ "=" expression ] ;

delegationSpecifiers = delegationSpecifier { "," delegationSpecifier } ;

delegationSpecifier = constructorInvocation
                    | qualifiedType [ "by" expression ] ;

constructorInvocation = qualifiedType "(" [ arguments ] ")" ;

classBody = "{" { classMember } "}" ;

classMember = declaration
            | initializer
            | deinitializer ;

initializer = modifiers "init" "(" [ parameters ] ")" block ;

deinitializer = "deinit" block ;
```

### Interface Declaration

```ebnf
interfaceDeclaration = modifiers "interface" IDENTIFIER
                       [ typeParameters ]
                       [ ":" delegationSpecifiers ]
                       [ interfaceBody ] ;

interfaceBody = "{" { interfaceMember } "}" ;

interfaceMember = functionDeclaration
                | propertyDeclaration ;
```

### Object Declaration

```ebnf
objectDeclaration = modifiers "object" IDENTIFIER
                    [ ":" delegationSpecifiers ]
                    [ classBody ] ;
```

### Extension Declaration

Extensions add members to existing types without modifying their source. Generic extensions can extend all types matching a constraint.

```ebnf
extensionDeclaration = "extension" [ typeParameters ] qualifiedType
                       [ ":" interfaceTypes ]
                       [ typeConstraints ]
                       extensionBody ;

extensionBody = "{" { extensionMember } "}" ;

extensionMember = functionDeclaration
                | propertyDeclaration
                | initializer ;
```

**Examples:**

```silk
// Extend a specific type
extension String {
    func Reversed(): String = ...
}

// Generic extension - extend all types
extension<T> T {
    func Let<R>(block: (T) -> R): R = block(self)
}

// Generic extension with constraint
extension<T: Comparable> T {
    func ClampedTo(range: ClosedRange<T>): T = ...
}

// Extend a generic type
extension<T> List<T> {
    func SecondOrNull(): T? = if self.Count >= 2 { self[1] } else { null }
}
```

### Function Declaration

The `mutating` modifier marks struct methods and setters that modify the struct. They can only be used on a struct that may change ([rule 4.4](04-declarations.md)).

```ebnf
functionDeclaration = modifiers "func"
                      IDENTIFIER
                      [ typeParameters ]
                      "(" [ parameters ] ")"
                      [ ":" type ]
                      [ typeConstraints ]
                      [ functionBody ] ;

parameters = parameter { "," parameter } ;

parameter = [ parameterModifier ] IDENTIFIER ":" [ typeModifier ] type [ "=" expression ] ;

typeModifier = "ref" ;

functionBody = block | "=" expression ;

block = "{" { statement } "}" ;
```

### Property Declaration

```ebnf
propertyDeclaration = modifiers ( "let" | "var" )
                      IDENTIFIER
                      [ typeParameters ]
                      [ ":" type ]
                      [ "=" expression ]
                      [ propertyAccessors ] ;

propertyAccessors = getter [ setter ] | setter [ getter ] ;

getter = modifiers "get" [ "(" ")" ] [ functionBody ] ;

setter = modifiers "set" [ "(" setterParameter ")" ] [ functionBody ] ;

setterParameter = [ IDENTIFIER ":" ] type ;
```

## 2.4 Type Parameters

```ebnf
typeParameters = "<" typeParameter { "," typeParameter } ">" ;

typeParameter = [ varianceModifier ] IDENTIFIER [ ":" typeBound ] ;

typeBound = type { "&" type } ;

varianceModifier = "in" | "out" ;

typeArguments = "<" typeArgument { "," typeArgument } ">" ;

typeArgument = type | "*" | varianceModifier type ;

typeConstraints = "where" typeConstraint { "," typeConstraint } ;

typeConstraint = IDENTIFIER ":" typeBound ;
```

## 2.5 Types

```ebnf
type = typeReference | nullableType | functionType | parenthesizedType ;

typeReference = qualifiedType ;

qualifiedType = simpleType { "." simpleType } ;

simpleType = IDENTIFIER [ typeArguments ] ;

(* The "?" touches its type (rule 5.9.7): Int?. *)
nullableType = typeReference "?" ;

(* In a nullable receiver, String?.() -> Int, the "?." token is the receiver's
   "?" followed by its "." (rule 5.9.7). *)
functionType = [ receiverType "." ] "(" [ parameterTypes ] ")" "->" type ;

receiverType = simpleType [ "?" ] ;

parameterTypes = type { "," type } ;

parenthesizedType = "(" type ")" ;
```

## 2.6 Statements

```ebnf
statement = declaration
          | assignment
          | loopStatement
          | expressionStatement ;

assignment = assignableExpression assignmentOperator expression ;

assignmentOperator = "=" | "+=" | "-=" | "*=" | "/=" | "%=" ;

assignableExpression = IDENTIFIER
                     | postfixUnaryExpression navigationSuffix
                     | postfixUnaryExpression indexingSuffix ;

(* A label names the loop for "break@label" and "continue@label": outer@ for. *)
loopStatement = [ IDENTIFIER "@" ] ( forStatement | whileStatement | doWhileStatement ) ;

forStatement = "for" variableDeclaration "in" expression block ;

whileStatement = "while" expression block ;

doWhileStatement = "do" block "while" expression ;

(* Silk requires braces for control flow bodies, which removes the need for
   parentheses around conditions. A when entry is the exception: its body is a
   controlBody, a block or a single statement. *)
controlBody = block | statement ;

expressionStatement = expression ;

variableDeclaration = IDENTIFIER [ ":" type ]
                    | "(" IDENTIFIER { "," IDENTIFIER } ")" ;
```

## 2.7 Expressions

Expressions are defined by precedence level, from lowest to highest.

### Ternary Level (Precedence 2)

```ebnf
expression = ternaryExpression ;

ternaryExpression = disjunction [ "?" expression ":" ternaryExpression ] ;
```

### Disjunction Level (Precedence 4)

```ebnf
disjunction = conjunction { "||" conjunction } ;
```

### Conjunction Level (Precedence 5)

```ebnf
conjunction = equality { "&&" equality } ;
```

### Equality Level (Precedence 6)

```ebnf
equality = comparison { equalityOperator comparison } ;

equalityOperator = "==" | "!=" | "===" | "!==" ;
```

### Comparison Level (Precedence 7)

```ebnf
comparison = infixOperation { comparisonOperator infixOperation } ;

comparisonOperator = "<" | ">" | "<=" | ">=" ;
```

### Infix Operations (Precedence 8-9)

```ebnf
infixOperation = elvisExpression { infixOperator elvisExpression } ;

infixOperator = "in" | "!in" | "is" | "!is"
              | IDENTIFIER ;    (* user-defined infix functions *)
```

### Elvis Level (Precedence 3)

```ebnf
elvisExpression = rangeExpression { "?:" rangeExpression } ;
```

### Range Level (Precedence 10)

```ebnf
rangeExpression = additiveExpression { rangeOperator additiveExpression } ;

rangeOperator = "..." | "..<" ;
```

### Additive Level (Precedence 11)

```ebnf
additiveExpression = multiplicativeExpression { additiveOperator multiplicativeExpression } ;

additiveOperator = "+" | "-" ;
```

### Multiplicative Level (Precedence 12)

```ebnf
multiplicativeExpression = asExpression { multiplicativeOperator asExpression } ;

multiplicativeOperator = "*" | "/" | "%" ;
```

### Type Cast Level (Precedence 13)

```ebnf
asExpression = prefixUnaryExpression { asOperator type } ;

asOperator = "as" | "as?" ;
```

### Prefix Unary Level (Precedence 14)

```ebnf
prefixUnaryExpression = { prefixUnaryOperator } postfixUnaryExpression ;

prefixUnaryOperator = "+" | "-" | "!" | "++" | "--" ;
```

### Postfix Unary Level (Precedence 15-16)

```ebnf
postfixUnaryExpression = primaryExpression { postfixUnarySuffix } ;

postfixUnarySuffix = postfixUnaryOperator
                   | callSuffix
                   | indexingSuffix
                   | navigationSuffix ;

postfixUnaryOperator = "++" | "--" | "!!" ;

callSuffix = [ typeArguments ] "(" [ arguments ] ")" [ lambdaLiteral ]
           | lambdaLiteral ;

arguments = argument { "," argument } ;

argument = [ IDENTIFIER ":" ] expression ;

indexingSuffix = ( "[" | "?[" ) expression { "," expression } "]" ;

navigationSuffix = memberAccessOperator memberName ;

(* Type.init is a constructor reference and Type.self is metatype access *)
memberName = IDENTIFIER | KEYWORD ;

memberAccessOperator = "." | "?." ;
```

### Primary Expressions

```ebnf
primaryExpression = parenthesizedExpression
                  | literalConstant
                  | stringLiteral
                  | selfExpression
                  | superExpression
                  | ifExpression
                  | whenExpression
                  | tryExpression
                  | jumpExpression
                  | lambdaLiteral
                  | objectLiteral
                  | keyPathExpression
                  | stackallocExpression
                  | simpleIdentifier ;

parenthesizedExpression = "(" expression ")" ;

literalConstant = INTEGER_LITERAL
                | FLOAT_LITERAL
                | CHARACTER_LITERAL
                | "true" | "false"
                | "null" ;

selfExpression = "self" [ "@" IDENTIFIER ] ;

superExpression = "super" [ "<" type ">" ] [ "@" IDENTIFIER ] ;
```

### If Expression

```ebnf
ifExpression = "if" expression block [ "else" ( ifExpression | block ) ] ;
```

### When Expression

```ebnf
whenExpression = "when" [ expression ] "{" { whenEntry } "}" ;

whenEntry = whenCondition { "," whenCondition } "->" controlBody
          | "else" "->" controlBody ;

whenCondition = expression
              | "in" expression
              | "!in" expression
              | "is" type
              | "!is" type ;
```

### Try Expression

```ebnf
tryExpression = "try" block { catchBlock } [ finallyBlock ] ;

catchBlock = "catch" [ IDENTIFIER ":" type ] block ;

finallyBlock = "finally" block ;
```

### Jump Expressions

```ebnf
jumpExpression = "return" [ "@" IDENTIFIER ] [ expression ]
               | "break" [ "@" IDENTIFIER ]
               | "continue" [ "@" IDENTIFIER ]
               | "throw" expression ;
```

### Lambda Literals

```ebnf
lambdaLiteral = "{" [ lambdaParameters "->" ] statements "}" ;

lambdaParameters = lambdaParameter { "," lambdaParameter } ;

lambdaParameter = IDENTIFIER [ ":" type ]
                | "(" IDENTIFIER { "," IDENTIFIER } ")" ":" type ;
```

### KeyPath Expression

```ebnf
keyPathExpression = "\" type "." memberName { "." memberName } ;
```

### Stack Allocation

Explicit stack allocation for arrays and single values:

```ebnf
stackallocExpression = "stackalloc" "[" expression "]" type
                     | "stackalloc" type "(" [ arguments ] ")" ;
```

## 2.8 Operator Precedence Summary

| Precedence | Operators | Associativity |
|------------|-----------|---------------|
| 16 | `()` `[]` `?[]` `.` `?.` `!!` | Left |
| 15 | `++` `--` (postfix) | Left |
| 14 | `!` `-` `+` (unary) `++` `--` (prefix) | Right |
| 13 | `as` `as?` | Left |
| 12 | `*` `/` `%` | Left |
| 11 | `+` `-` | Left |
| 10 | `...` `..<` | Left |
| 9 | `in` `!in` | Left |
| 8 | `is` `!is` | Left |
| 7 | `<` `>` `<=` `>=` | Left |
| 6 | `==` `!=` `===` `!==` | Left |
| 5 | `&&` | Left |
| 4 | `\|\|` | Left |
| 3 | `?:` | Right |
| 2 | `? :` (ternary) | Right |
| 1 | `=` `+=` `-=` `*=` `/=` `%=` | None |

See [Appendix A](appendix-a-precedence.md) for the complete precedence table.
