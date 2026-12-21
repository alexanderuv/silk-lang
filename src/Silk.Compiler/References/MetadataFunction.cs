using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// A member of a type declared in a referenced assembly that takes arguments, and so may be
/// overloaded: a method, a constructor or an indexer.
/// </summary>
/// <param name="name">The name of the member in metadata.</param>
/// <param name="parameters">The parameters.</param>
/// <param name="signatureTypes">The types of the parameters in the signature.</param>
/// <param name="returnType">The type of the value it gives.</param>
/// <param name="declaringType">The type that declares it.</param>
/// <param name="obstacle">Why a program cannot use it, or <see langword="null"/> if it can.</param>
internal abstract class MetadataFunction(
    string name,
    ImmutableArray<ParameterSymbol> parameters,
    ImmutableArray<SignatureType> signatureTypes,
    TypeSymbol returnType,
    MetadataTypeSymbol declaringType,
    MemberObstacle? obstacle) : FunctionSymbol(name, parameters, returnType)
{
    /// <inheritdoc/>
    public override CallKind CallKind => CallKind.OtherAssembly;

    /// <summary>Gets the type that declares the member.</summary>
    public MetadataTypeSymbol DeclaringType { get; } = declaringType;

    /// <summary>
    /// Gets the types of the parameters in the signature, in order, without what annotations say
    /// about null, which an override may say differently.
    /// </summary>
    public ImmutableArray<SignatureType> SignatureTypes { get; } = signatureTypes;

    /// <summary>
    /// Gets the number of type parameters the member itself has.
    /// </summary>
    public abstract int Arity { get; }

    /// <summary>
    /// Gets whether a derived type can override the member, or could if it were not final.
    /// </summary>
    public abstract bool IsVirtual { get; }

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
    public sealed override string DisplayName => NameWith(DeclaringType.SilkName);

    /// <summary>
    /// Gets the name of the member with <paramref name="typeName"/> for the declaring type.
    /// </summary>
    public virtual string NameWith(string typeName) => $"{typeName}.{MemberName}";

    /// <summary>
    /// Gets whether <paramref name="other"/>, a member of the same name, has the same parameters
    /// apart from their names, so that the one of the more derived type overrides or hides the other.
    /// </summary>
    public bool HasSameSignature(MetadataFunction other) => HaveSameParameters(other, static (type, otherType) => type.IsSameAs(otherType));

    /// <summary>
    /// Gets whether this member, an override, may be one of <paramref name="other"/>, a member of
    /// a generic base type: their parameters are the same except where those of
    /// <paramref name="other"/> depend on the type parameters.
    /// </summary>
    public bool MayOverrideGeneric(MetadataFunction other)
        => other.DeclaringType.Arity > 0
            && HaveSameParameters(other, static (type, otherType) => otherType.Obstacle == MemberObstacle.GenericTypes || type.IsSameAs(otherType));

    private bool HaveSameParameters(MetadataFunction other, Func<SignatureType, SignatureType, bool> areSame)
    {
        if (Arity != other.Arity || SignatureTypes.Length != other.SignatureTypes.Length)
            return false;

        for (var i = 0; i < SignatureTypes.Length; i++)
        {
            if (Parameters[i].IsIn != other.Parameters[i].IsIn || !areSame(SignatureTypes[i], other.SignatureTypes[i]))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Reads what a call passes for <paramref name="parameter"/>, one that has a default, when it
    /// has no argument for it.
    /// </summary>
    public abstract ParameterDefault ReadDefault(ParameterSymbol parameter);
}
