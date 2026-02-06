# Tasks: Silk Parser Foundation

**Input**: Design documents from `/specs/002-silk-parser/`
**Prerequisites**: plan.md (required), spec.md (required), research.md, ast-nodes.md
**TDD Requirement**: Constitution mandates skeleton-first TDD (skeleton → failing tests → implementation)

**Organization**: Tasks are grouped by user story to enable independent implementation and testing of each story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

## Path Conventions

- **Single project**: `src/Silk.Compiler/`, `tests/Silk.Compiler.Tests/` at repository root
- Parser code: `src/Silk.Compiler/Syntax/`
- Test code: `tests/Silk.Compiler.Tests/Syntax/`

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: AST skeleton and shared types required by all user stories

- [X] T001 Create base SyntaxNode abstract class in src/Silk.Compiler/Syntax/SyntaxNode.cs
- [X] T002 [P] Create SeparatedList<T> helper struct in src/Silk.Compiler/Syntax/SeparatedList.cs
- [X] T003 [P] Create Precedence enum in src/Silk.Compiler/Syntax/Internal/PrecedenceTable.cs
- [X] T004 [P] Create BinaryOperatorKind enum in src/Silk.Compiler/Syntax/Nodes/Expressions/BinaryOperatorKind.cs
- [X] T005 [P] Create UnaryOperatorKind enum in src/Silk.Compiler/Syntax/Nodes/Expressions/UnaryOperatorKind.cs
- [X] T006 [P] Create ModifierKind enum in src/Silk.Compiler/Syntax/Nodes/Other/ModifierKind.cs
- [X] T007 [P] Create LiteralKind enum in src/Silk.Compiler/Syntax/Nodes/Expressions/LiteralKind.cs
- [X] T008 [P] Create AssignmentOperatorKind enum in src/Silk.Compiler/Syntax/Nodes/Expressions/AssignmentOperatorKind.cs

---

## Phase 2: Foundational (AST Node Skeletons)

**Purpose**: Complete AST node hierarchy skeleton - MUST be complete before parser implementation (TDD Phase 1)

**⚠️ CRITICAL**: Parser implementation cannot begin until all AST node skeletons exist

### 2.1 Expression Node Skeletons

- [X] T009 Create abstract Expression base class in src/Silk.Compiler/Syntax/Nodes/Expressions/Expression.cs
- [X] T010 [P] Create LiteralExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/LiteralExpression.cs
- [X] T011 [P] Create IdentifierExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/IdentifierExpression.cs
- [X] T012 [P] Create BinaryExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/BinaryExpression.cs
- [X] T013 [P] Create BinaryOperator node skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/BinaryOperator.cs
- [X] T014 [P] Create UnaryExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/UnaryExpression.cs
- [X] T015 [P] Create ParenthesizedExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/ParenthesizedExpression.cs
- [X] T016 [P] Create IfExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/IfExpression.cs
- [X] T017 [P] Create WhenExpression and WhenEntry skeletons in src/Silk.Compiler/Syntax/Nodes/Expressions/WhenExpression.cs
- [X] T018 [P] Create WhenCondition hierarchy (ExpressionWhenCondition, InWhenCondition, IsWhenCondition) in src/Silk.Compiler/Syntax/Nodes/Expressions/WhenCondition.cs
- [X] T019 [P] Create TryExpression, CatchClause, FinallyClause skeletons in src/Silk.Compiler/Syntax/Nodes/Expressions/TryExpression.cs
- [X] T020 [P] Create CallExpression and Argument skeletons in src/Silk.Compiler/Syntax/Nodes/Expressions/CallExpression.cs
- [X] T021 [P] Create MemberAccessExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/MemberAccessExpression.cs
- [X] T022 [P] Create IndexExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/IndexExpression.cs
- [X] T023 [P] Create AsExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/AsExpression.cs
- [X] T024 [P] Create IsExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/IsExpression.cs
- [X] T025 [P] Create InExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/InExpression.cs
- [X] T026 [P] Create RangeExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/RangeExpression.cs
- [X] T027 [P] Create LambdaExpression and LambdaParameter skeletons in src/Silk.Compiler/Syntax/Nodes/Expressions/LambdaExpression.cs
- [X] T028 [P] Create AssignmentExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/AssignmentExpression.cs
- [X] T029 [P] Create jump expression skeletons (ReturnExpression, BreakExpression, ContinueExpression, ThrowExpression) in src/Silk.Compiler/Syntax/Nodes/Expressions/JumpExpressions.cs
- [X] T030 [P] Create SelfExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/SelfExpression.cs
- [X] T031 [P] Create SuperExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/SuperExpression.cs
- [X] T032 [P] Create ObjectLiteralExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/ObjectLiteralExpression.cs
- [X] T033 [P] Create KeyPathExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/KeyPathExpression.cs
- [X] T034 [P] Create StackallocExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/StackallocExpression.cs
- [X] T035 [P] Create InterpolatedStringExpression and parts skeletons in src/Silk.Compiler/Syntax/Nodes/Expressions/InterpolatedStringExpression.cs
- [X] T036 [P] Create ErrorExpression skeleton in src/Silk.Compiler/Syntax/Nodes/Expressions/ErrorExpression.cs

