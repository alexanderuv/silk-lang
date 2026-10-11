using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Emits IL code from a bound program to produce a .NET assembly.
/// </summary>
public sealed class Emitter
{
    private readonly BoundProgram _program;
    private readonly string _moduleName;
    private readonly DiagnosticBag _diagnostics = new();

    private MetadataBuilder _metadata = null!;
    private BlobBuilder _ilBuilder = null!;
    private MethodBodyStreamEncoder _methodBodyStream;

    // IL for the method currently being emitted
    private InstructionEncoder _il;

    // References to external types and methods
    private AssemblyReferenceHandle _systemRuntimeRef;
    private AssemblyReferenceHandle _systemConsoleRef;
    private TypeReferenceHandle _consoleTypeRef;
    private TypeReferenceHandle _objectTypeRef;

    // Method handles for user-defined functions
    private readonly Dictionary<FunctionSymbol, MethodDefinitionHandle> _methodHandles = new();

    // TypeRef and MemberRef rows for external types and methods, created on first use
    private readonly Dictionary<(AssemblyReferenceHandle Assembly, string Namespace, string Name), TypeReferenceHandle> _typeReferences = new();
    private readonly Dictionary<(TypeReferenceHandle Parent, string Name, string Key), MemberReferenceHandle> _memberReferences = new();

    public Emitter(BoundProgram program, string moduleName)
    {
        _program = program;
        _moduleName = moduleName;
    }

    /// <summary>
    /// Emits the bound program to a .NET assembly at the specified path.
    /// </summary>
    /// <returns>The diagnostics generated during emission.</returns>
    public DiagnosticBag Emit(string outputPath)
    {
        if (_program.MainFunction == null)
        {
            // No main function, nothing to emit
            return _diagnostics;
        }

        _metadata = new MetadataBuilder();
        _ilBuilder = new BlobBuilder();
        _methodBodyStream = new MethodBodyStreamEncoder(_ilBuilder);

        // Define external references
        DefineAssemblyReferences();
        DefineTypeReferences();

        // Define the assembly and module
        var assemblyHandle = _metadata.AddAssembly(
            _metadata.GetOrAddString(_moduleName),
            version: new Version(1, 0, 0, 0),
            culture: default,
            publicKey: default,
            flags: default,
            hashAlgorithm: AssemblyHashAlgorithm.None);

        var moduleHandle = _metadata.AddModule(
            generation: 0,
            _metadata.GetOrAddString(_moduleName + ".dll"),
            _metadata.GetOrAddGuid(Guid.NewGuid()),
            encId: default,
            encBaseId: default);

        // Define the Program class
        var programTypeHandle = _metadata.AddTypeDefinition(
            attributes: TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            @namespace: default,
            name: _metadata.GetOrAddString("Program"),
            baseType: _objectTypeRef,
            fieldList: MetadataTokens.FieldDefinitionHandle(1),
            methodList: MetadataTokens.MethodDefinitionHandle(1));

        // First pass: create method handles (for forward references)
        var methodIndex = 1;
        foreach (var function in _program.Functions)
        {
            var handle = MetadataTokens.MethodDefinitionHandle(methodIndex++);
            _methodHandles[function.Symbol] = handle;
        }

        // Second pass: emit method bodies and definitions
        MethodDefinitionHandle? entryPointHandle = null;

        foreach (var function in _program.Functions)
        {
            var handle = EmitMethod(function);
            if (function.Symbol.Name == "Main")
            {
                entryPointHandle = handle;
            }
        }

        // Create the PE image
        var peHeaderBuilder = new PEHeaderBuilder(
            imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll);

        var peBuilder = new ManagedPEBuilder(
            header: peHeaderBuilder,
            metadataRootBuilder: new MetadataRootBuilder(_metadata),
            ilStream: _ilBuilder,
            entryPoint: entryPointHandle ?? default,
            flags: CorFlags.ILOnly);

        // Write the PE to a blob
        var peBlob = new BlobBuilder();
        peBuilder.Serialize(peBlob);

        // Write to file
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
        peBlob.WriteContentTo(fs);

        // Write runtimeconfig.json for dotnet execution
        WriteRuntimeConfig(outputPath);

        return _diagnostics;
    }

