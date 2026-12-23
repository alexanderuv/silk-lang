using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of the properties of a class or struct, or of those at the top level, which are
/// static: for each its accessors and, if it has one, its private backing field.
/// </summary>
internal sealed class EmittedProperties
{
    /// <summary>The attributes of an accessor of an object or struct, beside its accessibility.</summary>
    public const MethodAttributes AccessorAttributes = MethodAttributes.HideBySig | MethodAttributes.SpecialName;

    private readonly ImmutableArray<DefinedProperty> _properties;

    /// <summary>
    /// Creates the definitions of <paramref name="properties"/>.
    /// </summary>
    public EmittedProperties(IEnumerable<PropertySymbol> properties) => _properties = [.. properties.Select(Define)];

    /// <summary>Gets the backing fields, in definition order.</summary>
    public ImmutableArray<EmittedField> Fields => [.. _properties.Select(static property => property.Field).OfType<EmittedField>()];

    /// <summary>Gets the properties, in definition order.</summary>
    public ImmutableArray<EmittedProperty> Definitions => [.. _properties.Select(static property => property.Definition)];

    /// <summary>Gets the accessors of every property, in definition order.</summary>
    public IEnumerable<EmittedMethod> AccessorMethods => GetAccessors().Select(static accessor => accessor.Method);

    /// <summary>Gets the accessors that the compiler generates, in definition order.</summary>
    public IEnumerable<EmittedMethod> GeneratedAccessorMethods => GetGeneratedAccessors().Select(static accessor => accessor.Method);

    /// <summary>
    /// Gets the accessors that the program writes, whose bodies are emitted with those of the functions.
    /// </summary>
    public IEnumerable<KeyValuePair<FunctionSymbol, EmittedMethod>> GetCustomAccessors()
        => GetAccessors()
            .Where(static accessor => !accessor.Symbol.IsGenerated)
            .Select(static accessor => KeyValuePair.Create<FunctionSymbol, EmittedMethod>(accessor.Symbol, accessor.Method));

    /// <summary>
    /// Gets what a call of each generated accessor invokes.
    /// </summary>
    /// <param name="layout">The layout, which has the type with the properties.</param>
    public IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
        => GetGeneratedAccessors().Select(accessor => KeyValuePair.Create<FunctionSymbol, CallTarget>(accessor.Symbol, layout.GetCallTarget(accessor.Method)));

    /// <summary>
    /// Gets the backing field of each property that has one.
    /// </summary>
    /// <param name="layout">The layout, which has the type with the properties.</param>
    public IEnumerable<KeyValuePair<BackingFieldSymbol, FieldDefinitionHandle>> GetBackingFields(MetadataLayout layout)
    {
        foreach (var property in _properties)
        {
            if (property.Field is { } field)
                yield return new(property.Symbol.BackingField, layout.GetHandle(field));
        }
    }

    /// <summary>
    /// Emits the bodies of the generated accessors.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <returns>Each method with the offset of its body in the IL stream.</returns>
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

    private IEnumerable<(AccessorSymbol Symbol, EmittedMethod Method)> GetAccessors()
    {
        foreach (var (symbol, _, definition) in _properties)
        {
            yield return (symbol.Getter, definition.Getter);
            if (symbol.Setter is { } setter && definition.Setter is { } method)
                yield return (setter, method);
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

        var definition = new EmittedProperty(
            property.Name, property.Type, DefineAccessor(property.Getter), property.Setter is { } setter ? DefineAccessor(setter) : null);
        return new DefinedProperty(property, field, definition);
    }

    private static EmittedMethod DefineAccessor(AccessorSymbol accessor)
    {
        var attributes = VisibilityAttributes.Of(accessor) | AccessorAttributes;
        if (accessor.Property.IsStatic)
            attributes |= MethodAttributes.Static;
        return new EmittedMethod(accessor.Name, attributes, EmittedParameter.Of(accessor), accessor.ReturnType)
        {
            IsReadOnly = accessor is { EnclosingType: StructSymbol, IsMutating: false },
        };
    }

    /// <summary>
    /// A property with its definitions, of which a computed one has no field.
    /// </summary>
    private sealed record DefinedProperty(PropertySymbol Symbol, EmittedField? Field, EmittedProperty Definition);
}
