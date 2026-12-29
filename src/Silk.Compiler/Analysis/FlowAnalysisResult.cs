using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Analysis;

/// <summary>
/// What <see cref="FlowAnalysis"/> finds out about a program.
/// </summary>
/// <param name="Diagnostics">What it reports.</param>
/// <param name="FirstAssignments">
/// The calls of generated setters in construction code that assign a property which a subclass can override, where it is
/// not yet assigned on every path. They store in the backing field instead of running the override (rule 4.22.4).
/// </param>
/// <param name="UnassignedProperties">The properties that it reports as not assigned where they are read or where a constructor ends.</param>
/// <param name="EarlyReads">What the initializers at the top level use, or <see langword="null"/> if there are none.</param>
internal sealed record FlowAnalysisResult(
    DiagnosticBag Diagnostics, IReadOnlySet<BoundCallExpression> FirstAssignments, IReadOnlySet<PropertySymbol> UnassignedProperties, EarlyReads? EarlyReads)
{
    /// <summary>
    /// Gets the diagnostics of <paramref name="program"/>, the one that was analyzed, followed by <see cref="Diagnostics"/>.
    /// The errors in <see cref="BoundProgram.OverridesOfUnassigned"/> for one of <see cref="UnassignedProperties"/> are left
    /// out, since that one may be meant to be <c>abstract</c>, and those in <see cref="BoundProgram.EarlyUses"/> say what to declare first.
    /// Unreachable code is left out where the function, accessor, constructor or initializer that it is in has another error, which may be
    /// the reason that no path gets there (rule 6.28). That may be one of <paramref name="syntaxDiagnostics"/>, those of the parser for
    /// <paramref name="unit"/>, which are not in the result.
    /// </summary>
    public DiagnosticBag DiagnosticsWith(BoundProgram program, CompilationUnit unit, DiagnosticBag syntaxDiagnostics)
    {
        var following = program.OverridesOfUnassigned.Where(entry => UnassignedProperties.Contains(entry.Property)).Select(static entry => entry.Error).ToHashSet();
        DiagnosticBag diagnostics = [];
        diagnostics.AddRangeExcept(program.Diagnostics, following);
        foreach (var (used, initialized, error) in program.EarlyUses)
        {
            if (EarlyReads?.CanDeclareAbove(used, initialized) is true)
                diagnostics.AddNote(error, new(used.DeclaredAt, $"declare '{used.Name}' above '{initialized.Name}'"));
        }

        diagnostics.AddRange(Diagnostics);
        var otherErrors = syntaxDiagnostics.Concat(diagnostics)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && !IsUnreachableCode(diagnostic))
            .Select(static error => error.Span)
            .ToList();
        diagnostics.Remove(diagnostics.Where(diagnostic => IsUnreachableCode(diagnostic) && otherErrors.Exists(CodeAround(diagnostic.Span, unit).Contains)).ToHashSet());
        return diagnostics;

        static bool IsUnreachableCode(Diagnostic diagnostic) => diagnostic.Descriptor == DiagnosticDescriptors.Binder.UnreachableCode;
    }

    /// <summary>
    /// Gets the span of the function, accessor, constructor or initializer in <paramref name="unit"/> that has the code at
    /// <paramref name="span"/>. That of a primary constructor is the header of its type.
    /// </summary>
    private static TextSpan CodeAround(TextSpan span, CompilationUnit unit)
    {
        for (SyntaxNode? node = unit; node is not null; node = node.Children.FirstOrDefault(child => child.Span.Contains(span)))
        {
            TextSpan? code = node switch
            {
                FunctionDeclaration or PropertyAccessor or ConstructorDeclaration or InitializerBlock => node.Span,
                PropertyDeclaration { Initializer: { } initializer } => TextSpan.FromBounds(node.Span.Start, initializer.Span.End),
                TypeDeclaration type => TextSpan.FromBounds(type.Span.Start, type.OpenBrace?.Span.Start ?? type.Span.End),
                _ => null,
            };
            if (code?.Contains(span) is true)
                return code.Value;
        }

        return unit.Span;
    }
}
