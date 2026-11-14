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
public sealed class Emitter : BoundTreeVisitor<object?>
{
    /// <summary>
    /// The largest number of strings <c>String.Concat</c> takes as separate arguments.
    /// </summary>
    internal const int MaxConcatArguments = 4;

    /// <summary>
    /// The public key token of the framework assemblies (the ECMA key), which every target shares.
    /// </summary>
    private static readonly byte[] FrameworkPublicKeyToken = [0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a];

    private readonly BoundProgram _program;
    private readonly string _moduleName;
    private readonly TargetFramework _target;
    private readonly DiagnosticBag _diagnostics = new();

    private MetadataBuilder _metadata = null!;
    private BlobBuilder _ilBuilder = null!;
    private MethodBodyStreamEncoder _methodBodyStream;

    // IL for the method currently being emitted, the types of its locals by slot,
    // and the slot of each of its variables
    private InstructionEncoder _il;
    private readonly List<TypeSymbol> _locals = new();
    private readonly Dictionary<VariableSymbol, int> _localSlots = new();

    // The number of values enclosing expressions have left on the evaluation stack
    // below the expression being emitted. A jump out of the expression pops them.
    private int _stackDepth;

    // Where break and continue go for each loop being emitted, and the stack depth
    // at the loop, which a jump from inside an expression must restore.
    private readonly Dictionary<LoopTarget, (LabelHandle Break, LabelHandle Continue, int StackDepth)> _loops = new();

    // References to external types and methods
    private AssemblyReferenceHandle _systemRuntimeRef;
    private AssemblyReferenceHandle _systemConsoleRef;
    private TypeReferenceHandle _consoleTypeRef;
    private TypeReferenceHandle _stringTypeRef;
    private TypeReferenceHandle _objectTypeRef;

    // Method handles for user-defined functions
    private readonly Dictionary<FunctionSymbol, MethodDefinitionHandle> _methodHandles = new();

    // TypeRef and MemberRef rows for external types and methods, created on first use
    private readonly Dictionary<(AssemblyReferenceHandle Assembly, string Namespace, string Name), TypeReferenceHandle> _typeReferences = new();
    private readonly Dictionary<(TypeReferenceHandle Parent, string Name, BlobHandle Signature), MemberReferenceHandle> _memberReferences = new();

