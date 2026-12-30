using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>The definitions of a struct. Beside what every type has, it can copy and compare itself.</summary>
internal sealed class EmittedStruct : EmittedDeclaredType
{
    private const MethodAttributes OverrideAttributes = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual;
    private const MethodAttributes OperatorAttributes = MethodAttributes.Public | AccessorAttributes | MethodAttributes.Static;

    private readonly StructSymbol _symbol;

    // Null if no property can be replaced in a copy.
    private readonly EmittedMethod? _copyConstructor;
    private readonly EmittedMethod _equals;

    // Null if the program declares them.
    private readonly EmittedMethod? _objectEquals;
    private readonly EmittedMethod? _getHashCode;
    private readonly EmittedMethod _equalityOperator;
    private readonly EmittedMethod _inequalityOperator;

    public EmittedStruct(StructSymbol symbol, BoundDeclaredType type, ImmutableArray<EmittedMethod> methods, TypeSymbol valueType)
        : base(type)
    {
        _symbol = symbol;
        if (symbol.CopyConstructor is { } copyConstructor)
            _copyConstructor = DefineConstructor(EmittedParameter.Of(copyConstructor), MethodAttributes.Private);

        // It implements IEquatable<T>, by its name and signature.
        _equals = DefineMethod(symbol.EqualsMethod, OverrideAttributes | MethodAttributes.NewSlot | MethodAttributes.Final);
        if (symbol.ObjectEqualsMethod.IsGenerated)
            _objectEquals = DefineMethod(symbol.ObjectEqualsMethod, OverrideAttributes);
        if (symbol.GetHashCodeMethod.IsGenerated)
            _getHashCode = DefineMethod(symbol.GetHashCodeMethod, OverrideAttributes);
        ImmutableArray<EmittedParameter> operands = [new("left", symbol), new("right", symbol)];
        _equalityOperator = new EmittedMethod("op_Equality", OperatorAttributes, operands, TypeSymbol.Bool);
        _inequalityOperator = new EmittedMethod("op_Inequality", OperatorAttributes, operands, TypeSymbol.Bool);
        Type = DefineType(
            TypeAttributes.SequentialLayout | TypeAttributes.AnsiClass | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            GetCopyConstructors(),
            [.. methods, .. GetComparisonMethods()],
            valueType);
    }

    public override EmittedType Type { get; }

    public override IEnumerable<KeyValuePair<FunctionSymbol, CallTarget>> GetCallTargets(MetadataLayout layout)
    {
        foreach (var target in base.GetCallTargets(layout))
            yield return target;

        if (_symbol.CopyConstructor is { } copyConstructor && _copyConstructor is not null)
            yield return new(copyConstructor, layout.GetCreationTarget(_copyConstructor));

        yield return new(_symbol.EqualsMethod, layout.GetCallTarget(_equals));
        if (_objectEquals is not null)
            yield return new(_symbol.ObjectEqualsMethod, layout.GetCallTarget(_objectEquals));
        if (_getHashCode is not null)
            yield return new(_symbol.GetHashCodeMethod, layout.GetCallTarget(_getHashCode));
    }

    public override IEnumerable<(EmittedMethod Method, int BodyOffset)> EmitBodies(MethodBodyContext context)
    {
        foreach (var body in base.EmitBodies(context))
            yield return body;

        if (_symbol.CopyConstructor is { } copyConstructor && _copyConstructor is not null)
            yield return (_copyConstructor, MethodBodyEmitter.EmitCopyConstructor(context, copyConstructor));

        (TypeSymbol Type, FieldDefinitionHandle Field)[] properties = [.. _symbol.StoredProperties.Select(property => (property.Type, context.BackingFields[property.BackingField]))];
        yield return (_equals, _objectEquals is null
            ? MethodBodyEmitter.EmitEqualsByOverride(context, _symbol)
            : MethodBodyEmitter.EmitEquals(context, _symbol, properties));
        if (_objectEquals is not null)
            yield return (_objectEquals, MethodBodyEmitter.EmitEqualsWithObject(context, _symbol));
        if (_getHashCode is not null)
            yield return (_getHashCode, MethodBodyEmitter.EmitGetHashCode(context, _symbol, properties));
        yield return (_equalityOperator, MethodBodyEmitter.EmitEqualityOperator(context, _symbol, isEqual: true));
        yield return (_inequalityOperator, MethodBodyEmitter.EmitEqualityOperator(context, _symbol, isEqual: false));
    }

    protected override IEnumerable<EmittedMethod> GetGeneratedMethods()
        => [.. GetDefaultMethods(), .. GetCopyConstructors(), .. GetGeneratedAccessorMethods(), .. GetComparisonMethods()];

    private static EmittedMethod DefineMethod(FunctionSymbol method, MethodAttributes attributes)
        => new(method.Name, attributes, EmittedParameter.Of(method), method.ReturnType) { IsReadOnly = true };

    private IEnumerable<EmittedMethod> GetCopyConstructors() => _copyConstructor is null ? [] : [_copyConstructor];

    private IEnumerable<EmittedMethod> GetComparisonMethods()
    {
        yield return _equals;
        if (_objectEquals is not null)
            yield return _objectEquals;
        if (_getHashCode is not null)
            yield return _getHashCode;
        yield return _equalityOperator;
        yield return _inequalityOperator;
    }
}
