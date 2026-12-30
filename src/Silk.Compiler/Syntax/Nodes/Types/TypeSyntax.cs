namespace Silk.Compiler.Syntax.Nodes.Types;

internal abstract class TypeSyntax : SyntaxNode
{
    /// <summary>Gets the type in any parentheses around it, which mean nothing themselves.</summary>
    public TypeSyntax WithoutParentheses()
    {
        var syntax = this;
        while (syntax is ParenthesizedTypeSyntax parenthesized)
            syntax = parenthesized.InnerType;
        return syntax;
    }

    /// <summary>
    /// Finds the names that the type consists of, outermost first, or returns <see langword="null"/> if it is more than
    /// names.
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
