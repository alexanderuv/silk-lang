# Chapter 2: Grammar

This chapter defines the syntactic grammar of Silk in EBNF notation.

> **Note:** The authoritative grammar is in `grammar/silk.ebnf`. This chapter repeats its productions with explanations. The tokens are in [Chapter 1](01-lexical-structure.md).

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
compilationUnit = [ namespaceDirective ] { importDirective }
                  [ declaration { statementTerminator declaration } [ statementTerminator ] ] EOF ;

namespaceDirective = "namespace" qualifiedName statementTerminator ;

importDirective = "import" qualifiedName [ "as" IDENTIFIER ] statementTerminator ;

qualifiedName = IDENTIFIER { "." IDENTIFIER } ;

statementTerminator = ";" | NEWLINE ;
```

Declarations, the members of a type and statements are separated by a newline or `;` ([rule 6.27](06-statements.md#67-statement-termination)). The end of the file also ends a directive. `as` is valid only for a type, not for a namespace.

**Example:**
```silk
namespace Example.MyApp

import System.Collections.Generic.LinkedList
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
            | subscriptDeclaration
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

(* Only on a parameter, before its name; not a general modifier. *)
parameterModifier = "vararg" ;
```

### Struct Declaration

Structs are value types with a generated `Equals`, `GetHashCode`, `ToString` and `Copy`. Primary constructor parameters with `let` or `var` become properties.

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

structBody = "{" [ structMember { statementTerminator structMember } [ statementTerminator ] ] "}" ;

structMember = functionDeclaration
             | propertyDeclaration
             | subscriptDeclaration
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

delegationSpecifiers = delegationSpecifier { "," delegationSpecifier } ;

(* A "{" after the expression of a "by", outside parentheses and brackets, opens the
   body of the declaration and is not a trailing lambda (rule 5.5.12). *)
delegationSpecifier = constructorInvocation
                    | qualifiedType [ "by" expression ] ;

constructorInvocation = qualifiedType "(" [ arguments ] ")" ;

classBody = "{" [ classMember { statementTerminator classMember } [ statementTerminator ] ] "}" ;

classMember = declaration
            | initializer ;

initializer = initializerBlock | constructorDeclaration ;

(* Runs during construction, in source order with property initializers. *)
initializerBlock = "init" block ;

(* An additional constructor. *)
constructorDeclaration = modifiers "init" "(" [ parameters ] ")" [ ":" constructorCall ] block ;

(* Calls another constructor of the type (rule 4.6) or one of the base class (rule 4.7.2). *)
constructorCall = ( "self" | "super" ) "(" [ arguments ] ")" ;
```

A class uses the same `primaryConstructor` as a struct.

### Interface Declaration

```ebnf
interfaceDeclaration = modifiers "interface" IDENTIFIER
                       [ typeParameters ]
                       [ ":" interfaceTypes ]
                       [ typeConstraints ]
                       [ interfaceBody ] ;

interfaceBody = "{" [ interfaceMember { statementTerminator interfaceMember } [ statementTerminator ] ] "}" ;

interfaceMember = functionDeclaration
                | propertyDeclaration
                | subscriptDeclaration ;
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

extensionBody = "{" [ extensionMember { statementTerminator extensionMember } [ statementTerminator ] ] "}" ;

extensionMember = functionDeclaration
                | propertyDeclaration
                | subscriptDeclaration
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
extension<T : IComparable<T>> T {
    func ClampedTo(range: ClosedRange<T>): T = ...
}

// Extend a generic type
extension<T : AnyObject> List<T> {
    func SecondOrNull(): T? = if self.Count >= 2 { self[1] } else { null }
}
```

### Function Declaration

The `mutating` modifier marks struct methods and setters that modify the struct. They can only be used on a struct that may change ([rule 4.4](04-declarations.md)).

```ebnf
functionDeclaration = modifiers "func"
                      [ explicitInterface ] IDENTIFIER
                      [ typeParameters ]
                      "(" [ parameters ] ")"
                      [ ":" type ]
                      [ typeConstraints ]
                      [ functionBody ] ;

(* Only in the body of a class, struct or interface: 'override func A.F()'
   (rule 4.10.6). *)
explicitInterface = qualifiedType "." ;

parameters = parameter { "," parameter } ;

parameter = [ parameterModifier ] IDENTIFIER ":" [ typeModifier ] type [ "=" expression ] ;

typeModifier = "ref" ;

functionBody = block | "=" expression ;

block = "{" [ statement { statementTerminator statement } [ statementTerminator ] ] "}" ;
```

