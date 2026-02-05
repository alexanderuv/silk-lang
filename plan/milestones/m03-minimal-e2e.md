# Milestone 3: Minimal End-to-End Compiler

**Duration**: Weeks 5-6
**Status**: Not Started
**Dependencies**: M2 (Parser)

## Objectives

1. Implement basic symbol table and name resolution
2. Create IL emitter for trivial programs
3. Build CLI tool that produces .NET assemblies
4. Compile and run "Hello, World!"

## Tasks

### Week 5: Semantic Foundation

- [ ] Implement symbol infrastructure
  - [ ] `Symbol` base class
  - [ ] `FunctionSymbol`
  - [ ] `VariableSymbol`
  - [ ] `ParameterSymbol`
  - [ ] `TypeSymbol` (built-in types only)

- [ ] Implement scope management
  - [ ] `Scope` class (parent chain)
  - [ ] `GlobalScope` for top-level
  - [ ] `FunctionScope` for function bodies
  - [ ] `BlockScope` for local blocks
  - [ ] Name lookup (walk parent chain)

- [ ] Implement binder (semantic analyzer)
  - [ ] `Binder` class
  - [ ] Bind function declarations
  - [ ] Bind variable declarations
  - [ ] Bind expressions (identifier lookup)
  - [ ] Bind function calls (resolve function)

- [ ] Create bound tree (typed AST)
  - [ ] `BoundExpression` hierarchy
  - [ ] `BoundStatement` hierarchy
  - [ ] `BoundProgram` root

- [ ] Wire up error reporting
  - [ ] Undefined identifier errors
  - [ ] Undefined function errors
  - [ ] Type mismatch errors (basic)

### Week 6: Code Generation & CLI

- [ ] Set up IL emission infrastructure
  - [ ] Reference `System.Reflection.Metadata`
  - [ ] Reference `System.Reflection.PortableExecutable`
  - [ ] Create `ILEmitter` class

- [ ] Implement basic IL emission
  - [ ] Assembly metadata setup
  - [ ] Module definition
  - [ ] Type definitions (static class for functions)
  - [ ] Method definitions
  - [ ] Entry point attribute

- [ ] Implement expression emission
  - [ ] Integer literals → `ldc.i4`
  - [ ] String literals → `ldstr`
  - [ ] Local variable load → `ldloc`
  - [ ] Local variable store → `stloc`
  - [ ] Function calls → `call`

- [ ] Implement statement emission
  - [ ] Expression statement
  - [ ] Return statement
  - [ ] Variable declaration

- [ ] Implement built-in function mapping
  - [ ] `Print(x)` → `System.Console.WriteLine`

- [ ] Build CLI tool
  - [ ] Parse command-line arguments
  - [ ] `silkc <file.silk>` → compile
  - [ ] `-o <output>` for output path
  - [ ] Exit codes (0 = success, 1 = errors)
  - [ ] Error output formatting

- [ ] Create integration tests
  - [ ] Compile and run test programs
  - [ ] Capture stdout, verify output
  - [ ] Test error cases

## Supported Syntax (This Milestone)

```silk
// hello.silk
func Main() {
    Print("Hello, World!")
}

// variables.silk
func Main() {
    let message = "Silk"
    Print(message)
}

// functions.silk
func Greet(name: String) {
    Print("Hello, ")
    Print(name)
}

func Main() {
    Greet("Developer")
}
```

## IL Emission Example

For `Print("Hello")`:

```il
.method public static void Main() cil managed
{
    .entrypoint
    ldstr "Hello"
    call void [System.Console]System.Console::WriteLine(string)
    ret
}
```

## Built-in Types (This Milestone)

| Silk | .NET | IL Type |
|------|------|---------|
| Int | System.Int32 | int32 |
| String | System.String | string |
| Unit | System.Void | void |

## Architecture

```
Source (.silk)
     │
     ▼
┌─────────┐
│  Lexer  │
└────┬────┘
     │ Tokens
     ▼
┌─────────┐
│ Parser  │
└────┬────┘
     │ AST
     ▼
┌─────────┐
│ Binder  │
└────┬────┘
     │ Bound Tree
     ▼
┌─────────┐
│ Emitter │
└────┬────┘
     │
     ▼
Assembly (.dll)
```

## Acceptance Criteria

- [ ] `silkc hello.silk` produces `hello.dll`
- [ ] `dotnet hello.dll` prints "Hello, World!"
- [ ] Undefined variable produces error with location
- [ ] Undefined function produces error with location
- [ ] Multiple functions can be defined and called
- [ ] String and integer literals work
- [ ] Local variables can be declared and used

## Test Plan

```csharp
[Fact]
public void Compiler_HelloWorld_ProducesValidAssembly()
{
    var source = @"func Main() { Print(""Hello"") }";
    var result = Compile(source);

    Assert.True(result.Success);
    Assert.True(File.Exists(result.OutputPath));

    var output = RunAssembly(result.OutputPath);
    Assert.Equal("Hello\n", output);
}

[Fact]
public void Compiler_UndefinedVariable_ReportsError()
{
    var source = @"func Main() { Print(x) }";
    var result = Compile(source);

    Assert.False(result.Success);
    Assert.Contains(result.Diagnostics,
        d => d.Code == "E0001" && d.Message.Contains("x"));
}

[Fact]
public void Compiler_FunctionCalls_WorkCorrectly()
{
    var source = @"
        func Greet() { Print(""Hi"") }
        func Main() { Greet() }
    ";
    var result = Compile(source);
    var output = RunAssembly(result.OutputPath);
    Assert.Equal("Hi\n", output);
}

[Fact]
public void Compiler_LocalVariables_Work()
{
    var source = @"
        func Main() {
            let name = ""World""
            Print(name)
        }
    ";
    var result = Compile(source);
    var output = RunAssembly(result.OutputPath);
    Assert.Equal("World\n", output);
}
```

## CLI Usage

```bash
# Basic compilation
silkc hello.silk
# Produces: hello.dll

# Specify output
silkc hello.silk -o greeting.dll

# Multiple files (future)
silkc *.silk -o app.dll

# Verbose mode
silkc hello.silk --verbose

# Help
silkc --help
```

## Deliverables

1. `silkc` CLI tool that compiles Silk to .NET
2. Basic semantic analysis with error reporting
3. IL emitter producing valid assemblies
4. Integration test harness
5. Sample programs that compile and run

## Notes

- Use `MetadataBuilder` + `BlobBuilder` for IL
- Entry point needs `[STAThread]` for some scenarios
- Consider embedding Silk.Stdlib reference (later)
- Assembly name derived from first source file or `-o` flag
- `Print()` is a compiler built-in, not stdlib (stdlib comes in M17)
