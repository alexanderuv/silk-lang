using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Emits IL code from a bound program to produce a .NET assembly.
/// </summary>
/// <param name="program">The lowered program to emit.</param>
/// <param name="moduleName">The name of the assembly and its module.</param>
/// <param name="target">The target framework the assembly references and runs on.</param>
internal sealed class Emitter(BoundProgram program, string moduleName, TargetFramework target)
    : BoundTreeVisitor<object?>
{
    /// <summary>
    /// The largest number of strings <c>String.Concat</c> takes as separate arguments.
    /// </summary>
    internal const int MaxConcatArguments = 4;

    /// <summary>
    /// The suffix of the name of a function's stub that fills in its default values.
    /// </summary>
    internal const string DefaultStubSuffix = "$default";

    /// <summary>
    /// The number of parameters each <c>Int</c> mask of a <c>$default</c> stub covers.
    /// </summary>
    private const int ParametersPerMask = 32;

    /// <summary>
    /// The attributes of every emitted function. A <c>$default</c> stub shares them, so
    /// it has the accessibility of its function.
    /// </summary>
    private const MethodAttributes FunctionAttributes = MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig;

    /// <summary>
    /// The public key token of the framework assemblies (the ECMA key), which every target shares.
    /// </summary>
    private static readonly byte[] FrameworkPublicKeyToken = [0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a];

    /// <summary>
    /// The value blob of a custom attribute without arguments: the prolog and a count of
    /// zero named arguments.
    /// </summary>
    private static readonly byte[] AttributeValueWithoutArguments = [0x01, 0x00, 0x00, 0x00];

    private readonly BoundProgram _program = program;
    private readonly string _moduleName = moduleName;
    private readonly TargetFramework _target = target;
    private readonly DiagnosticBag _diagnostics = new();

    private readonly MetadataBuilder _metadata = new();

    // The IL stream, which holds the bodies of all methods
    private readonly MethodBodyStreamEncoder _methodBodies = new(new BlobBuilder());

    // IL for the method currently being emitted, which tracks its stack depth (a jump
    // out of an expression pops the values enclosing expressions left below it), the
    // types of its locals by slot, and the slot of each of its variables
    private StackTrackingEncoder? _methodBody;
    private readonly List<TypeSymbol> _locals = [];
    private readonly Dictionary<VariableSymbol, int> _localSlots = new();

    // Where break and continue go for each loop being emitted, and the stack depth
    // at the loop, which a jump from inside an expression must restore.
    private readonly Dictionary<LoopTarget, (LabelHandle Break, LabelHandle Continue, int StackDepth)> _loops = new();

    // References to external types and methods
    private AssemblyReferenceHandle _systemRuntimeRef;
    private AssemblyReferenceHandle _systemConsoleRef;
    private TypeReferenceHandle _consoleTypeRef;
    private TypeReferenceHandle _stringTypeRef;
    private TypeReferenceHandle _objectTypeRef;

    // Method handles for user-defined functions, and for the $default stub of each
    // function with defaults
    private readonly Dictionary<FunctionSymbol, MethodDefinitionHandle> _methodHandles = new();
    private readonly Dictionary<FunctionSymbol, MethodDefinitionHandle> _defaultStubHandles = new();

    // The constructor of [CompilerGenerated], referenced on first use
    private MemberReferenceHandle _compilerGeneratedConstructor;

    // TypeRef and MemberRef rows for external types and methods, created on first use
    private readonly Dictionary<(AssemblyReferenceHandle Assembly, string Namespace, string Name), TypeReferenceHandle> _typeReferences = new();
    private readonly Dictionary<(TypeReferenceHandle Parent, string Name, BlobHandle Signature), MemberReferenceHandle> _memberReferences = new();

    /// <summary>
    /// The IL of the method currently being emitted.
    /// </summary>
    private StackTrackingEncoder IL =>
        _methodBody ?? throw new UnreachableException("IL is only emitted inside a method body.");

    /// <summary>
    /// Emits the bound program to a .NET assembly at the specified path.
    /// </summary>
    /// <returns>The diagnostics generated during emission.</returns>
    public DiagnosticBag Emit(string outputPath)
    {
        if (_program.MainFunction is null)
        {
            // No main function, nothing to emit
            return _diagnostics;
        }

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

        // The MVID is a placeholder until the image is serialized; it is then
        // patched with an ID derived from the image's content.
        var mvid = _metadata.ReserveGuid();
        var moduleHandle = _metadata.AddModule(
            generation: 0,
            _metadata.GetOrAddString(_moduleName + ".dll"),
            mvid.Handle,
            encId: default,
            encBaseId: default);

        // The first TypeDef row is always the module type (ECMA-335 II.22.37); other
        // languages and reflection skip it, so without it Program would be hidden.
        _metadata.AddTypeDefinition(
            attributes: default,
            @namespace: default,
            name: _metadata.GetOrAddString("<Module>"),
            baseType: default,
            fieldList: MetadataTokens.FieldDefinitionHandle(1),
            methodList: MetadataTokens.MethodDefinitionHandle(1));

        // Define the Program class
        var programTypeHandle = _metadata.AddTypeDefinition(
            attributes: TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            @namespace: default,
            name: _metadata.GetOrAddString("Program"),
            baseType: _objectTypeRef,
            fieldList: MetadataTokens.FieldDefinitionHandle(1),
            methodList: MetadataTokens.MethodDefinitionHandle(1));

        // First pass: create method handles (for forward references). A function's
        // $default stub is the method right after it.
        var methodIndex = 1;
        foreach (var function in _program.Functions)
        {
            _methodHandles[function.Symbol] = MetadataTokens.MethodDefinitionHandle(methodIndex++);
            if (function.Symbol.HasDefaults)
                _defaultStubHandles[function.Symbol] = MetadataTokens.MethodDefinitionHandle(methodIndex++);
        }

        // Second pass: emit method bodies and definitions, in the same order
        MethodDefinitionHandle? entryPointHandle = null;

        foreach (var function in _program.Functions)
        {
            var handle = EmitMethod(function);
            Debug.Assert(handle == _methodHandles[function.Symbol], "Methods are defined in the order their handles were given.");
            if (function == _program.MainFunction)
            {
                entryPointHandle = handle;
            }

            if (function.Symbol.HasDefaults)
            {
                var stub = EmitDefaultStub(function);
                Debug.Assert(stub == _defaultStubHandles[function.Symbol], "A function's stub is defined right after it.");
            }
        }

        // Create the PE image
        var peHeaderBuilder = new PEHeaderBuilder(
            imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll);

        var peBuilder = new ManagedPEBuilder(
            header: peHeaderBuilder,
            metadataRootBuilder: new MetadataRootBuilder(_metadata),
            ilStream: _methodBodies.Builder,
            entryPoint: entryPointHandle ?? default,
            flags: CorFlags.ILOnly,
            deterministicIdProvider: ContentIdFromHash);

        // Write the PE to a blob; the content ID also sets the PE header timestamp
        var peBlob = new BlobBuilder();
        var contentId = peBuilder.Serialize(peBlob);
        new BlobWriter(mvid.Content).WriteGuid(contentId.Guid);

        // Write to file
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
        peBlob.WriteContentTo(fs);

        // Write runtimeconfig.json for dotnet execution
        WriteRuntimeConfig(outputPath);

        return _diagnostics;
    }

    /// <summary>
    /// Derives the module version ID and PE timestamp from a SHA-256 hash of the image,
    /// so the same input always produces the same bytes.
    /// </summary>
    private static BlobContentId ContentIdFromHash(IEnumerable<Blob> content)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var blob in content)
            hash.AppendData(blob.GetBytes());

        return BlobContentId.FromHash(hash.GetHashAndReset());
    }

    private void DefineAssemblyReferences()
    {
        // System.Runtime holds Object and String; System.Console holds Console
        _systemRuntimeRef = AddFrameworkAssemblyReference("System.Runtime");
        _systemConsoleRef = AddFrameworkAssemblyReference("System.Console");
    }

    /// <summary>
    /// Adds a reference to the framework assembly <paramref name="name"/> at the target's version.
    /// </summary>
    private AssemblyReferenceHandle AddFrameworkAssemblyReference(string name) =>
        _metadata.AddAssemblyReference(
            name: _metadata.GetOrAddString(name),
            version: _target.ReferenceAssemblyVersion,
            culture: default,
            publicKeyOrToken: _metadata.GetOrAddBlob(FrameworkPublicKeyToken),
            flags: default,
            hashValue: default);

    private void DefineTypeReferences()
    {
        _objectTypeRef = GetTypeReference(_systemRuntimeRef, "System", "Object");
        _consoleTypeRef = GetTypeReference(_systemConsoleRef, "System", "Console");
        _stringTypeRef = GetTypeReference(_systemRuntimeRef, "System", "String");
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
    /// MemberRef row on first use. Overloads are told apart by their signature blob,
    /// which the metadata builder deduplicates. A null <paramref name="returnType"/>
    /// means the method returns <c>void</c>.
    /// </summary>
    private CallTarget GetMethodReference(
        TypeReferenceHandle parent,
        string name,
        Action<SignatureTypeEncoder>? returnType,
        Action<ParametersEncoder> parameters,
        int parameterCount)
    {
        var signature = new BlobBuilder();
        new BlobEncoder(signature)
            .MethodSignature()
            .Parameters(parameterCount,
                encoder =>
                {
                    if (returnType is null)
                        encoder.Void();
                    else
                        returnType(encoder.Type());
                },
                parameters);
        var signatureHandle = _metadata.GetOrAddBlob(signature);

        var cacheKey = (parent, name, signatureHandle);
        if (!_memberReferences.TryGetValue(cacheKey, out var handle))
        {
            handle = _metadata.AddMemberReference(parent, _metadata.GetOrAddString(name), signatureHandle);
            _memberReferences[cacheKey] = handle;
        }

        return new CallTarget(handle, parameterCount, ReturnsValue: returnType is not null);
    }

    /// <summary>
    /// Emits <paramref name="function"/>. A parameter whose default is a constant is
    /// optional in metadata and carries that constant, so C# callers can omit it.
    /// </summary>
    private MethodDefinitionHandle EmitMethod(BoundFunction function)
        => AddMethod(
            function.Symbol.Name,
            [.. function.Parameters.Select((parameter, i) => new EmittedParameter(parameter.Name, parameter.Type, function.Defaults[i]?.ConstantValue))],
            function.Symbol.ReturnType,
            () => EmitBlockStatement(function.Body));

    /// <summary>
    /// Emits <c>F$default</c> for a function <c>F</c> with defaults: it takes <c>F</c>'s
    /// parameters and then one <c>Int</c> mask per 32 parameters, where bit <c>i % 32</c>
    /// of mask <c>i / 32</c> is set when parameter <c>i</c> was omitted. It computes the
    /// default of each omitted parameter, in parameter order, into that parameter, and
    /// then calls <c>F</c>. Callers that omit an argument pass the type's zero value for it.
    /// </summary>
    private MethodDefinitionHandle EmitDefaultStub(BoundFunction function)
    {
        var symbol = function.Symbol;
        var count = function.Parameters.Count;
        List<EmittedParameter> parameters = [.. function.Parameters.Select(static parameter => new EmittedParameter(parameter.Name, parameter.Type))];
        for (var mask = 0; mask < MaskCount(count); mask++)
            parameters.Add(new EmittedParameter($"$mask{mask}", TypeSymbol.Int));

        var handle = AddMethod(symbol.Name + DefaultStubSuffix, parameters, symbol.ReturnType, () =>
        {
            for (var i = 0; i < count; i++)
            {
                if (function.Defaults[i] is not { } value)
                    continue;

                var given = IL.DefineLabel();
                IL.LoadArgument(count + i / ParametersPerMask);
                IL.LoadConstantI4(MaskBit(i));
                IL.OpCode(ILOpCode.And);
                IL.Branch(ILOpCode.Brfalse, given);
                Visit(value);
                IL.StoreArgument(i);
                IL.MarkLabel(given);
            }

            for (var i = 0; i < count; i++)
                IL.LoadArgument(i);
            IL.Call(new CallTarget(_methodHandles[symbol], count, TypeMapper.ReturnsValue(symbol.ReturnType)));
            IL.OpCode(ILOpCode.Ret);
        });

        _metadata.AddCustomAttribute(handle, GetCompilerGeneratedConstructor(), _metadata.GetOrAddBlob(AttributeValueWithoutArguments));
        return handle;
    }

    /// <summary>
    /// The number of <c>Int</c> masks a <c>$default</c> stub takes for <paramref name="parameterCount"/> parameters.
    /// </summary>
    private static int MaskCount(int parameterCount) => (parameterCount + ParametersPerMask - 1) / ParametersPerMask;

    /// <summary>
    /// The bit that marks parameter <paramref name="ordinal"/> as omitted, within its mask.
    /// </summary>
    private static int MaskBit(int ordinal) => 1 << (ordinal % ParametersPerMask);

    /// <summary>
    /// Returns the constructor of <c>System.Runtime.CompilerServices.CompilerGeneratedAttribute</c>,
    /// adding its MemberRef row on first use.
    /// </summary>
    private MemberReferenceHandle GetCompilerGeneratedConstructor()
    {
        if (_compilerGeneratedConstructor.IsNil)
        {
            var type = GetTypeReference(_systemRuntimeRef, "System.Runtime.CompilerServices", "CompilerGeneratedAttribute");
            var signature = new BlobBuilder();
            new BlobEncoder(signature)
                .MethodSignature(isInstanceMethod: true)
                .Parameters(0, static returnType => returnType.Void(), static _ => { });
            _compilerGeneratedConstructor = _metadata.AddMemberReference(
                type, _metadata.GetOrAddString(".ctor"), _metadata.GetOrAddBlob(signature));
        }

        return _compilerGeneratedConstructor;
    }

    /// <summary>
    /// Adds a static method named <paramref name="name"/> to the program type, with a
    /// body written by <paramref name="emitBody"/>, and its Param rows, so parameter
    /// names and constant defaults are visible to other .NET languages.
    /// </summary>
    private MethodDefinitionHandle AddMethod(
        string name,
        IReadOnlyList<EmittedParameter> parameters,
        TypeSymbol returnType,
        Action emitBody)
    {
        // Build method signature
        var signatureBuilder = new BlobBuilder();
        new BlobEncoder(signatureBuilder)
            .MethodSignature()
            .Parameters(parameters.Count,
                returnTypeEncoder => TypeMapper.EncodeReturn(returnTypeEncoder, returnType),
                parametersEncoder =>
                {
                    foreach (var parameter in parameters)
                        TypeMapper.Encode(parametersEncoder.AddParameter().Type(), parameter.Type);
                });

        // Emit IL. Locals get their slots as their declarations are emitted.
        _methodBody = new StackTrackingEncoder(TypeMapper.ReturnsValue(returnType));
        _locals.Clear();
        _localSlots.Clear();
        _loops.Clear();

        emitBody();

        // Build locals signature, ordered by local index
        StandaloneSignatureHandle localsSignature = default;
        if (_locals.Count > 0)
        {
            var localsSigBuilder = new BlobBuilder();
            var localsEncoder = new BlobEncoder(localsSigBuilder).LocalVariableSignature(_locals.Count);

            foreach (var type in _locals)
                TypeMapper.Encode(localsEncoder.AddVariable().Type(), type);

            localsSignature = _metadata.AddStandaloneSignature(_metadata.GetOrAddBlob(localsSigBuilder));
        }

        // Encode method body
        var bodyOffset = IL.AddMethodBody(_methodBodies, localsSignature);

        // Add Param rows so parameter names are visible to other .NET languages.
        // A method's parameter list starts at the next Param row; rows for each
        // method are contiguous because methods are emitted in definition order.
        var firstParameter = MetadataTokens.ParameterHandle(_metadata.GetRowCount(TableIndex.Param) + 1);
        for (var i = 0; i < parameters.Count; i++)
        {
            var constant = parameters[i].Constant;
            var parameter = _metadata.AddParameter(
                attributes: constant is null ? ParameterAttributes.None : ParameterAttributes.Optional | ParameterAttributes.HasDefault,
                name: _metadata.GetOrAddString(parameters[i].Name),
                sequenceNumber: i + 1);
            if (constant is not null)
                _metadata.AddConstant(parameter, constant);
        }

        // Add method definition
        var methodHandle = _metadata.AddMethodDefinition(
            attributes: FunctionAttributes,
            implAttributes: MethodImplAttributes.IL | MethodImplAttributes.Managed,
            name: _metadata.GetOrAddString(name),
            signature: _metadata.GetOrAddBlob(signatureBuilder),
            bodyOffset: bodyOffset,
            parameterList: firstParameter);

        return methodHandle;
    }

    /// <summary>
    /// Emits <c>return</c>. The values enclosing expressions left on the stack are
    /// dropped first, since <c>ret</c> requires a stack holding only the return value.
    /// </summary>
    private void EmitReturn(BoundReturnExpression ret)
    {
        for (var below = IL.Depth; below > 0; below--)
            IL.OpCode(ILOpCode.Pop);

        if (ret.Value is not null)
            Visit(ret.Value);

        IL.OpCode(ILOpCode.Ret);
    }

    /// <summary>
    /// Emits <c>break</c> or <c>continue</c>, dropping the values that expressions
    /// inside the loop left on the stack.
    /// </summary>
    private void EmitJump(LoopTarget target, bool isBreak)
    {
        var loop = _loops[target];
        for (var above = IL.Depth - loop.StackDepth; above > 0; above--)
            IL.OpCode(ILOpCode.Pop);

        IL.Branch(ILOpCode.Br, isBreak ? loop.Break : loop.Continue);
    }

    /// <summary>
    /// Defines the exit and continue labels of a loop for the jumps in its body.
    /// </summary>
    private (LabelHandle Break, LabelHandle Continue) DefineLoopLabels(LoopTarget target)
    {
        var labels = (Break: IL.DefineLabel(), Continue: IL.DefineLabel());
        _loops[target] = (labels.Break, labels.Continue, IL.Depth);
        return labels;
    }

    /// <summary>
    /// Gives <paramref name="variable"/> the next IL slot of the current method.
    /// Every declaration gets its own slot, so locals of sibling blocks never share one.
    /// </summary>
    private void DeclareLocal(VariableSymbol variable)
    {
        _localSlots.Add(variable, _locals.Count);
        _locals.Add(variable.Type);
    }

    /// <summary>
    /// The IL slot <see cref="DeclareLocal"/> gave <paramref name="variable"/> in the current method.
    /// </summary>
    private int SlotOf(VariableSymbol variable) => _localSlots[variable];

    // ---- Visitor: one method per bound node type ----

    /// <inheritdoc/>
    protected internal override object? VisitBlockStatement(BoundBlockStatement node)
    {
        EmitBlockStatement(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitExpressionStatement(BoundExpressionStatement node)
    {
        if (node.Expression is BoundIncrementExpression increment)
        {
            EmitIncrement(increment, valueUsed: false);
            return null;
        }

        Visit(node.Expression);
        if (node.Expression.Type.HasValue)
            IL.OpCode(ILOpCode.Pop);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitVariableDeclaration(BoundVariableDeclaration node)
    {
        DeclareLocal(node.Variable);
        if (node.Initializer is not null)
        {
            Visit(node.Initializer);
            IL.StoreLocal(SlotOf(node.Variable));
        }

        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitAssignmentStatement(BoundAssignmentStatement node)
    {
        Visit(node.Value);
        IL.StoreLocal(SlotOf(node.Variable));
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitWhileStatement(BoundWhileStatement node)
    {
        EmitWhile(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitDoWhileStatement(BoundDoWhileStatement node)
    {
        EmitDoWhile(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitUnreachableStatement(BoundUnreachableStatement node)
    {
        // An instruction for branches and fall-throughs to land on; it never runs.
        IL.OpCode(ILOpCode.Ldnull);
        IL.OpCode(ILOpCode.Throw);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitLiteralExpression(BoundLiteralExpression node)
    {
        EmitLiteral(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitVariableExpression(BoundVariableExpression node)
    {
        IL.LoadLocal(SlotOf(node.Variable));
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitParameterExpression(BoundParameterExpression node)
    {
        // Functions are static, so argument 0 is the first parameter.
        IL.LoadArgument(node.Parameter.Ordinal);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitCallExpression(BoundCallExpression node)
    {
        EmitCall(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitUnaryExpression(BoundUnaryExpression node)
    {
        EmitUnary(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitBinaryExpression(BoundBinaryExpression node)
    {
        EmitBinary(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitIncrementExpression(BoundIncrementExpression node)
    {
        EmitIncrement(node, valueUsed: true);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitConversionExpression(BoundConversionExpression node)
    {
        Visit(node.Operand);
        EmitNumericConversion(node.Operand.Type, node.Type);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitIfExpression(BoundIfExpression node)
    {
        EmitIf(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitBlockExpression(BoundBlockExpression node)
    {
        EmitBlockExpression(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitReturnExpression(BoundReturnExpression node)
    {
        EmitReturn(node);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitBreakExpression(BoundBreakExpression node)
    {
        EmitJump(node.Target, isBreak: true);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitContinueExpression(BoundContinueExpression node)
    {
        EmitJump(node.Target, isBreak: false);
        return null;
    }

    /// <summary>
    /// Never called: the pipeline does not reach the emitter when binding reported errors.
    /// </summary>
    protected internal override object? VisitErrorExpression(BoundErrorExpression node)
        => throw new UnreachableException("Cannot emit an expression that failed to bind.");

    // ---- Nodes the lowerer rewrites, which never reach the emitter ----

    /// <summary>Never called: the lowerer rewrites <c>for</c> over a range.</summary>
    protected internal override object? VisitForRangeStatement(BoundForRangeStatement node)
        => throw NotLowered(node);

    /// <summary>Never called: the lowerer rewrites <c>when</c>.</summary>
    protected internal override object? VisitWhenExpression(BoundWhenExpression node)
        => throw NotLowered(node);

    /// <summary>Never called: the lowerer rewrites <c>when</c>.</summary>
    protected internal override object? VisitWhenEntry(BoundWhenEntry node)
        => throw NotLowered(node);

    /// <summary>Never called: the lowerer rewrites range tests.</summary>
    protected internal override object? VisitRangeTestExpression(BoundRangeTestExpression node)
        => throw NotLowered(node);

    /// <summary>Never called: the lowerer rewrites string templates.</summary>
    protected internal override object? VisitStringTemplateExpression(BoundStringTemplateExpression node)
        => throw NotLowered(node);

    private static UnreachableException NotLowered(BoundNode node)
        => new($"'{node.GetType().Name}' is not expected after lowering.");

    private void EmitBlockStatement(BoundBlockStatement block)
    {
        foreach (var statement in block.Statements)
        {
            Visit(statement);
        }
    }

    /// <summary>
    /// Emits <c>if</c>: the condition branches to the else branch (or past the then
    /// branch) when false. As an expression, both branches leave their value on the
    /// stack at the join point.
    /// </summary>
    private void EmitIf(BoundIfExpression ifExpression)
    {
        var elseLabel = IL.DefineLabel();
        var end = IL.DefineLabel();

        EmitBranch(ifExpression.Condition, jumpIfTrue: false, elseLabel);
        Visit(ifExpression.Then);

        if (ifExpression.Else is null)
        {
            IL.MarkLabel(elseLabel);
            return;
        }

        // A then branch that never completes needs no jump over the else branch.
        if (ifExpression.Then.Type != TypeSymbol.Nothing)
            IL.Branch(ILOpCode.Br, end);
        IL.MarkLabel(elseLabel);
        Visit(ifExpression.Else);
        IL.MarkLabel(end);
    }

    private void EmitBlockExpression(BoundBlockExpression block)
    {
        foreach (var statement in block.Statements)
            Visit(statement);

        if (block.Value is not null)
            Visit(block.Value);
    }

    /// <summary>
    /// Emits <c>while</c>, testing the condition before each iteration.
    /// </summary>
    private void EmitWhile(BoundWhileStatement loop)
    {
        var (end, condition) = DefineLoopLabels(loop.Target);

        IL.MarkLabel(condition);
        EmitBranch(loop.Condition, jumpIfTrue: false, end);
        EmitBlockStatement(loop.Body);
        IL.Branch(ILOpCode.Br, condition);
        IL.MarkLabel(end);
    }

    /// <summary>
    /// Emits <c>do-while</c>: the body runs first and the condition, tested after
    /// it, branches back to the top.
    /// </summary>
    private void EmitDoWhile(BoundDoWhileStatement loop)
    {
        var top = IL.DefineLabel();
        var (end, condition) = DefineLoopLabels(loop.Target);

        IL.MarkLabel(top);
        EmitBlockStatement(loop.Body);
        IL.MarkLabel(condition);
        EmitBranch(loop.Condition, jumpIfTrue: true, top);
        IL.MarkLabel(end);
    }

    private void EmitUnary(BoundUnaryExpression unary)
    {
        Visit(unary.Operand);

        switch (unary.Operator.Kind)
        {
            case BoundUnaryOperatorKind.Identity:
                break;
            case BoundUnaryOperatorKind.Negation:
                IL.OpCode(ILOpCode.Neg);
                break;
            case BoundUnaryOperatorKind.LogicalNegation:
                EmitLogicalNegation();
                break;
            default:
                throw new UnreachableException($"Unknown unary operator '{unary.Operator.Kind}'.");
        }
    }

    /// <summary>
    /// Emits <c>++</c>/<c>--</c> on a local. When the value is used, the old value
    /// (postfix) or the new value (prefix) is left on the stack.
    /// </summary>
    private void EmitIncrement(BoundIncrementExpression increment, bool valueUsed)
    {
        var type = increment.Variable.Type;

        IL.LoadLocal(SlotOf(increment.Variable));
        if (valueUsed && !increment.IsPrefix)
            IL.OpCode(ILOpCode.Dup);

        EmitOne(type);
        IL.OpCode(increment.Operator.Kind == BoundUnaryOperatorKind.Increment ? ILOpCode.Add : ILOpCode.Sub);
        EmitWrapToType(type);

        if (valueUsed && increment.IsPrefix)
            IL.OpCode(ILOpCode.Dup);
        IL.StoreLocal(SlotOf(increment.Variable));
    }

    /// <summary>
    /// Converts the value of numeric type <paramref name="from"/> on top of the stack to
    /// numeric type <paramref name="to"/>. The binder only inserts exact conversions:
    /// widenings, and promotions of 8- and 16-bit integers (and <c>Char</c>) to <c>Int</c>,
    /// which need no code because those values are already int32 on the stack.
    /// </summary>
    private void EmitNumericConversion(TypeSymbol from, TypeSymbol to)
    {
        // Char is an unsigned 16-bit code unit.
        var fromUnsigned = from.NumericKind == NumericKind.UnsignedInteger || from == TypeSymbol.Char;

        if (to.NumericKind == NumericKind.FloatingPoint)
        {
            // conv.r.un reads the integer as unsigned before converting.
            if (fromUnsigned && from.BitWidth >= 32)
                IL.OpCode(ILOpCode.Conv_r_un);
            IL.OpCode(to.BitWidth == 32 ? ILOpCode.Conv_r4 : ILOpCode.Conv_r8);
        }
        else if (to.BitWidth == 64 && from.BitWidth < 64)
        {
            IL.OpCode(fromUnsigned ? ILOpCode.Conv_u8 : ILOpCode.Conv_i8);
        }
    }

    /// <summary>
    /// Pushes the value 1 in the stack representation of numeric type <paramref name="type"/>.
    /// </summary>
    private void EmitOne(TypeSymbol type)
    {
        switch (type.NumericKind, type.BitWidth)
        {
            case (NumericKind.FloatingPoint, 32):
                IL.LoadConstantR4(1);
                break;
            case (NumericKind.FloatingPoint, _):
                IL.LoadConstantR8(1);
                break;
            case (_, 64):
                IL.LoadConstantI8(1);
                break;
            default:
                IL.LoadConstantI4(1);
                break;
        }
    }

    /// <summary>
    /// Truncates the 32-bit result of arithmetic on an 8- or 16-bit integer back
    /// to that type, so the value wraps around like the type itself.
    /// </summary>
    private void EmitWrapToType(TypeSymbol type)
    {
        if (!type.IsNarrowInteger)
            return;

        var signed = type.NumericKind == NumericKind.SignedInteger;
        IL.OpCode((type.BitWidth, signed) switch
        {
            (8, true) => ILOpCode.Conv_i1,
            (8, false) => ILOpCode.Conv_u1,
            (16, true) => ILOpCode.Conv_i2,
            _ => ILOpCode.Conv_u2,
        });
    }

    private void EmitBinary(BoundBinaryExpression binary)
    {
        var kind = binary.Operator.Kind;
        if (kind is BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr)
        {
            EmitShortCircuit(binary);
            return;
        }

        if (kind == BoundBinaryOperatorKind.StringConcatenation)
        {
            EmitConcatenation(Concatenation.Operands(binary));
            return;
        }

        Visit(binary.Left);
        Visit(binary.Right);

        // Unsigned operands use the .un forms. For floating-point operands, <= and >=
        // are emitted as "not (unordered or >)" so that comparisons with NaN are false.
        var operandType = binary.Operator.LeftType;
        var unsigned = operandType.NumericKind == NumericKind.UnsignedInteger;
        var unordered = unsigned || operandType.NumericKind == NumericKind.FloatingPoint;

        switch (kind)
        {
            // Arithmetic is unchecked: integer overflow wraps around.
            case BoundBinaryOperatorKind.Addition:
                IL.OpCode(ILOpCode.Add);
                break;
            case BoundBinaryOperatorKind.Subtraction:
                IL.OpCode(ILOpCode.Sub);
                break;
            case BoundBinaryOperatorKind.Multiplication:
                IL.OpCode(ILOpCode.Mul);
                break;
            case BoundBinaryOperatorKind.Division:
                IL.OpCode(unsigned ? ILOpCode.Div_un : ILOpCode.Div);
                break;
            case BoundBinaryOperatorKind.Remainder:
                IL.OpCode(unsigned ? ILOpCode.Rem_un : ILOpCode.Rem);
                break;

            case BoundBinaryOperatorKind.LessThan:
                IL.OpCode(unsigned ? ILOpCode.Clt_un : ILOpCode.Clt);
                break;
            case BoundBinaryOperatorKind.GreaterThan:
                IL.OpCode(unsigned ? ILOpCode.Cgt_un : ILOpCode.Cgt);
                break;
            case BoundBinaryOperatorKind.LessThanOrEqual:
                IL.OpCode(unordered ? ILOpCode.Cgt_un : ILOpCode.Cgt);
                EmitLogicalNegation();
                break;
            case BoundBinaryOperatorKind.GreaterThanOrEqual:
                IL.OpCode(unordered ? ILOpCode.Clt_un : ILOpCode.Clt);
                EmitLogicalNegation();
                break;

            case BoundBinaryOperatorKind.Equal:
                IL.OpCode(ILOpCode.Ceq);
                break;
            case BoundBinaryOperatorKind.NotEqual:
                IL.OpCode(ILOpCode.Ceq);
                EmitLogicalNegation();
                break;
            case BoundBinaryOperatorKind.StringConcatenation:
                throw new UnreachableException("Concatenation is emitted by EmitConcatenation.");

            case BoundBinaryOperatorKind.StringEqual:
                IL.Call(GetStringComparison("op_Equality"));
                break;
            case BoundBinaryOperatorKind.StringNotEqual:
                IL.Call(GetStringComparison("op_Inequality"));
                break;

            default:
                throw new UnreachableException($"Unknown binary operator '{kind}'.");
        }
    }

    /// <summary>
    /// Emits <c>&amp;&amp;</c> or <c>||</c>: when the left operand alone decides the
    /// result, the right operand is skipped and that result is pushed instead.
    /// </summary>
    private void EmitShortCircuit(BoundBinaryExpression binary)
    {
        var isAnd = binary.Operator.Kind == BoundBinaryOperatorKind.LogicalAnd;
        var decided = IL.DefineLabel();
        var end = IL.DefineLabel();

        EmitBranch(binary.Left, jumpIfTrue: !isAnd, decided);
        Visit(binary.Right);
        IL.Branch(ILOpCode.Br, end);
        IL.MarkLabel(decided);
        IL.LoadConstantI4(isAnd ? 0 : 1);
        IL.MarkLabel(end);
    }

    /// <summary>
    /// Emits <paramref name="condition"/> and a branch to <paramref name="target"/> taken
    /// when the condition is <paramref name="jumpIfTrue"/>. Comparisons of integers branch
    /// on the comparison itself, <c>!</c>, <c>&amp;&amp;</c> and <c>||</c> branch on their
    /// operands, and a constant either always or never branches, so no <c>Bool</c> is
    /// pushed for them. Any other condition is pushed and tested.
    /// </summary>
    private void EmitBranch(BoundExpression condition, bool jumpIfTrue, LabelHandle target)
    {
        switch (condition)
        {
            case BoundLiteralExpression { Value: bool value }:
                if (value == jumpIfTrue)
                    IL.Branch(ILOpCode.Br, target);
                return;

            case BoundUnaryExpression { Operator.Kind: BoundUnaryOperatorKind.LogicalNegation } not:
                EmitBranch(not.Operand, !jumpIfTrue, target);
                return;

            case BoundBlockExpression { Value: not null } block:
                foreach (var statement in block.Statements)
                    Visit(statement);
                EmitBranch(block.Value, jumpIfTrue, target);
                return;

            case BoundBinaryExpression { Operator.Kind: BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr } binary:
            {
                // `a && b` jumps when false as soon as either is false, and when true
                // only if both are; `a || b` is the mirror image.
                var isAnd = binary.Operator.Kind == BoundBinaryOperatorKind.LogicalAnd;
                if (jumpIfTrue != isAnd)
                {
                    EmitBranch(binary.Left, jumpIfTrue, target);
                    EmitBranch(binary.Right, jumpIfTrue, target);
                    return;
                }

                var skip = IL.DefineLabel();
                EmitBranch(binary.Left, !jumpIfTrue, skip);
                EmitBranch(binary.Right, jumpIfTrue, target);
                IL.MarkLabel(skip);
                return;
            }

            case BoundBinaryExpression binary when ComparisonBranch(binary, jumpIfTrue) is { } branch:
                Visit(binary.Left);
                Visit(binary.Right);
                IL.Branch(branch, target);
                return;

            default:
                Visit(condition);
                IL.Branch(jumpIfTrue ? ILOpCode.Brtrue : ILOpCode.Brfalse, target);
                return;
        }
    }

    /// <summary>
    /// The branch that compares the operands of <paramref name="binary"/> and jumps
    /// when the comparison is <paramref name="jumpIfTrue"/>, or <see langword="null"/>
    /// if it is not a comparison of integers (or of <c>Char</c> or <c>Bool</c> values).
    /// Floating-point comparisons are left out: with NaN, a comparison and its
    /// opposite can both be false, so a branch can't be negated by flipping it.
    /// </summary>
    private static ILOpCode? ComparisonBranch(BoundBinaryExpression binary, bool jumpIfTrue)
    {
        var operandType = binary.Operator.LeftType;
        if (operandType.NumericKind == NumericKind.FloatingPoint)
            return null;

        var unsigned = operandType.NumericKind == NumericKind.UnsignedInteger;
        return (binary.Operator.Kind, jumpIfTrue) switch
        {
            (BoundBinaryOperatorKind.LessThan, true) or (BoundBinaryOperatorKind.GreaterThanOrEqual, false) => unsigned ? ILOpCode.Blt_un : ILOpCode.Blt,
            (BoundBinaryOperatorKind.LessThanOrEqual, true) or (BoundBinaryOperatorKind.GreaterThan, false) => unsigned ? ILOpCode.Ble_un : ILOpCode.Ble,
            (BoundBinaryOperatorKind.GreaterThan, true) or (BoundBinaryOperatorKind.LessThanOrEqual, false) => unsigned ? ILOpCode.Bgt_un : ILOpCode.Bgt,
            (BoundBinaryOperatorKind.GreaterThanOrEqual, true) or (BoundBinaryOperatorKind.LessThan, false) => unsigned ? ILOpCode.Bge_un : ILOpCode.Bge,
            (BoundBinaryOperatorKind.Equal, true) or (BoundBinaryOperatorKind.NotEqual, false) => ILOpCode.Beq,
            (BoundBinaryOperatorKind.NotEqual, true) or (BoundBinaryOperatorKind.Equal, false) => ILOpCode.Bne_un,
            _ => null,
        };
    }

    /// <summary>
    /// Negates the Bool on top of the stack.
    /// </summary>
    private void EmitLogicalNegation()
    {
        IL.LoadConstantI4(0);
        IL.OpCode(ILOpCode.Ceq);
    }

    /// <summary>
    /// Emits the concatenation of the text of <paramref name="operands"/> with one call:
    /// <c>String.Concat</c> of up to four strings, or of an array of them.
    /// </summary>
    private void EmitConcatenation(IReadOnlyList<BoundExpression> operands)
    {
        if (operands.Count <= MaxConcatArguments)
        {
            for (var i = 0; i < operands.Count; i++)
            {
                Visit(operands[i]);
                EmitValueToString(operands[i].Type);
            }

            if (operands.Count == 0)
                IL.LoadString(_metadata.GetOrAddUserString(""));
            else if (operands.Count > 1)
                IL.Call(GetStringConcat(operands.Count));
            return;
        }

        IL.LoadConstantI4(operands.Count);
        IL.OpCode(ILOpCode.Newarr);
        IL.Token(_stringTypeRef);
        for (var i = 0; i < operands.Count; i++)
        {
            IL.OpCode(ILOpCode.Dup);
            IL.LoadConstantI4(i);
            Visit(operands[i]);
            EmitValueToString(operands[i].Type);
            IL.OpCode(ILOpCode.Stelem_ref);
        }

        IL.Call(GetMethodReference(_stringTypeRef, "Concat",
            type => type.String(),
            parameters => parameters.AddParameter().Type().SZArray().String(),
            parameterCount: 1));
    }

    private CallTarget GetStringConcat(int count) =>
        GetMethodReference(_stringTypeRef, "Concat",
            type => type.String(),
            parameters =>
            {
                for (var i = 0; i < count; i++)
                    parameters.AddParameter().Type().String();
            },
            parameterCount: count);

    private CallTarget GetStringComparison(string name) =>
        GetMethodReference(_stringTypeRef, name,
            type => type.Boolean(),
            parameters =>
            {
                parameters.AddParameter().Type().String();
                parameters.AddParameter().Type().String();
            },
            parameterCount: 2);

    private void EmitLiteral(BoundLiteralExpression literal)
    {
        switch (literal.Value)
        {
            // Integers up to 32 bits are pushed as int32, wider ones as int64; unsigned
            // values keep their bit pattern.
            case sbyte or byte or short or ushort or int:
                IL.LoadConstantI4(Convert.ToInt32(literal.Value));
                break;
            case uint value:
                IL.LoadConstantI4(unchecked((int)value));
                break;
            case long value:
                IL.LoadConstantI8(value);
                break;
            case ulong value:
                IL.LoadConstantI8(unchecked((long)value));
                break;
            case bool value:
                IL.LoadConstantI4(value ? 1 : 0);
                break;
            case char value:
                IL.LoadConstantI4(value);
                break;
            case float value:
                IL.LoadConstantR4(value);
                break;
            case double value:
                IL.LoadConstantR8(value);
                break;
            case string value:
                IL.LoadString(_metadata.GetOrAddUserString(value));
                break;
            default:
                throw new UnreachableException(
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
            Visit(argument);
            EmitValueToString(argument.Type);
            IL.Call(GetMethodReference(_consoleTypeRef, "WriteLine",
                returnType: null,
                parameters => parameters.AddParameter().Type().String(),
                parameterCount: 1));
            return;
        }

        if (call.Function.IsBuiltIn)
            throw new UnreachableException($"Unknown built-in function '{call.Function.Name}'.");

        if (!call.IsInParameterOrder)
            throw new UnreachableException($"A call to '{call.Function.Name}' with arguments out of parameter order is not expected after lowering.");

        var returnsValue = TypeMapper.ReturnsValue(call.Function.ReturnType);
        if (call.UsesDefaults)
        {
            EmitCallThroughDefaultStub(call, returnsValue);
            return;
        }

        for (var i = 0; i < call.Arguments.Count; i++)
            Visit(call.Arguments[i]);

        if (!_methodHandles.TryGetValue(call.Function, out var methodHandle))
            throw new UnreachableException($"No method definition for function '{call.Function.Name}'.");

        IL.Call(new CallTarget(methodHandle, call.Arguments.Count, returnsValue));
    }

    /// <summary>
    /// Emits a call that leaves parameters to their defaults: it passes, in parameter
    /// order, each argument where the call has one and the zero value of the parameter
    /// where it does not, then the masks that mark the parameters without an argument,
    /// and calls the function's <c>$default</c> stub.
    /// </summary>
    private void EmitCallThroughDefaultStub(BoundCallExpression call, bool returnsValue)
    {
        if (!_defaultStubHandles.TryGetValue(call.Function, out var stubHandle))
            throw new UnreachableException($"No '{DefaultStubSuffix}' stub for function '{call.Function.Name}'.");

        var parameters = call.Function.Parameters;
        var arguments = call.Arguments;
        var masks = new int[MaskCount(parameters.Count)];
        var next = 0;
        for (var i = 0; i < parameters.Count; i++)
        {
            // The arguments are in parameter order, so the next one fills this parameter or a later one.
            if (next < arguments.Count && (call.ParameterForArgument?[next] ?? next) == i)
            {
                Visit(arguments[next++]);
                continue;
            }

            EmitZeroValue(parameters[i].Type);
            masks[i / ParametersPerMask] |= MaskBit(i);
        }

        foreach (var mask in masks)
            IL.LoadConstantI4(mask);

        IL.Call(new CallTarget(stubHandle, parameters.Count + masks.Length, returnsValue));
    }

    /// <summary>
    /// Pushes the zero value of <paramref name="type"/>: <c>null</c> for a reference
    /// type, and all bits zero otherwise.
    /// </summary>
    private void EmitZeroValue(TypeSymbol type)
    {
        switch (type.SignatureCode)
        {
            case PrimitiveTypeCode.String:
                IL.OpCode(ILOpCode.Ldnull);
                break;
            case PrimitiveTypeCode.Int64 or PrimitiveTypeCode.UInt64:
                IL.LoadConstantI8(0);
                break;
            case PrimitiveTypeCode.Single:
                IL.LoadConstantR4(0);
                break;
            case PrimitiveTypeCode.Double:
                IL.LoadConstantR8(0);
                break;
            case PrimitiveTypeCode.Boolean or PrimitiveTypeCode.Char
                or PrimitiveTypeCode.SByte or PrimitiveTypeCode.Byte
                or PrimitiveTypeCode.Int16 or PrimitiveTypeCode.UInt16
                or PrimitiveTypeCode.Int32 or PrimitiveTypeCode.UInt32:
                IL.LoadConstantI4(0);
                break;
            default:
                throw new UnreachableException($"Type '{type.Name}' has no zero value to pass.");
        }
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
                var isTrue = IL.DefineLabel();
                var end = IL.DefineLabel();
                IL.Branch(ILOpCode.Brtrue, isTrue);
                IL.LoadString(_metadata.GetOrAddUserString("false"));
                IL.Branch(ILOpCode.Br, end);
                IL.MarkLabel(isTrue);
                IL.LoadString(_metadata.GetOrAddUserString("true"));
                IL.MarkLabel(end);
                break;
            }

            case ToStringConversion.InvariantCulture:
            {
                var cultureInfo = GetTypeReference(_systemRuntimeRef, "System.Globalization", "CultureInfo");
                var formatProvider = GetTypeReference(_systemRuntimeRef, "System", "IFormatProvider");
                var convert = GetTypeReference(_systemRuntimeRef, "System", "Convert");

                IL.Call(GetMethodReference(cultureInfo, "get_InvariantCulture",
                    type => type.Type(cultureInfo, isValueType: false),
                    parameters => { },
                    parameterCount: 0));
                IL.Call(GetMethodReference(convert, "ToString",
                    type => type.String(),
                    parameters =>
                    {
                        TypeMapper.Encode(parameters.AddParameter().Type(), type);
                        parameters.AddParameter().Type().Type(formatProvider, isValueType: false);
                    },
                    parameterCount: 2));
                break;
            }

            default:
                throw new UnreachableException($"Type '{type.Name}' has no conversion to String.");
        }
    }

    private void WriteRuntimeConfig(string dllPath)
    {
        var runtimeConfigPath = Path.ChangeExtension(dllPath, ".runtimeconfig.json");
        var content = $$"""
{
  "runtimeOptions": {
    "tfm": "{{_target.Moniker}}",
    "framework": {
      "name": "{{_target.RuntimeFrameworkName}}",
      "version": "{{_target.RuntimeFrameworkVersion}}"
    }
  }
}
""";
        File.WriteAllText(runtimeConfigPath, content);
    }
}
