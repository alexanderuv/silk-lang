using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The handles of all definitions of a module, given before any IL is written, so that a method body can refer to any
/// of them. <see cref="Write"/> must add the rows in the same order.
/// </summary>
internal sealed class MetadataLayout
{
    private readonly ImmutableArray<EmittedType> _types;
    private readonly Dictionary<EmittedType, TypeDefinitionHandle> _typeHandles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<EmittedField, FieldDefinitionHandle> _fieldHandles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<EmittedMethod, MethodDefinitionHandle> _methodHandles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<EmittedMethod, ParameterHandle> _firstParameters = new(ReferenceEqualityComparer.Instance);

    // Where the lists of each type start. An empty list starts where the next member of that kind would be.
    private readonly Dictionary<EmittedType, (FieldDefinitionHandle Fields, MethodDefinitionHandle Methods)> _memberLists = new(ReferenceEqualityComparer.Instance);

    private MetadataLayout(ImmutableArray<EmittedType> types)
    {
        _types = types;

        // Rows are numbered from 1, and <Module> is the first type.
        var nextType = 2;
        var nextField = 1;
        var nextMethod = 1;
        var nextParameter = 1;
        foreach (var type in types)
        {
            _typeHandles.Add(type, MetadataTokens.TypeDefinitionHandle(nextType++));
            _memberLists.Add(type, (MetadataTokens.FieldDefinitionHandle(nextField), MetadataTokens.MethodDefinitionHandle(nextMethod)));

            foreach (var field in type.Fields)
                _fieldHandles.Add(field, MetadataTokens.FieldDefinitionHandle(nextField++));

            foreach (var method in type.Methods)
            {
                _methodHandles.Add(method, MetadataTokens.MethodDefinitionHandle(nextMethod++));
                _firstParameters.Add(method, MetadataTokens.ParameterHandle(nextParameter));
                nextParameter += method.Parameters.Length + (method.HasReturnRow ? 1 : 0);
            }
        }
    }

    public static MetadataLayout Create(ImmutableArray<EmittedType> types) => new(types);

    public TypeDefinitionHandle GetHandle(EmittedType type) => _typeHandles[type];

    public FieldDefinitionHandle GetHandle(EmittedField field) => _fieldHandles[field];

    public MethodDefinitionHandle GetHandle(EmittedMethod method) => _methodHandles[method];

    /// <summary>
    /// Gets the first parameter row of a method, which may be that of what it returns. For a method without any, it is
    /// the next row.
    /// </summary>
    public ParameterHandle GetFirstParameter(EmittedMethod method) => _firstParameters[method];

    public CallTarget GetCreationTarget(EmittedMethod constructor)
        => new(GetHandle(constructor), constructor.Parameters.Length, ReturnsValue: true);

    public CallTarget GetCallTarget(EmittedMethod method)
        => new(
            GetHandle(method),
            method.Parameters.Length + (method.Attributes.HasFlag(MethodAttributes.Static) ? 0 : 1),
            TypeMapper.ReturnsValue(method.ReturnType));

    /// <summary>Adds the rows of all definitions, and those that belong to them.</summary>
    /// <param name="metadata">The builder, which must not have any of these rows yet.</param>
    /// <param name="references">What the rows refer to.</param>
    /// <param name="interfaces">
    /// The interfaces of a type in the order of their rows, and whether the source lists each. They can contain types
    /// of the module, so they are known only once those have handles.
    /// </param>
    /// <param name="bodyOffset">Where the body of a method is in the IL stream, or -1 for a method without one.</param>
    public void Write(
        MetadataBuilder metadata,
        MetadataReferences references,
        Func<EmittedType, IEnumerable<(EntityHandle Type, bool IsListed)>> interfaces,
        Func<EmittedMethod, int> bodyOffset)
    {
        if (metadata.GetRowCount(TableIndex.TypeDef) != 0
            || metadata.GetRowCount(TableIndex.Field) != 0
            || metadata.GetRowCount(TableIndex.MethodDef) != 0
            || metadata.GetRowCount(TableIndex.Param) != 0)
        {
            throw new InvalidOperationException("The layout numbers definitions from the first row, so the builder must have none yet.");
        }

        // Other languages and reflection skip the first type, so without the module type they would not see the first
        // one of the program.
        metadata.AddTypeDefinition(
            attributes: default,
            @namespace: default,
            name: metadata.GetOrAddString("<Module>"),
            baseType: default,
            fieldList: MetadataTokens.FieldDefinitionHandle(1),
            methodList: MetadataTokens.MethodDefinitionHandle(1));

        foreach (var type in _types)
        {
            var (fieldList, methodList) = _memberLists[type];
            var handle = metadata.AddTypeDefinition(
                type.Attributes,
                @namespace: type.Namespace.Length == 0 ? default : metadata.GetOrAddString(type.Namespace),
                name: metadata.GetOrAddString(type.Name),
                type.BaseType is { } baseType ? references.GetType(baseType) : default,
                fieldList,
                methodList);
            Debug.Assert(handle == GetHandle(type), "Types are added in layout order.");

            // A [Nullable] of its own would be for the type arguments of a base type, which none can have yet.
            var context = type.NullableContext;
            if (context is { } value)
                references.MarkNullableContext(handle, value);

            foreach (var field in type.Fields)
                WriteField(metadata, references, field, context);

            // ECMA-335 also asks for the interfaces of a type to be sorted, but no reader needs that, and the order of
            // the source would be lost.
            foreach (var (@interface, isListed) in interfaces(type))
            {
                var row = metadata.AddInterfaceImplementation(handle, @interface);
                if (!isListed)
                    references.Mark(row, references.GetCompilerGeneratedConstructor());
            }

            WriteProperties(metadata, references, type, context);
        }

        foreach (var type in _types)
        {
            var context = type.NullableContext;
            foreach (var method in type.Methods)
                WriteMethod(metadata, references, method, bodyOffset(method), context);
        }
    }

