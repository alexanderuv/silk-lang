# Research: Minimal End-to-End Compiler

**Date**: 2026-02-07
**Feature**: 003-minimal-e2e
**Scope**: Symbol table, name resolution, bound tree, IL emission, CLI

---

## Table of Contents

1. [IL Emission with System.Reflection.Metadata](#1-il-emission-with-systemreflectionmetadata)
2. [Symbol Table and Scope Chain Design](#2-symbol-table-and-scope-chain-design)
3. [Bound Tree Design Patterns](#3-bound-tree-design-patterns)
4. [Implementation Decisions](#4-implementation-decisions)

---

## 1. IL Emission with System.Reflection.Metadata

### Decision Summary

| Aspect | Decision | Rationale |
|--------|----------|-----------|
| IL Library | System.Reflection.Metadata + PortableExecutable | Standard .NET, no dependencies, production quality |
| Assembly Format | .NET 10.0 DLL/EXE | Matches existing Silk.Compiler project |
| External References | System.Console for Print() | Minimal interop, well-documented |

### Core Components

**Three key builders are required:**
- `MetadataBuilder`: Writes metadata (types, methods, references) in ECMA-335 format
- `BlobBuilder`: Stores IL bytecode and binary data
- `ManagedPEBuilder`: Serializes complete PE (Portable Executable) file

### Assembly Structure

```
Assembly (hello.dll)
├── AssemblyDef
│   ├── Name: "hello"
│   ├── Version: 1.0.0.0
│   └── Flags: PublicKey
├── ModuleDef
│   └── Name: "hello.dll"
└── TypeDef: "Program" (static class)
    └── MethodDef: "Main" (entry point)
        └── IL Body
```

### IL Instructions Reference (M3 Scope)

| Category | Opcode | Purpose | Stack Effect |
|----------|--------|---------|--------------|
| **Load** | `ldstr` | Load string literal | +1 (string) |
| | `ldc.i4 <val>` | Load 32-bit integer | +1 (int32) |
| | `ldloc.0`-`.3` | Load local variable | +1 (value) |
| | `ldarg.0`-`.3` | Load argument | +1 (value) |
| **Store** | `stloc.0`-`.3` | Store to local | -1 |
| **Call** | `call` | Call static/instance method | -args, +ret |
| **Control** | `ret` | Return from method | empties stack |

### External Method Reference Pattern

To call `System.Console.WriteLine`:

1. Create assembly reference to `System.Runtime`
2. Create type reference for `System.Console`
3. Create member reference for `WriteLine(string)` overload
4. Emit `ldstr` + `call` with member reference token

```csharp
// Pseudocode for referencing Console.WriteLine
var systemRuntime = metadataBuilder.AddAssemblyReference(
    "System.Runtime", version, publicKeyToken, flags);
var consoleType = metadataBuilder.AddTypeReference(
    systemRuntime, "System", "Console");
var writeLineMethod = metadataBuilder.AddMemberReference(
    consoleType, "WriteLine", signatureBlob);
```

### Local Variables

Local variables are declared in method signature and accessed by index:

```il
.locals init (
    string V_0,   // First local
    int32 V_1     // Second local
)
stloc.0           // Store to first local
ldloc.0           // Load from first local
```

### Entry Point Requirements (ECMA-335)

- Exactly one method marked with `.entrypoint`
- Must be `public static`
- Signature: `void Main()` or `int Main(string[] args)`
- Return type can be `void`, `int32`, or `uint32`

---

## 2. Symbol Table and Scope Chain Design

### Decision Summary

| Aspect | Decision | Rationale |
|--------|----------|-----------|
| Resolution Strategy | Two-pass compilation | Enables forward references, matches Roslyn pattern |
| Scope Structure | Chain with parent pointers | Standard pattern, efficient lookup |
| Built-in Handling | Pre-populated in GlobalScope | Uniform treatment of all functions |

### Symbol Hierarchy

```
Symbol (abstract base)
├── FunctionSymbol
│   ├── Name: string
│   ├── Parameters: ParameterSymbol[]
│   ├── ReturnType: TypeSymbol
│   ├── IsBuiltIn: bool
│   └── Declaration: FunctionDeclaration?
├── VariableSymbol
│   ├── Name: string
│   ├── Type: TypeSymbol
│   ├── IsMutable: bool (let vs var)
│   └── LocalIndex: int (for IL)
├── ParameterSymbol
│   ├── Name: string
│   ├── Type: TypeSymbol
│   └── Ordinal: int
└── TypeSymbol
    ├── Int (maps to System.Int32)
    ├── String (maps to System.String)
    └── Unit (maps to System.Void)
```

### Scope Structure

```
Scope (abstract base)
├── GlobalScope
│   └── Contains: built-in types, built-in functions, user functions
├── FunctionScope
│   └── Contains: parameters, local variables
└── BlockScope
    └── Contains: block-local variables (future: loops, conditionals)
```

**Parent chain for lookup:**
```
GlobalScope (Print, Int, String, Unit, user functions)
    ↑ parent
FunctionScope (Main parameters)
    ↑ parent
BlockScope (if statement locals)
```

### Name Resolution Algorithm

```
ResolveIdentifier(name: string, scope: Scope) → Symbol?
{
    // 1. Search current scope
    if scope.Contains(name)
        return scope.Get(name)

    // 2. Walk parent chain
    if scope.Parent != null
        return ResolveIdentifier(name, scope.Parent)

    // 3. Not found
    return null  // Report error
}
```

### Two-Pass Compilation

**Pass 1 - Declaration Collection:**
- Walk AST, collect all function declarations
- Add FunctionSymbol to GlobalScope
- Do NOT resolve usages yet

**Pass 2 - Reference Resolution:**
- Walk AST again, binding expressions and statements
- All forward references are now resolvable
- Report errors for undefined identifiers

**Benefits:**
- Functions can call functions defined later in file
- Enables mutual recursion
- Simple to implement and debug

### Built-in Functions

Pre-populated in GlobalScope before semantic analysis:

```csharp
// GlobalScope initialization
_symbols["Print"] = new FunctionSymbol(
    name: "Print",
    parameters: new[] { new ParameterSymbol("value", TypeSymbol.String) },
    returnType: TypeSymbol.Unit,
    isBuiltIn: true);

_symbols["Int"] = TypeSymbol.Int;
_symbols["String"] = TypeSymbol.String;
_symbols["Unit"] = TypeSymbol.Unit;
```

### Error Reporting

Collect all errors; don't stop on first:

```
Error E0001: Undefined identifier 'x'
Location: hello.silk:3:10
Context: func Main()
```

```
Error E0002: Undefined function 'Foo'
Location: hello.silk:5:5
Context: func Main()
```

---

## 3. Bound Tree Design Patterns

### Decision Summary

| Aspect | Decision | Rationale |
|--------|----------|-----------|
| Design Style | Roslyn-style sealed classes | Production-proven, type-safe |
| Type Attachment | Every BoundExpression has Type property | Enables type checking and IL emission |
| Syntax Link | BoundNode stores original SyntaxNode | Enables error location reporting |

### Syntax Tree vs. Bound Tree

| Aspect | Syntax Tree | Bound Tree |
|--------|-------------|------------|
| Source | Parser output | Binder output |
| Types | None | Every expression typed |
| Symbols | Unresolved names | Resolved to Symbol references |
| Purpose | Syntactic structure | Semantic meaning |

### Bound Expression Hierarchy

```csharp
BoundExpression (abstract)
├── Type: TypeSymbol (abstract property)
├── Syntax: SyntaxNode (for diagnostics)
│
├── BoundLiteralExpression
│   ├── Value: object
│   └── Type: TypeSymbol
│
├── BoundVariableExpression
│   ├── Variable: VariableSymbol
│   └── Type => Variable.Type
│
├── BoundCallExpression
│   ├── Function: FunctionSymbol
│   ├── Arguments: BoundExpression[]
│   └── Type => Function.ReturnType
│
├── BoundAssignmentExpression
│   ├── Variable: VariableSymbol
│   ├── Expression: BoundExpression
│   └── Type => Expression.Type
│
└── BoundErrorExpression
    └── Type => TypeSymbol.Error
```

### Bound Statement Hierarchy

```csharp
BoundStatement (abstract)
├── Syntax: SyntaxNode
│
├── BoundBlockStatement
│   └── Statements: BoundStatement[]
│
├── BoundExpressionStatement
│   └── Expression: BoundExpression
│
├── BoundVariableDeclaration
│   ├── Variable: VariableSymbol
│   └── Initializer: BoundExpression?
│
├── BoundReturnStatement
│   └── Expression: BoundExpression?
│
└── BoundErrorStatement
```

### BoundProgram Structure

```csharp
BoundProgram
├── Functions: BoundFunction[]
├── MainFunction: BoundFunction?
├── Diagnostics: DiagnosticBag
└── GlobalScope: Scope

BoundFunction
├── Symbol: FunctionSymbol
├── Parameters: ParameterSymbol[]
└── Body: BoundBlockStatement
```

### Visitor Pattern

```csharp
abstract class BoundNodeVisitor
{
    void VisitBoundLiteralExpression(BoundLiteralExpression node);
    void VisitBoundVariableExpression(BoundVariableExpression node);
    void VisitBoundCallExpression(BoundCallExpression node);
    // ... one per node type
}

abstract class BoundNodeVisitor<T>
{
    T VisitBoundLiteralExpression(BoundLiteralExpression node);
    T VisitBoundVariableExpression(BoundVariableExpression node);
    T VisitBoundCallExpression(BoundCallExpression node);
    // ... one per node type
}
```

### Error Recovery

Use error nodes to continue analysis after errors:

```csharp
// When identifier is undefined
_diagnostics.Report("Undefined identifier 'x'", span);
return new BoundErrorExpression(syntax);  // Continue binding
```

`BoundErrorExpression.Type` returns `TypeSymbol.Error` to prevent cascading type errors.

---

## 4. Implementation Decisions

### Architecture Overview

```
Source (.silk)
     │
     ▼
┌─────────┐
│  Lexer  │  [EXISTING - M1]
└────┬────┘
     │ Tokens
     ▼
┌─────────┐
│ Parser  │  [EXISTING - M2]
└────┬────┘
     │ SyntaxTree (AST)
     ▼
┌─────────┐
│ Binder  │  [NEW - M3]
└────┬────┘
     │ BoundProgram
     ▼
┌─────────┐
│ Emitter │  [NEW - M3]
└────┬────┘
     │
     ▼
Assembly (.dll)
```

### Key Design Decisions

| Decision | Choice | Alternatives Rejected |
|----------|--------|----------------------|
| IL library | System.Reflection.Metadata | Mono.Cecil (external dependency), Reflection.Emit (deprecated for persistence) |
| Bound tree style | Immutable sealed classes | Mutable nodes (error-prone), interface-based (too abstract) |
| Symbol resolution | Two-pass | Single-pass (no forward refs), demand-driven (complex) |
| CLI framework | Manual args parsing | System.CommandLine (heavy for minimal CLI) |
| Entry point | Static void Main() | Instance method (non-standard) |

### M3 Scope Boundaries

**In Scope:**
- Integer and string literals
- Local variables (`let` declarations)
- Function declarations and calls
- `Print()` built-in → Console.WriteLine
- Entry point detection (Main function)
- Undefined identifier errors
- Single-file compilation
- CLI with `-o` flag

**Out of Scope (Future Milestones):**
- Type inference
- Generics
- Classes, structs, interfaces
- Properties
- Control flow (if, while, for)
- Operators (arithmetic, comparison)
- Pattern matching (when)
- Multiple file compilation
- Imports/namespaces

### File Organization

```
src/Silk.Compiler/
├── Symbols/
│   ├── Symbol.cs           # Abstract base
│   ├── FunctionSymbol.cs
│   ├── VariableSymbol.cs
│   ├── ParameterSymbol.cs
│   ├── TypeSymbol.cs
│   ├── BuiltInFunctions.cs # Print, built-in types
│   ├── Scope.cs            # Base scope class
│   └── GlobalScope.cs      # Pre-populated global
│
├── Binding/
│   ├── Binder.cs           # Main semantic analyzer
│   ├── BoundNode.cs        # Abstract base
│   ├── BoundNodeVisitor.cs # Visitor interfaces
│   ├── BoundExpression.cs  # Expression hierarchy
│   ├── BoundStatement.cs   # Statement hierarchy
│   ├── BoundFunction.cs
│   └── BoundProgram.cs
│
├── Emit/
│   ├── Emitter.cs          # IL generation
│   └── TypeMapper.cs       # Silk → .NET type mapping
│
└── Compilation.cs          # Pipeline orchestration

src/Silk.Cli/
├── Silk.Cli.csproj
└── Program.cs              # Entry point, arg parsing
```

### Test Strategy

**Unit Tests (Silk.Compiler.Tests):**
- Symbol/Scope lookup tests
- Binder expression binding tests
- Binder error reporting tests
- Emitter IL generation tests (isolated)

**Integration Tests (Silk.Integration.Tests):**
- End-to-end compilation tests
- Output assembly execution tests
- Error message format tests
- CLI argument parsing tests

### Hello World IL Target

For `func Main() { Print("Hello, World!") }`:

```il
.assembly hello { }
.assembly extern System.Runtime { }

.class public auto ansi Program
{
    .method public static void Main() cil managed
    {
        .entrypoint
        .maxstack 1

        ldstr "Hello, World!"
        call void [System.Console]System.Console::WriteLine(string)
        ret
    }
}
```

---

## Sources

### IL Emission
- [Emitting Dynamic Methods and Assemblies - Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/fundamentals/reflection/emitting-dynamic-methods-and-assemblies)
- [MetadataBuilder Class - Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.metadata.ecma335.metadatabuilder)
- [InstructionEncoder Struct - Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.metadata.ecma335.instructionencoder)
- [ManagedPEBuilder Class - Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.portableexecutable.managedpebuilder)
- [ECMA-335 CLI Standard](https://ecma-international.org/publications-and-standards/standards/ecma-335/)
- [OpCodes Class - Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.emit.opcodes)

### Symbol Tables
- [Symbol Table in Compiler - GeeksforGeeks](https://www.geeksforgeeks.org/compiler-design/symbol-table-compiler/)
- [.NET Compiler Platform SDK - Microsoft Learn](https://learn.microsoft.com/en-us/dotnet/csharp/roslyn-sdk/compiler-api-model)
- [Multi-pass Compiler - Wikipedia](https://en.wikipedia.org/wiki/Multi-pass_compiler)

### Bound Trees
- [Roslyn GitHub Repository](https://github.com/dotnet/roslyn)
- [TypeScript Compiler Notes - GitHub](https://github.com/microsoft/TypeScript-Compiler-Notes)
- Crafting Interpreters (Nystrom) - Semantic Analysis chapters
