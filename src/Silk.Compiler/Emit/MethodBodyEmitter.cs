using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// Emits the IL of one method body. An instance lives for one method and holds its
/// state: the IL with its stack tracking, the types and slots of its locals, and where
/// <c>break</c> and <c>continue</c> go in each loop.
/// </summary>
internal sealed partial class MethodBodyEmitter : LoweredTreeVisitor
{
    private readonly MethodBodyContext _context;

    // The IL, which tracks its stack depth: a jump out of an expression pops the values
    // enclosing expressions left below it
    private readonly StackTrackingEncoder _il;

    // The types of the locals by slot, with whether each holds a reference to a variable of the
    // type instead of a value, and the slot of each variable
    private readonly List<(TypeSymbol Type, bool IsReference)> _locals = [];
    private readonly Dictionary<VariableSymbol, int> _localSlots = new();

    // The slot that the zero value of each struct is made in
    private readonly Dictionary<TypeSymbol, int> _zeroValueSlots = [];

    // Where break and continue go for each loop, the stack depth at the loop, which
    // a jump from inside an expression must restore, and the protected depth there
    private readonly Dictionary<LoopTarget, (LabelHandle Break, LabelHandle Continue, int StackDepth, int ProtectedDepth)> _loops = new();

    // How many 'try', 'catch' and 'finally' blocks are around the code. Only 'leave' gets out of the first two, and no jump out of the last
    private int _protectedDepth;

    // The variable of the innermost 'catch' around the code, if it has one and no 'finally' is nearer
    private VariableSymbol? _caught;

    // Where a return in such a block goes, after all other code, and the slot of its value, if the method returns one
    private (LabelHandle Label, int? Slot)? _return;

    private readonly TypeSymbol _returnType;

    // The type that an instance method is one of, or null for a static method
    private readonly DeclaredTypeSymbol? _selfType;

    // The index of the argument of the first parameter: argument 0 of an instance method is the
    // object, or the address of the struct, that it is called on
    private readonly int _firstParameter;

    // Whether the parameters that have defaults are references to variables, as in `init$default`
    private readonly bool _defaultsAreReferences;

    private MethodBodyEmitter(MethodBodyContext context, TypeSymbol returnType, DeclaredTypeSymbol? selfType, bool defaultsAreReferences = false, bool omitsUnreachable = false)
    {
        _context = context;
        _defaultsAreReferences = defaultsAreReferences;
        _selfType = selfType;
        _firstParameter = selfType is null ? 0 : 1;
        _returnType = returnType;
        _il = new StackTrackingEncoder(TypeMapper.ReturnsValue(returnType), omitsUnreachable);
    }

