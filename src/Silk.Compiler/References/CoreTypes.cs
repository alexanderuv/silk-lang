using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// The .NET types the compiler itself needs, found in the target's reference assemblies: those
/// that represent the primitive types, and those whose members the emitted code uses.
/// </summary>
internal sealed class CoreTypes
{
    // The full name of every type found here, in the order missing ones are reported.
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

    // The primitive type each of those that represent one stands for.
    private static readonly FrozenDictionary<(string Namespace, string Name), PrimitiveTypeSymbol> Primitives =
        TypeSymbol.BuiltInTypes.Where(static type => type.HasValue).ToFrozenDictionary(GetMetadataName);

    private readonly Dictionary<(string Namespace, string Name), MetadataTypeSymbol> _types;

    private CoreTypes(ReferenceSet references, Dictionary<(string Namespace, string Name), MetadataTypeSymbol> types)
    {
        References = references;
        _types = types;
    }

    /// <summary>Gets the assemblies the types were found in.</summary>
    public ReferenceSet References { get; }

    /// <summary>Gets <c>System.Object</c>.</summary>
    public MetadataTypeSymbol Object => GetPrimitive(TypeSymbol.Any);

    /// <summary>Gets <c>System.String</c>.</summary>
    public MetadataTypeSymbol String => GetPrimitive(TypeSymbol.String);

    /// <summary>Gets <c>System.Console</c>.</summary>
    public MetadataTypeSymbol Console => _types[("System", "Console")];

    /// <summary>Gets <c>System.Convert</c>.</summary>
    public MetadataTypeSymbol Convert => _types[("System", "Convert")];

    /// <summary>Gets <c>System.Exception</c>.</summary>
    public MetadataTypeSymbol Exception => _types[("System", "Exception")];

    /// <summary>Gets <c>System.HashCode</c>.</summary>
    public MetadataTypeSymbol HashCode => _types[("System", "HashCode")];

    /// <summary>Gets the definition of <c>System.IEquatable&lt;T&gt;</c>.</summary>
    public MetadataTypeSymbol Equatable => _types[("System", "IEquatable`1")];

    /// <summary>Gets <c>System.IFormatProvider</c>.</summary>
    public MetadataTypeSymbol FormatProvider => _types[("System", "IFormatProvider")];

    /// <summary>Gets <c>System.IFormattable</c>.</summary>
    public MetadataTypeSymbol Formattable => _types[("System", "IFormattable")];

    /// <summary>Gets the definition of <c>System.Nullable&lt;T&gt;</c>.</summary>
    public MetadataTypeSymbol Nullable => _types[("System", "Nullable`1")];

    /// <summary>Gets <c>System.NullReferenceException</c>.</summary>
    public MetadataTypeSymbol NullReferenceException => _types[("System", "NullReferenceException")];

    /// <summary>Gets <c>System.ValueType</c>.</summary>
    public MetadataTypeSymbol ValueType => _types[("System", "ValueType")];

    /// <summary>
    /// Gets the public methods that a struct of the program inherits from <see cref="ValueType"/>, the
    /// base class that it is emitted with, and so from <see cref="Object"/>. The virtual ones, such as
    /// <c>ToString()</c>, are not among them, because every struct overrides them.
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

    /// <summary>
    /// Gets the public methods of <see cref="Object"/>, which every class of the program inherits.
    /// </summary>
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
    /// Gets whether every type inherits a method <paramref name="name"/> from <c>Any</c>, a static or a protected one included.
    /// </summary>
    public bool IsNameOfMethodOfAny(string name) => MethodsOfAny.Any(method => method.Name == name) || IsProtectedMethodOfAny(name);

    /// <summary>
    /// Gets whether <c>Any</c> has a public method with the name and parameters of <paramref name="method"/>.
    /// </summary>
    public bool HasSignatureOfAny(FunctionSymbol method)
        => MethodsOfAny.Any(ofAny => ofAny.Name == method.Name && MemberSignatures.HaveSameParameters(ofAny, method));

