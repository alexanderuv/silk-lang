using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an extension declaration.
/// </summary>
internal sealed class ExtensionDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token extensionKeyword,
    TypeSyntax extendedType,
    Token? colon,
    SeparatedList<TypeSyntax> conformances,
    ImmutableArray<TypeConstraintClause> constraints,
    Token openBrace,
    ImmutableArray<SyntaxNode> members,
    Token closeBrace) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token ExtensionKeyword { get; } = extensionKeyword;
    public TypeSyntax ExtendedType { get; } = extendedType;
    public Token? Colon { get; } = colon;
    public SeparatedList<TypeSyntax> Conformances { get; } = conformances;
    public ImmutableArray<TypeConstraintClause> Constraints { get; } = constraints;
    public Token OpenBrace { get; } = openBrace;
    public ImmutableArray<SyntaxNode> Members { get; } = members;
    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : ExtensionKeyword.Span.Start;
            return TextSpan.FromBounds(start, CloseBrace.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            yield return ExtendedType;
            foreach (var conformance in Conformances)
                yield return conformance;
            foreach (var constraint in Constraints)
                yield return constraint;
            foreach (var member in Members)
                yield return member;
        }
    }

    public override string Description => "extension declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExtensionDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitExtensionDeclaration(this);
}
