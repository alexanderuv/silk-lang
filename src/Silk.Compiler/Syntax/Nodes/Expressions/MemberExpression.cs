using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// An expression that names a member after a dot, either of what is before the dot or of the expected type.
/// </summary>
internal abstract class MemberExpression : Expression
{
    public abstract Token MemberName { get; }

    public abstract TypeArgumentList? TypeArguments { get; }

    public string Name => MemberName.Value as string ?? string.Empty;
}
