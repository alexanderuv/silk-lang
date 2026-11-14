using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Diagnostic descriptors for parser errors. IDs lie in the parser range
/// <c>SILK1001</c>–<c>SILK1999</c>.
/// </summary>
public static class ParserDiagnostics
{
    /// <summary>A required token is missing. Arguments: expected token kind, actual token kind.</summary>
    public static readonly DiagnosticDescriptor ExpectedToken = new(
        id: "SILK1001",
        title: "Expected token",
        messageFormat: "Expected {0}, got {1}",
        severity: DiagnosticSeverity.Error);

    /// <summary>A token cannot start a declaration or expression here. Argument: token kind.</summary>
    public static readonly DiagnosticDescriptor UnexpectedToken = new(
        id: "SILK1002",
        title: "Unexpected token",
        messageFormat: "Unexpected token '{0}'",
        severity: DiagnosticSeverity.Error);

    /// <summary>A type is required. Argument: actual token kind.</summary>
    public static readonly DiagnosticDescriptor ExpectedType = new(
        id: "SILK1003",
        title: "Expected type",
        messageFormat: "Expected type, got {0}",
        severity: DiagnosticSeverity.Error);

    /// <summary>A parenthesized list of several types is not followed by <c>-&gt;</c>.</summary>
    public static readonly DiagnosticDescriptor ExpectedFunctionTypeArrow = new(
        id: "SILK1004",
        title: "Expected '->' for function type",
        messageFormat: "Expected '->' for function type",
        severity: DiagnosticSeverity.Error);

    /// <summary>A <c>when</c> entry or lambda is missing its <c>-&gt;</c>.</summary>
    public static readonly DiagnosticDescriptor ExpectedArrow = new(
        id: "SILK1005",
        title: "Expected '->'",
        messageFormat: "Expected '->'",
        severity: DiagnosticSeverity.Error);

    /// <summary>Two items share a line without a separator. Argument: what the items are.</summary>
    public static readonly DiagnosticDescriptor MissingSeparator = new(
        id: "SILK1006",
        title: "Missing separator",
        messageFormat: "Consecutive {0} on a line must be separated by ';' or a newline",
        severity: DiagnosticSeverity.Error);

    /// <summary>A declaration or reference is missing its name. Argument: what is being named.</summary>
    public static readonly DiagnosticDescriptor ExpectedName = new(
        id: "SILK1007",
        title: "Expected name",
        messageFormat: "Expected {0} name",
        severity: DiagnosticSeverity.Error);

    /// <summary><c>@</c> is not followed by a label name.</summary>
    public static readonly DiagnosticDescriptor ExpectedLabelName = new(
        id: "SILK1008",
        title: "Expected label name",
        messageFormat: "Expected label name after '@'",
        severity: DiagnosticSeverity.Error);

    /// <summary>A <c>.</c> in a key path is not followed by a member name.</summary>
    public static readonly DiagnosticDescriptor ExpectedKeyPathMember = new(
        id: "SILK1009",
        title: "Expected key path member",
        messageFormat: "Expected member name after '.' in key path",
        severity: DiagnosticSeverity.Error);

    /// <summary>A qualified name does not start with an identifier.</summary>
    public static readonly DiagnosticDescriptor ExpectedIdentifier = new(
        id: "SILK1010",
        title: "Expected identifier",
        messageFormat: "Expected identifier",
        severity: DiagnosticSeverity.Error);

    /// <summary>A <c>.</c> in a qualified name is not followed by an identifier.</summary>
    public static readonly DiagnosticDescriptor ExpectedIdentifierAfterDot = new(
        id: "SILK1011",
        title: "Expected identifier after '.'",
        messageFormat: "Expected identifier after '.'",
        severity: DiagnosticSeverity.Error);

    /// <summary>A construct is not followed by the token that completes it. Arguments: token text, preceding construct.</summary>
    public static readonly DiagnosticDescriptor ExpectedTokenAfter = new(
        id: "SILK1012",
        title: "Expected token after construct",
        messageFormat: "Expected '{0}' after {1}",
        severity: DiagnosticSeverity.Error);

    /// <summary>Top-level modifiers are not followed by a declaration.</summary>
    public static readonly DiagnosticDescriptor ExpectedDeclarationAfterModifiers = new(
        id: "SILK1013",
        title: "Expected declaration",
        messageFormat: "Expected declaration after modifiers",
        severity: DiagnosticSeverity.Error);

    /// <summary>Member modifiers inside a type body are not followed by a member declaration.</summary>
    public static readonly DiagnosticDescriptor ExpectedMemberDeclaration = new(
        id: "SILK1014",
        title: "Expected member declaration",
        messageFormat: "Expected member declaration",
        severity: DiagnosticSeverity.Error);

    /// <summary>A label is not followed by a loop. Argument: actual token kind.</summary>
    public static readonly DiagnosticDescriptor ExpectedLoopAfterLabel = new(
        id: "SILK1015",
        title: "Expected loop after label",
        messageFormat: "Expected 'for', 'while', or 'do' after label, got {0}",
        severity: DiagnosticSeverity.Error);
}