    private void WriteField(MetadataBuilder metadata, MetadataReferences references, EmittedField field, byte? context)
    {
        var signature = new BlobBuilder();
        references.Encode(new BlobEncoder(signature).Field().Type(), field.Type);

        var handle = metadata.AddFieldDefinition(
            field.Attributes,
            metadata.GetOrAddString(field.Name),
            metadata.GetOrAddBlob(signature));
        Debug.Assert(handle == GetHandle(field), "Fields are added in layout order.");
        references.MarkNullable(handle, field.Annotation, context);
    }

    private void WriteProperties(MetadataBuilder metadata, MetadataReferences references, EmittedType type, byte? context)
    {
        for (var i = 0; i < type.Properties.Length; i++)
        {
            var property = type.Properties[i];
            var signature = new BlobBuilder();
            new BlobEncoder(signature)
                .PropertySignature(isInstanceProperty: !property.Getter.Attributes.HasFlag(MethodAttributes.Static))
                .Parameters(0, returnType => references.EncodeReturn(returnType, property.Type), static _ => { });

            var handle = metadata.AddProperty(PropertyAttributes.None, metadata.GetOrAddString(property.Name), metadata.GetOrAddBlob(signature));
            if (i == 0)
                metadata.AddPropertyMap(GetHandle(type), handle);

            references.MarkNullable(handle, property.Annotation, context);
            metadata.AddMethodSemantics(handle, MethodSemanticsAttributes.Getter, GetHandle(property.Getter));
            if (property.Setter is { } setter)
                metadata.AddMethodSemantics(handle, MethodSemanticsAttributes.Setter, GetHandle(setter));
        }
    }

    /// <summary>
    /// Adds a method after its parameters, so that other .NET languages see their names and defaults.
    /// <paramref name="typeContext"/> is what the type says about null.
    /// </summary>
    private void WriteMethod(MetadataBuilder metadata, MetadataReferences references, EmittedMethod method, int bodyOffset, byte? typeContext)
    {
        var parameters = method.Parameters;
        var context = method.NullableContext;
        var firstParameter = GetFirstParameter(method);
        if (method.HasReturnRow)
        {
            var returned = metadata.AddParameter(ParameterAttributes.None, name: default, sequenceNumber: 0);
            Debug.Assert(returned == firstParameter, "What a method returns comes before its parameters.");
            references.MarkNullable(returned, method.ReturnAnnotation, context);
        }

        for (var i = 0; i < parameters.Length; i++)
        {
            var constant = parameters[i].Constant;
            var attributes = parameters[i].ReferenceKind == ReferenceKind.In ? ParameterAttributes.In : ParameterAttributes.None;
            if (constant is not null)
                attributes |= ParameterAttributes.Optional | ParameterAttributes.HasDefault;
            var parameter = metadata.AddParameter(
                attributes,
                name: metadata.GetOrAddString(parameters[i].Name),
                sequenceNumber: i + 1);
            Debug.Assert(
                MetadataTokens.GetRowNumber(parameter) == MetadataTokens.GetRowNumber(firstParameter) + i + (method.HasReturnRow ? 1 : 0),
                "Parameters are added in layout order.");
            if (constant is not null)
                metadata.AddConstant(parameter, constant.BoxedValue);
            references.MarkNullable(parameter, parameters[i].Annotation, context);
        }

        var signature = new BlobBuilder();
        new BlobEncoder(signature)
            .MethodSignature(isInstanceMethod: !method.Attributes.HasFlag(MethodAttributes.Static))
            .Parameters(parameters.Length,
                returnType => references.EncodeReturn(returnType, method.ReturnType),
                parameterTypes =>
                {
                    foreach (var parameter in parameters)
                    {
                        // The modifier tells an 'in' parameter from a 'ref' one, also where only the signature is
                        // compared.
                        var encoder = parameterTypes.AddParameter();
                        if (parameter.ReferenceKind == ReferenceKind.In)
                            encoder.CustomModifiers().AddModifier(references.GetInAttribute(), isOptional: false);
                        references.Encode(encoder.Type(isByRef: parameter.ReferenceKind != ReferenceKind.None), parameter.Type);
                    }
                });

        var handle = metadata.AddMethodDefinition(
            method.Attributes,
            MethodImplAttributes.IL | MethodImplAttributes.Managed,
            metadata.GetOrAddString(method.Name),
            metadata.GetOrAddBlob(signature),
            bodyOffset,
            parameterList: firstParameter);
        Debug.Assert(handle == GetHandle(method), "Methods are added in layout order.");
        if (context is { } value && value != typeContext)
            references.MarkNullableContext(handle, value);
    }
}