    private void DefineAssemblyReferences()
    {
        // Reference System.Runtime (for Object, Console.WriteLine)
        _systemRuntimeRef = _metadata.AddAssemblyReference(
            name: _metadata.GetOrAddString("System.Runtime"),
            version: new Version(10, 0, 0, 0),
            culture: default,
            publicKeyOrToken: _metadata.GetOrAddBlob(new byte[] { 0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a }),
            flags: default,
            hashValue: default);

        // Reference System.Console (for Console.WriteLine)
        _systemConsoleRef = _metadata.AddAssemblyReference(
            name: _metadata.GetOrAddString("System.Console"),
            version: new Version(10, 0, 0, 0),
            culture: default,
            publicKeyOrToken: _metadata.GetOrAddBlob(new byte[] { 0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a }),
            flags: default,
            hashValue: default);
    }

    private void DefineTypeReferences()
    {
        _objectTypeRef = GetTypeReference(_systemRuntimeRef, "System", "Object");
        _consoleTypeRef = GetTypeReference(_systemConsoleRef, "System", "Console");
    }

    /// <summary>
    /// Returns a cached reference to an external type, adding the TypeRef row on first use.
    /// </summary>
    private TypeReferenceHandle GetTypeReference(AssemblyReferenceHandle assembly, string @namespace, string name)
    {
        var cacheKey = (assembly, @namespace, name);
        if (_typeReferences.TryGetValue(cacheKey, out var handle))
            return handle;

        handle = _metadata.AddTypeReference(
            resolutionScope: assembly,
            @namespace: _metadata.GetOrAddString(@namespace),
            name: _metadata.GetOrAddString(name));
        _typeReferences[cacheKey] = handle;
        return handle;
    }

    /// <summary>
    /// Returns a cached reference to a static method on an external type, adding the
    /// MemberRef row on first use. <paramref name="key"/> distinguishes overloads.
    /// </summary>
    private MemberReferenceHandle GetMethodReference(
        TypeReferenceHandle parent,
        string name,
        Action<ReturnTypeEncoder> returnType,
        Action<ParametersEncoder> parameters,
        int parameterCount,
        string key)
    {
        var cacheKey = (parent, name, key);
        if (_memberReferences.TryGetValue(cacheKey, out var handle))
            return handle;

        var signature = new BlobBuilder();
        new BlobEncoder(signature)
            .MethodSignature()
            .Parameters(parameterCount, returnType, parameters);

        handle = _metadata.AddMemberReference(
            parent: parent,
            name: _metadata.GetOrAddString(name),
            signature: _metadata.GetOrAddBlob(signature));
        _memberReferences[cacheKey] = handle;
        return handle;
    }

    private MethodDefinitionHandle EmitMethod(BoundFunction function)
    {
        // Build method signature
        var signatureBuilder = new BlobBuilder();
        new BlobEncoder(signatureBuilder)
            .MethodSignature()
            .Parameters(function.Parameters.Count,
                returnType => TypeMapper.EncodeReturn(returnType, function.Symbol.ReturnType),
                parameters =>
                {
                    foreach (var param in function.Parameters)
                        TypeMapper.Encode(parameters.AddParameter().Type(), param.Type);
                });

        var locals = CollectLocals(function);

        // Emit IL. The control-flow builder resolves branch labels.
        _il = new InstructionEncoder(new BlobBuilder(), new ControlFlowBuilder());

        EmitBlockStatement(function.Body);

        // Unit functions may fall off the end; the binder guarantees that
        // non-Unit functions end in an explicit return.
        if (function.Body.Statements.Count == 0 || function.Body.Statements[^1] is not BoundReturnStatement)
        {
            _il.OpCode(ILOpCode.Ret);
        }

        // Build locals signature, ordered by local index
        StandaloneSignatureHandle localsSignature = default;
        if (locals.Count > 0)
        {
            var localsSigBuilder = new BlobBuilder();
            var localsEncoder = new BlobEncoder(localsSigBuilder).LocalVariableSignature(locals.Count);

            foreach (var local in locals)
                TypeMapper.Encode(localsEncoder.AddVariable().Type(), local.Type);

            localsSignature = _metadata.AddStandaloneSignature(_metadata.GetOrAddBlob(localsSigBuilder));
        }

        // Encode method body
        var bodyOffset = _methodBodyStream.AddMethodBody(
            _il,
            maxStack: MaxStackEstimator.Estimate(function.Body),
            localVariablesSignature: localsSignature,
            attributes: MethodBodyAttributes.InitLocals);

        // Add Param rows so parameter names are visible to other .NET languages.
        // A method's parameter list starts at the next Param row; rows for each
        // method are contiguous because methods are emitted in definition order.
        var firstParameter = MetadataTokens.ParameterHandle(_metadata.GetRowCount(TableIndex.Param) + 1);
        foreach (var param in function.Parameters)
        {
            _metadata.AddParameter(
                attributes: ParameterAttributes.None,
                name: _metadata.GetOrAddString(param.Name),
                sequenceNumber: param.Ordinal + 1);
        }

        // Add method definition
        var methodHandle = _metadata.AddMethodDefinition(
            attributes: MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
            implAttributes: MethodImplAttributes.IL | MethodImplAttributes.Managed,
            name: _metadata.GetOrAddString(function.Symbol.Name),
            signature: _metadata.GetOrAddBlob(signatureBuilder),
            bodyOffset: bodyOffset,
            parameterList: firstParameter);

        return methodHandle;
    }