### 2.2 Statement Node Skeletons

- [X] T037 Create abstract Statement base class in src/Silk.Compiler/Syntax/Nodes/Statements/Statement.cs
- [X] T038 [P] Create ExpressionStatement skeleton in src/Silk.Compiler/Syntax/Nodes/Statements/ExpressionStatement.cs
- [X] T039 [P] Create ForStatement skeleton in src/Silk.Compiler/Syntax/Nodes/Statements/ForStatement.cs
- [X] T040 [P] Create WhileStatement skeleton in src/Silk.Compiler/Syntax/Nodes/Statements/WhileStatement.cs
- [X] T041 [P] Create DoWhileStatement skeleton in src/Silk.Compiler/Syntax/Nodes/Statements/DoWhileStatement.cs
- [X] T042 [P] Create Block skeleton in src/Silk.Compiler/Syntax/Nodes/Statements/Block.cs

### 2.3 Declaration Node Skeletons

- [X] T043 Create abstract Declaration base class in src/Silk.Compiler/Syntax/Nodes/Declarations/Declaration.cs
- [X] T044 [P] Create FunctionDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/FunctionDeclaration.cs
- [X] T045 [P] Create FunctionBody hierarchy (BlockFunctionBody, ExpressionFunctionBody) in src/Silk.Compiler/Syntax/Nodes/Declarations/FunctionBody.cs
- [X] T046 [P] Create PropertyDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/PropertyDeclaration.cs
- [X] T047 [P] Create ClassDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/ClassDeclaration.cs
- [X] T048 [P] Create StructDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/StructDeclaration.cs
- [X] T049 [P] Create InterfaceDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/InterfaceDeclaration.cs
- [X] T050 [P] Create ObjectDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/ObjectDeclaration.cs
- [X] T051 [P] Create ExtensionDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/ExtensionDeclaration.cs
- [X] T052 [P] Create EnumDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/EnumDeclaration.cs
- [X] T053 [P] Create SubscriptDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/SubscriptDeclaration.cs
- [X] T054 [P] Create InitializerDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/InitializerDeclaration.cs
- [X] T055 [P] Create DeinitializerDeclaration skeleton in src/Silk.Compiler/Syntax/Nodes/Declarations/DeinitializerDeclaration.cs

### 2.4 Type Syntax Node Skeletons

- [X] T056 Create abstract TypeSyntax base class in src/Silk.Compiler/Syntax/Nodes/Types/TypeSyntax.cs
- [X] T057 [P] Create SimpleTypeSyntax skeleton in src/Silk.Compiler/Syntax/Nodes/Types/SimpleTypeSyntax.cs
- [X] T058 [P] Create QualifiedTypeSyntax skeleton in src/Silk.Compiler/Syntax/Nodes/Types/QualifiedTypeSyntax.cs
- [X] T059 [P] Create NullableTypeSyntax skeleton in src/Silk.Compiler/Syntax/Nodes/Types/NullableTypeSyntax.cs
- [X] T060 [P] Create FunctionTypeSyntax skeleton in src/Silk.Compiler/Syntax/Nodes/Types/FunctionTypeSyntax.cs
- [X] T061 [P] Create ParenthesizedTypeSyntax skeleton in src/Silk.Compiler/Syntax/Nodes/Types/ParenthesizedTypeSyntax.cs
- [X] T062 [P] Create ErrorTypeSyntax skeleton in src/Silk.Compiler/Syntax/Nodes/Types/ErrorTypeSyntax.cs

