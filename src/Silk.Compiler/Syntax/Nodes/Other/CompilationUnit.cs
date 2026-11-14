using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a complete compilation unit (source file).
/// </summary>
internal sealed class CompilationUnit : SyntaxNode
{
    public CompilationUnit(
        NamespaceDirective? namespaceDirective,
        ImmutableArray<ImportDirective> imports,
        ImmutableArray<SyntaxNode> declarations,
        Token endOfFile)
    {
        NamespaceDirective = namespaceDirective;
        Imports = imports;
        Declarations = declarations;
        EndOfFile = endOfFile;
    }

    public NamespaceDirective? NamespaceDirective { get; }
    public ImmutableArray<ImportDirective> Imports { get; }
    public ImmutableArray<SyntaxNode> Declarations { get; }
    public Token EndOfFile { get; }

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
            if (NamespaceDirective != null)
                yield return NamespaceDirective;
            foreach (var import in Imports)
                yield return import;
            foreach (var decl in Declarations)
                yield return decl;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitCompilationUnit(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitCompilationUnit(this);
}
