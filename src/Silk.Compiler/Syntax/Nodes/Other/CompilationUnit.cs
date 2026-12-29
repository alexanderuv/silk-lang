using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a complete compilation unit (source file).
/// </summary>
internal sealed class CompilationUnit(
    SourceText source,
    NamespaceDirective? namespaceDirective,
    ImmutableArray<ImportDirective> imports,
    ImmutableArray<Token> semicolons,
    ImmutableArray<SyntaxNode> declarations,
    Token endOfFile) : SyntaxNode
{
    /// <summary>
    /// Gets the text that was parsed, which the spans of all nodes are positions in.
    /// </summary>
    public SourceText Source { get; } = source;

    public NamespaceDirective? NamespaceDirective { get; } = namespaceDirective;
    public ImmutableArray<ImportDirective> Imports { get; } = imports;

    /// <summary>
    /// Gets the <c>;</c> written after the directives and the declarations, in source order.
    /// </summary>
    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public ImmutableArray<SyntaxNode> Declarations { get; } = declarations;

    /// <summary>
    /// Gets whether the parser abandoned a declaration or directive, so that it is not known what else the file declares.
    /// </summary>
    public bool HasBrokenDeclaration => Declarations.Any(static declaration => declaration is ErrorNode);

    public Token EndOfFile { get; } = endOfFile;

    // A misplaced directive is kept with the others, so the first child may not be the first one written.
    public override TextSpan Span => TextSpan.FromBounds(
        Children.Select(static child => child.Span.Start).DefaultIfEmpty(0).Min(),
        EndOfFile.Span.End);

    public override string Description => "source file";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitCompilationUnit(this);
}