### 2.5 Supporting Node Skeletons

- [X] T063 [P] Create CompilationUnit skeleton in src/Silk.Compiler/Syntax/Nodes/Other/CompilationUnit.cs
- [X] T064 [P] Create NamespaceDirective skeleton in src/Silk.Compiler/Syntax/Nodes/Other/NamespaceDirective.cs
- [X] T065 [P] Create ImportDirective skeleton in src/Silk.Compiler/Syntax/Nodes/Other/ImportDirective.cs
- [X] T066 [P] Create QualifiedName skeleton in src/Silk.Compiler/Syntax/Nodes/Other/QualifiedName.cs
- [X] T067 [P] Create Parameter skeleton in src/Silk.Compiler/Syntax/Nodes/Other/Parameter.cs
- [X] T068 [P] Create TypeParameter skeleton in src/Silk.Compiler/Syntax/Nodes/Other/TypeParameter.cs
- [X] T069 [P] Create TypeParameterList skeleton in src/Silk.Compiler/Syntax/Nodes/Other/TypeParameterList.cs
- [X] T070 [P] Create TypeArgumentList skeleton in src/Silk.Compiler/Syntax/Nodes/Other/TypeArgumentList.cs
- [X] T071 [P] Create TypeConstraintClause and TypeConstraint skeletons in src/Silk.Compiler/Syntax/Nodes/Other/TypeConstraint.cs
- [X] T072 [P] Create Modifier skeleton in src/Silk.Compiler/Syntax/Nodes/Other/Modifier.cs
- [X] T073 [P] Create PrimaryConstructor and PrimaryConstructorParameter skeletons in src/Silk.Compiler/Syntax/Nodes/Other/PrimaryConstructor.cs
- [X] T074 [P] Create DelegationSpecifier hierarchy (ConstructorDelegation, InterfaceDelegation) in src/Silk.Compiler/Syntax/Nodes/Other/DelegationSpecifier.cs
- [X] T075 [P] Create ErrorNode skeleton in src/Silk.Compiler/Syntax/Nodes/Other/ErrorNode.cs

### 2.6 Visitor Pattern

- [X] T076 Create SyntaxNodeVisitor base class in src/Silk.Compiler/Syntax/SyntaxNodeVisitor.cs
- [X] T077 Create SyntaxNodeVisitor<T> generic base class in src/Silk.Compiler/Syntax/SyntaxNodeVisitorT.cs

### 2.7 Parser Skeleton

- [X] T078 Create Parser class skeleton with constructor and public Parse method in src/Silk.Compiler/Syntax/Parser.cs

**Checkpoint**: AST skeleton complete - TDD Phase 2 (failing tests) can begin

---

## Phase 3: User Story 1 - Parse Simple Expressions (Priority: P1)

**Goal**: Parse arithmetic and logical expressions with correct operator precedence

**Independent Test**: Parse `1 + 2 * 3` and verify AST structure shows `Add(1, Mul(2, 3))`

### Tests for User Story 1 (TDD Phase 2 - Must FAIL initially)

- [X] T079 [P] [US1] Write precedence tests (15 levels) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserPrecedenceTests.cs
- [X] T080 [P] [US1] Write literal expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T081 [P] [US1] Write binary expression tests (+, -, *, /, %, ==, !=, <, >, &&, ||, etc.) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T082 [P] [US1] Write unary expression tests (prefix: +, -, !, ++, --; postfix: ++, --, !!) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T083 [P] [US1] Write parenthesized expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T084 [P] [US1] Write safe navigation tests (a?.b?.c) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T085 [P] [US1] Write assignment expression tests (=, +=, -=, *=, /=, %=) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T086 [P] [US1] Write range expression tests (..., ..<) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T087 [P] [US1] Write type check expression tests (is, !is, as, as?) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T088 [P] [US1] Write containment expression tests (in, !in) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T089 [P] [US1] Write elvis operator tests (?:) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T090 [P] [US1] Write call expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T091 [P] [US1] Write index expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T092 [P] [US1] Write member access expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs

### Implementation for User Story 1 (TDD Phase 3 - Make tests pass)

