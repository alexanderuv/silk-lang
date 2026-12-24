using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A class that the program declares. It extends at most one class, of the program or of .NET, and implements any number
/// of interfaces (rule 4.7.1).
/// </summary>
/// <param name="namespace">The namespace of the file, or an empty string for the root one.</param>
/// <param name="declaringType">The class whose body declares it, or <see langword="null"/> at the top level.</param>
/// <param name="name">The class's name.</param>
/// <param name="declaration">The declaration.</param>
/// <param name="methodsOfAny">The public methods of <c>Any</c>.</param>
internal sealed class ClassSymbol(
    string @namespace, ClassSymbol? declaringType, string name, ClassDeclaration declaration, ImmutableArray<MetadataMethod> methodsOfAny)
    : DeclaredTypeSymbol(@namespace, declaringType, name, declaration, methodsOfAny)
{
    private readonly List<DeclaredTypeSymbol> _nestedTypes = [];
    private readonly Dictionary<string, DeclaredTypeSymbol> _firstNestedTypes = new(StringComparer.Ordinal);
    private bool _listsUnknownTypes;

    /// <inheritdoc/>
    public override string KindName => "class";

    /// <summary>
    /// Gets whether the class is <c>abstract</c>, so that only objects of its subclasses are created.
    /// </summary>
    public bool IsAbstract { get; } = Has(declaration, ModifierKind.Abstract);

    /// <summary>
    /// Gets whether another class can extend this one (rule 4.7). A <c>sealed</c> class, which is not
    /// supported yet and has been reported, can be extended in its file.
    /// </summary>
    public bool CanBeExtended { get; } = Has(declaration, ModifierKind.Open) || Has(declaration, ModifierKind.Abstract) || Has(declaration, ModifierKind.Sealed);

    /// <summary>
    /// Gets the class that this one extends, which is a <see cref="ClassSymbol"/>, a
    /// <see cref="MetadataTypeSymbol"/> or <c>Any</c>. It is the error type when that is not known because
    /// of an error that has been reported, and <see langword="null"/> until the binder has found it.
    /// </summary>
    public TypeSymbol? BaseType { get; private set; } = declaration.DelegationSpecifiers.Count == 0 ? Any : null;

    /// <summary>
    /// Gets where the header lists <see cref="BaseType"/>, with the arguments of the base constructor, or
    /// <see langword="null"/> for a class that lists none.
    /// </summary>
    public DelegationSpecifier? BaseSpecifier { get; private set; }

    /// <summary>
    /// Gets the .NET class that this one extends, directly or through other classes of the program, or
    /// <see langword="null"/> if there is none but <c>Any</c>.
    /// </summary>
    public MetadataTypeSymbol? DotNetBaseClass
    {
        get
        {
            var type = this;
            while (type.BaseType is ClassSymbol next)
                type = next;
            return type.BaseType as MetadataTypeSymbol;
        }
    }

    /// <inheritdoc/>
    public override bool HasUnknownSupertypes
    {
        get
        {
            if (ListedInterfaces.Any(static listed => listed.HasUnknownSupertypes))
                return true;

            for (var type = this; type is not null; type = type.BaseType as ClassSymbol)
            {
                if (type._listsUnknownTypes || type.BaseType is null || type.BaseType == Error)
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Sets the class that this one extends and the interfaces that it implements. Following the base classes never leads
    /// back to a class.
    /// </summary>
    /// <param name="baseType">The <see cref="BaseType"/>.</param>
    /// <param name="specifier">The <see cref="BaseSpecifier"/>.</param>
    /// <param name="interfaces">The <see cref="DeclaredTypeSymbol.Interfaces"/>.</param>
    /// <param name="listsUnknownTypes">Whether the header lists another type that has been reported.</param>
    public void DefineBaseTypes(TypeSymbol baseType, DelegationSpecifier? specifier, ImmutableArray<InterfaceSymbol> interfaces, bool listsUnknownTypes)
    {
        Interfaces = interfaces;
        BaseType = baseType;
        BaseSpecifier = specifier;
        _listsUnknownTypes = listsUnknownTypes;
    }

    /// <inheritdoc/>
    protected override IEnumerable<InterfaceSymbol> ListedInterfaces
    {
        get
        {
            for (var type = this; type is not null; type = type.BaseType as ClassSymbol)
            {
                foreach (var listed in type.Interfaces)
                    yield return listed;
            }
        }
    }

    /// <summary>
    /// Gets the interfaces whose members .NET has to match with those of this class again (runtime semantics 10.13): the
    /// ones that it lists, with all those that they extend, and the ones that a member which it declares implements a
    /// member of, also when a base class already lists them.
    /// </summary>
    public IEnumerable<InterfaceSymbol> ReimplementedInterfaces
        => WithInherited(Interfaces)
            .Concat(Methods.SelectMany(static method => method.Implemented).Select(static member => member.DeclaringType)
                .Concat(Properties.SelectMany(static property => property.Implemented).Select(static member => member.DeclaringType))
                .OfType<InterfaceSymbol>())
            .Distinct();

    /// <summary>
    /// Gets the interface members that .NET would not match with the member of the class that implements them, each with
    /// that one (runtime semantics 10.13). The class gets a generated method for each. The binder sets them once the
    /// type of every member is known.
    /// </summary>
    public ImmutableArray<(FunctionSymbol Member, FunctionSymbol Implementation)> Bridges { get; set; } = [];

    /// <summary>
    /// Gets whether this class is <paramref name="other"/> or extends it, directly or through other classes.
    /// </summary>
    public bool IsOrExtends(ClassSymbol other)
    {
        for (var type = this; type is not null; type = type.BaseType as ClassSymbol)
        {
            if (type == other)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether this class extends <paramref name="type"/>, one of the program or of .NET, directly or through other
    /// classes. <c>Any</c>, which every class extends, does not count.
    /// </summary>
    public bool Extends(TypeSymbol type) => type switch
    {
        ClassSymbol declared => declared != this && IsOrExtends(declared),
        // Of the classes that a .NET one derives from, only 'Any' derives from none.
        MetadataTypeSymbol { LookupLevels.Types.Length: > 1 } dotNet => DotNetBaseClass?.LookupLevels.Types.Any(level => level.Contains(dotNet)) is true,
        _ => false,
    };

    /// <summary>
    /// Gets whether the class declares a virtual method that .NET takes for <paramref name="function"/>, one of another
    /// class: it has the same .NET name and signature. A method can be named like the accessor of a property, such as
    /// <c>get_Name</c>.
    /// </summary>
    public bool DeclaresVirtualMethodLike(FunctionSymbol function)
    {
        var accessors = Properties.SelectMany(static property => new[] { property.Getter, property.Setter }).OfType<AccessorSymbol>();
        return Methods.Concat<FunctionSymbol>(accessors).Any(other => other.Name == function.Name
            && other.ReturnType == function.ReturnType
            && other.Parameters.Select(static parameter => parameter.Type).SequenceEqual(function.Parameters.Select(static parameter => parameter.Type))
            && other.IsVirtual);
    }

    /// <summary>
    /// Gets the types that the body declares, in source order, also those whose name is taken.
    /// </summary>
    public IReadOnlyList<DeclaredTypeSymbol> NestedTypes => _nestedTypes;

    /// <summary>
    /// Finds the first of <see cref="NestedTypes"/> that is named <paramref name="name"/>.
    /// </summary>
    public DeclaredTypeSymbol? FindNestedType(string name) => _firstNestedTypes.GetValueOrDefault(name);

    /// <summary>
    /// Adds <paramref name="type"/>, which the body declares, to the nested types.
    /// </summary>
    public void AddNestedType(DeclaredTypeSymbol type)
    {
        _nestedTypes.Add(type);
        _firstNestedTypes.TryAdd(type.Name, type);
    }

    private static bool Has(ClassDeclaration declaration, ModifierKind kind) => declaration.Modifiers.Any(modifier => modifier.Kind == kind);
}
