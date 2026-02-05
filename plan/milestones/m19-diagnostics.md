# Milestone 19: Diagnostics

**Duration**: Weeks 37-38
**Status**: Not Started
**Dependencies**: M18 (Delegation)

## Objectives

1. Implement comprehensive, actionable error messages
2. Add warning system
3. Enable error recovery for multiple diagnostics
4. Provide suggestions and quick fixes

## Tasks

### Week 37: Error Message Quality

- [ ] Audit all existing error messages
  - [ ] Review clarity and actionability
  - [ ] Add missing context
  - [ ] Ensure consistent style

- [ ] Implement error message template system
  - [ ] Error codes (EXXX)
  - [ ] Severity levels
  - [ ] Parameterized messages
  - [ ] Multi-span highlighting

- [ ] Rich source location display
  - [ ] Show source line
  - [ ] Underline error location
  - [ ] Show related locations
  - [ ] Context lines (before/after)

- [ ] Add "did you mean" suggestions
  - [ ] Typo detection (Levenshtein distance)
  - [ ] Similar names in scope
  - [ ] Common mistakes

- [ ] Improve type mismatch messages
  - [ ] Show expected vs found clearly
  - [ ] Trace type inference path
  - [ ] Suggest conversions

- [ ] Add help text to errors
  - [ ] Explain why error occurred
  - [ ] Provide solution options
  - [ ] Link to documentation

### Week 38: Warnings & Recovery

- [ ] Implement warning system
  - [ ] Warning codes (WXXX)
  - [ ] Configurable severity
  - [ ] Suppress with compiler directive (TODO: define attribute syntax in grammar)
  - [ ] Treat warnings as errors flag

- [ ] Common warnings
  - [ ] Unused variables/imports
  - [ ] Deprecated API usage
  - [ ] Platform type usage
  - [ ] Unnecessary null safety
  - [ ] Shadowed names
  - [ ] Unreachable code

- [ ] Parser error recovery
  - [ ] Continue after syntax error
  - [ ] Synchronize at statement boundaries
  - [ ] Minimize cascading errors

- [ ] Semantic error recovery
  - [ ] Use error type for failed expressions
  - [ ] Continue binding after errors
  - [ ] Report all independent errors

- [ ] Diagnostic filtering
  - [ ] By severity
  - [ ] By code
  - [ ] By file/location

- [ ] Machine-readable output
  - [ ] JSON format for tools
  - [ ] SARIF format support
  - [ ] IDE integration format

## Error Message Format

```
error[E0001]: Type mismatch
  --> src/main.silk:15:12
   |
14 |     func Process(): String {
15 |         return 42
   |                ^^ expected String, found Int
   |
   = note: function 'Process' is declared to return String at line 14
   = help: convert to string: 42.toString()

warning[W0001]: Unused variable 'x'
  --> src/main.silk:8:9
   |
 8 |     let x = Calculate()
   |         ^ variable 'x' is never used
   |
   = help: prefix with underscore to suppress: _x
   = help: or remove the variable

error[E0015]: Cannot find 'prntln' in scope
  --> src/main.silk:12:5
   |
12 |     prntln("Hello")
   |     ^^^^^^ not found
   |
   = help: did you mean 'Print'?

error[E0020]: Null safety violation
  --> src/main.silk:5:10
   |
 3 |     func GetName(): String? = ...
   |                    ------- returns nullable String?
...
 5 |     let len = GetName().Length
   |               ^^^^^^^^^ cannot call 'Length' on nullable
   |
   = help: use safe call: GetName()?.Length
           or assert non-null: GetName()!!.Length
```

## Error Codes

### Syntax Errors (E0001-E0099)
- E0001: Unexpected token
- E0002: Expected expression
- E0003: Expected statement
- E0004: Expected type
- E0005: Unclosed delimiter
- E0006: Invalid number literal
- E0007: Unterminated string

### Name Resolution (E0100-E0199)
- E0100: Undefined name
- E0101: Undefined type
- E0102: Undefined function
- E0103: Ambiguous name
- E0104: Name already defined
- E0105: Cannot access member