    /// <summary>
    /// Assigns each local of <paramref name="function"/> its IL slot
    /// (<see cref="VariableSymbol.LocalIndex"/>) and returns them in slot order.
    /// </summary>
    private static List<VariableSymbol> CollectLocals(BoundFunction function)
    {
        var locals = new List<VariableSymbol>();
        foreach (var statement in function.Body.Statements)
        {
            if (statement is BoundVariableDeclaration varDecl)
            {
                varDecl.Variable.LocalIndex = locals.Count;
                locals.Add(varDecl.Variable);
            }
        }

        return locals;
    }

    private void EmitBlockStatement(BoundBlockStatement block)
    {
        foreach (var statement in block.Statements)
        {
            EmitStatement(statement);
        }
    }

    private void EmitStatement(BoundStatement statement)
    {
        switch (statement)
        {
            case BoundExpressionStatement exprStmt:
                EmitExpression(exprStmt.Expression);
                if (exprStmt.Expression.Type != TypeSymbol.Unit)
                    _il.OpCode(ILOpCode.Pop);
                break;
            case BoundVariableDeclaration varDecl:
                if (varDecl.Initializer != null)
                {
                    EmitExpression(varDecl.Initializer);
                    _il.StoreLocal(varDecl.Variable.LocalIndex);
                }
                break;
            case BoundReturnStatement ret:
                if (ret.Expression != null)
                    EmitExpression(ret.Expression);
                _il.OpCode(ILOpCode.Ret);
                break;
            default:
                throw new InvalidOperationException(
                    $"Cannot emit bound statement of kind '{statement.GetType().Name}'.");
        }
    }

    private void EmitExpression(BoundExpression expression)
    {
        switch (expression)
        {
            case BoundLiteralExpression literal:
                EmitLiteral(literal);
                break;
            case BoundVariableExpression variable:
                _il.LoadLocal(variable.Variable.LocalIndex);
                break;
            case BoundParameterExpression parameter:
                // Functions are static, so argument 0 is the first parameter.
                _il.LoadArgument(parameter.Parameter.Ordinal);
                break;
            case BoundCallExpression call:
                EmitCall(call);
                break;
            case BoundUnaryExpression unary:
                EmitUnary(unary);
                break;
            case BoundBinaryExpression binary:
                EmitBinary(binary);
                break;
            default:
                // Includes BoundErrorExpression: the pipeline must not reach the
                // emitter when binding reported errors.
                throw new InvalidOperationException(
                    $"Cannot emit bound expression of kind '{expression.GetType().Name}'.");
        }
    }

    private void EmitUnary(BoundUnaryExpression unary)
    {
        EmitExpression(unary.Operand);

        switch (unary.Operator.Kind)
        {
            case BoundUnaryOperatorKind.Identity:
                break;
            case BoundUnaryOperatorKind.Negation:
                _il.OpCode(ILOpCode.Neg);
                break;
            default:
                throw new InvalidOperationException($"Unknown unary operator '{unary.Operator.Kind}'.");
        }
    }

