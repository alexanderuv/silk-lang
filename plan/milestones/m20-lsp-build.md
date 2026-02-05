# Milestone 20: LSP & Build System

**Duration**: Weeks 39-40
**Status**: Not Started
**Dependencies**: M19 (Diagnostics)

## Objectives

1. Implement LSP server for Silk
2. Enable real-time diagnostics
3. Provide code navigation
4. Create VS Code extension
5. Create MSBuild integration
6. Define project file format (.silkproj)
7. Enable `dotnet` CLI commands
8. Support NuGet package creation

## Tasks

### Week 39: LSP Server & VS Code Extension

- [ ] Set up LSP infrastructure
  - [ ] JSON-RPC communication
  - [ ] stdio transport
  - [ ] Initialize/shutdown handshake
  - [ ] Capability negotiation

- [ ] Implement document synchronization
  - [ ] `textDocument/didOpen`
  - [ ] `textDocument/didChange`
  - [ ] `textDocument/didClose`
  - [ ] Incremental sync support

- [ ] Implement diagnostics
  - [ ] `textDocument/publishDiagnostics`
  - [ ] Real-time error reporting
  - [ ] Debounced compilation
  - [ ] Clear diagnostics on fix

- [ ] Implement document symbols
  - [ ] `textDocument/documentSymbol`
  - [ ] Classes, functions, properties
  - [ ] Hierarchical symbols
  - [ ] Symbol kinds

- [ ] Implement workspace symbols
  - [ ] `workspace/symbol`
  - [ ] Search across project
  - [ ] Fuzzy matching

- [ ] Implement go to definition
  - [ ] `textDocument/definition`
  - [ ] Variables, functions, classes
  - [ ] Cross-file navigation
  - [ ] External library stubs

- [ ] Implement find references
  - [ ] `textDocument/references`
  - [ ] All usages of symbol
  - [ ] Include declaration option

- [ ] Implement hover information
  - [ ] `textDocument/hover`
  - [ ] Type information
  - [ ] Documentation
  - [ ] Signature for functions

- [ ] Implement basic completion
  - [ ] `textDocument/completion`
  - [ ] Keywords
  - [ ] Local variables
  - [ ] Members after `.`
  - [ ] Types after `:`

- [ ] Create VS Code extension
  - [ ] Language configuration
  - [ ] Syntax highlighting (TextMate)
  - [ ] Extension packaging
  - [ ] Launch configuration

- [ ] Implement signature help
  - [ ] `textDocument/signatureHelp`
  - [ ] Function parameters
  - [ ] Active parameter highlighting

### Week 40: MSBuild Integration & Templates

- [ ] Create Silk SDK
  - [ ] `Silk.Sdk` NuGet package
  - [ ] SDK props/targets
  - [ ] Import standard targets
  - [ ] Define build items

- [ ] Implement MSBuild task
  - [ ] `SilkCompile` task
  - [ ] Input: source files
  - [ ] Output: assembly
  - [ ] Incremental build support

- [ ] Define .silkproj format
  - [ ] SDK-style project
  - [ ] Property groups
  - [ ] Item groups
  - [ ] Package references

- [ ] Standard build targets
  - [ ] `Build` - compile
  - [ ] `Clean` - remove outputs
  - [ ] `Rebuild` - clean + build
  - [ ] `Pack` - create NuGet

- [ ] Integrate with dotnet CLI
  - [ ] `dotnet build`
  - [ ] `dotnet run`
  - [ ] `dotnet clean`
  - [ ] `dotnet publish`

- [ ] Create project templates
  - [ ] Console application
  - [ ] Class library
  - [ ] Web API (ASP.NET Core)
  - [ ] Install via `dotnet new`

- [ ] `dotnet new silk` template
  - [ ] Template manifest
  - [ ] Default project structure
  - [ ] Sample code

- [ ] NuGet package creation
  - [ ] `dotnet pack` support
  - [ ] Package metadata
  - [ ] Include source assemblies
  - [ ] Symbols package

- [ ] Multi-project solutions
  - [ ] Project references
  - [ ] Dependency ordering
  - [ ] Parallel build

- [ ] Debug symbol generation
  - [ ] PDB files
  - [ ] Source mapping
  - [ ] Step debugging support

- [ ] Documentation
  - [ ] Getting started guide
  - [ ] Project file reference
  - [ ] CLI command reference

## LSP Messages

### Initialization
```json
{
  "jsonrpc": "2.0",
  "id": 1,
  "method": "initialize",
  "params": {
    "capabilities": {
      "textDocument": {
        "completion": { "completionItem": { "snippetSupport": true } },
        "hover": { "contentFormat": ["markdown", "plaintext"] },
        "definition": { "linkSupport": true }
      }
    }
  }
}
```

