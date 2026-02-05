# Milestone 19: Language Server Protocol (LSP)

**Duration**: Weeks 37-38
**Status**: Not Started
**Dependencies**: M18 (Diagnostics)

## Objectives

1. Implement LSP server for Silk
2. Enable real-time diagnostics
3. Provide code navigation
4. Create VS Code extension

## Tasks

### Week 37: LSP Server Core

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

### Week 38: Navigation & VS Code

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
    "value": "```silk\nfun greet(name: String): String\n```\n\nGreets a person by name.\n\n**Parameters:**\n- `name` - The name to greet"
  }
}
```

### Completion Response
```json
{
  "isIncomplete": false,
  "items": [
    {
      "label": "println",
      "kind": 3,
      "detail": "fun println(message: Any?)",
      "documentation": "Prints a line to stdout"
    },
    {
      "label": "print",
      "kind": 3,
      "detail": "fun print(message: Any?)"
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
        "match": "\\b(fun|val|var|class|interface|object|if|else|when|for|while|return)\\b",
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

## Performance Considerations

- Parse incrementally (reuse unchanged parts)
- Cache symbol tables
- Debounce compilation (300ms delay)
- Background thread for heavy work
- Incremental document updates

## Acceptance Criteria

- [ ] LSP server starts and responds
- [ ] Diagnostics appear in editor
- [ ] Diagnostics update within 500ms
- [ ] Go to definition works
- [ ] Find references works
- [ ] Hover shows type info
- [ ] Basic completion works
- [ ] VS Code extension installable

## Test Plan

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
            Text = "fun main() { val x: String = 42 }"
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
                fun greet() { }
                fun main() { greet() }
            "
        }
    });

    var result = await server.Definition(new TextDocumentPositionParams {
        TextDocument = new TextDocumentIdentifier { Uri = "file:///test.silk" },
        Position = new Position { Line = 2, Character = 30 }  // On 'greet()'
    });

    Assert.NotNull(result);
    Assert.Equal(1, result.Range.Start.Line);  // Line of 'fun greet()'
}

[Fact]
public async Task LSP_Hover_ShowsTypeInfo()
{
    var server = new SilkLanguageServer();
    await server.DidOpenTextDocument(new DidOpenTextDocumentParams {
        TextDocument = new TextDocumentItem {
            Uri = "file:///test.silk",
            Text = "fun main() { val x = 42 }"
        }
    });

    var result = await server.Hover(new TextDocumentPositionParams {
        TextDocument = new TextDocumentIdentifier { Uri = "file:///test.silk" },
        Position = new Position { Line = 0, Character = 18 }  // On 'x'
    });

    Assert.Contains("Int", result.Contents.Value);
}
```

## Deliverables

1. LSP server executable
2. Real-time diagnostics
3. Go to definition
4. Find references
5. Hover information
6. Basic completion
7. Document/workspace symbols
8. VS Code extension

## Notes

- Use OmniSharp.Extensions.LanguageServer library
- Consider Roslyn patterns for incremental analysis
- Start with critical features, add more later
- TextMate grammar for syntax highlighting
- Consider tree-sitter for better highlighting (future)
