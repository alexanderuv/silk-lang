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
    ExplicitInterface? explicitInterface,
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

    /// <summary>Gets the interface whose member this one implements explicitly, or <see langword="null"/> if the program names none.</summary>
    public ExplicitInterface? ExplicitInterface { get; } = explicitInterface;
    public Token Name { get; } = name;
    public TypeParameterList? TypeParameters { get; } = typeParameters;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<Parameter> Parameters { get; } = parameters;
    public Token CloseParen { get; } = closeParen;
    public Token? Colon { get; } = colon;
    public TypeSyntax? ReturnType { get; } = returnType;
    public ImmutableArray<TypeConstraintClause> Constraints { get; } = constraints;
    public FunctionBody? Body { get; } = body;

    /// <summary>Gets the number of levels in the function, itself included (see <see cref="Nesting.MaxDepth"/>).</summary>
    public int NestingDepth { get; init; }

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

    public override string Description => "function declaration";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitFunctionDeclaration(this);
}