### Server Capabilities
```json
{
  "capabilities": {
    "textDocumentSync": {
      "openClose": true,
      "change": 2
    },
    "completionProvider": {
      "triggerCharacters": [".", ":", "@"]
    },
    "hoverProvider": true,
    "definitionProvider": true,
    "referencesProvider": true,
    "documentSymbolProvider": true,
    "workspaceSymbolProvider": true,
    "signatureHelpProvider": {
      "triggerCharacters": ["(", ","]
    }
  }
}
```

### Diagnostics
```json
{
  "jsonrpc": "2.0",
  "method": "textDocument/publishDiagnostics",
  "params": {
    "uri": "file:///project/src/main.silk",
    "diagnostics": [
      {
        "range": {
          "start": { "line": 5, "character": 10 },
          "end": { "line": 5, "character": 12 }
        },
        "severity": 1,
        "code": "E0200",
        "source": "silk",
        "message": "Type mismatch: expected String, found Int"
      }
    ]
  }
}
```

### Hover Response
```json
{
  "contents": {
    "kind": "markdown",
    "value": "```silk\nfunc Greet(name: String): String\n```\n\nGreets a person by name.\n\n**Parameters:**\n- `name` - The name to greet"
  }
}
```

### Completion Response
```json
{
  "isIncomplete": false,
  "items": [
    {
      "label": "Print",
      "kind": 3,
      "detail": "func Print(message: Any?)",
      "documentation": "Prints a line to stdout"
    },
    {
      "label": "PrintLine",
      "kind": 3,
      "detail": "func PrintLine(message: Any?)"
    }
  ]
}
```

## VS Code Extension Structure

```
silk-vscode/
├── package.json           # Extension manifest
├── language-configuration.json
├── syntaxes/
│   └── silk.tmLanguage.json  # TextMate grammar
├── src/
│   └── extension.ts       # Extension entry point
└── server/
    └── (bundled LSP server)
```

### package.json
```json
{
  "name": "silk-language",
  "displayName": "Silk Language",
  "version": "0.1.0",
  "engines": { "vscode": "^1.75.0" },
  "categories": ["Programming Languages"],
  "contributes": {
    "languages": [{
      "id": "silk",
      "aliases": ["Silk", "silk"],
      "extensions": [".silk"],
      "configuration": "./language-configuration.json"
    }],
    "grammars": [{
      "language": "silk",
      "scopeName": "source.silk",
      "path": "./syntaxes/silk.tmLanguage.json"
    }]
  },
  "main": "./out/extension.js",
  "activationEvents": ["onLanguage:silk"]
}
```

### TextMate Grammar (Excerpt)
```json
{
  "scopeName": "source.silk",
  "patterns": [
    { "include": "#comments" },
    { "include": "#keywords" },
    { "include": "#strings" },
    { "include": "#numbers" }
  ],
  "repository": {
    "keywords": {
      "patterns": [{
        "match": "\\b(func|let|var|class|struct|interface|object|if|else|when|for|while|return)\\b",
        "name": "keyword.control.silk"
      }]
    },
    "strings": {
      "begin": "\"",
      "end": "\"",
      "name": "string.quoted.double.silk",
      "patterns": [{
        "match": "\\$\\{[^}]+\\}",
        "name": "variable.other.interpolation.silk"
      }]
    }
  }
}
```

## Project File Format

```xml
<!-- MyApp.silkproj -->
<Project Sdk="Silk.Sdk/1.0.0">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Newtonsoft.Json" Version="13.0.1" />
    <PackageReference Include="Microsoft.Extensions.Logging" Version="8.0.0" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="../MyLib/MyLib.silkproj" />
  </ItemGroup>

</Project>
```

### Class Library
```xml
<Project Sdk="Silk.Sdk/1.0.0">

  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
  </PropertyGroup>

  <PropertyGroup>
    <PackageId>MyCompany.MyLib</PackageId>
    <Version>1.0.0</Version>
    <Authors>My Company</Authors>
    <Description>A useful library</Description>
  </PropertyGroup>

</Project>
```

## SDK Structure

```
Silk.Sdk/
├── Sdk/
│   ├── Sdk.props
│   └── Sdk.targets
├── build/
│   ├── Silk.Sdk.props
│   └── Silk.Sdk.targets
├── tasks/
│   └── Silk.Build.Tasks.dll
└── tools/
    └── silkc.dll
```

