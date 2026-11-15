using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a complete compilation unit (source file).
/// </summary>
internal sealed class CompilationUnit(
    NamespaceDirective? namespaceDirective,
    ImmutableArray<ImportDirective> imports,
    ImmutableArray<SyntaxNode> declarations,
    Token endOfFile) : SyntaxNode
{
    public NamespaceDirective? NamespaceDirective { get; } = namespaceDirective;
    public ImmutableArray<ImportDirective> Imports { get; } = imports;
    public ImmutableArray<SyntaxNode> Declarations { get; } = declarations;
    public Token EndOfFile { get; } = endOfFile;

    public override TextSpan Span
    {
        get
        {
            var start = NamespaceDirective?.Span.Start ??
                        (Imports.Length > 0 ? Imports[0].Span.Start :
                        (Declarations.Length > 0 ? Declarations[0].Span.Start : 0));
            return TextSpan.FromBounds(start, EndOfFile.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (NamespaceDirective is not null)
                yield return NamespaceDirective;
            foreach (var import in Imports)
                yield return import;
            foreach (var decl in Declarations)
                yield return decl;
        }
    }

    public override string Description => "source file";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitCompilationUnit(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitCompilationUnit(this);
}