### Property Declaration

```ebnf
propertyDeclaration = modifiers ( "let" | "var" )
                      [ explicitInterface ] IDENTIFIER
                      ( [ ":" type ] [ "=" expression ] [ propertyAccessors ]
                      | ":" type "by" expression ) ;

(* Accessors may start on a new line, and have no braces around them
   (rule 4.22.8). *)
propertyAccessors = getter [ setter ] | setter [ getter ] ;

(* get or set without parentheses and body is the generated accessor. *)
getter = modifiers "get" [ "(" ")" functionBody ] ;

setter = modifiers "set" [ "(" setterParameter ")" functionBody ] ;

setterParameter = IDENTIFIER [ ":" type ] ;
```

### Subscript Declaration

```ebnf
subscriptDeclaration = modifiers "subscript"
                       "(" [ parameters ] ")"
                       "->" type
                       ( subscriptBody | "=" expression ) ;

subscriptBody = "{" getter [ setter ] "}"
              | "{" setter [ getter ] "}" ;
```

### Enum Declaration

```ebnf
enumDeclaration = modifiers "enum" "class" IDENTIFIER
                  [ typeParameters ]
                  [ ":" interfaceTypes ]
                  [ enumBody ] ;

enumBody = "{" [ enumEntries ] [ ";" [ classMember { statementTerminator classMember } [ statementTerminator ] ] ] "}" ;

enumEntries = enumEntry { "," enumEntry } [ "," ] ;

enumEntry = IDENTIFIER [ "(" arguments ")" ] [ classBody ] ;
```

## 2.4 Type Parameters

```ebnf
typeParameters = "<" typeParameter { "," typeParameter } ">" ;

typeParameter = [ varianceModifier ] IDENTIFIER [ ":" typeBound ] ;

typeBound = type { "&" type } ;

(* Only on the type parameters of an interface (rule 8.5.1). *)
varianceModifier = "in" | "out" ;

typeArguments = "<" typeArgument { "," typeArgument } ">" ;

typeArgument = type ;

typeConstraints = "where" typeConstraint { "," typeConstraint } ;

typeConstraint = IDENTIFIER ":" typeBound ;
```

## 2.5 Types

```ebnf
type = typeReference | nullableType | functionType | parenthesizedType ;

typeReference = qualifiedType ;

qualifiedType = simpleType { "." simpleType } ;

simpleType = IDENTIFIER [ typeArguments ] ;

(* The "?" touches its type (rule 5.9.7): Int?. "T??" is not a type, because "??"
   is an operator (rule 3.7.2). *)
nullableType = ( typeReference | parenthesizedType ) "?" ;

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

(* "self = value" replaces a whole struct; "self" takes no other assignment
   operator (rule 4.4.4). *)
assignableExpression = IDENTIFIER
                     | "self"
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

### Disjunction Level (Precedence 3)

```ebnf
disjunction = conjunction { "||" conjunction } ;
```

### Conjunction Level (Precedence 4)

```ebnf
conjunction = equality { "&&" equality } ;
```

### Equality Level (Precedence 5)

```ebnf
equality = comparison { equalityOperator comparison } ;

equalityOperator = "==" | "!=" | "===" | "!==" ;
```

### Comparison Level (Precedence 6)

```ebnf
comparison = typeCheck { comparisonOperator typeCheck } ;

comparisonOperator = "<" | ">" | "<=" | ">=" ;
```

### Type Check Level (Precedence 7)

```ebnf
typeCheck = infixOperation { ( "is" | "!is" ) type } ;
```

### Infix Operations (Precedence 8)

```ebnf
infixOperation = nullCoalescingExpression { infixOperator nullCoalescingExpression } ;

infixOperator = "in" | "!in"
              | IDENTIFIER ;    (* user-defined infix functions *)
```

### Null Coalescing Level (Precedence 9)

```ebnf
(* Right-associative: a ?? b ?? c groups as a ?? (b ?? c). *)
nullCoalescingExpression = rangeExpression [ "??" nullCoalescingExpression ] ;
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
(* A postfix operator after the type applies to the result of the cast (rule 5.9.7). *)
asExpression = prefixUnaryExpression { asOperator type { postfixUnarySuffix } } ;