### Sdk.props
```xml
<Project>
  <PropertyGroup>
    <SilkVersion>1.0.0</SilkVersion>
    <DefaultLanguageSourceExtension>.silk</DefaultLanguageSourceExtension>
  </PropertyGroup>

  <ItemGroup>
    <Compile Include="**/*.silk" Exclude="bin/**;obj/**" />
  </ItemGroup>
</Project>
```

### Sdk.targets
```xml
<Project>
  <UsingTask TaskName="SilkCompile"
             AssemblyFile="$(MSBuildThisFileDirectory)../tasks/Silk.Build.Tasks.dll" />

  <Target Name="CoreCompile" DependsOnTargets="$(CoreCompileDependsOn)">
    <SilkCompile
        Sources="@(Compile)"
        References="@(ReferencePath)"
        OutputAssembly="$(IntermediateOutputPath)$(AssemblyName).dll"
        OutputPdb="$(IntermediateOutputPath)$(AssemblyName).pdb"
        TargetFramework="$(TargetFramework)"
        Optimize="$(Optimize)"
        DebugType="$(DebugType)">
      <Output TaskParameter="OutputAssembly" ItemName="IntermediateAssembly" />
    </SilkCompile>
  </Target>
</Project>
```

## CLI Commands

```bash
# Create new project
dotnet new silk-console -n MyApp
dotnet new silk-lib -n MyLib
dotnet new silk-webapi -n MyApi

# Build
cd MyApp
dotnet build
dotnet build -c Release

# Run
dotnet run
dotnet run -- arg1 arg2

# Clean
dotnet clean

# Publish
dotnet publish -c Release -o ./publish

# Create NuGet package
dotnet pack -c Release

# Add reference
dotnet add package Newtonsoft.Json
dotnet add reference ../MyLib/MyLib.silkproj

# Restore
dotnet restore
```

## Template Manifest

```json
// .template.config/template.json
{
  "$schema": "http://json.schemastore.org/template",
  "author": "Silk Language Team",
  "classifications": ["Console", "Silk"],
  "identity": "Silk.Console",
  "name": "Silk Console Application",
  "shortName": "silk-console",
  "tags": {
    "language": "Silk",
    "type": "project"
  },
  "sourceName": "SilkConsole",
  "preferNameDirectory": true,
  "symbols": {
    "Framework": {
      "type": "parameter",
      "description": "Target framework",
      "datatype": "choice",
      "choices": [
        { "choice": "net8.0", "description": ".NET 8.0" },
        { "choice": "net9.0", "description": ".NET 9.0" }
      ],
      "defaultValue": "net8.0"
    }
  }
}
```

### Console Template
```
templates/silk-console/
├── .template.config/
│   └── template.json
├── SilkConsole.silkproj
└── src/
    └── Main.silk
```

**Main.silk:**
```silk
func Main(args: Array<String>) {
    Print("Hello, Silk!")
}
```

## Debugging Support

### PDB Generation
- Emit portable PDB
- Source file mapping
- Local variable names
- Sequence points for stepping

### Launch Configuration (VS Code)
```json
{
  "version": "0.2.0",
  "configurations": [
    {
      "name": "Launch Silk App",
      "type": "coreclr",
      "request": "launch",
      "program": "${workspaceFolder}/bin/Debug/net8.0/MyApp.dll",
      "args": [],
      "cwd": "${workspaceFolder}",
      "console": "integratedTerminal"
    }
  ]
}
```

## Performance Considerations

- Parse incrementally (reuse unchanged parts)
- Cache symbol tables
- Debounce compilation (300ms delay)
- Background thread for heavy work
- Incremental document updates

## Acceptance Criteria

### LSP
- [ ] LSP server starts and responds
- [ ] Diagnostics appear in editor
- [ ] Diagnostics update within 500ms
- [ ] Go to definition works
- [ ] Find references works
- [ ] Hover shows type info
- [ ] Basic completion works
- [ ] VS Code extension installable

### Build System
- [ ] `dotnet new silk-console` creates project
- [ ] `dotnet build` compiles Silk code
- [ ] `dotnet run` executes application
- [ ] `dotnet pack` creates NuGet package
- [ ] Package references work
- [ ] Project references work
- [ ] Multi-project solutions build
- [ ] Debugging works in VS Code

## Test Plan

### LSP Tests