    /// <summary>
    /// Emits a body with code of the program. If its end can't be reached, it is emitted again without the code that never runs:
    /// after the <c>throw</c> of a method that always throws, that would hide from the JIT that the method never returns. The JIT
    /// could then inline the method, and stack traces would not show it (runtime semantics 10.8).
    /// </summary>
    /// <remarks>
    /// A body whose end can be reached is emitted once, with all its code. That can include a <c>ret</c> after its end for a
    /// <c>return</c> that never runs.
    /// </remarks>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="returnType">The type that the method returns.</param>
    /// <param name="selfType">The type that an instance method is one of, or <see langword="null"/> for a static method.</param>
    /// <param name="emit">Emits the code. It may run twice, each time with a new emitter.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    private static int EmitBody(MethodBodyContext context, TypeSymbol returnType, DeclaredTypeSymbol? selfType, Action<MethodBodyEmitter> emit)
    {
        var emitter = new MethodBodyEmitter(context, returnType, selfType);
        emit(emitter);
        if (emitter._il.EndsUnreachable)
        {
            emitter = new MethodBodyEmitter(context, returnType, selfType, omitsUnreachable: true);
            emit(emitter);
        }

        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of <paramref name="function"/>, if it has one. That of an <c>abstract</c> override in an interface
    /// throws (see <see cref="InheritanceAttributes.DefineOverrideInInterface"/>).
    /// </summary>
    /// <returns>The offset of the body in the IL stream, or -1 for any other <c>abstract</c> method.</returns>
    public static int EmitFunction(MethodBodyContext context, BoundFunction function)
    {
        if (function is { Body: null, Symbol.CalledThrough.IsEmpty: true })
            return -1;

        return EmitBody(context, function.Symbol.ReturnType, function.Symbol.EnclosingType, emitter =>
        {
            if (function.Body is { } body)
                emitter.EmitBlockStatement(body);
            else
                emitter.EmitUnreachable();
        });
    }

    /// <summary>
    /// Emits the body of the <see cref="DefaultStub"/> of <paramref name="function"/>: it
    /// computes the default of each omitted parameter, in parameter order, into that
    /// parameter, and then calls the function.
    /// </summary>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitDefaultStub(MethodBodyContext context, BoundFunction function)
    {
        var emitter = new MethodBodyEmitter(context, function.Symbol.ReturnType, function.Symbol.EnclosingType);
        var il = emitter._il;
        emitter.EmitOmittedDefaults(function);
        if (emitter._selfType is not null)
            emitter.LoadSelf();
        for (var i = 0; i < function.Parameters.Count; i++)
            il.LoadArgument(emitter._firstParameter + i);
        if (emitter._selfType is ClassSymbol)
            il.CallVirtual(context.Functions[function.Symbol]);
        else
            il.Call(context.Functions[function.Symbol]);
        if (function.Symbol.ReturnType == TypeSymbol.Nothing)
            emitter.EmitUnreachable();
        else
            il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of the <c>init$default</c> of a constructor, or of the static <c>F$default</c> of a method that
    /// can be overridden (see <see cref="DefaultStub"/>): it computes the default of each omitted
    /// parameter, in parameter order, into the variable that the parameter refers to.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="callable">The constructor or method.</param>
    /// <param name="selfType">The type of the object that the method is called on, or <see langword="null"/> for a constructor, which has none yet.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitDefaultsIntoReferences(MethodBodyContext context, BoundCallable callable, DeclaredTypeSymbol? selfType)
    {
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Unit, selfType, defaultsAreReferences: true);
        emitter.EmitOmittedDefaults(callable);
        emitter._il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of a constructor without parameters that calls <paramref name="constructor"/>
    /// with the default of every parameter (rule 10.5.3).
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="constructor">The primary constructor, whose parameters all have defaults.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitParameterlessConstructor(MethodBodyContext context, ConstructorSymbol constructor)
    {
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Unit, constructor.DeclaringType);
        var il = emitter._il;
        emitter.LoadSelf();
        emitter.EmitArgumentsAndDefaults(constructor, constructor, new BoundExpression?[constructor.Parameters.Count]);
        il.Call(context.Functions[constructor].OnExistingObject());
        il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Computes the default of each parameter of <paramref name="callable"/> whose bit is set in the
    /// masks, which are the arguments after the parameters, in parameter order, and stores it in that parameter.
    /// </summary>
    private void EmitOmittedDefaults(BoundCallable callable)
    {
        var parameters = callable.Parameters;
        for (var i = 0; i < parameters.Count; i++)
        {
            if (callable.Defaults[i] is not { } value)
                continue;

            var given = _il.DefineLabel();
            _il.LoadArgument(_firstParameter + parameters.Count + DefaultStub.MaskOf(i));
            _il.LoadConstantI4(DefaultStub.MaskBit(i));
            _il.OpCode(ILOpCode.And);
            _il.Branch(ILOpCode.Brfalse, given);
            if (IsReference(parameters[i]))
            {
                // The value may branch, so the address is pushed after it (runtime semantics 11.5).
                var slot = _locals.Count;
                _locals.Add((parameters[i].Type, IsReference: false));
                Visit(value);
                _il.StoreLocal(slot);
                _il.LoadArgument(_firstParameter + i, isAddress: true);
                _il.LoadLocal(slot);
                _il.OpCode(ILOpCode.Stobj);
                _il.Token(_context.References.GetType(parameters[i].Type));
            }
            else
            {
                Visit(value);
                _il.StoreArgument(_firstParameter + i);
            }

            _il.MarkLabel(given);
        }
    }

    /// <summary>
    /// Gets whether the argument of <paramref name="parameter"/> is a reference to a variable that
    /// holds its value.
    /// </summary>
    private bool IsReference(ParameterSymbol parameter) => _defaultsAreReferences && parameter.HasDefault;

    /// <summary>
    /// Emits the body of <paramref name="constructor"/>, which gives each property that it declares its
    /// argument. That of a class then calls the constructor of its base class (rule 4.7.3). The initializers
    /// of the type run next, and then the constructor's own code. One that delegates only calls the constructor that
    /// does the rest before its own code.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="constructor">The constructor.</param>
    /// <param name="type">The type, with its initializers.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitConstructor(MethodBodyContext context, BoundConstructor constructor, BoundDeclaredType type)
        => EmitBody(context, TypeSymbol.Unit, type.Symbol, emitter =>
        {
            if (!constructor.Delegates)
                emitter.EmitStoresToProperties(constructor.Symbol);

            if (constructor.Call is { } call)
            {
                emitter.EmitBlockStatement(call);
            }
            else if (type.Symbol is ClassSymbol)
            {
                emitter.LoadSelf();
                emitter._il.Call(context.References.GetObjectConstructor());
            }

            if (!constructor.Delegates)
                emitter.EmitBlockStatement(type.Initializers);

            emitter.EmitBlockStatement(constructor.Body);
            if (constructor.Body.Statements is not [.., BoundExpressionStatement { Expression: BoundReturnExpression }])
                emitter._il.OpCode(ILOpCode.Ret);
        });

    /// <summary>
    /// Emits the body of the static constructor of the class with the top-level properties, which runs
    /// their <paramref name="initializers"/>.
    /// </summary>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitStaticConstructor(MethodBodyContext context, BoundBlockStatement initializers)
        => EmitBody(context, TypeSymbol.Unit, selfType: null, emitter =>
        {
            emitter.EmitBlockStatement(initializers);
            emitter._il.OpCode(ILOpCode.Ret);
        });

    /// <summary>
    /// Emits the body of <paramref name="constructor"/>, the <see cref="StructSymbol.CopyConstructor"/>
    /// of a struct, which stores the struct that its first argument refers to and then gives each
    /// property its argument.
    /// </summary>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitCopyConstructor(MethodBodyContext context, ConstructorSymbol constructor)
    {
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Unit, constructor.DeclaringType);
        var il = emitter._il;
        var type = context.References.GetType(constructor.DeclaringType);
        il.LoadSelfAddress();
        il.LoadArgument(emitter._firstParameter, isAddress: true);
        il.OpCode(ILOpCode.Ldobj);
        il.Token(type);
        il.OpCode(ILOpCode.Stobj);
        il.Token(type);
        emitter.EmitStoresToProperties(constructor);
        il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of the generated setter of <paramref name="property"/>, which stores its argument.
    /// </summary>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitSetter(MethodBodyContext context, PropertySymbol property)
    {
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Unit, property.DeclaringType);
        emitter.EmitStoreToProperty(property, parameter: 0);
        emitter._il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of the generated getter of <paramref name="property"/>, which returns its backing field.
    /// </summary>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitGetter(MethodBodyContext context, PropertySymbol property)
    {
        var emitter = new MethodBodyEmitter(context, property.Type, property.DeclaringType);
        if (!property.IsStatic)
            emitter.LoadSelf();
        emitter.EmitFieldAccess(property.BackingField, property.IsStatic ? ILOpCode.Ldsfld : ILOpCode.Ldfld);
        emitter._il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Stores each argument of <paramref name="constructor"/> that gives a property its value.
    /// </summary>
    private void EmitStoresToProperties(ConstructorSymbol constructor)
    {
        foreach (var (i, property) in constructor.Properties.Index())
        {
            if (property is not null)
                EmitStoreToProperty(property, i);
        }
    }

    /// <summary>
    /// Stores the argument of the parameter at <paramref name="parameter"/> in the backing field of <paramref name="property"/>.
    /// </summary>
    private void EmitStoreToProperty(PropertySymbol property, int parameter)
    {
        if (!property.IsStatic)
            LoadSelf();
        _il.LoadArgument(_firstParameter + parameter);
        EmitFieldAccess(property.BackingField, property.IsStatic ? ILOpCode.Stsfld : ILOpCode.Stfld);
    }

    /// <summary>
    /// Pushes argument 0 of an instance method: the object, or the address of the struct, that it is called on.
    /// </summary>
    private void LoadSelf()
    {
        if (_selfType is StructSymbol)
            _il.LoadSelfAddress();
        else
            _il.LoadArgument(0);
    }

    /// <summary>
    /// Adds the body, with the signature of its locals ordered by slot, to the IL stream.
    /// </summary>
    private int AddMethodBody()
    {
        if (_return is { } @return)
        {
            _il.MarkLabel(@return.Label);
            if (@return.Slot is { } slot)
                _il.LoadLocal(slot);
            _il.OpCode(ILOpCode.Ret);
        }

        StandaloneSignatureHandle localsSignature = default;
        if (_locals.Count > 0)
        {
            var signature = new BlobBuilder();
            var encoder = new BlobEncoder(signature).LocalVariableSignature(_locals.Count);
            foreach (var (type, isReference) in _locals)
                _context.References.Encode(encoder.AddVariable().Type(isReference), type);

            localsSignature = _context.Metadata.AddStandaloneSignature(_context.Metadata.GetOrAddBlob(signature));
        }

        return _il.AddMethodBody(_context.Bodies, localsSignature);
    }

    /// <summary>
    /// Gives <paramref name="variable"/> the next IL slot. Every declaration gets its own
    /// slot, so locals of sibling blocks never share one.
    /// </summary>
    private void DeclareLocal(VariableSymbol variable)
    {
        _localSlots.Add(variable, _locals.Count);
        _locals.Add((variable.Type, variable.IsReference));
    }

    /// <summary>
    /// The IL slot <see cref="DeclareLocal"/> gave <paramref name="variable"/>.
    /// </summary>
    private int SlotOf(VariableSymbol variable) => _localSlots[variable];

    // ---- Visitor: one method per node type of the lowered node set ----

    /// <inheritdoc/>
    protected internal override void VisitBlockStatement(BoundBlockStatement node) => EmitBlockStatement(node);

    /// <inheritdoc/>
    protected internal override void VisitExpressionStatement(BoundExpressionStatement node)
    {
        if (node.Expression is BoundIncrementExpression increment)
        {
            EmitIncrement(increment, valueUsed: false);
            return;
        }

        Visit(node.Expression);
        if (node.Expression.Type.HasValue)
            _il.OpCode(ILOpCode.Pop);
    }

    /// <inheritdoc/>
    protected internal override void VisitVariableDeclaration(BoundVariableDeclaration node)
    {
        DeclareLocal(node.Variable);
        if (node.Initializer is not null)
        {
            if (node.Variable.IsReference)
                EmitAddress(node.Initializer);
            else
                Visit(node.Initializer);
            _il.StoreLocal(SlotOf(node.Variable));
        }
    }

    /// <inheritdoc/>
    protected internal override void VisitAssignmentStatement(BoundAssignmentStatement node)
    {
        Visit(node.Value);
        _il.StoreLocal(SlotOf(node.Variable));
    }

    /// <inheritdoc/>
    protected internal override void VisitFieldAssignmentStatement(BoundFieldAssignmentStatement node)
    {
        if (node.Receiver is not null)
            EmitObjectOrAddress(node.Receiver);
        Visit(node.Value);
        EmitFieldAccess(node.Field, node.Field.IsStatic ? ILOpCode.Stsfld : ILOpCode.Stfld);
    }

    /// <summary>
    /// Stores a struct at the address in argument 0, which is that of the struct that the method is called on.
    /// </summary>
    protected internal override void VisitSelfAssignmentStatement(BoundSelfAssignmentStatement node)
    {
        _il.LoadSelfAddress();
        Visit(node.Value);
        _il.OpCode(ILOpCode.Stobj);
        _il.Token(_context.References.GetType(node.Type));
    }

    /// <inheritdoc/>
    protected internal override void VisitElementAssignmentStatement(BoundElementAssignmentStatement node)
    {
        Visit(node.Array);
        Visit(node.Index);
        Visit(node.Value);
        var type = ((ArrayTypeSymbol)node.Array.Type).ElementType;
        EmitElementAccess(type, ElementInstructions(type).Store);
    }

    /// <summary>
    /// Emits <c>while</c>, testing the condition before each iteration.
    /// </summary>
    protected internal override void VisitWhileStatement(BoundWhileStatement node)
    {
        var (end, condition) = DefineLoopLabels(node.Target);

        _il.MarkLabel(condition);
        EmitBranch(node.Condition, jumpIfTrue: false, end);
        EmitBlockStatement(node.Body);
        _il.Branch(ILOpCode.Br, condition);
        _il.MarkLabel(end);
    }

    /// <summary>
    /// Emits <c>do-while</c>: the body runs first and the condition, tested after
    /// it, branches back to the top.
    /// </summary>
    protected internal override void VisitDoWhileStatement(BoundDoWhileStatement node)
    {
        var top = _il.DefineLabel();
        var (end, condition) = DefineLoopLabels(node.Target);

        _il.MarkLabel(top);
        EmitBlockStatement(node.Body);
        _il.MarkLabel(condition);
        EmitBranch(node.Condition, jumpIfTrue: true, top);
        _il.MarkLabel(end);
    }

    /// <inheritdoc/>
    protected internal override void VisitUnreachableStatement(BoundUnreachableStatement node) => EmitUnreachable();

    /// <summary>
    /// Emits instructions that never run, for branches to land on and so that no path falls through a call of a function
    /// that returns <c>Nothing</c> (runtime semantics 10.5). The encoder may leave them out where no path or branch goes.
    /// </summary>
    private void EmitUnreachable()
    {
        _il.OpCode(ILOpCode.Ldnull);
        _il.OpCode(ILOpCode.Throw);
    }

    /// <inheritdoc/>
    protected internal override void VisitLiteralExpression(BoundLiteralExpression node) => EmitConstant(node.Value);

    /// <inheritdoc/>
    protected internal override void VisitTypedConstantExpression(BoundTypedConstantExpression node)
    {
        if (node.Value is null)
        {
            EmitZeroValue(node.Type);
            return;
        }

        EmitConstant(node.Value);
        EmitConversionToNativeInteger(node.Type);
    }

    /// <inheritdoc/>
    protected internal override void VisitVariableExpression(BoundVariableExpression node)
    {
        if (node.Variable.IsReference)
            throw new UnreachableException("A local that holds a reference is used only where an address is passed.");

        _il.LoadLocal(SlotOf(node.Variable));
    }

    /// <inheritdoc/>
    protected internal override void VisitParameterExpression(BoundParameterExpression node)
    {
        _il.LoadArgument(_firstParameter + node.Parameter.Ordinal);
        if (IsReference(node.Parameter))
        {
            _il.OpCode(ILOpCode.Ldobj);
            _il.Token(_context.References.GetType(node.Type));
        }
    }

    /// <summary>
    /// Pushes the object that the method is called on, or a copy of the struct, which argument 0 is the address of.
    /// </summary>
    protected internal override void VisitSelfExpression(BoundSelfExpression node)
    {
        LoadSelf();
        if (!node.Type.IsValueType)
            return;

        _il.OpCode(ILOpCode.Ldobj);
        _il.Token(_context.References.GetType(node.Type));
    }

    /// <summary>
    /// Emits a read of a field, or the value of a constant, which has no storage to read.
    /// </summary>
    protected internal override void VisitFieldExpression(BoundFieldExpression node)
    {
        if (node.Field is MetadataField { Constant: { } constant })
        {
            EmitConstant(constant);
            EmitConversionToNativeInteger(node.Type);
            return;
        }

        // The field of a struct is read through the struct's address where it has one, so only
        // the field is copied.
        if (node.Receiver is { Type.IsValueType: true, IsPlace: false } value)
            Visit(value);
        else if (node.Receiver is not null)
            EmitObjectOrAddress(node.Receiver);
        EmitFieldAccess(node.Field, node.Field.IsStatic ? ILOpCode.Ldsfld : ILOpCode.Ldfld);
    }

    /// <inheritdoc/>
    protected internal override void VisitArrayCreationExpression(BoundArrayCreationExpression node)
    {
        _il.LoadConstantI4(node.Length);
        _il.OpCode(ILOpCode.Newarr);
        _il.Token(_context.References.GetType(node.ElementType));
    }

    /// <inheritdoc/>
    protected internal override void VisitElementExpression(BoundElementExpression node)
    {
        Visit(node.Array);
        Visit(node.Index);
        EmitElementAccess(node.Type, ElementInstructions(node.Type).Load);
    }

    /// <inheritdoc/>
    protected internal override void VisitCallExpression(BoundCallExpression node)
    {
        EmitCall(node);
        if (node.NeverReturns)
            EmitUnreachable();
    }

    /// <inheritdoc/>
    protected internal override void VisitUnaryExpression(BoundUnaryExpression node)
    {
        Visit(node.Operand);
        EmitOperator(node.Operator.IL);
    }

    /// <inheritdoc/>
    protected internal override void VisitBinaryExpression(BoundBinaryExpression node)
    {
        var kind = node.Operator.Kind;
        if (kind is BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr)
        {
            EmitShortCircuit(node);
            return;
        }

        if (kind == BoundBinaryOperatorKind.StringConcatenation)
            throw new UnreachableException("A string concatenation is not expected after lowering.");

        if (node.Operator.IL.ComparedType is { } type)
            _il.Call(_context.References.GetEqualityComparer(type).GetDefault);
        Visit(node.Left);
        Visit(node.Right);
        EmitOperator(node.Operator.IL);
    }

    /// <inheritdoc/>
    protected internal override void VisitIncrementExpression(BoundIncrementExpression node) => EmitIncrement(node, valueUsed: true);

    /// <inheritdoc/>
    protected internal override void VisitConversionExpression(BoundConversionExpression node)
    {
        Visit(node.Operand);
        if (node.Type is NullableTypeSymbol { IsValueType: true } nullable)
            _il.NewObject(_context.References.GetNullableConstructor(nullable));
        else if (node.Type.IsValueType)
            EmitNumericConversion(node.Operand.Type, node.Type);
        else if (node.Operand.Type.IsValueType)
            EmitBox(node.Operand.Type);
    }

    /// <inheritdoc/>
    protected internal override void VisitConcatenationExpression(BoundConcatenationExpression node) => EmitConcatenation(node);

    /// <inheritdoc/>
    protected internal override void VisitTypeTestExpression(BoundTypeTestExpression node)
    {
        EmitTestedReference(node);
        if (node.Operand.Type.IsValueType)
            return;

        _il.OpCode(ILOpCode.Ldnull);
        _il.OpCode(ILOpCode.Cgt_un);
    }

    /// <inheritdoc/>
    protected internal override void VisitCastExpression(BoundCastExpression node)
    {
        if (node.Operand.Type is NullableTypeSymbol { IsValueType: true } nullable)
        {
            EmitAddress(node.Operand);
            _il.Call(_context.References.GetNullableValue(nullable));
            return;
        }

        var type = node.Type.NonNullable;
        Visit(node.Operand);
        if (node.NeedsTypeTest)
            EmitTypeCheck(type);
        else if (node is { Kind: CastKind.Checked, Type: { IsValueType: false } and not NullableTypeSymbol })
            EmitNullCheck();

        // Every object is an 'Any'. One that is only known not to be null is of the type already.
        if (type == TypeSymbol.Any || node.Kind == CastKind.Known && node.Operand.Type.NonNullable == type)
            return;

        if (node.Kind == CastKind.Safe)
        {
            _il.OpCode(ILOpCode.Isinst);
            _il.Token(_context.References.GetType(type));
            if (!type.IsValueType)
                return;
        }

        // 'unbox.any' throws NullReferenceException for null itself, and makes it the null of a nullable type.
        _il.OpCode(type.IsValueType ? ILOpCode.Unbox_any : ILOpCode.Castclass);
        _il.Token(_context.References.GetType(node.Type));
    }

    /// <summary>
    /// Throws <c>InvalidCastException</c> if the object on top of the stack, which stays there, is not a boxed value of
    /// exactly <paramref name="type"/>. Null passes.
    /// </summary>
    private void EmitTypeCheck(TypeSymbol type)
    {
        var matches = _il.DefineLabel();
        _il.OpCode(ILOpCode.Dup);
        _il.OpCode(ILOpCode.Isinst);
        _il.Token(_context.References.GetType(type));
        _il.Branch(ILOpCode.Brtrue, matches);

        // Throws for any other object, with a message that names both types.
        _il.OpCode(ILOpCode.Castclass);
        _il.Token(_context.References.GetType(type));
        _il.MarkLabel(matches);
    }

    /// <summary>
    /// Throws <c>NullReferenceException</c> if the object on top of the stack, which stays there, is null.
    /// </summary>
    private void EmitNullCheck()
    {
        _il.OpCode(ILOpCode.Dup);
        _il.CallVirtual(_context.References.GetObjectGetType());
        _il.OpCode(ILOpCode.Pop);
    }

    /// <summary>
    /// Emits a value that throws for null. That of a nullable value type is read from its address, without the getter of
    /// its <c>Value</c>, which throws another exception.
    /// </summary>
    protected internal override void VisitNotNullExpression(BoundNotNullExpression node)
    {
        var present = _il.DefineLabel();
        if (node.Operand.Type is NullableTypeSymbol { IsValueType: true } nullable)
        {
            EmitAddress(node.Operand);
            _il.Call(_context.References.GetNullableHasValue(nullable));
            _il.Branch(ILOpCode.Brtrue, present);
            EmitThrowForNull();
            _il.MarkLabel(present);
            EmitAddress(node.Operand);
            _il.Call(_context.References.GetNullableValue(nullable));
            return;
        }

        Visit(node.Operand);
        _il.OpCode(ILOpCode.Dup);
        _il.Branch(ILOpCode.Brtrue, present);
        _il.OpCode(ILOpCode.Pop);
        EmitThrowForNull();
        _il.MarkLabel(present);

        void EmitThrowForNull()
        {
            _il.LoadString(_context.Metadata.GetOrAddUserString(BoundNotNullExpression.Message));
            _il.NewObject(_context.References.GetNullReferenceConstructor());
            _il.OpCode(ILOpCode.Throw);
        }
    }

    /// <inheritdoc/>
    protected internal override void VisitCoalesceExpression(BoundCoalesceExpression node)
    {
        var end = _il.DefineLabel();
        Visit(node.Left);
        _il.OpCode(ILOpCode.Dup);
        _il.Branch(ILOpCode.Brtrue, end);
        _il.OpCode(ILOpCode.Pop);
        Visit(node.Right);
        _il.MarkLabel(end);
    }

    /// <summary>
    /// Emits <c>if</c>: the condition branches to the else branch (or past the then
    /// branch) when false. As an expression, both branches leave their value on the
    /// stack at the join point, or, when it is an interface, in a local: where objects of
    /// different classes meet on the stack, IL sees only the base class that they share.
    /// </summary>
    protected internal override void VisitIfExpression(BoundIfExpression node)
    {
        var elseLabel = _il.DefineLabel();
        var end = _il.DefineLabel();

        EmitBranch(node.Condition, jumpIfTrue: false, elseLabel);
        Visit(node.Then);

        if (node.Else is null)
        {
            _il.MarkLabel(elseLabel);
            return;
        }

        int? slot = null;
        if (node.Type.DotNetType.IsInterface && node.Then.Type.HasValue && node.Else.Type.HasValue)
        {
            slot = _locals.Count;
            _locals.Add((node.Type, IsReference: false));
            _il.StoreLocal(slot.Value);
        }

        // A then branch that never completes needs no jump over the else branch.
        if (node.Then.Type != TypeSymbol.Nothing)
            _il.Branch(ILOpCode.Br, end);
        _il.MarkLabel(elseLabel);
        Visit(node.Else);
        if (slot is { } stored)
            _il.StoreLocal(stored);
        _il.MarkLabel(end);
        if (slot is { } loaded)
            _il.LoadLocal(loaded);
    }

    /// <inheritdoc/>
    protected internal override void VisitBlockExpression(BoundBlockExpression node)
    {
        foreach (var statement in node.Statements)
            Visit(statement);

        if (node.Value is not null)
            Visit(node.Value);
    }

    /// <summary>
    /// Emits <c>return</c>. The values enclosing expressions left on the stack are
    /// dropped first, since <c>ret</c> requires a stack holding only the return value.
    /// In a <c>try</c> or <c>catch</c> block, the value is stored in a local, and the method returns
    /// after the block has been left (runtime semantics 10.1).
    /// </summary>
    protected internal override void VisitReturnExpression(BoundReturnExpression node)
    {
        for (var below = _il.Depth; below > 0; below--)
            _il.OpCode(ILOpCode.Pop);

        if (node.Value is not null)
            Visit(node.Value);

        if (_protectedDepth == 0)
        {
            _il.OpCode(ILOpCode.Ret);
            return;
        }

        var (label, slot) = _return ??= DefineReturn();
        if (slot is { } stored)
            _il.StoreLocal(stored);
        _il.Branch(ILOpCode.Leave, label);
    }

    private (LabelHandle Label, int? Slot) DefineReturn()
    {
        var label = _il.DefineLabel();
        if (!TypeMapper.ReturnsValue(_returnType))
            return (label, null);

        _locals.Add((_returnType, IsReference: false));
        return (label, _locals.Count - 1);
    }

    /// <summary>
    /// Emits a <c>try</c>. Every block ends in a <c>leave</c>, also where its end cannot be reached, so that a label at
    /// its end is at an instruction inside it. A <c>finally</c> block ends in an <c>endfinally</c> instead, and its region is around that
    /// of the other blocks. In a body without unreachable code (see <see cref="EmitBody"/>), a <c>leave</c> or <c>endfinally</c> that
    /// never runs is left out, and so is the region of an empty <c>finally</c> block, so that a <c>throw</c> before it can end the body.
    /// The value, which <c>leave</c> would drop, is stored in a local and loaded after the regions.
    /// Nothing is on the stack yet, since <see cref="Lowering.BranchHoister"/> stores what is evaluated before it in locals.
    /// </summary>
    protected internal override void VisitTryExpression(BoundTryExpression node)
    {
        var @finally = _il.OmitsUnreachable && node.Finally is BoundBlockExpression { Statements: [], Value: null } ? null : node.Finally;
        if (@finally is null && node.Catches.Count == 0)
        {
            Visit(node.Body);
            return;
        }

        int? slot = null;
        if (node.Type.HasValue)
        {
            // No local can have the type of 'null'.
            slot = _locals.Count;
            _locals.Add((node.Type == TypeSymbol.Null ? TypeSymbol.Any : node.Type, IsReference: false));
        }

        var end = _il.DefineLabel();
        _protectedDepth++;
        if (@finally is null)
        {
            EmitTryWithCatches(node, slot, end);
        }
        else
        {
            // A 'continue' may go to what is right before the 'try'. If that were its first instruction, the jump would stay
            // inside the region, and the block would not run.
            _il.OpCode(ILOpCode.Nop);
            var region = _il.BeginTry();
            EmitTryWithCatches(node, slot, end);
            _il.BeginFinally(region);
            var around = _caught;
            _caught = null;
            Visit(@finally);
            _caught = around;
            _il.OpCode(ILOpCode.Endfinally);
            _il.EndTry(region);
        }

        _protectedDepth--;
        _il.MarkLabel(end);
        if (slot is { } stored)
            _il.LoadLocal(stored);
    }

    /// <summary>
    /// Emits the <c>try</c> block of <paramref name="node"/>, in a region of its own if there are <c>catch</c> blocks, and those. Each
    /// stores its value in <paramref name="slot"/>, if there is one, and leaves to <paramref name="end"/>.
    /// </summary>
    private void EmitTryWithCatches(BoundTryExpression node, int? slot, LabelHandle end)
    {
        var region = _il.BeginTry();
        Visit(node.Body);
        Leave(node.Body);
        foreach (var clause in node.Catches)
        {
            _il.BeginCatch(region, _context.References.GetType(clause.ExceptionType));
            Visit(clause);
            Leave(clause.Body);
        }

        _il.EndTry(region);

        // A block that never completes has no value.
        void Leave(BoundExpression block)
        {
            if (slot is { } stored && block.Type.HasValue)
                _il.StoreLocal(stored);
            _il.Branch(ILOpCode.Leave, end);
        }
    }

    /// <summary>
    /// Emits the code of a handler, which starts with the exception on the stack.
    /// </summary>
    protected internal override void VisitCatchClause(BoundCatchClause node)
    {
        if (node.Variable is { } variable)
        {
            DeclareLocal(variable);
            _il.StoreLocal(SlotOf(variable));
        }
        else
        {
            _il.OpCode(ILOpCode.Pop);
        }

        var around = _caught;
        _caught = node.Variable;
        Visit(node.Body);
        _caught = around;
    }

    /// <summary>
    /// Emits <c>throw</c>. The exception of a <c>catch</c> keeps its stack trace, which the instruction <c>throw</c> would replace.
    /// <c>rethrow</c> throws only the exception of the innermost handler, so a method of .NET throws that of another one (runtime
    /// semantics 10.8).
    /// </summary>
    protected internal override void VisitThrowExpression(BoundThrowExpression node)
    {
        if (node.CaughtVariable is { } caught)
        {
            if (caught == _caught)
            {
                _il.OpCode(ILOpCode.Rethrow);
                return;
            }

            Visit(node.Exception);
            _il.Call(_context.References.GetThrowKeepingStackTrace());
            _il.OpCode(ILOpCode.Ldnull);
        }
        else
        {
            Visit(node.Exception);
        }

        _il.OpCode(ILOpCode.Throw);
    }

    /// <inheritdoc/>
    protected internal override void VisitBreakExpression(BoundBreakExpression node) => EmitJump(node.Target, isBreak: true);

    /// <inheritdoc/>
    protected internal override void VisitContinueExpression(BoundContinueExpression node) => EmitJump(node.Target, isBreak: false);

    /// <inheritdoc/>
    protected internal override void VisitErrorExpression(BoundErrorExpression node)
        => throw new UnreachableException("A program that bound with errors is not emitted.");

    private void EmitBlockStatement(BoundBlockStatement block)
    {
        foreach (var statement in block.Statements)
            Visit(statement);
    }

    /// <summary>
    /// Emits <c>break</c> or <c>continue</c>, dropping the values that expressions
    /// inside the loop left on the stack. One that leaves a <c>try</c> or <c>catch</c> block does that with <c>leave</c>.
    /// </summary>
    private void EmitJump(LoopTarget target, bool isBreak)
    {
        var loop = _loops[target];
        var label = isBreak ? loop.Break : loop.Continue;
        if (_protectedDepth > loop.ProtectedDepth)
        {
            _il.Branch(ILOpCode.Leave, label);
            return;
        }

        for (var above = _il.Depth - loop.StackDepth; above > 0; above--)
            _il.OpCode(ILOpCode.Pop);

        _il.Branch(ILOpCode.Br, label);
    }

    /// <summary>
    /// Defines the exit and continue labels of a loop for the jumps in its body.
    /// </summary>
    private (LabelHandle Break, LabelHandle Continue) DefineLoopLabels(LoopTarget target)
    {
        var labels = (Break: _il.DefineLabel(), Continue: _il.DefineLabel());
        _loops[target] = (labels.Break, labels.Continue, _il.Depth, _protectedDepth);
        return labels;
    }

    /// <summary>
    /// Emits <c>++</c>/<c>--</c> on a local. When the value is used, the old value
    /// (postfix) or the new value (prefix) is left on the stack.
    /// </summary>
    private void EmitIncrement(BoundIncrementExpression increment, bool valueUsed)
    {
        _il.LoadLocal(SlotOf(increment.Variable));
        if (valueUsed && !increment.IsPrefix)
            _il.OpCode(ILOpCode.Dup);

        EmitOperator(increment.Operator.IL);

        if (valueUsed && increment.IsPrefix)
            _il.OpCode(ILOpCode.Dup);
        _il.StoreLocal(SlotOf(increment.Variable));
    }

    /// <summary>
    /// Converts the value of type <paramref name="from"/> on top of the stack to
    /// numeric type <paramref name="to"/> (rule 3.8.3). An integer keeps its low bits. A
    /// floating-point number becomes the nearest value of an integer type after its fraction is
    /// dropped, and NaN becomes 0. A conversion that changes nothing on the stack, where integers
    /// of up to 32 bits (and <c>Char</c>) are all an int32, needs no code.
    /// </summary>
    private void EmitNumericConversion(TypeSymbol from, TypeSymbol to)
    {
        if (from == to)
            return;

        // Char is an unsigned 16-bit code unit. NUInt is not numeric, but its text is that of a UInt64.
        var fromUnsigned = from.NumericKind == NumericKind.UnsignedInteger || from == TypeSymbol.Char || from == TypeSymbol.NUInt;

        if (to.NumericKind == NumericKind.FloatingPoint)
        {
            // conv.r.un reads the integer as unsigned before converting.
            if (fromUnsigned && from.BitWidth >= 32)
                _il.OpCode(ILOpCode.Conv_r_un);
            _il.OpCode(to.BitWidth == 32 ? ILOpCode.Conv_r4 : ILOpCode.Conv_r8);
        }
        else if (from.NumericKind == NumericKind.FloatingPoint)
        {
            // The instructions stop at the limits of the 32- and 64-bit types only.
            if (to.IsNarrowInteger)
                EmitClamp(from, to);
            _il.OpCode(Conversions.InstructionFor(to));
        }
        else if (to.BitWidth == 64)
        {
            // The sign of the source, not of the target, says how it is extended.
            if (from.BitWidth < 64)
                _il.OpCode(fromUnsigned ? ILOpCode.Conv_u8 : ILOpCode.Conv_i8);
        }
        else if (to.IsNarrowInteger ? !Conversions.IsImplicit(from, to) : from.BitWidth > to.BitWidth)
        {
            _il.OpCode(Conversions.InstructionFor(to));
        }
    }

    /// <summary>
    /// Replaces the number of floating-point type <paramref name="type"/> on top of the stack by
    /// the nearest limit of the 8- or 16-bit integer type <paramref name="target"/> if it is
    /// beyond it. NaN stays.
    /// </summary>
    private void EmitClamp(TypeSymbol type, TypeSymbol target)
    {
        var (min, max) = target.IntegerRange;
        EmitLimit(ILOpCode.Bge_un, (float)min);
        EmitLimit(ILOpCode.Ble_un, (float)max);

        // Both types hold the limits exactly. The .un branches are also taken for NaN.
        void EmitLimit(ILOpCode isWithin, float limit)
        {
            var end = _il.DefineLabel();
            _il.OpCode(ILOpCode.Dup);
            LoadLimit();
            _il.Branch(isWithin, end);
            _il.OpCode(ILOpCode.Pop);
            LoadLimit();
            _il.MarkLabel(end);

            void LoadLimit()
            {
                if (type.BitWidth == 32)
                    _il.LoadConstantR4(limit);
                else
                    _il.LoadConstantR8(limit);
            }
        }
    }

    /// <summary>
    /// Converts the 32-bit integer on top of the stack to <paramref name="type"/> if that is
    /// <c>NInt</c> or <c>NUInt</c>, which have no constants of their own.
    /// </summary>
    private void EmitConversionToNativeInteger(TypeSymbol type)
    {
        if (type == TypeSymbol.NInt)
            _il.OpCode(ILOpCode.Conv_i);
        else if (type == TypeSymbol.NUInt)
            _il.OpCode(ILOpCode.Conv_u);
    }

    /// <summary>
    /// Emits the IL of an operator whose operands, after its comparer if it has one, are on the stack.
    /// </summary>
    private void EmitOperator(OperatorIL il)
    {
        if (il.Constant is { } constant)
            EmitConstant(constant);
        if (il.Method is { } method)
            _il.Call(_context.References.GetOperatorMethod(method));
        if (il.ComparedType is { } type)
            _il.CallVirtual(_context.References.GetEqualityComparer(type).Compare);
        if (il.OpCode is { } opCode)
            _il.OpCode(opCode);
        if (il.ResultConversion is { } conversion)
            _il.OpCode(conversion);
        if (il.NegatesResult)
            EmitLogicalNegation();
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
    /// on the comparison itself, type tests on the reference, <c>!</c>, <c>&amp;&amp;</c> and
    /// <c>||</c> branch on their operands, and a constant either always or never branches, so no <c>Bool</c> is
    /// pushed for them. Any other condition is pushed and tested.
    /// </summary>
    private void EmitBranch(BoundExpression condition, bool jumpIfTrue, LabelHandle target)
    {
        switch (condition)
        {
            case BoundLiteralExpression { Value.Type: SpecialType.Bool } literal:
                if (literal.Value.BooleanValue == jumpIfTrue)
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

            case BoundTypeTestExpression test:
                EmitTestedReference(test);
                _il.Branch(jumpIfTrue ? ILOpCode.Brtrue : ILOpCode.Brfalse, target);
                return;

            case BoundBinaryExpression binary when ComparisonBranch(binary, jumpIfTrue) is { } branch:
                Visit(binary.Left);
                Visit(binary.Right);
                _il.Branch(branch, target);
                return;

            default:
                Visit(condition);
                _il.Branch(jumpIfTrue ? ILOpCode.Brtrue : ILOpCode.Brfalse, target);
                return;
        }
    }

    /// <summary>
    /// Pushes a reference that is null exactly when <paramref name="test"/> is false, or for a nullable value type its result.
    /// </summary>
    private void EmitTestedReference(BoundTypeTestExpression test)
    {
        if (test.Operand.Type is NullableTypeSymbol { IsValueType: true } nullable)
        {
            EmitAddress(test.Operand);
            _il.Call(_context.References.GetNullableHasValue(nullable));
            return;
        }

        Visit(test.Operand);
        if (test.TestedType == TypeSymbol.Any)
            return;

        _il.OpCode(ILOpCode.Isinst);
        _il.Token(_context.References.GetType(test.TestedType));
    }

    /// <summary>
    /// The branch that compares the operands of <paramref name="binary"/> and jumps
    /// when the comparison is <paramref name="jumpIfTrue"/>, or <see langword="null"/>
    /// if its operator has none and its result is pushed and tested instead.
    /// </summary>
    private static ILOpCode? ComparisonBranch(BoundBinaryExpression binary, bool jumpIfTrue)
        => jumpIfTrue ? binary.Operator.IL.BranchWhenTrue : binary.Operator.IL.BranchWhenFalse;

    /// <summary>
    /// Negates the Bool on top of the stack.
    /// </summary>
    private void EmitLogicalNegation()
    {
        _il.LoadConstantI4(0);
        _il.OpCode(ILOpCode.Ceq);
    }

    /// <summary>
    /// Emits <paramref name="concatenation"/> with one call:
    /// <c>String.Concat</c> of up to four strings, or of an array of them.
    /// </summary>
    private void EmitConcatenation(BoundConcatenationExpression concatenation)
    {
        var operands = concatenation.Operands;
        if (!concatenation.NeedsArray)
        {
            foreach (var operand in operands)
                Visit(operand);

            _il.Call(_context.References.GetStringConcat(operands.Length));
            return;
        }

        _il.LoadConstantI4(operands.Length);
        _il.OpCode(ILOpCode.Newarr);
        _il.Token(_context.References.GetString());
        for (var i = 0; i < operands.Length; i++)
        {
            _il.OpCode(ILOpCode.Dup);
            _il.LoadConstantI4(i);
            Visit(operands[i]);
            _il.OpCode(ILOpCode.Stelem_ref);
        }

        _il.Call(_context.References.GetStringConcatOfArray());
    }

    /// <summary>
    /// Pushes <paramref name="value"/>.
    /// </summary>
    private void EmitConstant(ConstantValue value)
    {
        switch (value.Type)
        {
            // Integers up to 32 bits are pushed as int32, wider ones as int64; unsigned
            // values keep their bit pattern.
            case SpecialType.Int8 or SpecialType.Int16 or SpecialType.Int
                or SpecialType.UInt8 or SpecialType.UInt16 or SpecialType.UInt32:
                _il.LoadConstantI4(unchecked((int)value.Int64Value));
                break;
            case SpecialType.Long or SpecialType.UInt64:
                _il.LoadConstantI8(value.Int64Value);
                break;
            case SpecialType.Bool:
                _il.LoadConstantI4(value.BooleanValue ? 1 : 0);
                break;
            case SpecialType.Char:
                _il.LoadConstantI4(value.CharValue);
                break;
            case SpecialType.Float:
                _il.LoadConstantR4(value.SingleValue);
                break;
            case SpecialType.Double:
                _il.LoadConstantR8(value.DoubleValue);
                break;
            case SpecialType.String:
                _il.LoadString(_context.Metadata.GetOrAddUserString(value.StringValue));
                break;
            case SpecialType.Nothing:
                _il.OpCode(ILOpCode.Ldnull);
                break;
            default:
                throw new UnreachableException($"Cannot emit a constant of type '{value.Type}'.");
        }
    }

    private void EmitCall(BoundCallExpression call)
    {
        if (call.Function.CallKind == CallKind.Intrinsic)
            throw new UnreachableException($"A call of the intrinsic '{call.Function.Name}' is not expected after lowering.");

        if (!call.IsInParameterOrder)
            throw new UnreachableException($"A call to '{call.Function.Name}' with arguments out of parameter order is not expected after lowering.");

        if (call.UsesDefaults)
        {
            if (call.Function is ConstructorSymbol constructor)
            {
                EmitReceiver(call);
                EmitArgumentsAndDefaults(constructor, constructor, ArgumentsByParameter(call));
                if (call.InitializesReceiver)
                    _il.Call(_context.Functions[constructor].OnExistingObject());
                else
                    _il.NewObject(_context.Functions[constructor]);
                return;
            }

            if ((call.InheritedDefaults ?? (call.Function as MethodSymbol)?.DefaultsDeclaration) is MethodSymbol { CanBeOverridden: true } declaration
                && call.Receiver is { } receiver)
            {
                // The object is needed twice: to compute the defaults, and for the call. A verifiable call on 'super' needs
                // the 'this' of the method, not a copy of it. The address of a struct that never changes is taken where it is
                // needed (runtime semantics 11.5).
                var isStruct = receiver.Type.IsValueType;
                Action loadReceiver = () => EmitReceiver(call);
                int slot;
                if (receiver is BoundCastExpression { Kind: CastKind.InPlace, Operand: var @object })
                {
                    // Both use the object, and not the address of the struct in it.
                    Visit(@object);
                    slot = _locals.Count;
                    _locals.Add((@object.Type, IsReference: false));
                    _il.StoreLocal(slot);
                    EmitArgumentsAndDefaults(
                        call.Function, declaration, ArgumentsByParameter(call), () => LoadAs(ILOpCode.Castclass, declaration.DeclaringType), () => LoadAs(ILOpCode.Unbox, receiver.Type));
                    EmitCallInstruction(call, FindTarget(call));
                    return;
                }

                if (!call.IsSuperCall && !(isStruct && Places.HasFixedAddress(receiver)))
                {
                    EmitReceiver(call);
                    slot = _locals.Count;
                    _locals.Add((receiver.Type, IsReference: isStruct));
                    _il.StoreLocal(slot);
                    loadReceiver = () => _il.LoadLocal(slot, isAddress: isStruct);
                }

                // The defaults of an interface method are computed on an object, which for a struct is a copy.
                Action loadObject = loadReceiver;
                if (isStruct && call.ReceiverPassing != ReceiverPassing.Boxed)
                {
                    loadObject = () =>
                    {
                        loadReceiver();
                        _il.OpCode(ILOpCode.Ldobj);
                        _il.Token(_context.References.GetType(receiver.Type));
                        EmitBox(receiver.Type);
                    };
                }

                EmitArgumentsAndDefaults(call.Function, declaration, ArgumentsByParameter(call), loadObject, loadReceiver);
                EmitCallInstruction(call, FindTarget(call));
                return;

                void LoadAs(ILOpCode cast, TypeSymbol type)
                {
                    _il.LoadLocal(slot);
                    _il.OpCode(cast);
                    _il.Token(_context.References.GetType(type));
                }
            }

            EmitCallThroughDefaultStub(call);
            return;
        }

        if (call.Function is ZeroValueConstructor)
        {
            EmitZeroValue(call.Type);
            return;
        }

        var method = FindTarget(call);
        EmitReceiver(call);
        for (var i = 0; i < call.Arguments.Count; i++)
        {
            if (call.ParameterOf(i).ReferenceKind != ReferenceKind.None)
                EmitAddress(call.Arguments[i]);
            else
                Visit(call.Arguments[i]);
        }

        EmitCallInstruction(call, method);
    }

    /// <summary>
    /// Emits the instruction that calls <paramref name="method"/>, the target of <paramref name="call"/>, once its receiver
    /// and its arguments are on the stack.
    /// </summary>
    private void EmitCallInstruction(BoundCallExpression call, CallTarget method)
    {
        switch (call.ReceiverPassing)
        {
            case var _ when call.InitializesReceiver:
                _il.Call(method.OnExistingObject());
                break;
            case ReceiverPassing.None when call.Function is ConstructorSymbol or MetadataMethod { IsConstructor: true }:
                _il.NewObject(method);
                break;
            case ReceiverPassing.None or ReceiverPassing.Address:
                _il.Call(method);
                EmitCastOfResult(call);
                break;
            case ReceiverPassing.ConstrainedAddress:
                _il.CallVirtual(method, constrainedType: _context.References.GetType(call.Receiver!.Type));
                EmitCastOfResult(call);
                break;
            // Also for a method that is not virtual, so that a call on null throws at the call.
            case ReceiverPassing.Reference or ReceiverPassing.Boxed:
                EmitCallOnObject(call, method);
                EmitCastOfResult(call);
                break;
            default:
                throw new UnreachableException($"Unexpected receiver passing '{call.ReceiverPassing}'.");
        }
    }

    /// <summary>
    /// Gets the .NET method that the instruction for <paramref name="call"/> names.
    /// </summary>
    private CallTarget FindTarget(BoundCallExpression call)
        => FindCalled(call) is var called && called is MetadataMethod method ? _context.References.GetMethodReference(method)
            : _context.Functions.TryGetValue(called, out var target) ? target
            : throw new UnreachableException($"No method definition for function '{call.Function.Name}'.");

    /// <summary>
    /// Gets the function that the instruction for <paramref name="call"/> names: its own, or for an override in an interface
    /// one that it overrides, if possible with the same return type. For a call on <c>super</c> it is the one that runs.
    /// </summary>
    private static FunctionSymbol FindCalled(BoundCallExpression call)
    {
        var function = call.Function;
        if (call.Receiver is BoundSelfExpression { SuperType: not null } super)
            return call.HiddenOverride ?? super.FindRunning(function);

        return function.CalledThrough.FirstOrDefault(overridden => overridden.ReturnType.DotNetType == function.ReturnType.DotNetType) ?? function.CalledThrough.FirstOrDefault(function);
    }

    /// <summary>
    /// Casts the result of <paramref name="call"/> if it names a function with a less specific return type (see
    /// <see cref="FindCalled"/>). Every override of the one that is meant returns an object of its type. The one that runs on
    /// <c>super</c> has the same type or a more specific one, unless it is an explicit implementation, which has the type of what
    /// it implements.
    /// </summary>
    private void EmitCastOfResult(BoundCallExpression call)
    {
        if (call.IsSuperCall && call.Function.ExplicitlyImplemented.IsEmpty || FindCalled(call).MetadataReturnType.DotNetType == call.Function.ReturnType.DotNetType)
            return;

        _il.OpCode(ILOpCode.Castclass);
        _il.Token(_context.References.GetType(call.Function.ReturnType));
    }

    /// <summary>
    /// Emits the instruction that calls <paramref name="target"/> on an object: the override of the object's class
    /// runs, unless <paramref name="call"/> is one on <c>super</c>.
    /// </summary>
    private void EmitCallOnObject(BoundCallExpression call, CallTarget target)
    {
        if (call.IsSuperCall)
            _il.Call(target);
        else
            _il.CallVirtual(target);
    }

    /// <summary>
    /// Pushes the receiver of <paramref name="call"/>, if it has one, in the form its method takes it.
    /// </summary>
    private void EmitReceiver(BoundCallExpression call)
    {
        if (call.Receiver is not { } receiver)
            return;

        if (call.NeedsReceiverCopy)
            throw new UnreachableException($"A receiver of '{call.Function.Name}' that is not stored in a local is not expected after lowering.");

        if (call.ReceiverPassing is ReceiverPassing.Reference or ReceiverPassing.Boxed)
        {
            Visit(receiver);
            if (call.ReceiverPassing == ReceiverPassing.Boxed)
                EmitBox(receiver.Type);
        }
        else
        {
            EmitAddress(receiver);
        }
    }

    /// <summary>
    /// Replaces the value of <paramref name="type"/>, a value type, on top of the stack by an
    /// object that holds a copy of it.
    /// </summary>
    private void EmitBox(TypeSymbol type)
    {
        _il.OpCode(ILOpCode.Box);
        _il.Token(_context.References.GetType(type));
    }

    /// <summary>
    /// Pushes <paramref name="receiver"/> as an instruction that uses one of its fields takes it:
    /// an object, or the address of a struct.
    /// </summary>
    private void EmitObjectOrAddress(BoundExpression receiver)
    {
        if (receiver.Type.IsValueType)
            EmitAddress(receiver);
        else
            Visit(receiver);
    }

    /// <summary>
    /// Pushes the address of <paramref name="place"/> (see <see cref="BoundExpression.IsPlace"/>).
    /// </summary>
    private void EmitAddress(BoundExpression place)
    {
        switch (place)
        {
            case BoundParameterExpression { Parameter: var reference } when IsReference(reference):
                _il.LoadArgument(_firstParameter + reference.Ordinal, isAddress: true);
                break;
            case BoundParameterExpression parameter:
                _il.LoadArgumentAddress(_firstParameter + parameter.Parameter.Ordinal);
                break;
            case BoundSelfExpression:
                _il.LoadSelfAddress();
                break;
            case BoundVariableExpression variable:
                if (variable.Variable.IsReference)
                    _il.LoadLocal(SlotOf(variable.Variable), isAddress: true);
                else
                    _il.LoadLocalAddress(SlotOf(variable.Variable));
                break;
            // The address of a `volatile` field is taken only for a `ref` or `out` parameter.
            case BoundFieldExpression { Field: ({ IsConstant: false, IsReadOnly: false } or BackingFieldSymbol { IsStatic: false }) and var field, Receiver: var receiver }:
                if (receiver is not null)
                    EmitObjectOrAddress(receiver);
                _il.OpCode(field.IsStatic ? ILOpCode.Ldsflda : ILOpCode.Ldflda);
                _il.Token(TokenOf(field));
                break;
            case BoundElementExpression element:
                Visit(element.Array);
                Visit(element.Index);
                _il.OpCode(ILOpCode.Ldelema);
                _il.Token(_context.References.GetType(element.Type));
                break;
            case BoundCastExpression { Kind: CastKind.InPlace } cast:
                Visit(cast.Operand);
                _il.OpCode(ILOpCode.Unbox);
                _il.Token(_context.References.GetType(cast.Type));
                break;
            case BoundBlockExpression { Value: { } value } block:
                foreach (var statement in block.Statements)
                    Visit(statement);
                EmitAddress(value);
                break;
            default:
                throw new UnreachableException($"'{place.GetType().Name}' is not a place, so it has no address.");
        }
    }

    /// <summary>
    /// Emits <paramref name="code"/>, which reads or writes <paramref name="field"/>.
    /// </summary>
    private void EmitFieldAccess(IFieldSymbol field, ILOpCode code)
    {
        if (field.IsVolatile)
            _il.OpCode(ILOpCode.Volatile);
        _il.OpCode(code);
        _il.Token(TokenOf(field));
    }

    /// <summary>
    /// Gets what an instruction that uses <paramref name="field"/> refers to.
    /// </summary>
    private EntityHandle TokenOf(IFieldSymbol field) => field switch
    {
        MetadataField referenced => _context.References.GetFieldReference(referenced),
        BackingFieldSymbol declared => _context.BackingFields[declared],
        _ => throw new UnreachableException($"Unexpected field '{field}'."),
    };

    /// <summary>
    /// Emits <paramref name="opCode"/>, one of the <see cref="ElementInstructions"/> of <paramref name="type"/>.
    /// </summary>
    private void EmitElementAccess(TypeSymbol type, ILOpCode opCode)
    {
        _il.OpCode(opCode);
        if (opCode is ILOpCode.Ldelem or ILOpCode.Stelem)
            _il.Token(_context.References.GetType(type));
    }

    /// <summary>
    /// Gets the instructions that read and write an element of an array of <paramref name="type"/>.
    /// Only those for a .NET struct or enum name the type; IL verification does not accept them
    /// for a <c>Bool</c> or a <c>Char</c>.
    /// </summary>
    private static (ILOpCode Load, ILOpCode Store) ElementInstructions(TypeSymbol type) => (type as PrimitiveTypeSymbol)?.SpecialType switch
    {
        SpecialType.Bool or SpecialType.UInt8 => (ILOpCode.Ldelem_u1, ILOpCode.Stelem_i1),
        SpecialType.Int8 => (ILOpCode.Ldelem_i1, ILOpCode.Stelem_i1),
        SpecialType.Int16 => (ILOpCode.Ldelem_i2, ILOpCode.Stelem_i2),
        SpecialType.UInt16 or SpecialType.Char => (ILOpCode.Ldelem_u2, ILOpCode.Stelem_i2),
        SpecialType.Int => (ILOpCode.Ldelem_i4, ILOpCode.Stelem_i4),
        SpecialType.UInt32 => (ILOpCode.Ldelem_u4, ILOpCode.Stelem_i4),
        SpecialType.Long or SpecialType.UInt64 => (ILOpCode.Ldelem_i8, ILOpCode.Stelem_i8),
        SpecialType.NInt or SpecialType.NUInt => (ILOpCode.Ldelem_i, ILOpCode.Stelem_i),
        SpecialType.Float => (ILOpCode.Ldelem_r4, ILOpCode.Stelem_r4),
        SpecialType.Double => (ILOpCode.Ldelem_r8, ILOpCode.Stelem_r8),
        _ => type.IsValueType ? (ILOpCode.Ldelem, ILOpCode.Stelem) : (ILOpCode.Ldelem_ref, ILOpCode.Stelem_ref),
    };

    /// <summary>
    /// Emits a call that leaves parameters to their defaults: it passes, in parameter
    /// order, each argument where the call has one and the zero value of the parameter
    /// where it does not, then the masks that mark the parameters without an argument,
    /// and calls the function's <c>$default</c> stub.
    /// </summary>
    private void EmitCallThroughDefaultStub(BoundCallExpression call)
    {
        if (!_context.DefaultStubs.TryGetValue(call.Function, out var stub))
            throw new UnreachableException($"No '{DefaultStub.Suffix}' stub for function '{call.Function.Name}'.");

        EmitReceiver(call);
        var arguments = ArgumentsByParameter(call);
        for (var i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] is { } argument)
                Visit(argument);
            else
                EmitZeroValue(call.Function.Parameters[i].Type);
        }

        EmitMasks(arguments);
        if (call.ReceiverPassing == ReceiverPassing.Reference)
            EmitCallOnObject(call, stub);
        else
            _il.Call(stub);
    }

    /// <summary>
    /// Pushes the arguments of a call of <paramref name="function"/>, a constructor or a method that can be overridden,
    /// that leaves parameters to their defaults. It evaluates the arguments there are, in parameter order, into
    /// locals, lets the <see cref="DefaultStub"/> store the defaults of the others in theirs, and reads all of them.
    /// </summary>
    /// <param name="function">The function that is called.</param>
    /// <param name="declaration">The one that declares the defaults, which <paramref name="function"/> may override or implement.</param>
    /// <param name="arguments">For each parameter, its argument, or <see langword="null"/> if it is omitted.</param>
    /// <param name="loadObject">Pushes the object that the defaults are computed on, or <see langword="null"/> for a constructor.</param>
    /// <param name="loadReceiver">Pushes what a method is called on, which comes before the arguments, or <see langword="null"/> for a constructor.</param>
    private void EmitArgumentsAndDefaults(
        FunctionSymbol function, FunctionSymbol declaration, BoundExpression?[] arguments, Action? loadObject = null, Action? loadReceiver = null)
    {
        if (!_context.DefaultStubs.TryGetValue(declaration, out var stub))
            throw new UnreachableException($"No '{DefaultStub.Suffix}' stub for '{function.DisplayName}'.");

        // The locals of this call are its own, since an argument can contain another call.
        // What one of an omitted argument holds does not matter: it is always overwritten.
        var parameters = function.Parameters;
        var firstSlot = _locals.Count;
        _locals.AddRange(parameters.Select(static parameter => (parameter.Type, IsReference: false)));
        for (var i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] is not { } argument)
                continue;

            Visit(argument);
            _il.StoreLocal(firstSlot + i);
        }

        loadObject?.Invoke();
        for (var i = 0; i < arguments.Length; i++)
        {
            if (declaration.Parameters[i].HasDefault)
                _il.LoadLocalAddress(firstSlot + i);
            else
                _il.LoadLocal(firstSlot + i);
        }

        EmitMasks(arguments);
        _il.Call(stub);
        loadReceiver?.Invoke();
        for (var i = 0; i < arguments.Length; i++)
            _il.LoadLocal(firstSlot + i);
    }

