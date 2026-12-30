using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A member of a .NET type that takes arguments, and so may be overloaded: a method, a constructor or an indexer.
/// </summary>
/// <param name="name">The name of the member in metadata.</param>
/// <param name="obstacle">Why a program cannot use it, or <see langword="null"/> if it can.</param>
internal abstract class MetadataFunction(
    string name,
    ImmutableArray<ParameterSymbol> parameters,
    TypeSymbol returnType,
    MetadataTypeSymbol declaringType,
    MemberObstacle? obstacle) : FunctionSymbol(name, parameters, returnType)
{
    public override CallKind CallKind => CallKind.OtherAssembly;

    public MetadataTypeSymbol DeclaringType { get; } = declaringType;

    public override NamedTypeSymbol ContainingType => DeclaringType;

    /// <summary>Gets whether the function overrides one of a base class.</summary>
    public abstract bool IsOverride { get; }

    public override MemberObstacle? Obstacle { get; } = obstacle;

    /// <summary>
    /// Gets the name with that of the declaring type, such as <c>Math.Max</c>. A member with the parameters of an
    /// override is named after that one, whose parameter names a call uses.
    /// </summary>
    public sealed override string DisplayName => NameWith((NamedBy?.DeclaringType ?? DeclaringType).SilkName);

    /// <summary>
    /// Gets the override whose parameter names and defaults this member has, or <see langword="null"/> if they are its
    /// own.
    /// </summary>
    public MetadataFunction? NamedBy { get; protected init; }

    /// <summary>
    /// Gets a text for each parameter that tells it from that of an overload. It leaves out what annotations say about
    /// null, because an override may say something else.
    /// </summary>
    /// <param name="typeArguments">
    /// The type arguments of <see cref="DeclaringType"/>, or none if they are not known.
    /// </param>
    public abstract ImmutableArray<string> IdentifyParameters(ImmutableArray<string> typeArguments);

    /// <summary>
    /// Gets this member with the parameter names and defaults of an override of it that a program cannot use.
    /// </summary>
    public abstract MetadataFunction WithParametersOf(MetadataFunction declaration);

    public bool IsInMoreDerivedTypeThan(MetadataFunction other)
        => DeclaringType != other.DeclaringType && DeclaringType.Supertypes.Types.Contains(other.DeclaringType);

    /// <summary>
    /// Gets the members of more derived types with the same parameters, or overrides of them in a class of the program.
    /// A call leaves this member out where one of them fits, static or not, also one that no program can use.
    /// </summary>
    public ImmutableArray<FunctionSymbol> Hiders { get; private set; } = [];

    /// <summary>Gets a copy of this member with the <see cref="Hiders"/>.</summary>
    public MetadataFunction HiddenBy(ImmutableArray<FunctionSymbol> hiders)
    {
        var hidden = (MetadataFunction)MemberwiseClone();
        hidden.Hiders = hiders;
        return hidden;
    }

    /// <summary>Gets the parameters of this member with the names and defaults of those of another.</summary>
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

    /// <summary>Reads what a call without an argument passes for a parameter that has a default.</summary>
    public abstract ParameterDefault ReadDefault(ParameterSymbol parameter);
}
