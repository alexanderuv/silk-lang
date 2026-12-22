using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The definitions of a struct that the program declares. Beside those of every
/// <see cref="EmittedDeclaredType"/>, it has the constructor that copies it and the generated members
/// that compare it.
/// </summary>
internal sealed class EmittedStruct : EmittedDeclaredType
{
    private const MethodAttributes PrivateConstructorAttributes = ConstructorAttributes & ~MethodAttributes.MemberAccessMask | MethodAttributes.Private;
    private const MethodAttributes OverrideAttributes = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual;
    private const MethodAttributes OperatorAttributes = AccessorAttributes | MethodAttributes.Static;

    private readonly StructSymbol _symbol;

    // The constructor that Copy calls, if the struct has properties.
    private readonly EmittedMethod? _copyConstructor;
    private readonly EmittedMethod _equals;
    private readonly EmittedMethod _objectEquals;

    // Not generated if the program declares it.
    private readonly EmittedMethod? _getHashCode;
    private readonly EmittedMethod _equalityOperator;
    private readonly EmittedMethod _inequalityOperator;

    /// <summary>
    /// Creates the definitions of a struct.
    /// </summary>
    /// <param name="symbol">The struct.</param>
    /// <param name="constructor">Its primary constructor.</param>
    /// <param name="methods">
    /// The methods that the program declares, the <see cref="Lowering.GeneratedMethods"/>, and their
    /// stubs, whose bodies are emitted with those of the functions.
    /// </param>
    /// <param name="valueType"><c>System.ValueType</c>.</param>
    public EmittedStruct(StructSymbol symbol, BoundConstructor constructor, ImmutableArray<EmittedMethod> methods, EntityHandle valueType)
        : base(constructor)
    {
        _symbol = symbol;
        if (symbol.CopyConstructor is { } copyConstructor)
            _copyConstructor = DefineConstructor(EmittedParameter.Of(copyConstructor), PrivateConstructorAttributes);

        // It implements IEquatable<T>, by its name and signature.
        _equals = DefineMember(symbol.EqualsMethod, OverrideAttributes | MethodAttributes.NewSlot | MethodAttributes.Final, isInStruct: true);
        _objectEquals = DefineMember(symbol.ObjectEqualsMethod, OverrideAttributes, isInStruct: true);
        if (symbol.GetHashCodeMethod.IsGenerated)
            _getHashCode = DefineMember(symbol.GetHashCodeMethod, OverrideAttributes, isInStruct: true);
        ImmutableArray<EmittedParameter> operands = [new("left", symbol), new("right", symbol)];
        _equalityOperator = new EmittedMethod("op_Equality", OperatorAttributes, operands, TypeSymbol.Bool);
        _inequalityOperator = new EmittedMethod("op_Inequality", OperatorAttributes, operands, TypeSymbol.Bool);
        Type = DefineType(
            TypeAttributes.Public | TypeAttributes.SequentialLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            GetCopyConstructors(),
            [.. methods, .. GetComparisonMethods()],
            valueType);
    }

    /// <inheritdoc/>
    public override EmittedType Type { get; }

    /// <inheritdoc/>
    public override IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
    {
        foreach (var target in base.GetCallTargets(layout))
            yield return target;

        if (_symbol.CopyConstructor is { } copyConstructor && _copyConstructor is not null)
            yield return new(copyConstructor, layout.GetCreationTarget(_copyConstructor));

        yield return new(_symbol.EqualsMethod, layout.GetCallTarget(_equals));
        yield return new(_symbol.ObjectEqualsMethod, layout.GetCallTarget(_objectEquals));
        if (_getHashCode is not null)
            yield return new(_symbol.GetHashCodeMethod, layout.GetCallTarget(_getHashCode));
    }

    /// <inheritdoc/>
    public override IEnumerable<(EmittedMethod Method, int BodyOffset)> EmitBodies(MethodBodyContext context, MetadataLayout layout)
    {
        foreach (var body in base.EmitBodies(context, layout))
            yield return body;

        if (_symbol.CopyConstructor is { } copyConstructor && _copyConstructor is not null)
            yield return (_copyConstructor, MethodBodyEmitter.EmitCopyConstructor(context, copyConstructor));

        (TypeSymbol Type, FieldDefinitionHandle Field)[] properties = [.. _symbol.Properties.Select(property => (property.Type, context.BackingFields[property.BackingField]))];
        yield return (_equals, MethodBodyEmitter.EmitEquals(context, _symbol, properties));
        yield return (_objectEquals, MethodBodyEmitter.EmitEqualsWithObject(context, _symbol));
        if (_getHashCode is not null)
            yield return (_getHashCode, MethodBodyEmitter.EmitGetHashCode(context, _symbol, properties));
        yield return (_equalityOperator, MethodBodyEmitter.EmitEqualityOperator(context, _symbol, isEqual: true));
        yield return (_inequalityOperator, MethodBodyEmitter.EmitEqualityOperator(context, _symbol, isEqual: false));
    }

    /// <inheritdoc/>
    protected override IEnumerable<EmittedMethod> GetGeneratedMethods()
        => [.. GetDefaultMethods(), .. GetCopyConstructors(), .. GetGeneratedAccessorMethods(), .. GetComparisonMethods()];

    private IEnumerable<EmittedMethod> GetCopyConstructors() => _copyConstructor is null ? [] : [_copyConstructor];

    /// <summary>
    /// Gets the generated methods that compare the struct, in definition order.
    /// </summary>
    private IEnumerable<EmittedMethod> GetComparisonMethods()
    {
        yield return _equals;
        yield return _objectEquals;
        if (_getHashCode is not null)
            yield return _getHashCode;
        yield return _equalityOperator;
        yield return _inequalityOperator;
    }
}