asOperator = "as" | "as?" ;
```

### Prefix Unary Level (Precedence 14)

```ebnf
prefixUnaryExpression = { prefixUnaryOperator } postfixUnaryExpression ;

prefixUnaryOperator = "+" | "-" | "!" | "++" | "--" ;
```

### Postfix Unary Level (Precedence 16)

```ebnf
postfixUnaryExpression = primaryExpression { postfixUnarySuffix } ;

postfixUnarySuffix = postfixUnaryOperator
                   | callSuffix
                   | indexingSuffix
                   | navigationSuffix ;

postfixUnaryOperator = "++" | "--" | "!!" ;

callSuffix = "(" [ arguments ] ")" [ lambdaLiteral ]
           | lambdaLiteral ;

arguments = argument { "," argument } ;

(* name: value names an argument; &x passes a variable by reference; *xs passes
   the elements of an array to a vararg parameter. *)
argument = [ IDENTIFIER ":" ] ( expression | "&" postfixUnaryExpression | "*" expression ) ;

indexingSuffix = ( "[" | "?[" ) expression { "," expression } "]" ;

navigationSuffix = memberAccessOperator memberName [ typeArguments ] ;

(* Type.init is a constructor reference and Type.self is metatype access.
   A hard keyword must be on the line of the operator (rule 5.5.8). *)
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
                  | implicitMember
                  | simpleIdentifier ;

(* A static member of the expected type (rule 5.5.13): .Monday, .Parse("1.2") *)
implicitMember = "." memberName [ typeArguments ] ;

parenthesizedExpression = "(" expression ")" ;

literalConstant = INTEGER_LITERAL
                | FLOAT_LITERAL
                | CHARACTER_LITERAL
                | "true" | "false"
                | "null" ;

stringLiteral = STRING_LITERAL | RAW_STRING_LITERAL ;

selfExpression = "self" [ "@" IDENTIFIER ] ;

(* Always followed by "." and a member (rule 5.5.9). *)
superExpression = "super" [ "<" type ">" ] [ "@" IDENTIFIER ] ;

(* In an expression, the "<" of type arguments touches the name before it
   (rule 5.5.12). *)
simpleIdentifier = IDENTIFIER [ typeArguments ] ;
```

### If Expression

```ebnf
ifExpression = "if" expression block [ "else" ( ifExpression | block ) ] ;
```

### When Expression

```ebnf
whenExpression = "when" [ expression ] "{" [ whenEntry { statementTerminator whenEntry } [ statementTerminator ] ] "}" ;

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
tryExpression = "try" block ( catchBlock { catchBlock } [ finallyBlock ] | finallyBlock ) ;

catchBlock = "catch" [ IDENTIFIER ":" type ] block ;

finallyBlock = "finally" block ;
```

### Jump Expressions

```ebnf
jumpExpression = "return" [ "@" IDENTIFIER ] [ expression ]
               | "break" [ "@" IDENTIFIER ]
               | "continue" [ "@" IDENTIFIER ]
               | "throw" [ expression ] ;
```

### Lambda Literals

```ebnf
lambdaLiteral = "{" [ lambdaParameters "->" ] statements "}" ;

lambdaParameters = lambdaParameter { "," lambdaParameter } ;

lambdaParameter = IDENTIFIER [ ":" type ]
                | "(" IDENTIFIER { "," IDENTIFIER } ")" ":" type ;

statements = [ statement { statementTerminator statement } [ statementTerminator ] ] ;
```

### Object Literals

```ebnf
objectLiteral = "object" [ ":" delegationSpecifiers ] classBody ;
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
| 16 | `()` `[]` `?[]` `.` `?.` `!!` `++` `--` (postfix) | Left |
| 14 | `!` `-` `+` (unary) `++` `--` (prefix) | Right |
| 13 | `as` `as?` | Left |
| 12 | `*` `/` `%` | Left |
| 11 | `+` `-` | Left |
| 10 | `...` `..<` | Left |
| 9 | `??` | Right |
| 8 | `in` `!in`, names of user-defined infix functions | Left |
| 7 | `is` `!is` | Left |
| 6 | `<` `>` `<=` `>=` | Left |
| 5 | `==` `!=` `===` `!==` | Left |
| 4 | `&&` | Left |
| 3 | `\|\|` | Left |
| 2 | `? :` (ternary) | Right |
| 1 | `=` `+=` `-=` `*=` `/=` `%=` | None |

See [Appendix A](appendix-a-precedence.md) for the complete precedence table.