- [X] T093 [US1] Implement Pratt parser core loop (ParseExpression with minPrecedence) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T094 [US1] Implement precedence lookup table in src/Silk.Compiler/Syntax/Internal/PrecedenceTable.cs
- [X] T095 [US1] Implement ParsePrefixExpression (literals, identifiers, unary, grouping) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T096 [US1] Implement ParseInfixExpression (binary operators, member access, calls, index) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T097 [US1] Implement multi-character operator combination (==, !=, &&, ||, ++, --, etc.) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T098 [US1] Implement literal parsing (int, long, float, double, char, string, bool, null) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T099 [US1] Implement identifier expression parsing in src/Silk.Compiler/Syntax/Parser.cs
- [X] T100 [US1] Implement binary expression parsing with correct associativity in src/Silk.Compiler/Syntax/Parser.cs
- [X] T101 [US1] Implement unary expression parsing (prefix and postfix) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T102 [US1] Implement parenthesized expression parsing in src/Silk.Compiler/Syntax/Parser.cs
- [X] T103 [US1] Implement assignment expression parsing in src/Silk.Compiler/Syntax/Parser.cs
- [X] T104 [US1] Implement call expression parsing with arguments in src/Silk.Compiler/Syntax/Parser.cs
- [X] T105 [US1] Implement member access parsing (. and ?.) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T106 [US1] Implement index expression parsing in src/Silk.Compiler/Syntax/Parser.cs
- [X] T107 [US1] Implement range expression parsing (..., ..<) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T108 [US1] Implement type check expressions (is, !is, as, as?) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T109 [US1] Implement containment expressions (in, !in) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T110 [US1] Implement elvis operator (?:) parsing in src/Silk.Compiler/Syntax/Parser.cs

**Checkpoint**: User Story 1 complete - all expression tests passing, precedence verified

---

## Phase 4: User Story 2 - Parse Function Declarations (Priority: P2)

**Goal**: Parse function declarations with parameter labels, default values, and bodies

**Independent Test**: Parse `func Greet(_ name: String): String = "Hello"` and verify AST structure

### Tests for User Story 2 (TDD Phase 2 - Must FAIL initially)

- [X] T111 [P] [US2] Write simple function declaration tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T112 [P] [US2] Write parameter label tests (_, label name:) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T113 [P] [US2] Write default parameter value tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T114 [P] [US2] Write generic function tests (type parameters) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T115 [P] [US2] Write function body tests (block and expression body) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T116 [P] [US2] Write type constraint tests (where clause) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T117 [P] [US2] Write function modifier tests (public, private, override, etc.) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T118 [P] [US2] Write function type parameter tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserTypeTests.cs

### Implementation for User Story 2 (TDD Phase 3 - Make tests pass)

- [X] T119 [US2] Implement type syntax parsing (simple, nullable, qualified) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T120 [US2] Implement function type syntax parsing in src/Silk.Compiler/Syntax/Parser.cs
- [X] T121 [US2] Implement ParseParameter with labels and default values in src/Silk.Compiler/Syntax/Parser.cs
- [X] T122 [US2] Implement ParseTypeParameter with variance modifiers in src/Silk.Compiler/Syntax/Parser.cs
- [X] T123 [US2] Implement ParseTypeConstraints (where clause) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T124 [US2] Implement ParseModifiers in src/Silk.Compiler/Syntax/Parser.cs
- [X] T125 [US2] Implement ParseFunctionDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T126 [US2] Implement ParseFunctionBody (block and expression) in src/Silk.Compiler/Syntax/Parser.cs
- [X] T127 [US2] Implement generic disambiguation (< as type args vs comparison) in src/Silk.Compiler/Syntax/Parser.cs

**Checkpoint**: User Story 2 complete - function declarations parse correctly

---

## Phase 5: User Story 3 - Parse Class and Struct Declarations (Priority: P3)

**Goal**: Parse class and struct declarations with primary constructors and inheritance

**Independent Test**: Parse `struct Point(let X: Int, let Y: Int)` and verify AST structure

### Tests for User Story 3 (TDD Phase 2 - Must FAIL initially)

- [X] T128 [P] [US3] Write class declaration tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T129 [P] [US3] Write struct declaration tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T130 [P] [US3] Write primary constructor tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T131 [P] [US3] Write inheritance/delegation tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T132 [P] [US3] Write interface declaration tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T133 [P] [US3] Write object declaration tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T134 [P] [US3] Write extension declaration tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T135 [P] [US3] Write enum declaration tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T136 [P] [US3] Write property declaration tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs
- [X] T137 [P] [US3] Write local struct tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserDeclarationTests.cs

