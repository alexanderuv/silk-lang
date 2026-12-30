using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// A function or type declared in a block. A local <c>let</c> or <c>var</c> is a
/// <see cref="LocalDeclarationStatement"/>.
/// </summary>
internal sealed class DeclarationStatement(Declaration declaration) : Statement
{
    public Declaration Declaration { get; } = declaration;

    public override TextSpan Span => Declaration.Span;

    public override string Description => "declaration statement";
}
