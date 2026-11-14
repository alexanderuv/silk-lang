using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents an extension declaration.
/// </summary>
internal sealed class ExtensionDeclaration : Declaration
{
    public ExtensionDeclaration(
        ImmutableArray<Modifier> modifiers,
        Token extensionKeyword,
        TypeSyntax extendedType,
        Token? colon,
        SeparatedList<TypeSyntax> conformances,
        ImmutableArray<TypeConstraintClause> constraints,
        Token openBrace,
        ImmutableArray<SyntaxNode> members,
        Token closeBrace)
    {
        Modifiers = modifiers;
        ExtensionKeyword = extensionKeyword;
        ExtendedType = extendedType;
        Colon = colon;
        Conformances = conformances;
        Constraints = constraints;
        OpenBrace = openBrace;
        Members = members;
        CloseBrace = closeBrace;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token ExtensionKeyword { get; }
    public TypeSyntax ExtendedType { get; }
    public Token? Colon { get; }
    public SeparatedList<TypeSyntax> Conformances { get; }
    public ImmutableArray<TypeConstraintClause> Constraints { get; }
    public Token OpenBrace { get; }
    public ImmutableArray<SyntaxNode> Members { get; }
    public Token CloseBrace { get; }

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

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitExtensionDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitExtensionDeclaration(this);
}
