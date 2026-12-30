using System.Reflection;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The attributes that say what a method overrides or implements, and which subclass can override it.
/// </summary>
internal static class InheritanceAttributes
{
    /// <summary>
    /// The end of the name of an override in an interface. Another assembly finds the override by it.
    /// </summary>
    public const string OverrideInInterfaceSuffix = MethodSymbol.ForwarderSuffix;

    /// <summary>
    /// Creates the method with the body of an override in an interface. That of an abstract one only throws: nothing
    /// calls it, but it says what the signature is.
    /// </summary>
    public static EmittedMethod DefineOverrideInInterface(FunctionSymbol function)
        => new(
            function.Name + OverrideInInterfaceSuffix,
            (function.IsAbstract ? MethodAttributes.Private : MethodAttributes.Public) | MethodAttributes.HideBySig,
            EmittedParameter.Of(function),
            function.ReturnType);

    /// <summary>
    /// Gets the attributes of a method. One that only implements interface members is final when its type can't be
    /// extended.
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

    /// <summary>Gets the attributes of an accessor. A setter that an override adds overrides nothing itself.</summary>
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
    /// Gets whether the method needs a <c>MethodImpl</c> to override what it should. By itself, the runtime overrides
    /// the closest method with the same name and signature, which may be another one.
    /// </summary>
    public static bool NeedsMethodImplementation(FunctionSymbol function)
    {
        if (function.OverriddenInDotNet is not { } overridden)
            return false;
        // Not every language names the accessors of a property like Silk and C# do.
        if (function.ReturnType.DotNetType != overridden.ReturnType.DotNetType || function.Name != overridden.Name)
            return true;

        for (var type = function.EnclosingType?.BaseClass; type is not null && type != overridden.EnclosingType; type = type.BaseClass)
        {
            if (type.DeclaresVirtualMethodLike(function))
                return true;
        }

        return overridden is MetadataMethod dotNet
            && (function.EnclosingType as ClassSymbol)?.DotNetBaseClass?.HasCloserVirtualMethodLike(dotNet) is true;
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
