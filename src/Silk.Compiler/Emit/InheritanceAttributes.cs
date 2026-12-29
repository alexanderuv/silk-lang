using System.Reflection;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The attributes that say what a method overrides or implements and which subclass can override it (runtime semantics 10.13).
/// </summary>
internal static class InheritanceAttributes
{
    /// <summary>
    /// The suffix of the name of an override in an interface. A program calls it only on <c>super</c>. Any other call names
    /// what it overrides. Another assembly also finds the override by it (see <see cref="References.InterfaceOverrides"/>).
    /// </summary>
    public const string OverrideInInterfaceSuffix = MethodSymbol.ForwarderSuffix;

    /// <summary>
    /// Defines the method that has the body of <paramref name="function"/>, an override in an interface (see
    /// <see cref="FunctionSymbol.CalledThrough"/>). The methods with a <c>MethodImpl</c> that call it are generated apart. The
    /// method of an abstract one is <c>private</c> and only throws: nothing calls it, but it says what the signature is.
    /// </summary>
    public static EmittedMethod DefineOverrideInInterface(FunctionSymbol function)
        => new(
            function.Name + OverrideInInterfaceSuffix,
            (function.IsAbstract ? MethodAttributes.Private : MethodAttributes.Public) | MethodAttributes.HideBySig,
            EmittedParameter.Of(function),
            function.ReturnType);

    /// <summary>
    /// Gets the attributes of <paramref name="method"/>. No subclass overrides one that only implements interface members
    /// when its type cannot be extended, or one that implements a member explicitly. In an interface, such a
    /// one only gives the member another body, or none, and has no slot of its own.
    /// </summary>
    public static MethodAttributes Of(MethodSymbol method)
    {
        if (!method.IsVirtual)
            return default;
        if (!method.ExplicitlyImplemented.IsEmpty)
            return OfExplicit(method);

        var onlyImplements = method.Overridden is null && !method.Implemented.IsEmpty;
        return Create(method, method.IsOverride && !onlyImplements && !method.IsReachedByBridge || method.OverriddenLeftOut is not null, method.IsAbstract, method.IsFinal || onlyImplements && !CanBeExtended(method.DeclaringType));
    }

    /// <summary>
    /// Gets the attributes of <paramref name="accessor"/>. A setter that an override adds overrides and implements nothing
    /// itself.
    /// </summary>
    public static MethodAttributes Of(AccessorSymbol accessor)
    {
        if (!accessor.IsVirtual)
            return default;
        if (!accessor.ExplicitlyImplemented.IsEmpty)
            return OfExplicit(accessor);

        var property = accessor.Property;
        var isOverride = accessor.OverriddenInDotNet is not null;
        return Create(
            accessor,
            isOverride,
            property.IsAbstract,
            property.IsFinal || !isOverride && accessor.ImplementsAnother && !CanBeExtended(property.DeclaringType));
    }

    private static MethodAttributes OfExplicit(FunctionSymbol function)
        => Create(function, isOverride: function.EnclosingType is InterfaceSymbol, function.IsAbstract, isFinal: true);

    private static bool CanBeExtended(DeclaredTypeSymbol? type) => type is ClassSymbol { CanBeExtended: true };

    /// <summary>
    /// Gets whether <paramref name="function"/> needs a <c>MethodImpl</c> row for the one that it overrides, and a slot of
    /// its own. The runtime finds what a method overrides by its name and whole signature, in the closest class that has
    /// one. That is not the overridden one if the return type is more specific, or if a class in between, also one of
    /// another assembly, has a method named like the accessor of a property, such as <c>get_Name</c>.
    /// </summary>
    public static bool NeedsMethodImplementation(FunctionSymbol function)
    {
        if (function.OverriddenInDotNet is not { } overridden)
            return false;
        // Not every language names the accessors of a property like Silk and C# do.
        if (function.ReturnType.DotNetType != overridden.ReturnType.DotNetType || function.Name != overridden.Name)
            return true;

        for (var type = BaseClassOf(function.EnclosingType); type is not null && type != overridden.EnclosingType; type = BaseClassOf(type))
        {
            if (type.DeclaresVirtualMethodLike(function))
                return true;
        }

        return overridden is MetadataMethod dotNet
            && (function.EnclosingType as ClassSymbol)?.DotNetBaseClass?.HasCloserVirtualMethodLike(dotNet) is true;

        static ClassSymbol? BaseClassOf(DeclaredTypeSymbol? type) => (type as ClassSymbol)?.BaseType as ClassSymbol;
    }

    private static MethodAttributes Create(FunctionSymbol function, bool isOverride, bool isAbstract, bool isFinal)
    {
        var attributes = MethodAttributes.Virtual;
        if (!isOverride || NeedsMethodImplementation(function))
            attributes |= MethodAttributes.NewSlot;
        if (isAbstract)
            attributes |= MethodAttributes.Abstract;
        if (isFinal)
            attributes |= MethodAttributes.Final;
        // As in C#, so that a method of another assembly, which cannot see this one, does not override it by accident.
        else if (function.Visibility == Visibility.Internal)
            attributes |= MethodAttributes.CheckAccessOnOverride;
        return attributes;
    }
}