### Type Errors (E0200-E0299)
- E0200: Type mismatch
- E0201: Cannot infer type
- E0202: Incompatible types
- E0203: Generic constraint not satisfied
- E0204: Variance violation

### Null Safety (E0300-E0399)
- E0300: Nullable dereference
- E0301: Cannot assign null
- E0302: Platform type unsafe use
- E0303: Smart cast not applicable

### Class/Inheritance (E0400-E0499)
- E0400: Cannot extend final class
- E0401: Must override abstract method
- E0402: Cannot instantiate abstract class
- E0403: Visibility violation
- E0404: Missing override modifier

### Function (E0500-E0599)
- E0500: Wrong number of arguments
- E0501: Argument type mismatch
- E0502: No matching overload
- E0503: Ambiguous overload

## Warnings

### Code Quality (W0001-W0099)
- W0001: Unused variable
- W0002: Unused import
- W0003: Unused parameter
- W0004: Shadowed name
- W0005: Unreachable code

### Deprecation (W0100-W0199)
- W0100: Deprecated function
- W0101: Deprecated class
- W0102: Deprecated parameter

### Nullability (W0200-W0299)
- W0200: Unnecessary safe call
- W0201: Unnecessary not-null assertion
- W0202: Platform type implicitly used

## Acceptance Criteria

- [ ] All errors have error codes
- [ ] All errors show source location with context
- [ ] Errors include actionable help text
- [ ] "Did you mean" for typos
- [ ] Multiple errors reported per file
- [ ] Warnings for common issues
- [ ] Warning suppression works (requires attribute grammar addition)
- [ ] Machine-readable output available

## Test Plan

```csharp
[Fact]
public void Error_ShowsSourceContext()
{
    var source = @"
        func Test(): String {
            return 42
        }
    ";
    var result = Compile(source);
    var error = result.Diagnostics.First();

    Assert.Equal("E0200", error.Code);
    Assert.Contains("return 42", error.FormattedMessage);
    Assert.Contains("expected String", error.FormattedMessage);
}

[Fact]
public void Error_SuggestsDidYouMean()
{
    var source = @"func Main() { prntln(""hi"") }";
    var result = Compile(source);

    Assert.Contains("did you mean 'Print'",
        result.Diagnostics.First().FormattedMessage);
}

[Fact]
public void Error_MultipleErrorsReported()
{
    var source = @"
        func Test() {
            let x: String = 42
            let y: Int = ""hello""
            UnknownFunc()
        }
    ";
    var result = Compile(source);

    Assert.True(result.Diagnostics.Count >= 3);
}

[Fact]
public void Warning_UnusedVariable()
{
    var source = @"func Test() { let x = 42 }";
    var result = Compile(source);

    Assert.Contains(result.Diagnostics,
        d => d.Code == "W0001" && d.Message.Contains("unused"));
}

[Fact]
// TODO: Warning suppression test - requires attribute syntax to be added to grammar
// Example of desired functionality (syntax TBD):
//   func Test() { let x = 42 }  // with some suppression mechanism
public void Warning_CanBeSuppressed()
{
    // Test implementation pending attribute grammar definition
    Assert.True(true, "Placeholder: attribute syntax needed in grammar");
}
```

## Machine-Readable Format

```json
{
  "diagnostics": [
    {
      "code": "E0200",
      "severity": "error",
      "message": "Type mismatch: expected String, found Int",
      "location": {
        "file": "src/main.silk",
        "line": 15,
        "column": 12,
        "endLine": 15,
        "endColumn": 14
      },
      "relatedLocations": [
        {
          "message": "function declared here",
          "file": "src/main.silk",
          "line": 14,
          "column": 5
        }
      ],
      "suggestions": [
        {
          "message": "convert to string",
          "replacement": "42.toString()"
        }
      ]
    }
  ]
}
```

## Deliverables

1. Comprehensive error codes
2. Rich source location display
3. "Did you mean" suggestions
4. Actionable help text
5. Warning system
6. Warning suppression mechanism (requires attribute grammar addition)
7. Error recovery (multiple errors)
8. Machine-readable output

## Notes

- Error messages are a key part of UX
- Follow Rust/Elm style for quality
- Consider color output for terminals
- Keep messages concise but complete
- Test error messages explicitly
