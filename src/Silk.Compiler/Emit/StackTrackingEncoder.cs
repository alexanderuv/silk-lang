using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Silk.Compiler.Emit;

/// <summary>
/// Writes the IL of one method body and tracks the evaluation-stack depth of every
/// instruction it writes, so the method header's <c>maxstack</c> is the peak depth
/// the code actually reaches.
/// </summary>
/// <remarks>
/// <para>
/// After an instruction that never falls through (<c>br</c>, <c>leave</c>, <c>endfinally</c>, <c>ret</c>, <c>throw</c>, <c>rethrow</c>)
/// the code that follows is unreachable until a label that a branch from reachable code
/// already targets; that label's depth is the depth recorded at the branch.
/// </para>
/// <para>
/// The emitter still writes unreachable code (after a nested <c>return</c>, say), unless the encoder
/// omits it, and <c>maxstack</c> must cover it too (ECMA-335 III.1.7.5): it starts from an empty stack,
/// or at a label from the deepest branch to it, and a pop from an empty stack leaves it
/// empty, since such code may consume values that a reachable path would have pushed.
/// </para>
/// <para>
/// A depth that would go negative, a <c>ret</c> with anything on the stack besides the
/// return value, and branches that reach a label at different depths are emitter bugs
/// that would make the method invalid, so they throw.
/// </para>
/// <para>
/// So does a branch while the address of a variable, a field or an element is on the stack. That is
/// valid IL, but the JIT of .NET 10 can compile it wrongly (runtime semantics 11.5).
/// </para>
/// </remarks>
/// <param name="returnsValue">
/// Whether the method's <c>ret</c> leaves a return value on the stack.
/// </param>
/// <param name="omitsUnreachable">
/// Whether instructions and protected regions that can't be reached are left out.
/// </param>
internal sealed class StackTrackingEncoder(bool returnsValue, bool omitsUnreachable = false)
{
    private readonly bool _returnsValue = returnsValue;
    private readonly Dictionary<LabelHandle, int> _labelDepths = new();
    private readonly Dictionary<LabelHandle, int> _unreachableLabelDepths = new();
    private readonly HashSet<LabelHandle> _markedLabels = [];

    // How many values are below each address on the stack, from the bottom
    private readonly Stack<int> _addresses = [];

    private readonly InstructionEncoder _encoder = new(new BlobBuilder(), new ControlFlowBuilder());

    /// <summary>
    /// Whether instructions and protected regions that can't be reached are left out.
    /// </summary>
    public bool OmitsUnreachable { get; } = omitsUnreachable;

    /// <summary>
    /// The offset of the next instruction.
    /// </summary>
    public int Offset => _encoder.Offset;

    /// <summary>
    /// The number of values on the stack before the next instruction. In unreachable
    /// code, the depth assumed for <c>maxstack</c>: it starts from an empty stack, or at a
    /// label from the deepest branch to it, and never drops below 0.
    /// </summary>
    public int Depth { get; private set; }

    /// <summary>
    /// The largest depth any instruction leaves on the stack.
    /// </summary>
    public int MaxDepth { get; private set; }

    /// <summary>
    /// Whether the next instruction can run: control falls through to it or a branch in
    /// reachable code targets it.
    /// </summary>
    public bool IsReachable { get; private set; } = true;

    /// <summary>
    /// Whether the last instruction that was written is unreachable.
    /// </summary>
    public bool EndsUnreachable { get; private set; }

    // Whether the next instruction is left out
    private bool IsOmitted => OmitsUnreachable && !IsReachable;