### Implementation for User Story 3 (TDD Phase 3 - Make tests pass)

- [X] T138 [US3] Implement ParsePrimaryConstructor in src/Silk.Compiler/Syntax/Parser.cs
- [X] T139 [US3] Implement ParseDelegationSpecifiers in src/Silk.Compiler/Syntax/Parser.cs
- [X] T140 [US3] Implement ParseClassDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T141 [US3] Implement ParseStructDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T142 [US3] Implement ParseInterfaceDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T143 [US3] Implement ParseObjectDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T144 [US3] Implement ParseExtensionDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T145 [US3] Implement ParseEnumDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T146 [US3] Implement ParsePropertyDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T147 [US3] Implement ParseSubscriptDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T148 [US3] Implement ParseInitializerDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T149 [US3] Implement ParseDeinitializerDeclaration in src/Silk.Compiler/Syntax/Parser.cs
- [X] T150 [US3] Implement class/struct body parsing in src/Silk.Compiler/Syntax/Parser.cs

**Checkpoint**: User Story 3 complete - all type declarations parse correctly

---

## Phase 6: User Story 4 - Parse Control Flow Expressions (Priority: P3)

**Goal**: Parse if/when expressions, loops, and jump statements

**Independent Test**: Parse `if a > b { a } else { b }` and verify AST structure

### Tests for User Story 4 (TDD Phase 2 - Must FAIL initially)

- [X] T151 [P] [US4] Write if expression tests (single, else, else if) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserControlFlowTests.cs
- [X] T152 [P] [US4] Write when expression tests (with subject, without subject) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserControlFlowTests.cs
- [X] T153 [P] [US4] Write when entry tests (conditions, else, multiple conditions) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserControlFlowTests.cs
- [X] T154 [P] [US4] Write for loop tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserStatementTests.cs
- [X] T155 [P] [US4] Write while loop tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserStatementTests.cs
- [X] T156 [P] [US4] Write do-while loop tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserStatementTests.cs
- [X] T157 [P] [US4] Write labeled control flow tests (outer@, break@outer) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserControlFlowTests.cs
- [X] T158 [P] [US4] Write jump expression tests (return, break, continue, throw) in tests/Silk.Compiler.Tests/Syntax/Parser/ParserControlFlowTests.cs
- [X] T159 [P] [US4] Write try/catch/finally expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserControlFlowTests.cs
- [X] T160 [P] [US4] Write lambda expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs
- [X] T161 [P] [US4] Write trailing lambda tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserExpressionTests.cs

### Implementation for User Story 4 (TDD Phase 3 - Make tests pass)

- [X] T162 [US4] Implement ParseIfExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T163 [US4] Implement ParseWhenExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T164 [US4] Implement ParseWhenEntry and ParseWhenCondition in src/Silk.Compiler/Syntax/Parser.cs
- [X] T165 [US4] Implement ParseForStatement in src/Silk.Compiler/Syntax/Parser.cs
- [X] T166 [US4] Implement ParseWhileStatement in src/Silk.Compiler/Syntax/Parser.cs
- [X] T167 [US4] Implement ParseDoWhileStatement in src/Silk.Compiler/Syntax/Parser.cs
- [X] T168 [US4] Implement label parsing for loops and jumps in src/Silk.Compiler/Syntax/Parser.cs
- [X] T169 [US4] Implement ParseReturnExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T170 [US4] Implement ParseBreakExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T171 [US4] Implement ParseContinueExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T172 [US4] Implement ParseThrowExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T173 [US4] Implement ParseTryExpression with catch/finally in src/Silk.Compiler/Syntax/Parser.cs
- [X] T174 [US4] Implement ParseLambdaExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T175 [US4] Implement trailing lambda parsing in src/Silk.Compiler/Syntax/Parser.cs
- [X] T176 [US4] Implement block/lambda disambiguation in src/Silk.Compiler/Syntax/Parser.cs
- [X] T177 [US4] Implement ParseBlock in src/Silk.Compiler/Syntax/Parser.cs
- [X] T178 [US4] Implement ParseStatement in src/Silk.Compiler/Syntax/Parser.cs

