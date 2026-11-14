using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Declarations;

/// <summary>
/// Represents a function declaration.
/// </summary>
internal sealed class FunctionDeclaration : Declaration
{
    public FunctionDeclaration(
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
        FunctionBody? body)
    {
        Modifiers = modifiers;
        FuncKeyword = funcKeyword;
        Name = name;
        TypeParameters = typeParameters;
        OpenParen = openParen;
        Parameters = parameters;
        CloseParen = closeParen;
        Colon = colon;
        ReturnType = returnType;
        Constraints = constraints;
        Body = body;
    }

    public ImmutableArray<Modifier> Modifiers { get; }
    public Token FuncKeyword { get; }
    public Token Name { get; }
    public TypeParameterList? TypeParameters { get; }
    public Token OpenParen { get; }
    public SeparatedList<Parameter> Parameters { get; }
    public Token CloseParen { get; }
    public Token? Colon { get; }
    public TypeSyntax? ReturnType { get; }
    public ImmutableArray<TypeConstraintClause> Constraints { get; }
    public FunctionBody? Body { get; }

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
            if (TypeParameters != null)
                yield return TypeParameters;
            foreach (var param in Parameters)
                yield return param;
            if (ReturnType != null)
                yield return ReturnType;
            foreach (var constraint in Constraints)
                yield return constraint;
            if (Body != null)
                yield return Body;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitFunctionDeclaration(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitFunctionDeclaration(this);
}
