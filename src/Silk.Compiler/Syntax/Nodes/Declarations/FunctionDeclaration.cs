using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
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

    /// <summary>Gets whether the function has a body in braces and no return type, so that it returns nothing.</summary>
    public bool LacksReturnType => ReturnType is null && Body is BlockFunctionBody;

    /// <summary>
    /// Gets whether the function <see cref="LacksReturnType"/> although a <c>return</c> in its body has a value, or may have one: nobody
    /// knows what text with a syntax error was meant to be.
    /// </summary>
    public bool MayNeedReturnType { get; } = returnType is null && body is BlockFunctionBody && MayReturnValue(body);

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

    // A 'return' in a function, type, accessor or lambda inside the code leaves only that.
    private static bool MayReturnValue(SyntaxNode code)
        => code is ReturnExpression { Label: null, Value: not null } or ErrorExpression
            || code is not (Declaration or PropertyAccessor or LambdaExpression) && code.Children.Any(MayReturnValue);
}