**Checkpoint**: User Story 4 complete - all control flow constructs parse correctly

---

## Phase 7: User Story 5 - Visualize AST for Debugging (Priority: P4)

**Goal**: Pretty-print AST back to valid Silk source for round-trip testing

**Independent Test**: Parse source, pretty-print, parse again, verify equivalent ASTs

### Tests for User Story 5 (TDD Phase 2 - Must FAIL initially)

- [X] T179 [P] [US5] Write expression round-trip tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserRoundTripTests.cs
- [X] T180 [P] [US5] Write declaration round-trip tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserRoundTripTests.cs
- [X] T181 [P] [US5] Write control flow round-trip tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserRoundTripTests.cs
- [X] T182 [P] [US5] Write minimal parentheses tests in tests/Silk.Compiler.Tests/Syntax/PrettyPrinter/PrettyPrinterTests.cs
- [X] T183 [P] [US5] Write indentation tests in tests/Silk.Compiler.Tests/Syntax/PrettyPrinter/PrettyPrinterTests.cs

### Implementation for User Story 5 (TDD Phase 3 - Make tests pass)

- [X] T184 [US5] Create PrettyPrinter class extending SyntaxNodeVisitor in src/Silk.Compiler/Syntax/PrettyPrinter.cs
- [X] T185 [US5] Implement expression printing with minimal parentheses in src/Silk.Compiler/Syntax/PrettyPrinter.cs
- [X] T186 [US5] Implement declaration printing in src/Silk.Compiler/Syntax/PrettyPrinter.cs
- [X] T187 [US5] Implement statement printing in src/Silk.Compiler/Syntax/PrettyPrinter.cs
- [X] T188 [US5] Implement type syntax printing in src/Silk.Compiler/Syntax/PrettyPrinter.cs
- [X] T189 [US5] Implement indentation management in src/Silk.Compiler/Syntax/PrettyPrinter.cs

**Checkpoint**: User Story 5 complete - round-trip tests passing

---

## Phase 8: Error Recovery & Full File Parsing

**Goal**: Parse complete compilation units with error recovery

### Tests for Error Recovery

- [X] T190 [P] Write error recovery tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserErrorRecoveryTests.cs
- [X] T191 [P] Write namespace/import directive tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserErrorRecoveryTests.cs
- [X] T192 [P] Write compilation unit tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserErrorRecoveryTests.cs
- [X] T193 [P] Write interpolated string tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserErrorRecoveryTests.cs
- [X] T194 [P] Write self/super expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserErrorRecoveryTests.cs
- [X] T195 [P] Write object literal tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserErrorRecoveryTests.cs
- [X] T196 [P] Write stackalloc expression tests in tests/Silk.Compiler.Tests/Syntax/Parser/ParserErrorRecoveryTests.cs

### Implementation for Error Recovery

- [X] T197 Implement ParseCompilationUnit in src/Silk.Compiler/Syntax/Parser.cs
- [X] T198 Implement ParseNamespaceDirective in src/Silk.Compiler/Syntax/Parser.cs
- [X] T199 Implement ParseImportDirective in src/Silk.Compiler/Syntax/Parser.cs
- [X] T200 Implement error recovery with synchronization points in src/Silk.Compiler/Syntax/Parser.cs
- [X] T201 Implement ErrorNode, ErrorExpression, ErrorTypeSyntax creation in src/Silk.Compiler/Syntax/Parser.cs
- [X] T202 Implement ParseInterpolatedString in src/Silk.Compiler/Syntax/Parser.cs
- [X] T203 Implement ParseSelfExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T204 Implement ParseSuperExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T205 Implement ParseObjectLiteralExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T206 Implement ParseStackallocExpression in src/Silk.Compiler/Syntax/Parser.cs
- [X] T207 Implement ParseKeyPathExpression in src/Silk.Compiler/Syntax/Parser.cs

**Checkpoint**: Full parser complete with error recovery

---

## Phase 9: Polish & Cross-Cutting Concerns

**Purpose**: Sample files, final validation, and cleanup

