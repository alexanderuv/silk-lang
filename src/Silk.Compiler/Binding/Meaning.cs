using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>What a name or another expression refers to.</summary>
internal abstract record Meaning;

/// <summary>A value.</summary>
/// <param name="Value">The bound expression, which is not erroneous.</param>
internal sealed record ValueMeaning(BoundExpression Value) : Meaning
{
    /// <summary>
    /// Gets the type or namespace that the name of the value hides and that has the member after the dot, or
    /// <see langword="null"/> if there is none.
    /// </summary>
    public HiddenMeaning? Hidden { get; init; }

    /// <summary>
    /// Gets the type that the name of the value also means, and that was not chosen for the member after the dot, or <see langword="null"/> if
    /// there is none.
    /// </summary>
    public NamedType? OfSameName { get; init; }
}

/// <summary>
/// A name that means both a value and the type of that value, between which the member after the dot decides.
/// </summary>
/// <param name="Syntax">The name.</param>
/// <param name="Type">The type.</param>
internal sealed record ValueOrTypeMeaning(IdentifierExpression Syntax, NamedType Type) : Meaning;

/// <summary>What a value hides because it has the same name.</summary>
/// <param name="Name">The name.</param>
/// <param name="Kind">What is hidden, in words: a type or a namespace.</param>
internal sealed record HiddenMeaning(string Name, string Kind);

/// <summary>A namespace.</summary>
/// <param name="Name">Its full name.</param>
internal sealed record NamespaceMeaning(string Name) : Meaning
{
    /// <summary>
    /// Gets what reports the first name that means nothing, if none of the types in the
    /// namespace is public. A program cannot name such a namespace, but when the names after it
    /// lead to one of the types, the error is about that type instead.
    /// </summary>
    public Action? ReportUndefined { get; init; }
}

/// <summary>A local variable or a parameter.</summary>
internal sealed record LocalMeaning(ValueSymbol Local) : Meaning;

/// <summary>A property, field or constant, which is not a value before it is read.</summary>
/// <param name="Member">The member.</param>
/// <param name="Receiver">The value whose member it is, or <see langword="null"/> for a static one or one at the top level.</param>
internal sealed record ValueMemberMeaning(ValueMemberSymbol Member, BoundExpression? Receiver) : Meaning;

/// <summary>The methods of a name, which can only be called.</summary>
/// <param name="Method">The first of them.</param>
/// <param name="Receiver">The value before the dot, or <see langword="null"/> if there is none.</param>
internal sealed record MethodMeaning(FunctionSymbol Method, BoundExpression? Receiver) : Meaning;

/// <summary>
/// A type.
/// </summary>
/// <param name="Type">The type in Silk.</param>
/// <param name="Definition">
/// The .NET type that has its members, or <see langword="null"/> for a type without any,
/// such as <c>Unit</c>, and for one that the program declares.
/// </param>
internal sealed record NamedType(TypeSymbol Type, MetadataTypeSymbol? Definition) : Meaning
{
    /// <summary>
    /// Gets <paramref name="type"/> as a named type. A .NET type that represents a primitive one
    /// is that one, and <c>System.Void</c> is <c>Unit</c>. The others get their members from <paramref name="core"/>.
    /// </summary>
    public static NamedType Of(TypeSymbol type, CoreTypes core) => type switch
    {
        MetadataTypeSymbol { Namespace: "System", MetadataName: "Void", DeclaringType: null } => new NamedType(TypeSymbol.Unit, null),
        MetadataTypeSymbol definition => new NamedType(definition.SilkType, definition),
        _ => new NamedType(type, core.FindDefinition(type)),
    };

    /// <summary>Gets the name the type has in Silk, whatever name the program used.</summary>
    public string Name => Type.Name;

    /// <summary>Gets the name with the namespace and the types around it.</summary>
    public string FullName => (Definition ?? Type as NamedTypeSymbol)?.FullName ?? Name;

    /// <summary>Gets whether nothing is a value of the type, so that a test cannot look for one.</summary>
    public bool IsWithoutValues => Type == TypeSymbol.Unit || Type == TypeSymbol.Nothing || Definition is { Kind: MetadataTypeKind.StaticClass };

    /// <summary>
    /// Gets whether the members of the type are used on <c>super</c>: the type is the base class of the one that the
    /// code is in.
    /// </summary>
    public bool IsSuper { get; init; }

    /// <summary>
    /// Gets the class that the code is in, if the type is the base class that a <c>super</c> without a type in angle
    /// brackets means. The member can then also be one of an interface that the class has. It is
    /// <see langword="null"/> for any other type.
    /// </summary>
    public DeclaredTypeSymbol? PlainSuperOf { get; init; }

    /// <summary>
    /// Gets the class of the program whose members are used, if the type is one that it extends, and
    /// otherwise <see langword="null"/>.
    /// </summary>
    public ClassSymbol? InheritedBy { get; init; }

    /// <summary>
    /// Gets what the value whose members are used hides (see <see cref="ValueMeaning.Hidden"/>), or
    /// <see langword="null"/> if it hides nothing with the member.
    /// </summary>
    public HiddenMeaning? HiddenByValue { get; init; }

    /// <summary>
    /// Gets the type that the member was looked for in before it was looked for in the value (see <see cref="ValueMeaning.OfSameName"/>), or
    /// <see langword="null"/> if there is none.
    /// </summary>
    public NamedType? NamedByValue { get; init; }

    /// <summary>
    /// Gets the value whose members are used, or <see langword="null"/> if the type is not that of a value.
    /// </summary>
    public BoundExpression? Receiver { get; init; }

    /// <summary>
    /// Gets the type whose interfaces the members come from, or <see langword="null"/> if they come from none: the type itself, if it is one
    /// of the program or a class or struct of a Silk assembly that has any, or for a <c>super</c> without a type the one that the code
    /// is in. What that inherits from an interface comes after the members of all its base classes.
    /// </summary>
    public NamedTypeSymbol? InheritingType
        => PlainSuperOf
            ?? Type as DeclaredTypeSymbol
            ?? (Definition is { IsInterface: false } dotNet && dotNet.AllInterfaces.Any() ? dotNet : (NamedTypeSymbol?)null);

    /// <summary>Gets the lookup levels of the members of the type, innermost first.</summary>
    public ImmutableArray<ImmutableArray<MetadataTypeSymbol>> Levels => Definition?.LookupLevels.Types ?? [];

    /// <inheritdoc cref="LookupLevels.FindMembers"/>
    public IEnumerable<ImmutableArray<FunctionSymbol>> FindMembers<TMember>(Func<MetadataTypeSymbol, IEnumerable<TMember>> declaredBy)
        where TMember : MetadataFunction
        => Definition?.LookupLevels.FindMembers(declaredBy).Select(ImmutableArray<FunctionSymbol>.CastUp) ?? [];
}