    /// <summary>
    /// Writes an instruction without an operand.
    /// </summary>
    public void OpCode(ILOpCode code)
    {
        if (!StartInstruction())
            return;

        switch (code)
        {
            case ILOpCode.Ret:
                Check(!IsReachable || Depth == (_returnsValue ? 1 : 0),
                    $"'ret' at IL offset {Offset} leaves {Depth} value(s) on the stack, but the method returns {(_returnsValue ? "one" : "none")}.");
                EndReachability();
                break;
            case ILOpCode.Throw:
                Adjust(pop: 1, push: 0);
                EndReachability();
                break;
            case ILOpCode.Endfinally or ILOpCode.Rethrow:
                EndReachability();
                break;
            case ILOpCode.Ldnull or ILOpCode.Ldsfld:
                Adjust(pop: 0, push: 1);
                break;
            case ILOpCode.Ldsflda:
                PushAddress(pop: 0);
                break;
            case ILOpCode.Ldflda or ILOpCode.Unbox:
                PushAddress(pop: 1);
                break;
            case ILOpCode.Ldelema:
                PushAddress(pop: 2);
                break;
            case ILOpCode.Dup:
                Adjust(pop: 1, push: 2);
                break;
            case ILOpCode.Pop or ILOpCode.Initobj or ILOpCode.Stsfld:
                Adjust(pop: 1, push: 0);
                break;
            case ILOpCode.Stfld or ILOpCode.Stobj:
                Adjust(pop: 2, push: 0);
                break;
            case ILOpCode.Volatile or ILOpCode.Nop:
                break;
            case ILOpCode.Neg or ILOpCode.Newarr or ILOpCode.Box or ILOpCode.Unbox_any or ILOpCode.Isinst or ILOpCode.Castclass
                or ILOpCode.Ldfld or ILOpCode.Ldobj
                or ILOpCode.Conv_i or ILOpCode.Conv_u or ILOpCode.Conv_i1 or ILOpCode.Conv_u1 or ILOpCode.Conv_i2 or ILOpCode.Conv_u2
                or ILOpCode.Conv_i4 or ILOpCode.Conv_u4 or ILOpCode.Conv_i8 or ILOpCode.Conv_u8 or ILOpCode.Conv_r4 or ILOpCode.Conv_r8 or ILOpCode.Conv_r_un:
                Adjust(pop: 1, push: 1);
                break;
            case ILOpCode.Add or ILOpCode.Sub or ILOpCode.Mul or ILOpCode.And
                or ILOpCode.Div or ILOpCode.Div_un or ILOpCode.Rem or ILOpCode.Rem_un
                or (>= ILOpCode.Ldelem_i1 and <= ILOpCode.Ldelem_ref) or ILOpCode.Ldelem
                or ILOpCode.Ceq or ILOpCode.Clt or ILOpCode.Clt_un or ILOpCode.Cgt or ILOpCode.Cgt_un:
                Adjust(pop: 2, push: 1);
                break;
            case (>= ILOpCode.Stelem_i and <= ILOpCode.Stelem_ref) or ILOpCode.Stelem:
                Adjust(pop: 3, push: 0);
                break;
            default:
                throw new InvalidOperationException($"The stack effect of '{code}' is not known.");
        }

        _encoder.OpCode(code);
    }

    /// <summary>
    /// Writes the metadata token operand of the previous instruction.
    /// </summary>
    public void Token(EntityHandle handle)
    {
        if (!IsOmitted)
            _encoder.Token(handle);
    }

