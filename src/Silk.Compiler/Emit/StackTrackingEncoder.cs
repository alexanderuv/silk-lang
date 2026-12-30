using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Silk.Compiler.Emit;

/// <summary>
/// Writes the IL of a method body and tracks how many values are on the stack, for the <c>maxstack</c> of the method.
/// An instruction that would make the body invalid throws, because it is a bug of the emitter.
/// </summary>
/// <remarks>
/// <c>maxstack</c> must also cover code that never runs. It starts there from an empty stack, and a pop from an empty one
/// leaves it empty, because a path that runs would have pushed the value.
/// </remarks>
/// <param name="returnsValue">Whether the method returns a value.</param>
/// <param name="omitsUnreachable">Whether code that never runs is left out.</param>
internal sealed class StackTrackingEncoder(bool returnsValue, bool omitsUnreachable = false)
{
    private readonly bool _returnsValue = returnsValue;
    private readonly Dictionary<LabelHandle, int> _labelDepths = new();
    private readonly Dictionary<LabelHandle, int> _unreachableLabelDepths = new();
    private readonly HashSet<LabelHandle> _markedLabels = [];

    // How many values are below each address on the stack. A branch over an address is valid IL, but the JIT of .NET 10
    // can compile it wrongly, so it throws.
    private readonly Stack<int> _addresses = [];

    private readonly InstructionEncoder _encoder = new(new BlobBuilder(), new ControlFlowBuilder());

    public bool OmitsUnreachable { get; } = omitsUnreachable;

    public int Offset => _encoder.Offset;

    /// <summary>
    /// How many values are on the stack. In code that never runs, it is only what <c>maxstack</c> has to cover.
    /// </summary>
    public int Depth { get; private set; }

    public int MaxDepth { get; private set; }

    /// <summary>Whether the next instruction can run.</summary>
    public bool IsReachable { get; private set; } = true;

    /// <summary>Whether the last instruction that was written never runs.</summary>
    public bool EndsUnreachable { get; private set; }

    private bool IsOmitted => OmitsUnreachable && !IsReachable;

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

    public void Token(EntityHandle handle)
    {
        if (!IsOmitted)
            _encoder.Token(handle);
    }

    public void LoadConstantI4(int value)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadConstantI4(value);
    }

    public void LoadConstantI8(long value)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadConstantI8(value);
    }

    public void LoadConstantR4(float value)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadConstantR4(value);
    }

    public void LoadConstantR8(double value)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadConstantR8(value);
    }

    public void LoadString(UserStringHandle handle)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 0, push: 1);
        _encoder.LoadString(handle);
    }

    /// <param name="isAddress">Whether the local holds the address of a variable.</param>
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

    public void StoreLocal(int slot)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 1, push: 0);
        _encoder.StoreLocal(slot);
    }

    /// <param name="isAddress">Whether the argument is the address of a variable.</param>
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

    public void LoadSelfAddress() => LoadArgument(0, isAddress: true);

    public void StoreArgument(int index)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: 1, push: 0);
        _encoder.StoreArgument(index);
    }

    public void LoadLocalAddress(int slot)
    {
        if (!StartInstruction())
            return;

        PushAddress(pop: 0);
        _encoder.LoadLocalAddress(slot);
    }

    public void LoadArgumentAddress(int index)
    {
        if (!StartInstruction())
            return;

        PushAddress(pop: 0);
        _encoder.LoadArgumentAddress(index);
    }

    public void Call(CallTarget target)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: target.ParameterCount, push: target.ReturnsValue ? 1 : 0);
        _encoder.Call(target.Method);
    }

    /// <summary>
    /// Writes a <c>callvirt</c>. With <paramref name="constrainedType"/>, the receiver is the address of a value of
    /// that type.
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

    public void NewObject(CallTarget target)
    {
        if (!StartInstruction())
            return;

        Adjust(pop: target.ParameterCount, push: target.ReturnsValue ? 1 : 0);
        _encoder.OpCode(ILOpCode.Newobj);
        _encoder.Token(target.Method);
    }

    public LabelHandle DefineLabel() => _encoder.DefineLabel();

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
    /// Marks the next instruction as the target of <paramref name="label"/>, which can make it reachable again.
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

    /// <summary>Starts a <c>try</c> block, where the stack must be empty unless it never runs.</summary>
    public ProtectedRegion BeginTry()
    {
        Check(!IsReachable || Depth == 0, $"The 'try' at IL offset {Offset} starts with {Depth} value(s) on the stack.");
        return new ProtectedRegion(MarkBoundary(), IsReachable);
    }

    /// <summary>Starts a handler, which can run if the <c>try</c> block can. The exception is on the stack.</summary>
    public void BeginCatch(ProtectedRegion region, EntityHandle exceptionType)
    {
        region.Handlers.Add((EndBlock(), exceptionType));
        IsReachable = region.IsReachable;
        if (!IsOmitted)
            Adjust(pop: 0, push: 1);
    }

    public void BeginFinally(ProtectedRegion region)
    {
        region.Handlers.Add((EndBlock(), null));
        IsReachable = region.IsReachable;
    }

    /// <summary>
    /// Ends the last handler. A region in another one ends first, so inner ones are listed first, as the runtime needs
    /// them.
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

    /// <summary>Ends a block, whose end control never reaches.</summary>
    private LabelHandle EndBlock()
    {
        Check(!IsReachable, $"Control falls out of a protected block at IL offset {Offset}.");
        return MarkBoundary();
    }

    // No branch goes to it, so it says nothing about the stack.
    private LabelHandle MarkBoundary()
    {
        var label = _encoder.DefineLabel();
        _encoder.MarkLabel(label);
        return label;
    }

    /// <summary>
    /// Records how many values are on the stack at a label. Every path to it must have the same number.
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

    public int AddMethodBody(MethodBodyStreamEncoder stream, StandaloneSignatureHandle localVariablesSignature)
        => stream.AddMethodBody(
            _encoder,
            maxStack: MaxDepth,
            localVariablesSignature: localVariablesSignature,
            attributes: MethodBodyAttributes.InitLocals);

    /// <summary>Records whether the next instruction can run, and returns whether to write it.</summary>
    private bool StartInstruction()
    {
        if (IsOmitted)
            return false;

        EndsUnreachable = !IsReachable;
        return true;
    }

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

    /// <param name="isReachable">Whether the block can run.</param>
    internal sealed class ProtectedRegion(LabelHandle start, bool isReachable)
    {
        public LabelHandle Start { get; } = start;

        public bool IsReachable { get; } = isReachable;

        /// <summary>
        /// Gets the start of each handler, where the block before it ends, and its type, or <see langword="null"/> for
        /// a <c>finally</c>.
        /// </summary>
        public List<(LabelHandle Start, EntityHandle? ExceptionType)> Handlers { get; } = [];
    }
}
