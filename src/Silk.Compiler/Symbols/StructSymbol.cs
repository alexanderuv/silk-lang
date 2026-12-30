using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Symbols;

/// <summary>A struct that the program declares.</summary>
internal sealed class StructSymbol : DeclaredTypeSymbol
{
    private MethodSymbol? _copyMethod;

    /// <param name="inheritedMethods">The public methods of <c>Any</c> that a struct does not override.</param>
    public StructSymbol(
        string @namespace, ClassSymbol? declaringType, string name, TypeDeclaration declaration, ImmutableArray<MetadataMethod> inheritedMethods)
        : base(@namespace, declaringType, name, declaration, inheritedMethods)
    {
        EqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("other", this)], TypeSymbol.Bool);
        ObjectEqualsMethod = new MethodSymbol(this, "Equals", [new ParameterSymbol("obj", new NullableTypeSymbol(TypeSymbol.Any))], TypeSymbol.Bool, isOverride: true);
        GetHashCodeMethod = new MethodSymbol(this, "GetHashCode", [], TypeSymbol.Int, isOverride: true);
        ToStringMethod = new MethodSymbol(this, "ToString", [], TypeSymbol.String, isOverride: true);
        CommonMethods = [EqualsMethod, ObjectEqualsMethod, GetHashCodeMethod, ToStringMethod, .. CommonMethods];
    }

    public override string KindName => "struct";

    public override bool IsValueType => true;

    /// <summary>Gets the generated method that compares the struct with another value of it.</summary>
    public MethodSymbol EqualsMethod { get; }

    /// <summary>
    /// Gets the method that compares the struct with any value, generated or declared by the program. If the program
    /// declares it, <see cref="EqualsMethod"/> calls it.
    /// </summary>
    public MethodSymbol ObjectEqualsMethod { get; private set; }

    /// <summary>Gets the method that returns the hash code, generated or declared by the program.</summary>
    public MethodSymbol GetHashCodeMethod { get; private set; }

    /// <summary>
    /// Gets the method that returns the text form, generated or declared by the program. A formattable struct has its
    /// text from another method.
    /// </summary>
    public MethodSymbol ToStringMethod { get; private set; }

    /// <summary>
    /// Gets the generated method that returns a copy with some of the <see cref="ReplaceableProperties"/> replaced.
    /// </summary>
    public MethodSymbol CopyMethod => _copyMethod ?? throw new UnreachableException($"The members of '{Name}' are not defined yet.");

    /// <summary>
    /// Gets the constructor that <see cref="CopyMethod"/> calls, if anything can be replaced. No other one has its
    /// signature, because a program cannot declare its <c>in</c> parameter.
    /// </summary>
    public ConstructorSymbol? CopyConstructor { get; private set; }

    /// <summary>Gets the properties that <see cref="CopyMethod"/> can replace. It copies the others.</summary>
    public IEnumerable<PropertySymbol> ReplaceableProperties => PrimaryConstructor?.Properties.OfType<PropertySymbol>() ?? [];

    /// <summary>Gets the properties that are compared and in the text form: those with a backing field.</summary>
    public IEnumerable<PropertySymbol> StoredProperties => AllProperties.Where(static property => property is { HasBackingField: true, MayLackBackingField: false });

    /// <summary>
    /// Adds the <see cref="CopyMethod"/>, after the primary constructor if there is one. It is as visible as the least
    /// visible property that it takes a value for.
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

    public override bool IsReadOnly => AllProperties.All(static property => !property.HasMutatingSetter) && Methods.Concat(ExplicitMethods).All(static method => !method.IsMutating);

    /// <summary>
    /// Gets the <c>mutating</c> implementations of interface members in source order. Only these can change the struct inside an object
    /// that holds it.
    /// </summary>
    public IEnumerable<MemberSymbol> ChangingImplementations
        => Methods.Concat(ExplicitMethods).Where(static method => method.IsMutating && method.Implemented.Count > 0)
            .Concat<MemberSymbol>(AllProperties.Where(static property => property.HasMutatingSetter && property.Implemented.Any(static implemented => implemented.HasSetter)))
            .OrderBy(static member => member.DeclaredAt?.Start);

    /// <summary>
    /// Gets whether one of the <see cref="ChangingImplementations"/> can replace the struct inside an object, with its
    /// <c>let</c> properties. A generated setter changes only its own property.
    /// </summary>
    public bool CanBeReplacedInObject
        => ChangingImplementations.Any(static member => member is not PropertySymbol property || property.Declaration?.Accessors?.Setter?.Body is not null);

    public override bool IsMethodOfAny(FunctionSymbol method)
        => base.IsMethodOfAny(method) || method == ObjectEqualsMethod || method == GetHashCodeMethod || method == ToStringMethod;
}
