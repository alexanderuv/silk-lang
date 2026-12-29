namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Base class for all type syntax nodes.
/// </summary>
internal abstract class TypeSyntax : SyntaxNode
{
    /// <summary>
    /// Gets the type in the parentheses around it, which mean nothing themselves.
    /// </summary>
    public TypeSyntax WithoutParentheses()
    {
        var syntax = this;
        while (syntax is ParenthesizedTypeSyntax parenthesized)
            syntax = parenthesized.InnerType;
        return syntax;
    }

    /// <summary>
    /// Finds the names that it consists of, outermost first, or returns <see langword="null"/> if it is not only names separated by dots.
    /// </summary>
    public IReadOnlyList<SimpleTypeSyntax>? FindNames()
    {
        List<SimpleTypeSyntax> names = [];
        var syntax = this;
        while (syntax is QualifiedTypeSyntax qualified)
        {
            names.Add(qualified.Right);
            syntax = qualified.Left;
        }

        if (syntax is not SimpleTypeSyntax first)
            return null;

        names.Add(first);
        names.Reverse();
        return names;
    }
}
