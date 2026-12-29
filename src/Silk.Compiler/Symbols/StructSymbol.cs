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
        ObjectEqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("obj", new NullableTypeSymbol(TypeSymbol.Any))], TypeSymbol.Bool) { IsOverride = true };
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
    /// Gets the method that compares the struct with any value: the generated one, which only a value of the same struct can
    /// equal, or the one that the program declares instead (rule 4.4.6). <see cref="EqualsMethod"/> then calls it.
    /// </summary>
    public MethodSymbol ObjectEqualsMethod { get; private set; }

    /// <summary>
    /// Gets the method that returns the hash code, which is the same for equal values: the generated
    /// one, or the one that the program declares instead (rule 4.4.6).
    /// </summary>
    public MethodSymbol GetHashCodeMethod { get; private set; }

    /// <summary>
    /// Gets the method that returns the text form, unless the struct is formattable (rule 3.12.2):
    /// the generated one, or the one that the program declares instead (rule 4.4.6).
    /// </summary>
    public MethodSymbol ToStringMethod { get; private set; }

    /// <summary>
    /// Gets the generated method that returns a copy with some properties replaced (rule 4.4.8). It has
    /// a parameter for each of <see cref="ReplaceableProperties"/>, whose default is the value of the property.
    /// </summary>
    public MethodSymbol CopyMethod => _copyMethod ?? throw new UnreachableException($"The members of '{Name}' are not defined yet.");

    /// <summary>
    /// Gets the constructor that <see cref="CopyMethod"/> calls, which no program can: it takes a value
    /// to copy and then the new value of each of <see cref="ReplaceableProperties"/>. The value is an <c>in</c>
    /// parameter, which no constructor of a program can have, so its signature is never that of another one. It is
    /// <see langword="null"/> for a struct without any.
    /// </summary>
    public ConstructorSymbol? CopyConstructor { get; private set; }

    /// <summary>
    /// Gets the properties that <see cref="CopyMethod"/> can replace: those that the primary
    /// constructor declares. It copies the others.
    /// </summary>
    public IEnumerable<PropertySymbol> ReplaceableProperties => PrimaryConstructor?.Properties.OfType<PropertySymbol>() ?? [];

    /// <summary>
    /// Gets the properties that make up the value of the struct, which are compared and in its text
    /// form (rule 4.4.5): those with a backing field.
    /// </summary>
    public IEnumerable<PropertySymbol> StoredProperties => AllProperties.Where(static property => property is { HasBackingField: true, MayLackBackingField: false });

    /// <summary>
    /// Gives the struct its <see cref="CopyMethod"/>, once, after the primary constructor if it has one.
    /// It is as visible as the least visible property that it takes a value for, whose type is at least as
    /// visible (rule 4.5.3).
    /// </summary>
    public void DefineCopy()
    {
        PropertySymbol[] properties = [.. ReplaceableProperties];
        var visibility = properties.Select(static property => property.Visibility).Append(Visibility.Public).Max();
        _copyMethod = new MethodSymbol(
            this,
            "Copy",
            [.. properties.Select(static (property, i) => new ParameterSymbol(property.Name, property.Type, i, hasDefault: true))],
            this,
            visibility: visibility);
        CommonMethods = CommonMethods.Add(_copyMethod);
        if (properties.Length == 0)
            return;

        CopyConstructor = new ConstructorSymbol(
            this,
            [
                new ParameterSymbol("source", this, referenceKind: ReferenceKind.In),
                .. properties.Select(static (property, i) => new ParameterSymbol(property.Name, property.Type, i + 1)),
            ],
            [null, .. properties]);
    }

    /// <inheritdoc/>
    public override void AddMethod(MethodSymbol method, FunctionSymbol? replaced)
    {
        base.AddMethod(method, replaced);
        if (replaced == ToStringMethod)
            ToStringMethod = method;
        else if (replaced == GetHashCodeMethod)
            GetHashCodeMethod = method;
        else if (replaced == ObjectEqualsMethod)
            ObjectEqualsMethod = method;
    }

    /// <summary>
    /// Gets whether no member changes the struct (rule 4.5): it has no <c>mutating</c> setter,
    /// generated ones included, and no <c>mutating</c> method.
    /// </summary>
    public bool IsReadOnly => AllProperties.All(static property => !property.HasMutatingSetter) && Methods.Concat(ExplicitMethods).All(static method => !method.IsMutating);

    /// <summary>
    /// Gets the <c>mutating</c> implementations of members of its interfaces: methods, and properties with a <c>mutating</c> setter
    /// that an interface has too. Only these can change the struct inside an object that holds it.
    /// </summary>
    public IEnumerable<ValueSymbol> ChangingImplementations
        => Methods.Concat(ExplicitMethods).Where(static method => method.IsMutating && !method.Implemented.IsEmpty)
            .Concat<ValueSymbol>(AllProperties.Where(static property => property.HasMutatingSetter && property.Implemented.Any(static implemented => implemented.HasSetter)));

    /// <summary>
    /// Gets whether one of the <see cref="ChangingImplementations"/> can replace the struct inside an object, with its <c>let</c>
    /// properties (rule 7.12). The setter generated for a <c>var</c> property changes only that property.
    /// </summary>
    public bool CanBeReplacedInObject
        => ChangingImplementations.Any(static member => member is not PropertySymbol property || property.Declaration?.Accessors?.Setter?.Body is not null);

    /// <inheritdoc/>
    public override bool IsMethodOfAny(FunctionSymbol method)
        => base.IsMethodOfAny(method) || method == ObjectEqualsMethod || method == GetHashCodeMethod || method == ToStringMethod;
}
