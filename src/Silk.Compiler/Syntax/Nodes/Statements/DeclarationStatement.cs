using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a function or type declared inside a block. A local <c>let</c> or
/// <c>var</c> is a <see cref="LocalDeclarationStatement"/> instead.
/// </summary>
internal sealed class DeclarationStatement(Declaration declaration) : Statement
{
    public Declaration Declaration { get; } = declaration;

    public override TextSpan Span => Declaration.Span;
    public override IEnumerable<SyntaxNode> Children => [Declaration];

    public override string Description => "declaration statement";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitDeclarationStatement(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitDeclarationStatement(this);
}
