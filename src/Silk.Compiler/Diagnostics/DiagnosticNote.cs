using Silk.Compiler.Text;

namespace Silk.Compiler.Diagnostics;

/// <summary>
/// A secondary location attached to a <see cref="Diagnostic"/>, such as a previous
/// declaration or one of the candidates of an overloaded call.
/// </summary>
/// <param name="Span">The source span the note points at.</param>
/// <param name="Message">What the note says about that location.</param>
public sealed record DiagnosticNote(TextSpan Span, string Message);
