using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// How messages name functions, methods and properties: with their parameters, with the type that declares them, and in notes that point to
/// their declarations.
/// </summary>
internal static class MemberNames
{
    /// <summary>
    /// Gets a note at <paramref name="declaredAt"/> about <paramref name="previous"/>, which keeps another function from being declared.
    /// </summary>
    public static DiagnosticNote NoteAtPrevious(FunctionSymbol previous, TextSpan declaredAt)
        => new(declaredAt, $"{(previous is ConstructorSymbol ? "Constructor" : "Previous declaration of")} '{SignatureWithNames(previous, new TypeNames(TypesIn(previous)))}'");

    /// <summary>
    /// Renders <c>F(a: Int, vararg b: String)</c>, with the types named by <paramref name="typeNames"/>.
    /// </summary>
    public static string SignatureWithNames(FunctionSymbol function, TypeNames typeNames)
        => $"{NameOf(function, typeNames)}{ParametersWithNames(function, typeNames)}";

    private static string ParametersWithNames(FunctionSymbol function, TypeNames typeNames)
        => $"({string.Join(", ", function.Parameters.Select(p => $"{VarargPrefix(p)}{p.Name}: {ReferencePrefix(p)}{typeNames.Of(p.Type)}"))})";

    /// <summary>
    /// Gets the name of <paramref name="function"/> with that of the type that declares it, as
    /// <paramref name="typeNames"/> gives it.
    /// </summary>
    public static string NameOf(FunctionSymbol function, TypeNames typeNames)
        => function.ContainingType is { } type ? function.NameWith(typeNames.Of(type.SilkType)) : function.DisplayName;

    /// <summary>Renders <c>F(Int, vararg String)</c>.</summary>
    public static string SignatureWithTypes(FunctionSymbol function)
    {
        var typeNames = new TypeNames(TypesIn(function));
        return NameOf(function, typeNames) + ParameterTypes(function, typeNames);
    }

    /// <summary>
    /// Renders <c>F(Int, vararg String)</c>, without the type that declares <paramref name="member"/>. One of a generic
    /// .NET method, which overrides only another generic one, is <c>F&lt;T&gt;(Int, vararg String)</c>.
    /// </summary>
    public static string SignatureInItsType(FunctionSymbol member)
    {
        var typeParameters = member.Arity > 0 ? $"<{string.Join(", ", member.TypeParameterNames)}>" : "";
        return $"{member.Name}{typeParameters}{ParameterTypes(member, new TypeNames(TypesIn(member)))}";
    }

    /// <summary>
    /// Renders the parameters of <paramref name="function"/> without their names, such as <c>(Int, vararg String)</c>.
    /// </summary>
    public static string ParameterTypes(FunctionSymbol function, TypeNames typeNames)
        => $"({string.Join(", ", function.Parameters.Select(p => $"{VarargPrefix(p)}{ReferencePrefix(p)}{typeNames.Of(p.Type)}"))})";

    /// <summary>
    /// Gets the types that the signature of <paramref name="function"/> shows: those of its
    /// parameters, and the one that declares it.
    /// </summary>
    public static IEnumerable<TypeSymbol> TypesIn(FunctionSymbol function)
        => function.Parameters.Select(static parameter => parameter.Type).Concat(DeclaringTypeOf(function));

    /// <summary>
    /// Gets the type that declares <paramref name="function"/>, or none for a top-level or built-in function.
    /// </summary>
    public static IEnumerable<TypeSymbol> DeclaringTypeOf(FunctionSymbol function)
        => function.ContainingType is { } type ? [type.SilkType] : [];

    /// <summary>Gets what comes before the name of <paramref name="parameter"/> in its declaration.</summary>
    public static string VarargPrefix(ParameterSymbol parameter) => parameter.IsVararg ? "vararg " : "";

    /// <summary>Gets what comes before the type of <paramref name="parameter"/> in its declaration.</summary>
    public static string ReferencePrefix(ParameterSymbol parameter) => parameter.ReferenceKind switch
    {
        ReferenceKind.None => "",
        ReferenceKind.Ref => "ref ",
        ReferenceKind.Out => "out ",
        ReferenceKind.In => "in ",
        _ => throw new UnreachableException($"Unexpected kind of reference '{parameter.ReferenceKind}'."),
    };

    /// <summary>
    /// Gets a note at the declaration of <paramref name="member"/>, a method or property that <paramref name="type"/>
    /// inherits, or none if the program does not declare it.
    /// </summary>
    public static ImmutableArray<DiagnosticNote> NotesAt(MemberSymbol member, NamedTypeSymbol type)
        => NotesAt(DeclaredAtOf(member), OwnerNameOf(member, type), member.Name);

    /// <summary>
    /// Gets a note at <paramref name="declaredAt"/> that the type <paramref name="owner"/> declares <paramref name="name"/> there, or none if
    /// the program does not declare it.
    /// </summary>
    public static ImmutableArray<DiagnosticNote> NotesAt(TextSpan? declaredAt, string owner, string name)
        => declaredAt is { } span ? [new DiagnosticNote(span, $"'{owner}.{name}' is declared here")] : [];

    /// <summary>
    /// Gets the name of the type that declares <paramref name="member"/>, in a message about <paramref name="type"/>, which inherits it.
    /// </summary>
    public static string OwnerNameOf(MemberSymbol member, NamedTypeSymbol type)
        => TypeNames.Of(type, NamedOwnerOf(member)).Second;

    /// <summary>
    /// Gets the type that a message names as the one that declares <paramref name="member"/>, which another one overrides:
    /// the generated methods of a struct stand for those of <c>Any</c> that they override.
    /// </summary>
    public static TypeSymbol NamedOwnerOf(MemberSymbol member) => member is MethodSymbol { IsGenerated: true, DeclaringType: StructSymbol } ? TypeSymbol.Any : OwnerOf(member);
}
