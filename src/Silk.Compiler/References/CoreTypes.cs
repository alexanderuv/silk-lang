using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The .NET types that the compiler itself needs: those that represent the primitive types, and those that the emitted
/// code uses.
/// </summary>
internal sealed class CoreTypes
{
    // Missing ones are reported in this order.
    private static readonly (string Namespace, string Name)[] RequiredTypes =
    [
        .. TypeSymbol.BuiltInTypes.Where(static type => type.HasValue).Select(GetMetadataName),
        ("System", "Console"),
        ("System", "Convert"),
        ("System", "Exception"),
        ("System", "HashCode"),
        ("System", "IEquatable`1"),
        ("System", "IFormatProvider"),
        ("System", "IFormattable"),
        ("System", "NullReferenceException"),
        ("System", "Nullable`1"),
        ("System", "ValueType"),
        ("System.Collections.Generic", "EqualityComparer`1"),
        ("System.Diagnostics.CodeAnalysis", "DoesNotReturnAttribute"),
        ("System.Globalization", "CultureInfo"),
        ("System.Reflection", "AssemblyMetadataAttribute"),
        ("System.Runtime.CompilerServices", "CompilerGeneratedAttribute"),
        ("System.Runtime.CompilerServices", "IsReadOnlyAttribute"),
        ("System.Runtime.CompilerServices", "NullableAttribute"),
        ("System.Runtime.CompilerServices", "NullableContextAttribute"),
        ("System.Runtime.CompilerServices", "PreserveBaseOverridesAttribute"),
        ("System.Runtime.CompilerServices", "RuntimeCompatibilityAttribute"),
        ("System.Runtime.InteropServices", "InAttribute"),
    ];

    private static readonly FrozenDictionary<(string Namespace, string Name), PrimitiveTypeSymbol> Primitives =
        TypeSymbol.BuiltInTypes.Where(static type => type.HasValue).ToFrozenDictionary(GetMetadataName);

    private readonly Dictionary<(string Namespace, string Name), MetadataTypeSymbol> _types;

    private CoreTypes(ReferenceSet references, Dictionary<(string Namespace, string Name), MetadataTypeSymbol> types)
    {
        References = references;
        _types = types;
    }

    public ReferenceSet References { get; }

    public MetadataTypeSymbol Object => GetPrimitive(TypeSymbol.Any);

    public MetadataTypeSymbol String => GetPrimitive(TypeSymbol.String);

    public MetadataTypeSymbol Console => _types[("System", "Console")];

    public MetadataTypeSymbol Convert => _types[("System", "Convert")];

    public MetadataTypeSymbol Exception => _types[("System", "Exception")];

    public MetadataTypeSymbol HashCode => _types[("System", "HashCode")];

    public MetadataTypeSymbol Equatable => _types[("System", "IEquatable`1")];

    public MetadataTypeSymbol FormatProvider => _types[("System", "IFormatProvider")];

    public MetadataTypeSymbol Formattable => _types[("System", "IFormattable")];

    public MetadataTypeSymbol Nullable => _types[("System", "Nullable`1")];

    public MetadataTypeSymbol NullReferenceException => _types[("System", "NullReferenceException")];

    public MetadataTypeSymbol ValueType => _types[("System", "ValueType")];

    /// <summary>
    /// Gets the public methods that a struct of the program inherits. The virtual ones, such as <c>ToString()</c>, are
    /// not among them, because every struct overrides them.
    /// </summary>
    public ImmutableArray<MetadataMethod> MethodsInheritedByStructs
    {
        get
        {
            if (field.IsDefault)
            {
                field =
                [
                    .. ValueType.LookupLevels.Types
                        .SelectMany(static level => level)
                        .SelectMany(static type => type.Methods)
                        .Where(static method => method is { IsSpecialName: false, IsVirtual: false }),
                ];
            }

            return field;
        }
    }

    /// <summary>Gets the public methods of <c>Any</c>.</summary>
    public ImmutableArray<MetadataMethod> MethodsOfAny
    {
        get
        {
            if (field.IsDefault)
                field = [.. Object.Methods.Where(static method => method is { IsConstructor: false, IsSpecialName: false })];
            return field;
        }
    }

