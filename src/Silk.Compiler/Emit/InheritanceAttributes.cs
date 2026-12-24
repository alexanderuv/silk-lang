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

    /// <summary>
    /// Gets whether <paramref name="function"/> needs a <c>MethodImpl</c> row for the one that it overrides, and a slot of
    /// its own. The runtime finds what a method overrides by its name and whole signature, in the closest class that has
    /// one. That is not the overridden one if the return type is more specific, or if a class in between has a method
    /// named like the accessor of a property, such as <c>get_Name</c>.
    /// </summary>
    public static bool NeedsMethodImplementation(FunctionSymbol function)
    {
        if (function.Overridden is not { } overridden)
            return false;
        if (function.HasMoreSpecificReturnType)
            return true;

        for (var type = BaseClassOf(function.EnclosingType); type is not null && type != overridden.EnclosingType; type = BaseClassOf(type))
        {
            var accessors = type.Properties.SelectMany(static property => new[] { property.Getter, property.Setter }).OfType<AccessorSymbol>();
            if (type.Methods.Concat<FunctionSymbol>(accessors).Any(HidesOverridden))
                return true;
        }

        return false;

        static ClassSymbol? BaseClassOf(DeclaredTypeSymbol? type) => (type as ClassSymbol)?.BaseType as ClassSymbol;

        bool HidesOverridden(FunctionSymbol other)
            => other.Name == function.Name
                && other.ReturnType == function.ReturnType
                && other.Parameters.Select(static parameter => parameter.Type).SequenceEqual(function.Parameters.Select(static parameter => parameter.Type))
                && (other is AccessorSymbol accessor ? Of(accessor) : Of((MethodSymbol)other)).HasFlag(MethodAttributes.Virtual);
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
        else if (function.Visibility == Visibility.Internal)
            attributes |= MethodAttributes.CheckAccessOnOverride;
        return attributes;
    }
}