    /// <summary>
    /// Gets, for each parameter of the function of <paramref name="call"/>, the argument that fills it,
    /// or <see langword="null"/> if it is left to its default.
    /// </summary>
    private static BoundExpression?[] ArgumentsByParameter(BoundCallExpression call)
    {
        var arguments = new BoundExpression?[call.Function.Parameters.Count];
        for (var i = 0; i < call.Arguments.Count; i++)
            arguments[call.ParameterForArgument?[i] ?? i] = call.Arguments[i];
        return arguments;
    }

    /// <summary>
    /// Pushes the masks that mark the parameters without an argument in <paramref name="arguments"/>.
    /// </summary>
    private void EmitMasks(BoundExpression?[] arguments)
    {
        var masks = new int[DefaultStub.MaskCount(arguments.Length)];
        for (var i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] is null)
                masks[DefaultStub.MaskOf(i)] |= DefaultStub.MaskBit(i);
        }

        foreach (var mask in masks)
            _il.LoadConstantI4(mask);
    }

    /// <summary>
    /// Pushes the zero value of <paramref name="type"/>: <c>null</c> for a reference
    /// type, and all bits zero otherwise.
    /// </summary>
    private void EmitZeroValue(TypeSymbol type)
    {
        if (type is NamedTypeSymbol { IsValueType: true } or NullableTypeSymbol { IsValueType: true })
        {
            // The slot is written and read at once, so every zero value of the type can use the same one.
            if (!_zeroValueSlots.TryGetValue(type, out var slot))
            {
                slot = _locals.Count;
                _locals.Add((type, IsReference: false));
                _zeroValueSlots.Add(type, slot);
            }

            _il.LoadLocalAddress(slot);
            _il.OpCode(ILOpCode.Initobj);
            _il.Token(_context.References.GetType(type));
            _il.LoadLocal(slot);
            return;
        }

        if (!type.IsValueType && type.HasValue)
        {
            _il.OpCode(ILOpCode.Ldnull);
            return;
        }

        switch ((type as PrimitiveTypeSymbol)?.SpecialType)
        {
            case SpecialType.Long or SpecialType.UInt64:
                _il.LoadConstantI8(0);
                break;
            case SpecialType.Float:
                _il.LoadConstantR4(0);
                break;
            case SpecialType.Double:
                _il.LoadConstantR8(0);
                break;
            case SpecialType.Bool or SpecialType.Char
                or SpecialType.Int8 or SpecialType.UInt8
                or SpecialType.Int16 or SpecialType.UInt16
                or SpecialType.Int or SpecialType.UInt32:
                _il.LoadConstantI4(0);
                break;
            case SpecialType.NInt or SpecialType.NUInt:
                _il.LoadConstantI4(0);
                EmitConversionToNativeInteger(type);
                break;
            default:
                throw new UnreachableException($"Type '{type.Name}' has no zero value to pass.");
        }
    }
}