    /// <summary>
    /// Creates an emitter that writes <paramref name="program"/> as an assembly named
    /// <paramref name="moduleName"/> for <paramref name="target"/>.
    /// </summary>
    public Emitter(BoundProgram program, string moduleName, TargetFramework target)
    {
        _program = program;
        _moduleName = moduleName;
        _target = target;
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

        // The MVID is a placeholder until the image is serialized; it is then
        // patched with an ID derived from the image's content.
        var mvid = _metadata.ReserveGuid();
        var moduleHandle = _metadata.AddModule(
            generation: 0,
            _metadata.GetOrAddString(_moduleName + ".dll"),
            mvid.Handle,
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
            if (function == _program.MainFunction)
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
    /// which the metadata builder deduplicates.
    /// </summary>
    private MemberReferenceHandle GetMethodReference(
        TypeReferenceHandle parent,
        string name,
        Action<ReturnTypeEncoder> returnType,
        Action<ParametersEncoder> parameters,
        int parameterCount)
    {
        var signature = new BlobBuilder();
        new BlobEncoder(signature)
            .MethodSignature()
            .Parameters(parameterCount, returnType, parameters);
        var signatureHandle = _metadata.GetOrAddBlob(signature);

        var cacheKey = (parent, name, signatureHandle);
        if (!_memberReferences.TryGetValue(cacheKey, out var handle))
        {
            handle = _metadata.AddMemberReference(parent, _metadata.GetOrAddString(name), signatureHandle);
            _memberReferences[cacheKey] = handle;
        }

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

        // Emit IL. The control-flow builder resolves branch labels. Locals get
        // their slots as their declarations are emitted.
        _il = new InstructionEncoder(new BlobBuilder(), new ControlFlowBuilder());
        _locals.Clear();
        _localSlots.Clear();
        _stackDepth = 0;
        _loops.Clear();

        EmitBlockStatement(function.Body);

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
    /// Emits <paramref name="expression"/> while <paramref name="valuesBelow"/> values of
    /// the enclosing expression wait on the stack beneath it.
    /// </summary>
    private void EmitExpressionAbove(int valuesBelow, BoundExpression expression)
    {
        _stackDepth += valuesBelow;
        Visit(expression);
        _stackDepth -= valuesBelow;
    }

    /// <summary>
    /// Emits <c>return</c>. The values enclosing expressions left on the stack are
    /// dropped first, since <c>ret</c> requires a stack holding only the return value.
    /// </summary>
    private void EmitReturn(BoundReturnExpression ret)
    {
        for (var i = 0; i < _stackDepth; i++)
            _il.OpCode(ILOpCode.Pop);

        if (ret.Value != null)
        {
            var depth = _stackDepth;
            _stackDepth = 0;
            Visit(ret.Value);
            _stackDepth = depth;
        }

        _il.OpCode(ILOpCode.Ret);
    }

    /// <summary>
    /// Emits <c>break</c> or <c>continue</c>, dropping the values that expressions
    /// inside the loop left on the stack.
    /// </summary>
    private void EmitJump(LoopTarget target, bool isBreak)
    {
        var loop = _loops[target];
        for (var i = loop.StackDepth; i < _stackDepth; i++)
            _il.OpCode(ILOpCode.Pop);

        _il.Branch(ILOpCode.Br, isBreak ? loop.Break : loop.Continue);
    }

    /// <summary>
    /// Defines the exit and continue labels of a loop for the jumps in its body.
    /// </summary>
    private (LabelHandle Break, LabelHandle Continue) DefineLoopLabels(LoopTarget target)
    {
        var labels = (Break: _il.DefineLabel(), Continue: _il.DefineLabel());
        _loops[target] = (labels.Break, labels.Continue, _stackDepth);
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
            _il.OpCode(ILOpCode.Pop);
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitVariableDeclaration(BoundVariableDeclaration node)
    {
        DeclareLocal(node.Variable);
        if (node.Initializer is not null)
        {
            Visit(node.Initializer);
            _il.StoreLocal(SlotOf(node.Variable));
        }

        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitAssignmentStatement(BoundAssignmentStatement node)
    {
        Visit(node.Value);
        _il.StoreLocal(SlotOf(node.Variable));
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
        _il.OpCode(ILOpCode.Ldnull);
        _il.OpCode(ILOpCode.Throw);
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
        _il.LoadLocal(SlotOf(node.Variable));
        return null;
    }

    /// <inheritdoc/>
    protected internal override object? VisitParameterExpression(BoundParameterExpression node)
    {
        // Functions are static, so argument 0 is the first parameter.
        _il.LoadArgument(node.Parameter.Ordinal);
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
        var elseLabel = _il.DefineLabel();
        var end = _il.DefineLabel();

        EmitBranch(ifExpression.Condition, jumpIfTrue: false, elseLabel);
        Visit(ifExpression.Then);

        if (ifExpression.Else is null)
        {
            _il.MarkLabel(elseLabel);
            return;
        }

        // A then branch that never completes needs no jump over the else branch.
        if (ifExpression.Then.Type != TypeSymbol.Nothing)
            _il.Branch(ILOpCode.Br, end);
        _il.MarkLabel(elseLabel);
        Visit(ifExpression.Else);
        _il.MarkLabel(end);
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

        _il.MarkLabel(condition);
        EmitBranch(loop.Condition, jumpIfTrue: false, end);
        EmitBlockStatement(loop.Body);
        _il.Branch(ILOpCode.Br, condition);
        _il.MarkLabel(end);
    }

    /// <summary>
    /// Emits <c>do-while</c>: the body runs first and the condition, tested after
    /// it, branches back to the top.
    /// </summary>
    private void EmitDoWhile(BoundDoWhileStatement loop)
    {
        var top = _il.DefineLabel();
        var (end, condition) = DefineLoopLabels(loop.Target);

        _il.MarkLabel(top);
        EmitBlockStatement(loop.Body);
        _il.MarkLabel(condition);
        EmitBranch(loop.Condition, jumpIfTrue: true, top);
        _il.MarkLabel(end);
    }

    private void EmitUnary(BoundUnaryExpression unary)
    {
        Visit(unary.Operand);

        switch (unary.Operator.Kind)
        {
            case BoundUnaryOperatorKind.Identity:
                break;
            case BoundUnaryOperatorKind.Negation:
                _il.OpCode(ILOpCode.Neg);
                break;
            case BoundUnaryOperatorKind.LogicalNegation:
                EmitLogicalNegation();
                break;
            default:
                throw new InvalidOperationException($"Unknown unary operator '{unary.Operator.Kind}'.");
        }
    }

    /// <summary>
    /// Emits <c>++</c>/<c>--</c> on a local. When the value is used, the old value
    /// (postfix) or the new value (prefix) is left on the stack.
    /// </summary>
    private void EmitIncrement(BoundIncrementExpression increment, bool valueUsed)
    {
        var type = increment.Variable.Type;

        _il.LoadLocal(SlotOf(increment.Variable));
        if (valueUsed && !increment.IsPrefix)
            _il.OpCode(ILOpCode.Dup);

        EmitOne(type);
        _il.OpCode(increment.Operator.Kind == BoundUnaryOperatorKind.Increment ? ILOpCode.Add : ILOpCode.Sub);
        EmitWrapToType(type);

        if (valueUsed && increment.IsPrefix)
            _il.OpCode(ILOpCode.Dup);
        _il.StoreLocal(SlotOf(increment.Variable));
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
                _il.OpCode(ILOpCode.Conv_r_un);
            _il.OpCode(to.BitWidth == 32 ? ILOpCode.Conv_r4 : ILOpCode.Conv_r8);
        }
        else if (to.BitWidth == 64 && from.BitWidth < 64)
        {
            _il.OpCode(fromUnsigned ? ILOpCode.Conv_u8 : ILOpCode.Conv_i8);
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
                _il.LoadConstantR4(1);
                break;
            case (NumericKind.FloatingPoint, _):
                _il.LoadConstantR8(1);
                break;
            case (_, 64):
                _il.LoadConstantI8(1);
                break;
            default:
                _il.LoadConstantI4(1);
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
        _il.OpCode((type.BitWidth, signed) switch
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
        EmitExpressionAbove(1, binary.Right);

        // Unsigned operands use the .un forms. For floating-point operands, <= and >=
        // are emitted as "not (unordered or >)" so that comparisons with NaN are false.
        var operandType = binary.Operator.LeftType;
        var unsigned = operandType.NumericKind == NumericKind.UnsignedInteger;
        var unordered = unsigned || operandType.NumericKind == NumericKind.FloatingPoint;

        switch (kind)
        {
            // Arithmetic is unchecked: integer overflow wraps around.
            case BoundBinaryOperatorKind.Addition:
                _il.OpCode(ILOpCode.Add);
                break;
            case BoundBinaryOperatorKind.Subtraction:
                _il.OpCode(ILOpCode.Sub);
                break;
            case BoundBinaryOperatorKind.Multiplication:
                _il.OpCode(ILOpCode.Mul);
                break;
            case BoundBinaryOperatorKind.Division:
                _il.OpCode(unsigned ? ILOpCode.Div_un : ILOpCode.Div);
                break;
            case BoundBinaryOperatorKind.Remainder:
                _il.OpCode(unsigned ? ILOpCode.Rem_un : ILOpCode.Rem);
                break;

            case BoundBinaryOperatorKind.LessThan:
                _il.OpCode(unsigned ? ILOpCode.Clt_un : ILOpCode.Clt);
                break;
            case BoundBinaryOperatorKind.GreaterThan:
                _il.OpCode(unsigned ? ILOpCode.Cgt_un : ILOpCode.Cgt);
                break;
            case BoundBinaryOperatorKind.LessThanOrEqual:
                _il.OpCode(unordered ? ILOpCode.Cgt_un : ILOpCode.Cgt);
                EmitLogicalNegation();
                break;
            case BoundBinaryOperatorKind.GreaterThanOrEqual:
                _il.OpCode(unordered ? ILOpCode.Clt_un : ILOpCode.Clt);
                EmitLogicalNegation();
                break;

            case BoundBinaryOperatorKind.Equal:
                _il.OpCode(ILOpCode.Ceq);
                break;
            case BoundBinaryOperatorKind.NotEqual:
                _il.OpCode(ILOpCode.Ceq);
                EmitLogicalNegation();
                break;
            case BoundBinaryOperatorKind.StringConcatenation:
                throw new UnreachableException("Concatenation is emitted by EmitConcatenation.");

            case BoundBinaryOperatorKind.StringEqual:
                _il.Call(GetStringComparison("op_Equality"));
                break;
            case BoundBinaryOperatorKind.StringNotEqual:
                _il.Call(GetStringComparison("op_Inequality"));
                break;

            default:
                throw new InvalidOperationException($"Unknown binary operator '{kind}'.");
        }
    }

    /// <summary>
    /// Emits <c>&amp;&amp;</c> or <c>||</c>: when the left operand alone decides the
    /// result, the right operand is skipped and that result is pushed instead.
    /// </summary>
    private void EmitShortCircuit(BoundBinaryExpression binary)
    {
        var isAnd = binary.Operator.Kind == BoundBinaryOperatorKind.LogicalAnd;
        var decided = _il.DefineLabel();
        var end = _il.DefineLabel();

        EmitBranch(binary.Left, jumpIfTrue: !isAnd, decided);
        Visit(binary.Right);
        _il.Branch(ILOpCode.Br, end);
        _il.MarkLabel(decided);
        _il.LoadConstantI4(isAnd ? 0 : 1);
        _il.MarkLabel(end);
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
                    _il.Branch(ILOpCode.Br, target);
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

                var skip = _il.DefineLabel();
                EmitBranch(binary.Left, !jumpIfTrue, skip);
                EmitBranch(binary.Right, jumpIfTrue, target);
                _il.MarkLabel(skip);
                return;
            }

            case BoundBinaryExpression binary when ComparisonBranch(binary, jumpIfTrue) is { } branch:
                Visit(binary.Left);
                EmitExpressionAbove(1, binary.Right);
                _il.Branch(branch, target);
                return;

            default:
                Visit(condition);
                _il.Branch(jumpIfTrue ? ILOpCode.Brtrue : ILOpCode.Brfalse, target);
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
        _il.LoadConstantI4(0);
        _il.OpCode(ILOpCode.Ceq);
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
                EmitExpressionAbove(i, operands[i]);
                EmitValueToString(operands[i].Type);
            }

            if (operands.Count == 0)
                _il.LoadString(_metadata.GetOrAddUserString(""));
            else if (operands.Count > 1)
                _il.Call(GetStringConcat(operands.Count));
            return;
        }

        _il.LoadConstantI4(operands.Count);
        _il.OpCode(ILOpCode.Newarr);
        _il.Token(_stringTypeRef);
        for (var i = 0; i < operands.Count; i++)
        {
            _il.OpCode(ILOpCode.Dup);
            _il.LoadConstantI4(i);
            // Below the operand: the array, its duplicate and the index.
            EmitExpressionAbove(3, operands[i]);
            EmitValueToString(operands[i].Type);
            _il.OpCode(ILOpCode.Stelem_ref);
        }

        _il.Call(GetMethodReference(_stringTypeRef, "Concat",
            returnType => returnType.Type().String(),
            parameters => parameters.AddParameter().Type().SZArray().String(),
            parameterCount: 1));
    }

    private MemberReferenceHandle GetStringConcat(int count)
    {
        return GetMethodReference(_stringTypeRef, "Concat",
            returnType => returnType.Type().String(),
            parameters =>
            {
                for (var i = 0; i < count; i++)
                    parameters.AddParameter().Type().String();
            },
            parameterCount: count);
    }

    private MemberReferenceHandle GetStringComparison(string name)
    {
        return GetMethodReference(_stringTypeRef, name,
            returnType => returnType.Type().Boolean(),
            parameters =>
            {
                parameters.AddParameter().Type().String();
                parameters.AddParameter().Type().String();
            },
            parameterCount: 2);
    }

    private void EmitLiteral(BoundLiteralExpression literal)
    {
        switch (literal.Value)
        {
            // Integers up to 32 bits are pushed as int32, wider ones as int64; unsigned
            // values keep their bit pattern.
            case sbyte or byte or short or ushort or int:
                _il.LoadConstantI4(Convert.ToInt32(literal.Value));
                break;
            case uint value:
                _il.LoadConstantI4(unchecked((int)value));
                break;
            case long value:
                _il.LoadConstantI8(value);
                break;
            case ulong value:
                _il.LoadConstantI8(unchecked((long)value));
                break;
            case bool value:
                _il.LoadConstantI4(value ? 1 : 0);
                break;
            case char value:
                _il.LoadConstantI4(value);
                break;
            case float value:
                _il.LoadConstantR4(value);
                break;
            case double value:
                _il.LoadConstantR8(value);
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
            Visit(argument);
            EmitValueToString(argument.Type);
            _il.Call(GetMethodReference(_consoleTypeRef, "WriteLine",
                returnType => returnType.Void(),
                parameters => parameters.AddParameter().Type().String(),
                parameterCount: 1));
            return;
        }

        if (call.Function.IsBuiltIn)
            throw new InvalidOperationException($"Unknown built-in function '{call.Function.Name}'.");

        for (var i = 0; i < call.Arguments.Count; i++)
            EmitExpressionAbove(i, call.Arguments[i]);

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
                    parameterCount: 0));
                _il.Call(GetMethodReference(convert, "ToString",
                    returnType => returnType.Type().String(),
                    parameters =>
                    {
                        TypeMapper.Encode(parameters.AddParameter().Type(), type);
                        parameters.AddParameter().Type().Type(formatProvider, isValueType: false);
                    },
                    parameterCount: 2));
                break;
            }

            default:
                throw new InvalidOperationException($"Type '{type.Name}' has no conversion to String.");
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