    /// <summary>
    /// Gets whether every type inherits a method with the name from <c>Any</c>, a static or protected one included.
    /// </summary>
    public bool IsNameOfMethodOfAny(string name) => MethodsOfAny.Any(method => method.Name == name) || IsProtectedMethodOfAny(name);

    /// <summary>Gets whether <c>Any</c> has a public method with the same name and parameters.</summary>
    public bool HasSignatureOfAny(FunctionSymbol method)
        => MethodsOfAny.Any(ofAny => ofAny.Name == method.Name && MemberSignatures.HaveSameParameters(ofAny, method));

    /// <summary>
    /// Gets whether a method has the name and parameters of one that its type inherits from <c>Any</c> and cannot
    /// override: one that is not virtual, or a protected one.
    /// </summary>
    public bool HidesMethodOfAny(MethodSymbol method)
        => MethodsOfAny.Any(inherited => !inherited.IsVirtual && inherited.Name == method.Name && MemberSignatures.HaveSameParameters(inherited, method))
            || method.Parameters.Count == 0 && IsProtectedMethodOfAny(method.Name);

    // The protected ones have no parameters.
    private bool IsProtectedMethodOfAny(string name)
        => Object.FindOtherMember(name) is { Kind: MetadataMemberKind.Method, Visibility: "protected" };

    public MetadataTypeSymbol EqualityComparer => _types[("System.Collections.Generic", "EqualityComparer`1")];

    public MetadataTypeSymbol DoesNotReturnAttribute => _types[("System.Diagnostics.CodeAnalysis", "DoesNotReturnAttribute")];

    public MetadataTypeSymbol CultureInfo => _types[("System.Globalization", "CultureInfo")];

    public MetadataTypeSymbol AssemblyMetadataAttribute => _types[("System.Reflection", "AssemblyMetadataAttribute")];

    public MetadataTypeSymbol CompilerGeneratedAttribute => _types[("System.Runtime.CompilerServices", "CompilerGeneratedAttribute")];

    public MetadataTypeSymbol IsReadOnlyAttribute => _types[("System.Runtime.CompilerServices", "IsReadOnlyAttribute")];

    public MetadataTypeSymbol NullableAttribute => _types[("System.Runtime.CompilerServices", "NullableAttribute")];

    public MetadataTypeSymbol NullableContextAttribute => _types[("System.Runtime.CompilerServices", "NullableContextAttribute")];

    public MetadataTypeSymbol PreserveBaseOverridesAttribute => _types[("System.Runtime.CompilerServices", "PreserveBaseOverridesAttribute")];

    public MetadataTypeSymbol RuntimeCompatibilityAttribute => _types[("System.Runtime.CompilerServices", "RuntimeCompatibilityAttribute")];

    public MetadataTypeSymbol InAttribute => _types[("System.Runtime.InteropServices", "InAttribute")];

    /// <summary>
    /// Finds the types, or reports each missing one and returns <see langword="null"/>.
    /// </summary>
    public static CoreTypes? Load(ReferenceSet references, DiagnosticBag diagnostics)
    {
        Dictionary<(string Namespace, string Name), MetadataTypeSymbol> types = [];
        foreach (var name in RequiredTypes)
        {
            if (references.FindType(name.Namespace, name.Name) is { } type)
                types.Add(name, type);
            else
                diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedType, default, $"{name.Namespace}.{name.Name}");
        }