    /// <summary>
    /// Gets whether <paramref name="method"/> has the name and parameters of a method that its type
    /// inherits from <c>Any</c> and cannot override: one that is not
    /// virtual, or a protected one, which is accessible in a type that inherits it. The
    /// protected ones have no parameters.
    /// </summary>
    public bool HidesMethodOfAny(MethodSymbol method)
        => MethodsOfAny.Any(inherited => !inherited.IsVirtual && inherited.Name == method.Name && MemberSignatures.HaveSameParameters(inherited, method))
            || method.Parameters.Count == 0 && IsProtectedMethodOfAny(method.Name);

    /// <summary>
    /// Gets whether every type inherits a protected method <paramref name="name"/> from <c>Any</c>.
    /// </summary>
    private bool IsProtectedMethodOfAny(string name)
        => Object.FindOtherMember(name) is { Kind: MetadataMemberKind.Method, Visibility: "protected" };

    /// <summary>Gets the definition of <c>System.Collections.Generic.EqualityComparer&lt;T&gt;</c>.</summary>
    public MetadataTypeSymbol EqualityComparer => _types[("System.Collections.Generic", "EqualityComparer`1")];

    /// <summary>Gets <c>System.Diagnostics.CodeAnalysis.DoesNotReturnAttribute</c>.</summary>
    public MetadataTypeSymbol DoesNotReturnAttribute => _types[("System.Diagnostics.CodeAnalysis", "DoesNotReturnAttribute")];

    /// <summary>Gets <c>System.Globalization.CultureInfo</c>.</summary>
    public MetadataTypeSymbol CultureInfo => _types[("System.Globalization", "CultureInfo")];

    /// <summary>Gets <c>System.Reflection.AssemblyMetadataAttribute</c>.</summary>
    public MetadataTypeSymbol AssemblyMetadataAttribute => _types[("System.Reflection", "AssemblyMetadataAttribute")];

    /// <summary>Gets <c>System.Runtime.CompilerServices.CompilerGeneratedAttribute</c>.</summary>
    public MetadataTypeSymbol CompilerGeneratedAttribute => _types[("System.Runtime.CompilerServices", "CompilerGeneratedAttribute")];

    /// <summary>Gets <c>System.Runtime.CompilerServices.IsReadOnlyAttribute</c>.</summary>
    public MetadataTypeSymbol IsReadOnlyAttribute => _types[("System.Runtime.CompilerServices", "IsReadOnlyAttribute")];

    /// <summary>Gets <c>System.Runtime.CompilerServices.NullableAttribute</c>.</summary>
    public MetadataTypeSymbol NullableAttribute => _types[("System.Runtime.CompilerServices", "NullableAttribute")];

    /// <summary>Gets <c>System.Runtime.CompilerServices.NullableContextAttribute</c>.</summary>
    public MetadataTypeSymbol NullableContextAttribute => _types[("System.Runtime.CompilerServices", "NullableContextAttribute")];

    /// <summary>Gets <c>System.Runtime.CompilerServices.PreserveBaseOverridesAttribute</c>.</summary>
    public MetadataTypeSymbol PreserveBaseOverridesAttribute => _types[("System.Runtime.CompilerServices", "PreserveBaseOverridesAttribute")];

    /// <summary>Gets <c>System.Runtime.CompilerServices.RuntimeCompatibilityAttribute</c>.</summary>
    public MetadataTypeSymbol RuntimeCompatibilityAttribute => _types[("System.Runtime.CompilerServices", "RuntimeCompatibilityAttribute")];

    /// <summary>Gets <c>System.Runtime.InteropServices.InAttribute</c>.</summary>
    public MetadataTypeSymbol InAttribute => _types[("System.Runtime.InteropServices", "InAttribute")];

