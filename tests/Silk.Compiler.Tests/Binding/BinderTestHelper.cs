using Silk.Compiler.Analysis;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lowering;
using Silk.Compiler.References;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Parses and binds Silk source, and asserts on the binder's diagnostics by id,
/// 1-based line:column, and message.
/// </summary>
internal static class BinderTestHelper
{
    /// <summary>
    /// The kinds of expressions that never complete and leave no loop: a <c>throw</c>, a call of a Silk function <c>Fail</c> that returns
    /// <c>Nothing</c>, and one of a .NET method marked <c>[DoesNotReturn]</c>.
    /// </summary>
    public static readonly string[] WaysToLeave = ["throw FormatException()", "Fail()", "Environment.Exit(1)"];

    /// <summary>
    /// Parses <paramref name="source"/>, asserting there are no syntax errors, and binds it with
    /// the .NET types of the default options, or of <paramref name="core"/>.
    /// </summary>
    public static (BoundProgram Program, SourceText Source) Bind(string source, CoreTypes? core = null)
    {
        var unit = Parse(source);
        return (new Binder(core ?? TestReferences.Core).Bind(unit), unit.Source);
    }

    private static CompilationUnit Parse(string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        Assert.Empty(parser.Diagnostics);
        return unit;
    }

    /// <summary>
    /// Binds <paramref name="source"/> and runs flow analysis on it, as a
    /// compilation does, and returns the binder's diagnostics followed by flow analysis's. The .NET types are those of the
    /// default options, or of <paramref name="core"/>.
    /// </summary>
    public static (BoundProgram Program, IReadOnlyList<Diagnostic> Diagnostics, SourceText Source) Analyze(string source, CoreTypes? core = null)
    {
        var unit = Parse(source);
        var (program, diagnostics) = Analyze(unit, [], core);
        return (program!, diagnostics, unit.Source);
    }

    /// <summary>
    /// Binds <paramref name="unit"/>, for which the parser reported <paramref name="syntaxDiagnostics"/>, and analyzes it like
    /// <see cref="Analyze(string, CoreTypes)"/>.
    /// </summary>
    public static (BoundProgram? Program, IReadOnlyList<Diagnostic> Diagnostics) Analyze(CompilationUnit unit, DiagnosticBag syntaxDiagnostics, CoreTypes? core = null)
    {
        if (unit.HasBrokenDeclaration)
            return (null, []);

        var program = new Binder(core ?? TestReferences.Core).Bind(unit);
        var errors = CodeWithErrors.Find(unit, syntaxDiagnostics, program);
        return (program, [.. FlowAnalysis.Analyze(program, errors).DiagnosticsWith(program, errors)]);
    }

    /// <summary>
    /// Parses <paramref name="source"/>, asserting the parser reports errors, and binds
    /// and flow-analyzes it as a compilation does; returns the binder's
    /// diagnostics followed by flow analysis's.
    /// </summary>
    public static (BoundProgram? Program, IReadOnlyList<Diagnostic> Diagnostics) AnalyzeWithSyntaxErrors(string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        Assert.True(parser.Diagnostics.HasErrors);
        return Analyze(unit, parser.Diagnostics);
    }

    /// <summary>
    /// Asserts that binding and flow analysis report nothing for <paramref name="source"/>,
    /// whose only errors are syntax errors.
    /// </summary>
    public static void AssertOnlySyntaxErrors(string source) => Assert.Empty(AnalyzeWithSyntaxErrors(source).Diagnostics);

    /// <summary>
    /// Asserts that the parser reports exactly <paramref name="count"/> errors in <paramref name="source"/>, and that
    /// binding and flow analysis add none.
    /// </summary>
    public static void AssertSyntaxErrors(int count, string source)
    {
        var parser = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();
        Assert.Equal(count, parser.Diagnostics.Count());
        AssertOnlySyntaxErrors(source);
    }

    public static Diagnostic AssertSingleError(string source, DiagnosticDescriptor expected, int line, int column)
    {
        var (_, diagnostics, text) = Analyze(source);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(expected.Id, diagnostic.Descriptor.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal((line, column), text.GetLineAndColumn(diagnostic.Span.Start));
        return diagnostic;
    }

    /// <summary>
    /// Asserts that <paramref name="source"/> has exactly the errors <paramref name="expected"/>, in
    /// any order, each written <c>id line:column: message</c>, followed by its notes on lines of their own.
    /// </summary>
    public static void AssertErrors(string source, params string[] expected)
    {
        var (_, diagnostics, text) = Analyze(source);
        Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity));
        AssertEqual(expected, diagnostics, text);
    }

    /// <summary>
    /// Asserts what <see cref="AssertErrors"/> does for a source that may have warnings too.
    /// </summary>
    public static void AssertErrorsBesideWarnings(string source, params string[] expected)
    {
        var (_, diagnostics, text) = Analyze(source);
        AssertEqual(expected, diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error), text);
    }

    private static void AssertEqual(string[] expected, IEnumerable<Diagnostic> diagnostics, SourceText text)
    {
        Assert.Equal(expected.Order(StringComparer.Ordinal), diagnostics
            .Select(diagnostic => string.Join('\n',
            [
                $"{diagnostic.Descriptor.Id} {PositionOf(diagnostic.Span.Start)}: {diagnostic.Message}",
                .. diagnostic.Notes.Select(note => $"{PositionOf(note.Span.Start)}: {note.Message}"),
            ]))
            .Order(StringComparer.Ordinal));

        string PositionOf(int offset)
        {
            var (line, column) = text.GetLineAndColumn(offset);
            return $"{line}:{column}";
        }
    }

    public static BoundProgram AssertNoDiagnostics(string source)
    {
        var (program, diagnostics, _) = Analyze(source);
        Assert.Empty(diagnostics);
        return program;
    }

    /// <summary>
    /// Formats each diagnostic as the CLI prints it, notes included, for a file named
    /// <c>prog.silk</c>, in the order they were reported.
    /// </summary>
    public static IEnumerable<string> Formatted(IEnumerable<Diagnostic> diagnostics, SourceText source)
        => diagnostics.Select(d => DiagnosticFormatter.Format(d, source, "prog.silk"));

    /// <summary>
    /// Binds <c>func Main() { &lt;body&gt; }</c> and returns Main's bound statements.
    /// </summary>
    public static IReadOnlyList<BoundStatement> BindMainBody(string body)
    {
        var program = AssertNoDiagnostics($$"""
            func Main() {
            {{body}}
            }
            """);
        return MainOf(program).Statements;
    }

    /// <summary>
    /// Returns <paramref name="program"/>'s <c>Main</c>, asserting that it has one.
    /// </summary>
    public static BoundFunction MainOf(BoundProgram program)
    {
        Assert.NotNull(program.MainFunction);
        return program.MainFunction;
    }

    /// <summary>
    /// Returns <paramref name="program"/>'s lowered <c>Main</c>, asserting that it has one.
    /// </summary>
    public static BoundFunction MainOf(LoweredProgram program)
    {
        Assert.NotNull(program.MainFunction);
        return program.MainFunction;
    }

    /// <summary>
    /// Binds <paramref name="body"/> as Main's body and returns the initializer of its
    /// last statement, which must be a variable declaration.
    /// </summary>
    public static BoundExpression BindLastInitializer(string body)
    {
        var declaration = Assert.IsType<BoundVariableDeclaration>(BindMainBody(body)[^1]);
        Assert.NotNull(declaration.Initializer);
        return declaration.Initializer;
    }
}