    /// <summary>
    /// Pushes a 32-bit integer constant.
    /// </summary>
    public void LoadConstantI4(int value)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadConstantI4(value);
    }

    /// <summary>
    /// Pushes a 64-bit integer constant.
    /// </summary>
    public void LoadConstantI8(long value)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadConstantI8(value);
    }

    /// <summary>
    /// Pushes a 32-bit floating-point constant.
    /// </summary>
    public void LoadConstantR4(float value)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadConstantR4(value);
    }

    /// <summary>
    /// Pushes a 64-bit floating-point constant.
    /// </summary>
    public void LoadConstantR8(double value)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadConstantR8(value);
    }

    /// <summary>
    /// Pushes a string literal.
    /// </summary>
    public void LoadString(UserStringHandle handle)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadString(handle);
    }

    /// <summary>
    /// Pushes the local in <paramref name="slot"/>, which <paramref name="isAddress"/> says holds
    /// the address of a variable.
    /// </summary>
    public void LoadLocal(int slot, bool isAddress = false)
    {
        if (!StartInstruction())
            return;

        if (isAddress)
            PushAddress(pop: 0);
        else
            Adjust(pop: 0, push: 1);
        _encoder.LoadLocal(slot);
    }

    /// <summary>
    /// Pops a value into the local in <paramref name="slot"/>.
    /// </summary>
    public void StoreLocal(int slot)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 1, push: 0);
        _encoder.StoreLocal(slot);
    }

    /// <summary>
    /// Pushes the argument at <paramref name="index"/>, which <paramref name="isAddress"/> says is
    /// the address of a variable. That of the struct that a method is called on is <see cref="LoadSelfAddress"/>.
    /// </summary>
    public void LoadArgument(int index, bool isAddress = false)
    {
        if (!StartInstruction())
            return;

        if (isAddress)
            PushAddress(pop: 0);
        else
            Adjust(pop: 0, push: 1);
        _encoder.LoadArgument(index);
    }

    /// <summary>
    /// Pushes argument 0 of a method of a struct, the address of the struct that it is called on.
    /// </summary>
    public void LoadSelfAddress() => LoadArgument(0, isAddress: true);

    /// <summary>
    /// Pops a value into the argument at <paramref name="index"/>.
    /// </summary>
    public void StoreArgument(int index)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 1, push: 0);
        _encoder.StoreArgument(index);
    }

    /// <summary>
    /// Pushes the address of the local in <paramref name="slot"/>.
    /// </summary>
    public void LoadLocalAddress(int slot)
    {
        if (!StartInstruction())
            return;

        PushAddress(pop: 0);
        _encoder.LoadLocalAddress(slot);
    }

    /// <summary>
    /// Pushes the address of the argument at <paramref name="index"/>.
    /// </summary>
    public void LoadArgumentAddress(int index)
    {
        if (!StartInstruction())
            return;

        PushAddress(pop: 0);
        _encoder.LoadArgumentAddress(index);
    }

    /// <summary>
    /// Writes a <c>call</c>, which pops the arguments and pushes the result, if any.
    /// </summary>
    public void Call(CallTarget target)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: target.ParameterCount, push: target.ReturnsValue ? 1 : 0);
        _encoder.Call(target.Method);
    }

    /// <summary>
    /// Writes a <c>callvirt</c>, which has the stack effect of <see cref="Call"/>. The receiver
    /// is an object, or, with <paramref name="constrainedType"/>, the address of a value of that type.
    /// </summary>
    public void CallVirtual(CallTarget target, EntityHandle constrainedType = default)
    {
        if (!StartInstruction())
            return;

        if (!constrainedType.IsNil)
        {
            _encoder.OpCode(ILOpCode.Constrained);
            _encoder.Token(constrainedType);
        }

        Adjust(pop: target.ParameterCount, push: target.ReturnsValue ? 1 : 0);
        _encoder.OpCode(ILOpCode.Callvirt);
        _encoder.Token(target.Method);
    }

    /// <summary>
    /// Writes a <c>newobj</c>, which pops the arguments of the constructor
    /// <paramref name="target"/> and pushes the new object or struct.
    /// </summary>
    public void NewObject(CallTarget target)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: target.ParameterCount, push: target.ReturnsValue ? 1 : 0);
        _encoder.OpCode(ILOpCode.Newobj);
        _encoder.Token(target.Method);
    }

    /// <summary>
    /// Defines a label to branch to and mark later.
    /// </summary>
    public LabelHandle DefineLabel() => _encoder.DefineLabel();

    /// <summary>
    /// Writes a branch to <paramref name="label"/>, which runs at the depth the branch
    /// leaves. Only <c>br</c> and <c>leave</c>, which empties the stack, never fall through.
    /// </summary>
    public void Branch(ILOpCode code, LabelHandle label)
    {
        if (!StartInstruction())
            return;

        var (pop, unconditional) = code switch
        {
            ILOpCode.Br => (0, true),
            ILOpCode.Leave => (Depth, true),
            ILOpCode.Brfalse or ILOpCode.Brtrue => (1, false),
            ILOpCode.Beq or ILOpCode.Bne_un or ILOpCode.Blt or ILOpCode.Blt_un or ILOpCode.Ble or ILOpCode.Ble_un
                or ILOpCode.Bgt or ILOpCode.Bgt_un or ILOpCode.Bge or ILOpCode.Bge_un => (2, false),
            _ => throw new InvalidOperationException($"The stack effect of '{code}' is not known."),
        };

        Adjust(pop, push: 0);
        if (IsReachable)
        {
            Check(_addresses.Count == 0, $"The branch at IL offset {Offset} leaves the address of a variable on the stack.");
            RecordLabelDepth(label);
        }
        else
        {
            _unreachableLabelDepths[label] = Math.Max(Depth, _unreachableLabelDepths.GetValueOrDefault(label));
        }

        if (unconditional)
            EndReachability();

        _encoder.Branch(code, label);
    }

    /// <summary>
    /// Marks <paramref name="label"/> at the next instruction. Code after an instruction
    /// that never falls through becomes reachable again if a branch targets the label.
    /// </summary>
    public void MarkLabel(LabelHandle label)
    {
        if (IsReachable)
        {
            RecordLabelDepth(label);
        }
        else if (_labelDepths.TryGetValue(label, out var depth))
        {
            Depth = depth;
            _addresses.Clear();
            IsReachable = true;
        }
        else if (_unreachableLabelDepths.TryGetValue(label, out var unreachableDepth))
        {
            Depth = Math.Max(Depth, unreachableDepth);
        }

        _markedLabels.Add(label);
        _encoder.MarkLabel(label);
    }

    /// <summary>
    /// Starts a <c>try</c> block at the next instruction, where the stack must be empty unless it never runs (runtime semantics 10.1).
    /// </summary>
    public ProtectedRegion BeginTry()
    {
        Check(!IsReachable || Depth == 0, $"The 'try' at IL offset {Offset} starts with {Depth} value(s) on the stack.");
        return new ProtectedRegion(MarkBoundary(), IsReachable);
    }

    /// <summary>
    /// Ends the <c>try</c> block of <paramref name="region"/>, or its last handler, and starts one for exceptions of
    /// <paramref name="exceptionType"/>. It can run if the <c>try</c> can, and the exception is on the stack.
    /// </summary>
    public void BeginCatch(ProtectedRegion region, EntityHandle exceptionType)
    {
        region.Handlers.Add((EndBlock(), exceptionType));
        IsReachable = region.IsReachable;
        if (!IsOmitted)
            Adjust(pop: 0, push: 1);
    }

    /// <summary>
    /// Ends the <c>try</c> block of <paramref name="region"/>, which has no other handler, and starts its <c>finally</c> block.
    /// </summary>
    public void BeginFinally(ProtectedRegion region)
    {
        region.Handlers.Add((EndBlock(), null));
        IsReachable = region.IsReachable;
    }

    /// <summary>
    /// Ends the last handler of <paramref name="region"/>. A region in another one ends before it, so inner ones are listed first,
    /// as the runtime needs them to be (ECMA-335 I.12.4.2).
    /// </summary>
    public void EndTry(ProtectedRegion region)
    {
        var end = EndBlock();
        if (OmitsUnreachable && !region.IsReachable)
            return;

        for (var i = 0; i < region.Handlers.Count; i++)
        {
            var (start, exceptionType) = region.Handlers[i];
            var handlerEnd = i + 1 < region.Handlers.Count ? region.Handlers[i + 1].Start : end;
            if (exceptionType is { } caught)
                _encoder.ControlFlowBuilder!.AddCatchRegion(region.Start, region.Handlers[0].Start, start, handlerEnd, caught);
            else
                _encoder.ControlFlowBuilder!.AddFinallyRegion(region.Start, region.Handlers[0].Start, start, handlerEnd);
        }
    }

    /// <summary>
    /// Ends a block that control leaves only by <c>leave</c>, <c>endfinally</c>, <c>throw</c>, <c>rethrow</c> or a loop without an end.
    /// </summary>
    private LabelHandle EndBlock()
    {
        Check(!IsReachable, $"Control falls out of a protected block at IL offset {Offset}.");
        return MarkBoundary();
    }

    // No branch targets it, so it says nothing about the stack.
    private LabelHandle MarkBoundary()
    {
        var label = _encoder.DefineLabel();
        _encoder.MarkLabel(label);
        return label;
    }

    /// <summary>
    /// Records the current depth as the depth at <paramref name="label"/>, which every
    /// path to the label must agree on.
    /// </summary>
    private void RecordLabelDepth(LabelHandle label)
    {
        if (_labelDepths.TryGetValue(label, out var recorded))
        {
            Check(recorded == Depth,
                $"A path reaches a label at IL offset {Offset} with {Depth} value(s) on the stack, but another reaches it with {recorded}.");
            return;
        }

        Check(!_markedLabels.Contains(label),
            $"A branch at IL offset {Offset} jumps back to a label in code that was emitted as unreachable.");
        _labelDepths[label] = Depth;
    }

    /// <summary>
    /// Writes the method body to <paramref name="stream"/>, with the peak depth as its
    /// <c>maxstack</c>, and returns the body's offset in the stream.
    /// </summary>
    public int AddMethodBody(MethodBodyStreamEncoder stream, StandaloneSignatureHandle localVariablesSignature)
        => stream.AddMethodBody(
            _encoder,
            maxStack: MaxDepth,
            localVariablesSignature: localVariablesSignature,
            attributes: MethodBodyAttributes.InitLocals);

    /// <summary>
    /// Records whether the next instruction can run, and returns whether to write it.
    /// </summary>
    private bool StartInstruction()
    {
        if (IsOmitted)
            return false;

        EndsUnreachable = !IsReachable;
        return true;
    }

    /// <summary>
    /// Marks the code after an instruction that never falls through as unreachable,
    /// starting from an empty stack.
    /// </summary>
    private void EndReachability()
    {
        IsReachable = false;
        Depth = 0;
        _addresses.Clear();
    }

    private void Adjust(int pop, int push)
    {
        if (IsReachable)
        {
            Check(Depth >= pop,
                $"The instruction at IL offset {Offset} pops {pop} value(s), but the stack holds {Depth}.");
            Depth -= pop;
        }
        else
        {
            Depth = Math.Max(Depth - pop, 0);
        }

        while (_addresses.TryPeek(out var below) && below >= Depth)
            _addresses.Pop();

        Depth += push;
        MaxDepth = Math.Max(MaxDepth, Depth);
    }

    /// <summary>
    /// Records that the next instruction pops <paramref name="pop"/> values and pushes an address.
    /// </summary>
    private void PushAddress(int pop)
    {
        Adjust(pop, push: 1);
        _addresses.Push(Depth - 1);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    /// <summary>
    /// A <c>try</c> block with its handlers, which are written after it.
    /// </summary>
    /// <param name="start">The start of the block.</param>
    /// <param name="isReachable">Whether the block can run.</param>
    internal sealed class ProtectedRegion(LabelHandle start, bool isReachable)
    {
        /// <summary>
        /// Gets the start of the <c>try</c> block.
        /// </summary>
        public LabelHandle Start { get; } = start;

        /// <summary>
        /// Gets whether the <c>try</c> block can run, and so its handlers.
        /// </summary>
        public bool IsReachable { get; } = isReachable;

        /// <summary>
        /// Gets the start of each handler, where the block before it ends, and the type of its exceptions, or <see langword="null"/> for a
        /// <c>finally</c> block.
        /// </summary>
        public List<(LabelHandle Start, EntityHandle? ExceptionType)> Handlers { get; } = [];
    }
}
