using Silk.Compiler.Text;

namespace Silk.Compiler.Symbols;

internal abstract class Symbol
{
    public abstract string Name { get; }

    /// <summary>Gets where the program names the type or member, if it declares this one.</summary>
    public virtual TextSpan? DeclaredAt => null;
}