```csharp
[Fact]
public async Task LSP_Initialize_ReturnsCapabilities()
{
    var server = new SilkLanguageServer();
    var result = await server.Initialize(new InitializeParams());

    Assert.True(result.Capabilities.HoverProvider);
    Assert.True(result.Capabilities.DefinitionProvider);
    Assert.NotNull(result.Capabilities.CompletionProvider);
}

[Fact]
public async Task LSP_Diagnostics_ReportedOnChange()
{
    var server = new SilkLanguageServer();
    var diagnostics = new List<PublishDiagnosticsParams>();
    server.OnPublishDiagnostics += d => diagnostics.Add(d);

    await server.DidOpenTextDocument(new DidOpenTextDocumentParams {
        TextDocument = new TextDocumentItem {
            Uri = "file:///test.silk",
            Text = "func Main() { let x: String = 42 }"
        }
    });

    await Task.Delay(500);  // Wait for debounce
    Assert.Single(diagnostics);
    Assert.Single(diagnostics[0].Diagnostics);
    Assert.Equal("E0200", diagnostics[0].Diagnostics[0].Code);
}

[Fact]
public async Task LSP_GoToDefinition_FindsDeclaration()
{
    var server = new SilkLanguageServer();
    await server.DidOpenTextDocument(new DidOpenTextDocumentParams {
        TextDocument = new TextDocumentItem {
            Uri = "file:///test.silk",
            Text = @"
                func Greet() { }
                func Main() { Greet() }
            "
        }
    });

    var result = await server.Definition(new TextDocumentPositionParams {
        TextDocument = new TextDocumentIdentifier { Uri = "file:///test.silk" },
        Position = new Position { Line = 2, Character = 30 }  // On 'Greet()'
    });

    Assert.NotNull(result);
    Assert.Equal(1, result.Range.Start.Line);  // Line of 'func Greet()'
}

[Fact]
public async Task LSP_Hover_ShowsTypeInfo()
{
    var server = new SilkLanguageServer();
    await server.DidOpenTextDocument(new DidOpenTextDocumentParams {
        TextDocument = new TextDocumentItem {
            Uri = "file:///test.silk",
            Text = "func Main() { let x = 42 }"
        }
    });

    var result = await server.Hover(new TextDocumentPositionParams {
        TextDocument = new TextDocumentIdentifier { Uri = "file:///test.silk" },
        Position = new Position { Line = 0, Character = 18 }  // On 'x'
    });

    Assert.Contains("Int", result.Contents.Value);
}
```

### Build System Tests

```csharp
[Fact]
public void MSBuild_CompilesProject()
{
    var projectDir = CreateTestProject(@"
        <Project Sdk=""Silk.Sdk/1.0.0"">
          <PropertyGroup>
            <OutputType>Exe</OutputType>
            <TargetFramework>net8.0</TargetFramework>
          </PropertyGroup>
        </Project>
    ", "func Main() { Print(\"Hello\") }");

    var result = DotNet("build", projectDir);

    Assert.Equal(0, result.ExitCode);
    Assert.True(File.Exists(Path.Combine(projectDir, "bin/Debug/net8.0/Test.dll")));
}

[Fact]
public void MSBuild_RunsApplication()
{
    var projectDir = CreateTestProject(...);

    var result = DotNet("run", projectDir);

    Assert.Equal(0, result.ExitCode);
    Assert.Contains("Hello", result.Output);
}

[Fact]
public void MSBuild_PackCreatesNuGet()
{
    var projectDir = CreateLibraryProject();

    var result = DotNet("pack -c Release", projectDir);

    Assert.Equal(0, result.ExitCode);
    Assert.True(File.Exists(Path.Combine(projectDir, "bin/Release/Test.1.0.0.nupkg")));
}

[Fact]
public void Template_CreatesValidProject()
{
    var tempDir = CreateTempDirectory();

    DotNet($"new silk-console -n TestApp -o {tempDir}");
    var result = DotNet("build", tempDir);

    Assert.Equal(0, result.ExitCode);
}
```

## Deliverables

### LSP & IDE
1. LSP server executable
2. Real-time diagnostics
3. Go to definition
4. Find references
5. Hover information
6. Basic completion
7. Document/workspace symbols
8. VS Code extension

### Build System
1. Silk.Sdk NuGet package
2. MSBuild task (SilkCompile)
3. .silkproj file support
4. dotnet CLI integration
5. Project templates (console, library, webapi)
6. NuGet package creation
7. Debug symbol generation
8. Documentation

## Notes

- LSP: Use OmniSharp.Extensions.LanguageServer library
- Consider Roslyn patterns for incremental analysis
- TextMate grammar for syntax highlighting
- SDK follows .NET SDK conventions
- Incremental build via input/output tracking
- Templates installed globally or via NuGet
- PDB format must match .NET debugging tools

## Post-Milestone

After M20, Silk has a complete 1.0 feature set:
- Full language implementation
- IDE support via LSP
- Integration with .NET ecosystem
- Production-ready tooling

Future work:
- Performance optimization
- REPL
- Incremental compilation
- Additional IDE plugins
