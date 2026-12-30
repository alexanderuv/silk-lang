using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of the properties of a type, or of the top level, with their accessors and backing fields.
/// </summary>
internal sealed class EmittedProperties
{
    public const MethodAttributes AccessorAttributes = MethodAttributes.HideBySig | MethodAttributes.SpecialName;

    private readonly ImmutableArray<DefinedProperty> _properties;

    public EmittedProperties(IEnumerable<PropertySymbol> properties) => _properties = [.. properties.Select(Define)];

    public ImmutableArray<EmittedField> Fields => [.. _properties.Select(static property => property.Field).OfType<EmittedField>()];

    /// <summary>
    /// Gets the properties to define. One that overrides another in an interface is left out, because .NET code uses it
    /// through that one.
    /// </summary>
    public ImmutableArray<EmittedProperty> Definitions => [.. _properties.Select(static property => property.Definition).OfType<EmittedProperty>()];

    public IEnumerable<EmittedMethod> AccessorMethods => GetAccessors().Select(static accessor => accessor.Method);

    public IEnumerable<EmittedMethod> GeneratedAccessorMethods => GetGeneratedAccessors().Select(static accessor => accessor.Method);

    public IEnumerable<KeyValuePair<BackingFieldSymbol, FieldDefinitionHandle>> GetBackingFields(MetadataLayout layout)
    {
        foreach (var property in _properties)
        {
            if (property.Field is { } field)
                yield return new(property.Symbol.BackingField, layout.GetHandle(field));
        }
    }

    /// <summary>
    /// Emits the bodies of the generated accessors. Those of the others are emitted with those of the functions.
    /// </summary>
    public IEnumerable<(EmittedMethod Method, int BodyOffset)> EmitBodies(MethodBodyContext context)
    {
        foreach (var (symbol, method) in GetGeneratedAccessors())
        {
            yield return (method, symbol == symbol.Property.Getter
                ? MethodBodyEmitter.EmitGetter(context, symbol.Property)
                : MethodBodyEmitter.EmitSetter(context, symbol.Property));
        }
    }

    private IEnumerable<(AccessorSymbol Symbol, EmittedMethod Method)> GetGeneratedAccessors()
        => GetAccessors().Where(static accessor => accessor.Symbol.IsGenerated);

    public IEnumerable<(AccessorSymbol Symbol, EmittedMethod Method)> GetAccessors()
    {
        foreach (var (symbol, _, _, getter, setter) in _properties)
        {
            yield return (symbol.Getter, getter);
            if (setter is not null && symbol.Setter is { } setterSymbol)
                yield return (setterSymbol, setter);
        }
    }

    private static DefinedProperty Define(PropertySymbol property)
    {
        EmittedField? field = null;
        if (property.HasBackingField)
        {
            var attributes = FieldAttributes.Private;
            if (property.IsStatic)
                attributes |= FieldAttributes.Static;
            // Every field of a readonly struct is read-only, that of a 'var' included.
            if (property.BackingField.IsReadOnly || property.DeclaringType is StructSymbol { IsReadOnly: true })
                attributes |= FieldAttributes.InitOnly;
            field = new EmittedField(property.BackingField.Name, property.Type, attributes);
        }

        var getter = DefineAccessor(property.Getter);
        var setter = property.Setter is { } setterSymbol ? DefineAccessor(setterSymbol) : null;
        var definition = property.Getter.CalledThrough.IsEmpty ? new EmittedProperty(property.MetadataName, property.Getter.MetadataReturnType, getter, setter) : null;
        return new DefinedProperty(property, field, definition, getter, setter);
    }

    private static EmittedMethod DefineAccessor(AccessorSymbol accessor)
    {
        if (!accessor.CalledThrough.IsEmpty)
            return InheritanceAttributes.DefineOverrideInInterface(accessor);

        var attributes = VisibilityAttributes.Of(accessor) | InheritanceAttributes.Of(accessor) | AccessorAttributes;
        if (accessor.Property.IsStatic)
            attributes |= MethodAttributes.Static;
        return new EmittedMethod(accessor.MetadataName, attributes, EmittedParameter.Of(accessor), accessor.MetadataReturnType)
        {
            IsReadOnly = accessor is { EnclosingType: StructSymbol, IsMutating: false },
        };
    }

    /// <summary>A property with its definitions.</summary>
    /// <param name="Field"><see langword="null"/> for a computed property.</param>
    /// <param name="Definition"><see langword="null"/> for a property that overrides another in an interface.</param>
    private sealed record DefinedProperty(PropertySymbol Symbol, EmittedField? Field, EmittedProperty? Definition, EmittedMethod Getter, EmittedMethod? Setter);
}