    private void EmitBinary(BoundBinaryExpression binary)
    {
        EmitExpression(binary.Left);
        EmitExpression(binary.Right);

        // Arithmetic is unchecked: integer overflow wraps around.
        var opCode = binary.Operator.Kind switch
        {
            BoundBinaryOperatorKind.Addition => ILOpCode.Add,
            BoundBinaryOperatorKind.Subtraction => ILOpCode.Sub,
            BoundBinaryOperatorKind.Multiplication => ILOpCode.Mul,
            BoundBinaryOperatorKind.Division => ILOpCode.Div,
            BoundBinaryOperatorKind.Remainder => ILOpCode.Rem,
            _ => throw new InvalidOperationException($"Unknown binary operator '{binary.Operator.Kind}'."),
        };
        _il.OpCode(opCode);
    }

    private void EmitLiteral(BoundLiteralExpression literal)
    {
        switch (literal.Value)
        {
            case int value:
                _il.LoadConstantI4(value);
                break;
            case bool value:
                _il.LoadConstantI4(value ? 1 : 0);
                break;
            case string value:
                _il.LoadString(_metadata.GetOrAddUserString(value));
                break;
            default:
                throw new InvalidOperationException(
                    $"Cannot emit a literal of type '{literal.Type.Name}'.");
        }
    }

    private void EmitCall(BoundCallExpression call)
    {
        if (call.Function == BuiltInFunctions.Print)
        {
            // Print(value) is Console.WriteLine(String) of the value's text, so it
            // agrees with every other value-to-string conversion.
            var argument = call.Arguments[0];
            EmitExpression(argument);
            EmitValueToString(argument.Type);
            _il.Call(GetMethodReference(_consoleTypeRef, "WriteLine",
                returnType => returnType.Void(),
                parameters => parameters.AddParameter().Type().String(),
                parameterCount: 1, key: "String"));
            return;
        }

        if (call.Function.IsBuiltIn)
            throw new InvalidOperationException($"Unknown built-in function '{call.Function.Name}'.");

        foreach (var arg in call.Arguments)
            EmitExpression(arg);

        if (!_methodHandles.TryGetValue(call.Function, out var methodHandle))
            throw new InvalidOperationException($"No method definition for function '{call.Function.Name}'.");

        _il.Call(methodHandle);
    }

    /// <summary>
    /// Converts the value of type <paramref name="type"/> on top of the stack to a
    /// <c>String</c>, as defined by the type's <see cref="TypeSymbol.ToStringConversion"/>.
    /// This is the only place values become text.
    /// </summary>
    private void EmitValueToString(TypeSymbol type)
    {
        switch (type.ToStringConversion)
        {
            case ToStringConversion.Identity:
                break;

            case ToStringConversion.BoolKeyword:
            {
                var isTrue = _il.DefineLabel();
                var end = _il.DefineLabel();
                _il.Branch(ILOpCode.Brtrue, isTrue);
                _il.LoadString(_metadata.GetOrAddUserString("false"));
                _il.Branch(ILOpCode.Br, end);
                _il.MarkLabel(isTrue);
                _il.LoadString(_metadata.GetOrAddUserString("true"));
                _il.MarkLabel(end);
                break;
            }

            case ToStringConversion.InvariantCulture:
            {
                var cultureInfo = GetTypeReference(_systemRuntimeRef, "System.Globalization", "CultureInfo");
                var formatProvider = GetTypeReference(_systemRuntimeRef, "System", "IFormatProvider");
                var convert = GetTypeReference(_systemRuntimeRef, "System", "Convert");

                _il.Call(GetMethodReference(cultureInfo, "get_InvariantCulture",
                    returnType => returnType.Type().Type(cultureInfo, isValueType: false),
                    parameters => { },
                    parameterCount: 0, key: ""));
                _il.Call(GetMethodReference(convert, "ToString",
                    returnType => returnType.Type().String(),
                    parameters =>
                    {
                        TypeMapper.Encode(parameters.AddParameter().Type(), type);
                        parameters.AddParameter().Type().Type(formatProvider, isValueType: false);
                    },
                    parameterCount: 2, key: type.Name + ",IFormatProvider"));
                break;
            }

            default:
                throw new InvalidOperationException($"Type '{type.Name}' has no conversion to String.");
        }
    }

    private void WriteRuntimeConfig(string dllPath)
    {
        var runtimeConfigPath = Path.ChangeExtension(dllPath, ".runtimeconfig.json");
        var content = """
{
  "runtimeOptions": {
    "tfm": "net10.0",
    "framework": {
      "name": "Microsoft.NETCore.App",
      "version": "10.0.0"
    }
  }
}
""";
        File.WriteAllText(runtimeConfigPath, content);
    }
}
