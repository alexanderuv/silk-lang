namespace Silk.Compiler.Diagnostics;

/// <summary>How serious a diagnostic is.</summary>
public enum DiagnosticSeverity
{
    /// <summary>Less than <see cref="Info"/>. The compiler reports none of this severity.</summary>
    Hidden,

    /// <summary>No problem in the source. The compiler reports none of this severity.</summary>
    Info,

    /// <summary>Probably a mistake, but the assembly is still written.</summary>
    Warning,

    /// <summary>A mistake that makes the compilation fail.</summary>
    Error
}