    /// <summary>
    /// Finds the types in <paramref name="references"/>.
    /// </summary>
    /// <returns>
    /// The types, or <see langword="null"/> if any is missing; each missing one is reported to
    /// <paramref name="diagnostics"/>.
    /// </returns>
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
    /// Gets the .NET type that represents <paramref name="type"/>, a primitive type that has a
    /// value, such as <c>System.Int32</c> for <c>Int</c>.
    /// </summary>
    public MetadataTypeSymbol GetPrimitive(PrimitiveTypeSymbol type) => _types[GetMetadataName(type)];

    /// <summary>
    /// Finds the .NET type whose members a value of <paramref name="type"/> has: the one that
    /// represents a primitive type, or <c>System.Array</c> for an array.
    /// </summary>
    /// <returns>The type, or <see langword="null"/> if <paramref name="type"/> has no value.</returns>
    public MetadataTypeSymbol? FindDefinition(TypeSymbol type) => type switch
    {
        MetadataTypeSymbol definition => definition,
        PrimitiveTypeSymbol { HasValue: true } primitive => GetPrimitive(primitive),
        ArrayTypeSymbol => References.FindType("System", "Array"),
        _ => null,
    };

    /// <summary>
    /// Gets whether every value of <paramref name="type"/> is also one of
    /// <paramref name="supertype"/>, boxed if it is not an object: <c>Any</c>, or a
    /// base class or interface. A type is a supertype of itself. A nullable type is related to no
    /// other here, although values convert to one (see <see cref="Binding.Conversions"/>).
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
    /// Gets whether <paramref name="type"/> is a subtype of <paramref name="supertype"/>, where <c>T</c> is one of <c>T?</c> if
    /// it is a reference type.
    /// </summary>
    public bool IsSubtypeWithNull(TypeSymbol type, TypeSymbol supertype)
        => (type is not NullableTypeSymbol || supertype is NullableTypeSymbol)
            && (type.DotNetType == supertype.DotNetType || IsSubtype(type.DotNetType, supertype.DotNetType));

    /// <summary>
    /// Finds the <c>ToString</c> that gives the text of a value of <paramref name="type"/> if that is known here: the one of a struct
    /// that the program declares, unless <c>IFormattable</c> gives its text.
    /// </summary>
    public MethodSymbol? FindTextMethod(TypeSymbol type)
        => type is StructSymbol declared && !IsSubtype(declared, Formattable) ? declared.ToStringMethod : null;

    /// <summary>
    /// Finds the .NET type that says which other .NET types are supertypes of <paramref name="type"/>: the one that
    /// has its members, or for a type of the program the innermost one that it derives from.
    /// </summary>
    private MetadataTypeSymbol? FindDotNetSupertype(TypeSymbol type) => type switch
    {
        // It has the base class that it is emitted with.
        StructSymbol => ValueType,
        ClassSymbol @class => @class.DotNetBaseClass,
        _ => FindDefinition(type),
    };

    /// <summary>
    /// Finds a type that the references do not have and that may decide whether
    /// <paramref name="type"/>, which is not known to be a subtype of <paramref name="supertype"/>,
    /// is one after all: a base class, which can have any supertype, or an interface, which can
    /// only extend others.
    /// </summary>
    /// <returns>The missing type, or <see langword="null"/> if there is none.</returns>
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
    /// Finds the primitive type that <paramref name="type"/> represents, such as <c>Int</c> for
    /// <c>System.Int32</c>.
    /// </summary>
    /// <returns>The primitive type, or <see langword="null"/> if the type represents none.</returns>
    public static PrimitiveTypeSymbol? FindPrimitive(MetadataTypeSymbol type)
        => type.DeclaringType is null ? Primitives.GetValueOrDefault((type.Namespace, type.MetadataName)) : null;

    /// <summary>
    /// Gets the namespace and name of the .NET type that represents <paramref name="type"/>, a
    /// primitive type that has a value.
    /// </summary>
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
