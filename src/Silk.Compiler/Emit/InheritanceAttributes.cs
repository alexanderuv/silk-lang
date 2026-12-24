using System.Reflection;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The attributes that say what a method overrides and which subclass can override it (runtime semantics 10.13).
/// </summary>
internal static class InheritanceAttributes
{
    /// <summary>
    /// All the attributes that <see cref="Of(MethodSymbol)"/> and <see cref="Of(AccessorSymbol)"/> can give.
    /// </summary>
    public const MethodAttributes Mask
        = MethodAttributes.Virtual | MethodAttributes.NewSlot | MethodAttributes.Abstract | MethodAttributes.Final | MethodAttributes.CheckAccessOnOverride;

    /// <summary>
    /// Gets the attributes of <paramref name="method"/>.
    /// </summary>
    public static MethodAttributes Of(MethodSymbol method)
        => method is { IsOpen: false, IsAbstract: false, IsOverride: false }
            ? default
            : Create(method, method.IsOverride, method.IsAbstract, method.IsFinal);

    /// <summary>
    /// Gets the attributes of <paramref name="accessor"/>. A setter that an override adds overrides nothing itself. No
    /// subclass overrides it when the property is <c>final</c> or the setter <c>private</c>, so it is not virtual then.
    /// </summary>
    public static MethodAttributes Of(AccessorSymbol accessor)
    {
        var property = accessor.Property;
        if (property is { IsOpen: false, IsAbstract: false, IsOverride: false })
            return default;

        var isOverride = accessor.Overridden is not null;
        return !isOverride && (property.IsFinal || accessor.Visibility == Visibility.Private)
            ? default
            : Create(accessor, isOverride, property.IsAbstract, property.IsFinal);
    }

    private static MethodAttributes Create(FunctionSymbol function, bool isOverride, bool isAbstract, bool isFinal)
    {
        var attributes = MethodAttributes.Virtual;
        // The runtime finds what a method overrides by its whole signature, so one with another return type needs a
        // slot of its own, which a MethodImpl row connects.
        if (!isOverride || function.HasMoreSpecificReturnType)
            attributes |= MethodAttributes.NewSlot;
        if (isAbstract)
            attributes |= MethodAttributes.Abstract;
        if (isFinal)
            attributes |= MethodAttributes.Final;
        else if (function.Visibility == Visibility.Internal)
            attributes |= MethodAttributes.CheckAccessOnOverride;
        return attributes;
    }
}
