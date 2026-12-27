using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A member of a type declared in a referenced assembly that takes arguments, and so may be
/// overloaded: a method, a constructor or an indexer.
/// </summary>
/// <param name="name">The name of the member in metadata.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="returnType">The type of the value it gives.</param>
/// <param name="declaringType">The type that declares it.</param>
/// <param name="obstacle">Why a program cannot use it, or <see langword="null"/> if it can.</param>
internal abstract class MetadataFunction(
    string name,
    ImmutableArray<ParameterSymbol> parameters,
    TypeSymbol returnType,
    MetadataTypeSymbol declaringType,
    MemberObstacle? obstacle) : FunctionSymbol(name, parameters, returnType)
{
    /// <inheritdoc/>
    public override CallKind CallKind => CallKind.OtherAssembly;

    /// <summary>Gets the type that declares the member.</summary>
    public MetadataTypeSymbol DeclaringType { get; } = declaringType;

    /// <inheritdoc/>
    public override NamedTypeSymbol ContainingType => DeclaringType;

    /// <summary>
    /// Gets the number of type parameters the member itself has.
    /// </summary>
    public abstract int Arity { get; }

    /// <summary>
    /// Gets whether the member overrides one of a base type.
    /// </summary>
    public abstract bool IsOverride { get; }

    /// <summary>
    /// Gets why a program cannot use the member, or <see langword="null"/> if it can.
    /// </summary>
    public MemberObstacle? Obstacle { get; } = obstacle;

    /// <summary>
    /// Gets the name of the member in Silk, which for a constructor or an indexer is the
    /// keyword that declares one.
    /// </summary>
    public abstract string MemberName { get; }

    /// <summary>
    /// Gets the name with that of the declaring type, such as <c>Math.Max</c>, or just the name of
    /// the type for a constructor, which is called by it.
    /// </summary>
    /// <remarks>
    /// A member with the parameters of an override that a program cannot use (see
    /// <see cref="WithParametersOf"/>) is named after that override, whose names a call uses.
    /// </remarks>
    public sealed override string DisplayName => NameWith((NamedBy?.DeclaringType ?? DeclaringType).SilkName);

    /// <summary>
    /// Gets the override whose parameter names and defaults this member has, or
    /// <see langword="null"/> if they are its own.
    /// </summary>
    public MetadataFunction? NamedBy { get; protected init; }

    /// <summary>
    /// Gets the name of the member with <paramref name="typeName"/> for the declaring type.
    /// </summary>
    public virtual string NameWith(string typeName) => $"{typeName}.{MemberName}";

    /// <summary>
    /// Gets what tells the parameters from those of an overload, one text for each: its type (see
    /// <see cref="TypeIdentityProvider"/>), and whether it is an <c>in</c> parameter. What
    /// annotations say about null is not part of it, because an override may say something else.
    /// </summary>
    /// <param name="typeArguments">
    /// The type arguments of <see cref="DeclaringType"/>, or none where they are not known.
    /// </param>
    public abstract ImmutableArray<string> IdentifyParameters(ImmutableArray<string> typeArguments);

    /// <summary>
    /// Gets this member with the parameter names and defaults of <paramref name="declaration"/>, an
    /// override of it that a program cannot use, and otherwise as it is.
    /// </summary>
    public abstract MetadataFunction WithParametersOf(MetadataFunction declaration);

    /// <summary>
    /// Gets whether the type that declares this member derives from the one that declares <paramref name="other"/>, or
    /// is an interface that extends it.
    /// </summary>
    public bool IsInMoreDerivedTypeThan(MetadataFunction other)
        => DeclaringType != other.DeclaringType && DeclaringType.Supertypes.Types.Contains(other.DeclaringType);

    /// <summary>
    /// Gets the members of more derived types that hide this one, which have the same parameters.
    /// A call leaves this one out where one of them fits, also one that is static when this one is
    /// not, or the reverse, and one that no program can use (rule 4.17.6). It can be the override of one of them in a class of
    /// the program.
    /// </summary>
    public ImmutableArray<FunctionSymbol> Hiders { get; private set; } = [];

    /// <summary>
    /// Gets this member as one that <paramref name="hiders"/> hide.
    /// </summary>
    public MetadataFunction HiddenBy(ImmutableArray<FunctionSymbol> hiders)
    {
        var hidden = (MetadataFunction)MemberwiseClone();
        hidden.Hiders = hiders;
        return hidden;
    }

    /// <summary>
    /// Gets the parameters of this member with the names and defaults of those of <paramref name="declaration"/>.
    /// </summary>
    protected ImmutableArray<ParameterSymbol> ParametersNamedBy(MetadataFunction declaration)
        => [.. Parameters.Select((parameter, i) =>
        {
            var named = declaration.Parameters[i];
            return new ParameterSymbol(named.Name, parameter.Type, parameter.Ordinal, named.HasDefault && !parameter.IsVararg, parameter.IsVararg, parameter.ReferenceKind)
            {
                IsUnannotated = parameter.IsUnannotated,
                NotNullAfter = parameter.NotNullAfter,
            };
        })];

    /// <summary>
    /// Reads what a call passes for <paramref name="parameter"/>, one that has a default, when it
    /// has no argument for it.
    /// </summary>
    public abstract ParameterDefault ReadDefault(ParameterSymbol parameter);
}
