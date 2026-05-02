using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Binding;

/// <summary>
/// Diagnostic descriptors for binding errors.
/// </summary>
public static class BindingDiagnostics
{
    public static readonly DiagnosticDescriptor UndefinedIdentifier = new(
        id: "SILK0001",
        title: "Undefined identifier",
        messageFormat: "The name '{0}' does not exist in the current context",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UndefinedFunction = new(
        id: "SILK0002",
        title: "Undefined function",
        messageFormat: "The function '{0}' does not exist",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor DuplicateSymbol = new(
        id: "SILK0003",
        title: "Duplicate symbol",
        messageFormat: "A symbol named '{0}' is already defined in this scope",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor MissingMainFunction = new(
        id: "SILK0004",
        title: "Missing Main function",
        messageFormat: "Program does not contain a 'Main' function suitable for an entry point",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UnsupportedExpression = new(
        id: "SILK0005",
        title: "Unsupported expression",
        messageFormat: "Expressions of kind '{0}' are not yet supported by the compiler",
        severity: DiagnosticSeverity.Error);
}