        return types.Count == RequiredTypes.Length ? new CoreTypes(references, types) : null;
    }

    /// <summary>
    /// Gets the .NET type that represents a primitive type with a value, such as <c>System.Int32</c> for <c>Int</c>.
    /// </summary>
    public MetadataTypeSymbol GetPrimitive(PrimitiveTypeSymbol type) => _types[GetMetadataName(type)];

    /// <summary>Finds the .NET type whose members a value of a primitive, array or .NET type has.</summary>
    public MetadataTypeSymbol? FindDefinition(TypeSymbol type) => type switch
    {
        MetadataTypeSymbol definition => definition,
        PrimitiveTypeSymbol { HasValue: true } primitive => GetPrimitive(primitive),
        ArrayTypeSymbol => References.FindType("System", "Array"),
        _ => null,
    };

    /// <summary>
    /// Gets whether every value of a type is also one of the other, boxed if it is not an object. A nullable type is
    /// related to no other here, although values convert to one.
    /// </summary>
    public bool IsSubtype(TypeSymbol type, TypeSymbol supertype) => supertype switch
    {
        _ when type is NullableTypeSymbol => type == supertype,
        PrimitiveTypeSymbol => type.HasValue && (type == supertype || supertype == TypeSymbol.Any),
        MetadataTypeSymbol target => FindDotNetSupertype(type)?.Supertypes.Types.Contains(target) is true
            || target.IsInterface && type is DeclaredTypeSymbol declared && declared.IsOrImplements(target),
        ClassSymbol target => type is ClassSymbol @class && @class.IsOrExtends(target),
        InterfaceSymbol target => type is DeclaredTypeSymbol implementing && implementing.IsOrImplements(target),
        _ => type == supertype,
    };

    /// <summary>
    /// Gets whether a type is a subtype of the other, where <c>T</c> is one of <c>T?</c> if it is a reference type.
    /// </summary>
    public bool IsSubtypeWithNull(TypeSymbol type, TypeSymbol supertype)
        => (type is not NullableTypeSymbol || supertype is NullableTypeSymbol)
            && (type.DotNetType == supertype.DotNetType || IsSubtype(type.DotNetType, supertype.DotNetType));

    /// <summary>
    /// Finds the <c>ToString</c> that gives the text of a value, if the compiler knows it: that of a struct of the
    /// program, unless <c>IFormattable</c> gives its text.
    /// </summary>
    public MethodSymbol? FindTextMethod(TypeSymbol type)
        => type is StructSymbol declared && !IsSubtype(declared, Formattable) ? declared.ToStringMethod : null;

    /// <summary>
    /// Finds the .NET type whose supertypes a type has too. For a class or struct of the program, that is the closest
    /// .NET class that it derives from.
    /// </summary>
    private MetadataTypeSymbol? FindDotNetSupertype(TypeSymbol type) => type switch
    {
        StructSymbol => ValueType,
        ClassSymbol @class => @class.DotNetBaseClass,
        _ => FindDefinition(type),
    };

    /// <summary>
    /// Finds a type that the references do not have, because of which a type may be a subtype of the other although it
    /// is not known to be one. A missing base class can have any supertype, a missing interface only other interfaces.
    /// </summary>
    public MemberObstacle? FindMissingSupertype(TypeSymbol type, TypeSymbol supertype)
    {
        if (supertype is not MetadataTypeSymbol { IsValueType: false } target || FindDotNetSupertype(type) is not { } definition)
            return null;

        var missing = target.Kind == MetadataTypeKind.Interface ? definition.Supertypes.Missing
            : definition.Kind == MetadataTypeKind.Interface ? null
            : definition.LookupLevels.Missing;

        // A type of another module of the same assembly has no assembly to reference.
        return missing is { Assembly: not null } ? missing : null;
    }

    /// <summary>
    /// Finds the primitive type that a .NET type represents, such as <c>Int</c> for <c>System.Int32</c>.
    /// </summary>
    public static PrimitiveTypeSymbol? FindPrimitive(MetadataTypeSymbol type)
        => type.DeclaringType is null ? Primitives.GetValueOrDefault((type.Namespace, type.MetadataName)) : null;

    /// <summary>Gets the name of the .NET type that represents a primitive type with a value.</summary>
    public static (string Namespace, string Name) GetMetadataName(PrimitiveTypeSymbol type) => ("System", type.SpecialType switch
    {
        SpecialType.Any => "Object",
        SpecialType.Int8 => "SByte",
        SpecialType.Int16 => "Int16",
        SpecialType.Int => "Int32",
        SpecialType.Long => "Int64",
        SpecialType.UInt8 => "Byte",
        SpecialType.UInt16 => "UInt16",
        SpecialType.UInt32 => "UInt32",
        SpecialType.UInt64 => "UInt64",
        SpecialType.NInt => "IntPtr",
        SpecialType.NUInt => "UIntPtr",
        SpecialType.Float => "Single",
        SpecialType.Double => "Double",
        SpecialType.Char => "Char",
        SpecialType.String => "String",
        SpecialType.Bool => "Boolean",
        _ => throw new ArgumentException($"Type '{type.Name}' is not represented by a .NET type.", nameof(type)),
    });
}
