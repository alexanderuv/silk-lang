using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a function declaration.
/// </summary>
internal sealed class FunctionDeclaration(
    ImmutableArray<Modifier> modifiers,
    Token funcKeyword,
    Token name,
    TypeParameterList? typeParameters,
    Token openParen,
    SeparatedList<Parameter> parameters,
    Token closeParen,
    Token? colon,
    TypeSyntax? returnType,
    ImmutableArray<TypeConstraintClause> constraints,
    FunctionBody? body) : Declaration
{
    public ImmutableArray<Modifier> Modifiers { get; } = modifiers;
    public Token FuncKeyword { get; } = funcKeyword;
    public Token Name { get; } = name;
    public TypeParameterList? TypeParameters { get; } = typeParameters;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Parameter> Parameters { get; } = parameters;
    public Token CloseParen { get; } = closeParen;
    public Token? Colon { get; } = colon;
    public TypeSyntax? ReturnType { get; } = returnType;
    public ImmutableArray<TypeConstraintClause> Constraints { get; } = constraints;
    public FunctionBody? Body { get; } = body;

    public override TextSpan Span
    {
        get
        {
            var start = Modifiers.Length > 0 ? Modifiers[0].Span.Start : FuncKeyword.Span.Start;
            var end = Body?.Span.End ??
                      (Constraints.Length > 0 ? Constraints[^1].Span.End :
                      (ReturnType?.Span.End ?? CloseParen.Span.End));
            return TextSpan.FromBounds(start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var mod in Modifiers)
                yield return mod;
            if (TypeParameters is not null)
                yield return TypeParameters;
            foreach (var param in Parameters.Nodes)
                yield return param;
            if (ReturnType is not null)
                yield return ReturnType;
            foreach (var constraint in Constraints)
                yield return constraint;
            if (Body is not null)
                yield return Body;
        }
    }

    public override string Description => "function declaration";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitFunctionDeclaration(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitFunctionDeclaration(this);
}
