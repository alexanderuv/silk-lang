using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Base class for expressions that name a member after a dot: of what is before the dot, or of the
/// expected type.
/// </summary>
internal abstract class MemberExpression : Expression
{
    /// <summary>Gets the name after the dot.</summary>
    public abstract Token MemberName { get; }

    /// <summary>Gets the type arguments written after the member's name (rule 5.5.12), if any.</summary>
    public abstract TypeArgumentList? TypeArguments { get; }

    /// <summary>Gets the text of <see cref="MemberName"/>.</summary>
    public string Name => MemberName.Value as string ?? string.Empty;
}