- [X] T208 [P] Create sample expressions .silk files in samples/expressions/
- [X] T209 [P] Create sample declarations .silk files in samples/declarations/
- [X] T210 [P] Create sample control-flow .silk files in samples/control-flow/
- [X] T211 [P] Create malformed .silk files for error recovery testing in samples/malformed/
- [X] T212 Run all sample files through parser and verify success
- [X] T213 Verify all success criteria from spec.md are met
- [X] T214 Verify test coverage exceeds 90% of AST node types

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies - can start immediately
- **Foundational (Phase 2)**: Depends on Phase 1 - BLOCKS all user stories
- **User Story 1 (Phase 3)**: Depends on Phase 2 completion
- **User Story 2 (Phase 4)**: Depends on Phase 2, benefits from US1 (expression parsing)
- **User Story 3 (Phase 5)**: Depends on Phase 2, benefits from US2 (type/parameter parsing)
- **User Story 4 (Phase 6)**: Depends on Phase 2, benefits from US1 (expressions in conditions/bodies)
- **User Story 5 (Phase 7)**: Depends on US1-US4 (needs complete AST to print)
- **Error Recovery (Phase 8)**: Can start after US1, integrates as stories complete
- **Polish (Phase 9)**: Depends on all phases complete

### User Story Dependencies

- **User Story 1 (P1)**: FOUNDATION - All other stories use expression parsing
- **User Story 2 (P2)**: Uses US1 (expressions in default values, bodies)
- **User Story 3 (P3)**: Uses US1 + US2 (primary constructor parameters, type parsing)
- **User Story 4 (P3)**: Uses US1 (expressions in conditions, bodies)
- **User Story 5 (P4)**: Uses US1-4 (prints all constructs)

### Within Each User Story (TDD Order)

1. Write tests - MUST FAIL initially
2. Implement - Make tests pass
3. Verify checkpoint

### Parallel Opportunities

- All Setup tasks marked [P] can run in parallel
- All Foundational skeleton tasks marked [P] can run in parallel (within Phase 2)
- All tests for a user story marked [P] can run in parallel
- Sample file creation marked [P] can run in parallel

---

## Parallel Example: Phase 2 AST Skeletons

```bash
# Launch all expression node skeletons together:
Task: "Create LiteralExpression skeleton"
Task: "Create IdentifierExpression skeleton"
Task: "Create BinaryExpression skeleton"
# ... (all T010-T036 in parallel)

# Launch all statement node skeletons together:
Task: "Create ExpressionStatement skeleton"
Task: "Create ForStatement skeleton"
# ... (all T038-T042 in parallel)

# Launch all declaration node skeletons together:
Task: "Create FunctionDeclaration skeleton"
Task: "Create ClassDeclaration skeleton"
# ... (all T044-T055 in parallel)
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup (T001-T008)
2. Complete Phase 2: Foundational AST skeletons (T009-T078)
3. Complete Phase 3: User Story 1 - Expressions (T079-T110)
4. **STOP and VALIDATE**: All expression tests pass, precedence verified
5. This provides a working expression parser as MVP

### Incremental Delivery

1. Setup + Foundational → AST skeleton complete
2. Add User Story 1 → Expression parsing works → MVP!
3. Add User Story 2 → Functions can be parsed
4. Add User Story 3 → Types can be parsed
5. Add User Story 4 → Control flow works
6. Add User Story 5 → Debugging via pretty-print
7. Add Error Recovery → Production-ready parser

### TDD Compliance (Constitution V)

Each user story follows skeleton-first TDD:
1. **Phase 2**: Skeleton (AST nodes exist but are stubs)
2. **Story Tests**: Write comprehensive tests (must fail)
3. **Story Implementation**: Make tests pass

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Each user story can be tested independently after completion
- Verify tests fail before implementing
- Commit after each task or logical group
- Stop at any checkpoint to validate story independently
- TDD mandate: All tests must fail before implementation begins

---

## Summary

| Metric | Count |
|--------|-------|
| **Total Tasks** | 214 |
| **Phase 1 (Setup)** | 8 |
| **Phase 2 (Foundational)** | 70 |
| **User Story 1 (Expressions)** | 32 |
| **User Story 2 (Functions)** | 17 |
| **User Story 3 (Types)** | 23 |
| **User Story 4 (Control Flow)** | 28 |
| **User Story 5 (Pretty Printer)** | 11 |
| **Phase 8 (Error Recovery)** | 18 |
| **Phase 9 (Polish)** | 7 |
| **Parallel Opportunities** | ~150 tasks marked [P] |
| **MVP Scope** | Phases 1-3 (110 tasks) |
