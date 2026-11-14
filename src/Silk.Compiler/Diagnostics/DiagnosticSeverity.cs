namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Severity level for diagnostics.
/// </summary>
public enum DiagnosticSeverity
{
    /// <summary>
    /// A diagnostic meant for tooling rather than the user. The compiler reports none of this severity.
    /// </summary>
    Hidden,

    /// <summary>
    /// A note that does not indicate a problem in the source. The compiler reports none of this severity.
    /// </summary>
    Info,

    /// <summary>
    /// A likely problem in the source that does not stop the assembly from being emitted.
    /// </summary>
    Warning,

    /// <summary>
    /// A problem in the source that makes the compilation fail.
    /// </summary>
    Error
}
