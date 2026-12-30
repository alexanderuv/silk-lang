using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// How an accessor uses <c>field</c>, the backing field of its property.
/// </summary>
/// <param name="UsedAt">Where it first uses the backing field, or <see langword="null"/> if it does not.</param>
/// <param name="MayBeUsed">Whether it may use it.</param>
/// <param name="IsDeclared">Whether it declares, or may declare, a local or parameter of that name, which is an error.</param>
internal readonly record struct FieldUse(TextSpan? UsedAt, bool MayBeUsed, bool IsDeclared)
{
    public const string Name = "field";

    /// <summary>That of an accessor with a syntax error.</summary>
    private static readonly FieldUse Unknown = new(UsedAt: null, MayBeUsed: true, IsDeclared: true);

    /// <summary>Gets whether the accessor uses the backing field.</summary>
    public bool IsUsed => UsedAt is not null;

    /// <summary>
    /// Gets whether <paramref name="token"/>, a name in an accessor, is the keyword <c>field</c>, also as
    /// <c>$field</c> in a string. In backticks it is an ordinary name.
    /// </summary>
    public static bool IsKeyword(Token token)
        => token.Kind == TokenKind.FieldKeyword || token is { Kind: TokenKind.InterpolatedIdentifier, Value: Name };

    /// <summary>
    /// Finds how <paramref name="accessor"/> uses <c>field</c>. If it declares the name too, or has a syntax error, it only may use the
    /// backing field.
    /// </summary>
    public static FieldUse In(PropertyAccessor? accessor, BrokenNodes broken)
    {
        if (accessor?.Body is not { } body)
            return default;

        if (broken.Contains(body))
            return Unknown;

        TextSpan? usedAt = null;
        var isDeclared = accessor.Parameter?.Name.Value is Name;
        Stack<SyntaxNode> pending = new([body]);
        while (pending.TryPop(out var node))
        {
            switch (node)
            {
                case IdentifierExpression identifier:
                    if (IsKeyword(identifier.Identifier) && !(usedAt?.Start < identifier.Identifier.Span.Start))
                        usedAt = identifier.Identifier.Span;
                    break;
                case LocalDeclarationStatement local:
                    isDeclared |= local.Name.Value is Name;
                    break;
                case ForStatement loop:
                    isDeclared |= loop.Variable.Value is Name;
                    break;
            }

            foreach (var child in node.Children)
                pending.Push(child);
        }

        return new(isDeclared ? null : usedAt, usedAt is not null, isDeclared);
    }
}
