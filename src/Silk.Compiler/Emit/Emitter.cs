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

    // References to external types and methods
    private AssemblyReferenceHandle _systemRuntimeRef;
    private AssemblyReferenceHandle _systemConsoleRef;
    private TypeReferenceHandle _consoleTypeRef;
    private MemberReferenceHandle _consoleWriteLineStringRef;
    private MemberReferenceHandle _consoleWriteLineInt32Ref;
    private TypeReferenceHandle _objectTypeRef;

    // Method handles for user-defined functions
    private readonly Dictionary<FunctionSymbol, MethodDefinitionHandle> _methodHandles = new();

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
        DefineMemberReferences();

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
        // System.Object from System.Runtime
        _objectTypeRef = _metadata.AddTypeReference(
            resolutionScope: _systemRuntimeRef,
            @namespace: _metadata.GetOrAddString("System"),
            name: _metadata.GetOrAddString("Object"));

        // System.Console from System.Console
        _consoleTypeRef = _metadata.AddTypeReference(
            resolutionScope: _systemConsoleRef,
            @namespace: _metadata.GetOrAddString("System"),
            name: _metadata.GetOrAddString("Console"));
    }

    private void DefineMemberReferences()
    {
        // Console.WriteLine(string)
        var writeLineStringSig = new BlobBuilder();
        new BlobEncoder(writeLineStringSig)
            .MethodSignature()
            .Parameters(1,
                returnType => returnType.Void(),
                parameters => parameters.AddParameter().Type().String());

        _consoleWriteLineStringRef = _metadata.AddMemberReference(
            parent: _consoleTypeRef,
            name: _metadata.GetOrAddString("WriteLine"),
            signature: _metadata.GetOrAddBlob(writeLineStringSig));

        // Console.WriteLine(int)
        var writeLineInt32Sig = new BlobBuilder();
        new BlobEncoder(writeLineInt32Sig)
            .MethodSignature()
            .Parameters(1,
                returnType => returnType.Void(),
                parameters => parameters.AddParameter().Type().Int32());

        _consoleWriteLineInt32Ref = _metadata.AddMemberReference(
            parent: _consoleTypeRef,
            name: _metadata.GetOrAddString("WriteLine"),
            signature: _metadata.GetOrAddBlob(writeLineInt32Sig));
    }

    private MethodDefinitionHandle EmitMethod(BoundFunction function)
    {
        // Build method signature
        var signatureBuilder = new BlobBuilder();
        new BlobEncoder(signatureBuilder)
            .MethodSignature()
            .Parameters(function.Parameters.Count,
                returnType =>
                {
                    if (function.Symbol.ReturnType == TypeSymbol.Unit)
                        returnType.Void();
                    else if (function.Symbol.ReturnType == TypeSymbol.Int)
                        returnType.Type().Int32();
                    else if (function.Symbol.ReturnType == TypeSymbol.String)
                        returnType.Type().String();
                    else if (function.Symbol.ReturnType == TypeSymbol.Bool)
                        returnType.Type().Boolean();
                    else
                        returnType.Void();
                },
                parameters =>
                {
                    foreach (var param in function.Parameters)
                    {
                        var paramBuilder = parameters.AddParameter();
                        if (param.Type == TypeSymbol.Int)
                            paramBuilder.Type().Int32();
                        else if (param.Type == TypeSymbol.String)
                            paramBuilder.Type().String();
                        else if (param.Type == TypeSymbol.Bool)
                            paramBuilder.Type().Boolean();
                        else
                            paramBuilder.Type().Object();
                    }
                });

        // Collect local variables
        var locals = CollectLocals(function);

        // Emit IL
        var ilBytes = new BlobBuilder();
        var encoder = new InstructionEncoder(ilBytes);

        EmitBlockStatement(function.Body, encoder, locals);

        // Ensure ret is at the end
        encoder.OpCode(ILOpCode.Ret);

        // Build locals signature
        StandaloneSignatureHandle localsSignature = default;
        if (locals.Count > 0)
        {
            var localsSigBuilder = new BlobBuilder();
            var localsEncoder = new BlobEncoder(localsSigBuilder).LocalVariableSignature(locals.Count);

            // Sort by local index to emit in correct order
            foreach (var kv in locals.OrderBy(kvp => kvp.Value))
            {
                var local = kv.Key;
                var varEncoder = localsEncoder.AddVariable();
                if (local.Type == TypeSymbol.Int)
                    varEncoder.Type().Int32();
                else if (local.Type == TypeSymbol.String)
                    varEncoder.Type().String();
                else if (local.Type == TypeSymbol.Bool)
                    varEncoder.Type().Boolean();
                else
                    varEncoder.Type().Object();
            }

            localsSignature = _metadata.AddStandaloneSignature(_metadata.GetOrAddBlob(localsSigBuilder));
        }

        // Encode method body
        var bodyOffset = _methodBodyStream.AddMethodBody(
            encoder,
            maxStack: 8,
            localVariablesSignature: localsSignature,
            attributes: MethodBodyAttributes.InitLocals);

        // Add method definition
        var methodHandle = _metadata.AddMethodDefinition(
            attributes: MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
            implAttributes: MethodImplAttributes.IL | MethodImplAttributes.Managed,
            name: _metadata.GetOrAddString(function.Symbol.Name),
            signature: _metadata.GetOrAddBlob(signatureBuilder),
            bodyOffset: bodyOffset,
            parameterList: default);

        return methodHandle;
    }

    private Dictionary<VariableSymbol, int> CollectLocals(BoundFunction function)
    {
        var locals = new Dictionary<VariableSymbol, int>();
        CollectLocalsFromBlock(function.Body, locals);
        return locals;
    }

    private void CollectLocalsFromBlock(BoundBlockStatement block, Dictionary<VariableSymbol, int> locals)
    {
        foreach (var statement in block.Statements)
        {
            if (statement is BoundVariableDeclaration varDecl)
            {
                if (!locals.ContainsKey(varDecl.Variable))
                {
                    var index = locals.Count;
                    locals[varDecl.Variable] = index;
                    varDecl.Variable.LocalIndex = index;
                }
            }
        }
    }

    private void EmitBlockStatement(BoundBlockStatement block, InstructionEncoder encoder, Dictionary<VariableSymbol, int> locals)
    {
        foreach (var statement in block.Statements)
        {
            EmitStatement(statement, encoder, locals);
        }
    }

    private void EmitStatement(BoundStatement statement, InstructionEncoder encoder, Dictionary<VariableSymbol, int> locals)
    {
        switch (statement)
        {
            case BoundExpressionStatement exprStmt:
                EmitExpression(exprStmt.Expression, encoder, locals);
                // Pop result if not void
                if (exprStmt.Expression.Type != TypeSymbol.Unit)
                {
                    encoder.OpCode(ILOpCode.Pop);
                }
                break;
            case BoundVariableDeclaration varDecl:
                if (varDecl.Initializer != null)
                {
                    EmitExpression(varDecl.Initializer, encoder, locals);
                    EmitStoreLocal(encoder, varDecl.Variable.LocalIndex);
                }
                break;
            case BoundReturnStatement ret:
                if (ret.Expression != null)
                {
                    EmitExpression(ret.Expression, encoder, locals);
                }
                encoder.OpCode(ILOpCode.Ret);
                break;
        }
    }

    private void EmitExpression(BoundExpression expression, InstructionEncoder encoder, Dictionary<VariableSymbol, int> locals)
    {
        switch (expression)
        {
            case BoundLiteralExpression literal:
                EmitLiteral(literal, encoder);
                break;
            case BoundVariableExpression variable:
                EmitLoadLocal(encoder, variable.Variable.LocalIndex);
                break;
            case BoundCallExpression call:
                EmitCall(call, encoder, locals);
                break;
            case BoundErrorExpression:
                // Don't emit anything for error expressions
                break;
        }
    }

    private void EmitLiteral(BoundLiteralExpression literal, InstructionEncoder encoder)
    {
        if (literal.Type == TypeSymbol.Int)
        {
            var value = Convert.ToInt32(literal.Value);
            encoder.LoadConstantI4(value);
        }
        else if (literal.Type == TypeSymbol.String)
        {
            var value = literal.Value as string ?? "";
            var userStringHandle = _metadata.GetOrAddUserString(value);
            encoder.LoadString(userStringHandle);
        }
        else if (literal.Type == TypeSymbol.Bool)
        {
            var value = (bool)literal.Value;
            encoder.LoadConstantI4(value ? 1 : 0);
        }
    }

    private void EmitCall(BoundCallExpression call, InstructionEncoder encoder, Dictionary<VariableSymbol, int> locals)
    {
        // Emit arguments
        foreach (var arg in call.Arguments)
        {
            EmitExpression(arg, encoder, locals);
        }

        if (call.Function.IsBuiltIn)
        {
            // Handle built-in functions
            if (call.Function == BuiltInFunctions.Print)
            {
                // Determine which overload to use based on argument type
                if (call.Arguments.Count > 0)
                {
                    var argType = call.Arguments[0].Type;
                    if (argType == TypeSymbol.Int)
                    {
                        encoder.Call(_consoleWriteLineInt32Ref);
                    }
                    else
                    {
                        encoder.Call(_consoleWriteLineStringRef);
                    }
                }
                else
                {
                    encoder.Call(_consoleWriteLineStringRef);
                }
            }
        }
        else
        {
            // Call user-defined function
            if (_methodHandles.TryGetValue(call.Function, out var methodHandle))
            {
                encoder.Call(methodHandle);
            }
        }
    }

    private void EmitLoadLocal(InstructionEncoder encoder, int index)
    {
        switch (index)
        {
            case 0: encoder.OpCode(ILOpCode.Ldloc_0); break;
            case 1: encoder.OpCode(ILOpCode.Ldloc_1); break;
            case 2: encoder.OpCode(ILOpCode.Ldloc_2); break;
            case 3: encoder.OpCode(ILOpCode.Ldloc_3); break;
            default:
                if (index <= 255)
                {
                    encoder.OpCode(ILOpCode.Ldloc_s);
                    encoder.Token(index);
                }
                else
                {
                    encoder.OpCode(ILOpCode.Ldloc);
                    encoder.Token(index);
                }
                break;
        }
    }

    private void EmitStoreLocal(InstructionEncoder encoder, int index)
    {
        switch (index)
        {
            case 0: encoder.OpCode(ILOpCode.Stloc_0); break;
            case 1: encoder.OpCode(ILOpCode.Stloc_1); break;
            case 2: encoder.OpCode(ILOpCode.Stloc_2); break;
            case 3: encoder.OpCode(ILOpCode.Stloc_3); break;
            default:
                if (index <= 255)
                {
                    encoder.OpCode(ILOpCode.Stloc_s);
                    encoder.Token(index);
                }
                else
                {
                    encoder.OpCode(ILOpCode.Stloc);
                    encoder.Token(index);
                }
                break;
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
