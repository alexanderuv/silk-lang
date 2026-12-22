using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A struct that the program declares.
/// </summary>
internal sealed class StructSymbol : DeclaredTypeSymbol
{
    private MethodSymbol? _copyMethod;

    /// <summary>
    /// Creates a struct without its members.
    /// </summary>
    /// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
    /// <param name="declaringType">The class whose body declares it, or <see langword="null"/> at the top level.</param>
    /// <param name="name">The struct's name.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="inheritedMethods">The public methods of <c>Any</c> that a struct does not override.</param>
    public StructSymbol(
        string @namespace, ClassSymbol? declaringType, string name, StructDeclaration declaration, ImmutableArray<MetadataMethod> inheritedMethods)
        : base(@namespace, declaringType, name, declaration, inheritedMethods)
    {
        EqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("other", this)], TypeSymbol.Bool);
        ObjectEqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("obj", TypeSymbol.Any)], TypeSymbol.Bool) { IsOverride = true };
        GetHashCodeMethod = new MethodSymbol(this, "GetHashCode", [], TypeSymbol.Int) { IsOverride = true };
        ToStringMethod = new MethodSymbol(this, "ToString", [], TypeSymbol.String) { IsOverride = true };
        CommonMethods = [EqualsMethod, ObjectEqualsMethod, GetHashCodeMethod, ToStringMethod, .. CommonMethods];
    }

    /// <inheritdoc/>
    public override string KindName => "struct";

    /// <inheritdoc/>
    public override bool IsValueType => true;

    /// <summary>
    /// Gets the generated method that compares the struct with another value of it (rule 4.4.5).
    /// </summary>
    public MethodSymbol EqualsMethod { get; }

    /// <summary>
    /// Gets the generated method that compares the struct with any value, which only one of the
    /// same struct can equal.
    /// </summary>
    public MethodSymbol ObjectEqualsMethod { get; }

    /// <summary>
    /// Gets the method that returns the hash code, which is the same for equal values: the generated
    /// one, or the one that the program declares instead (rule 4.4.6).
    /// </summary>
    public MethodSymbol GetHashCodeMethod { get; private set; }

    /// <summary>
    /// Gets the method that returns the text form (rule 3.12.2): the generated one, or the one that
    /// the program declares instead (rule 4.4.6).
    /// </summary>
    public MethodSymbol ToStringMethod { get; private set; }

    /// <summary>
    /// Gets the generated method that returns a copy with some properties replaced (rule 4.4.8). It has
    /// a parameter for each of <see cref="DeclaredTypeSymbol.Properties"/>, whose default is the value of the property.
    /// </summary>
    public MethodSymbol CopyMethod => _copyMethod ?? throw new UnreachableException($"The members of '{Name}' are not defined yet.");

    /// <summary>
    /// Gets the constructor that <see cref="CopyMethod"/> calls, which no program can: it takes a value
    /// to copy and then the new value of each property. It is <see langword="null"/> for a struct
    /// without properties.
    /// </summary>
    public ConstructorSymbol? CopyConstructor { get; private set; }

    /// <inheritdoc/>
    public override void DefinePrimaryConstructor(IReadOnlyList<ParameterSymbol> parameters, ImmutableArray<PropertySymbol?> properties)
    {
        base.DefinePrimaryConstructor(parameters, properties);
        _copyMethod = new MethodSymbol(
            this, "Copy", [.. Properties.Select(static (property, i) => new ParameterSymbol(property.Name, property.Type, i, hasDefault: true))], this);
        CommonMethods = CommonMethods.Add(_copyMethod);
        if (Properties.IsEmpty)
            return;

        CopyConstructor = new ConstructorSymbol(
            this,
            [
                new ParameterSymbol("source", this, referenceKind: ReferenceKind.In),
                .. Properties.Select(static (property, i) => new ParameterSymbol(property.Name, property.Type, i + 1)),
            ],
            [null, .. Properties]);
    }

    /// <inheritdoc/>
    public override void AddMethod(MethodSymbol method, FunctionSymbol? replaced)
    {
        base.AddMethod(method, replaced);
        if (replaced == ToStringMethod)
            ToStringMethod = method;
        else if (replaced == GetHashCodeMethod)
            GetHashCodeMethod = method;
    }

    /// <summary>
    /// Gets whether no member changes the struct (rule 4.5): it has no <c>var</c> property, whose
    /// setter would, and no <c>mutating</c> method.
    /// </summary>
    public bool IsReadOnly => Properties.All(static property => !property.HasSetter) && Methods.All(static method => !method.IsMutating);

    /// <inheritdoc/>
    public override bool IsMethodOfAny(FunctionSymbol method)
        => base.IsMethodOfAny(method) || method == ObjectEqualsMethod || method == GetHashCodeMethod || method == ToStringMethod;
}
