using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Silk.Compiler.Emit;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The encoder tracks the stack depth of each instruction it writes, and rejects
/// sequences that would make the method invalid.
/// </summary>
public sealed class StackTrackingEncoderTests
{
    [Fact]
    public void MaxDepth_IsThePeakDepth()
    {
        var il = new StackTrackingEncoder(returnsValue: true);
        il.LoadConstantI4(1);
        il.LoadConstantI4(2);
        il.LoadConstantI4(3);
        il.OpCode(ILOpCode.Add);
        il.OpCode(ILOpCode.Add);
        il.OpCode(ILOpCode.Ret);

        Assert.Equal(3, il.MaxDepth);
    }

    [Fact]
    public void Call_PopsItsArgumentsAndPushesItsResult()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.LoadConstantI4(1);
        il.LoadConstantI4(2);
        il.Call(new CallTarget(default(MethodDefinitionHandle), ParameterCount: 2, ReturnsValue: true));

        Assert.Equal(1, il.Depth);
        Assert.Equal(2, il.MaxDepth);
    }

    [Fact]
    public void CallVirtual_AndNewObject_HaveTheStackEffectOfTheirMethods()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.LoadLocalAddress(0);
        il.LoadArgumentAddress(0);
        il.CallVirtual(new CallTarget(default(MethodDefinitionHandle), ParameterCount: 2, ReturnsValue: true), constrainedType: default(TypeReferenceHandle));
        Assert.Equal(1, il.Depth);

        il.NewObject(new CallTarget(default(MethodDefinitionHandle), ParameterCount: 1, ReturnsValue: true));
        Assert.Equal(1, il.Depth);

        il.CallVirtual(new CallTarget(default(MethodDefinitionHandle), ParameterCount: 1, ReturnsValue: false));
        Assert.Equal(0, il.Depth);
        Assert.Equal(2, il.MaxDepth);
    }

    [Theory]
    [InlineData(ILOpCode.Ldelem)]
    [InlineData(ILOpCode.Ldelem_i1)]
    [InlineData(ILOpCode.Ldelem_ref)]
    [InlineData(ILOpCode.Ldelema)]
    public void ElementRead_TakesTheArrayAndTheIndex(ILOpCode opCode)
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.LoadArgument(0);
        il.LoadConstantI4(0);
        il.OpCode(opCode);

        Assert.Equal(1, il.Depth);
    }

    [Theory]
    [InlineData(ILOpCode.Stelem)]
    [InlineData(ILOpCode.Stelem_i)]
    [InlineData(ILOpCode.Stelem_ref)]
    public void ElementAssignment_TakesTheArrayTheIndexAndTheValue(ILOpCode opCode)
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.LoadArgument(0);
        il.LoadConstantI4(0);
        il.LoadConstantI4(1);
        il.OpCode(opCode);

        Assert.Equal(0, il.Depth);
    }

    [Fact]
    public void FieldInstructions_TakeTheObjectAndTheValue()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.OpCode(ILOpCode.Ldsflda);
        il.OpCode(ILOpCode.Ldflda);
        il.OpCode(ILOpCode.Volatile);
        il.OpCode(ILOpCode.Ldsfld);
        Assert.Equal(2, il.Depth);

        il.OpCode(ILOpCode.Stfld);
        Assert.Equal(0, il.Depth);

        il.LoadArgument(0);
        il.OpCode(ILOpCode.Ldfld);
        Assert.Equal(1, il.Depth);

        il.OpCode(ILOpCode.Stsfld);
        Assert.Equal(0, il.Depth);
        Assert.Equal(2, il.MaxDepth);
    }

    [Fact]
    public void StoreOfAStruct_TakesTheAddressAndTheValue()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.LoadArgument(0);
        il.LoadArgument(1);
        il.OpCode(ILOpCode.Stobj);

        Assert.Equal(0, il.Depth);
    }

    [Theory]
    [InlineData(ILOpCode.Isinst)]
    [InlineData(ILOpCode.Castclass)]
    [InlineData(ILOpCode.Unbox_any)]
    public void CastsAndTypeTests_ReplaceTheReference(ILOpCode opCode)
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.OpCode(ILOpCode.Ldnull);
        il.OpCode(opCode);

        Assert.Equal(1, il.Depth);
        Assert.Equal(1, il.MaxDepth);
    }

    [Fact]
    public void Box_LeavesOneValue_AndInitobjTakesTheAddress()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.LoadConstantI4(1);
        il.OpCode(ILOpCode.Box);
        Assert.Equal(1, il.Depth);

        il.OpCode(ILOpCode.Initobj);
        Assert.Equal(0, il.Depth);
    }

    [Theory]
    [InlineData(ILOpCode.Beq)]
    [InlineData(ILOpCode.Bne_un)]
    [InlineData(ILOpCode.Blt)]
    [InlineData(ILOpCode.Blt_un)]
    [InlineData(ILOpCode.Ble)]
    [InlineData(ILOpCode.Ble_un)]
    [InlineData(ILOpCode.Bgt)]
    [InlineData(ILOpCode.Bgt_un)]
    [InlineData(ILOpCode.Bge)]
    [InlineData(ILOpCode.Bge_un)]
    public void ComparisonBranch_PopsBothOperandsAndFallsThrough(ILOpCode branch)
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var target = il.DefineLabel();
        il.LoadConstantI4(1);
        il.LoadConstantI4(2);
        il.Branch(branch, target);

        Assert.True(il.IsReachable);
        Assert.Equal(0, il.Depth);

        il.MarkLabel(target);
        Assert.Equal(0, il.Depth);
        Assert.Equal(2, il.MaxDepth);
    }

    [Fact]
    public void Label_TakesTheDepthRecordedAtTheBranchToIt()
    {
        var il = new StackTrackingEncoder(returnsValue: true);
        var end = il.DefineLabel();
        il.LoadConstantI4(1);
        il.Branch(ILOpCode.Br, end);
        Assert.False(il.IsReachable);

        il.MarkLabel(end);

        Assert.True(il.IsReachable);
        Assert.Equal(1, il.Depth);
    }

    [Fact]
    public void UnreachableCode_CountsFromAnEmptyStackAndNeverBelowIt()
    {
        var il = new StackTrackingEncoder(returnsValue: true);
        il.LoadConstantI4(1);
        il.OpCode(ILOpCode.Ret);
        il.OpCode(ILOpCode.Add);
        il.LoadConstantI4(1);
        il.LoadConstantI4(1);

        Assert.False(il.IsReachable);
        Assert.Equal(3, il.Depth);
        Assert.Equal(3, il.MaxDepth);
    }

    [Fact]
    public void LabelInUnreachableCode_TakesTheDeepestUnreachableBranchToIt()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var label = il.DefineLabel();
        il.OpCode(ILOpCode.Ret);
        il.LoadConstantI4(1);
        il.LoadConstantI4(2);
        il.Branch(ILOpCode.Br, label);

        il.MarkLabel(label);

        Assert.False(il.IsReachable);
        Assert.Equal(2, il.Depth);
    }

    [Fact]
    public void EndsUnreachable_SaysWhetherTheLastInstructionCanRun()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var label = il.DefineLabel();
        il.LoadConstantI4(1);
        il.Branch(ILOpCode.Brtrue, label);
        il.OpCode(ILOpCode.Ret);
        Assert.False(il.EndsUnreachable);

        il.OpCode(ILOpCode.Ret);
        Assert.True(il.EndsUnreachable);

        il.MarkLabel(label);
        il.OpCode(ILOpCode.Ret);
        Assert.False(il.EndsUnreachable);
    }

    [Fact]
    public void OmittedUnreachableCode_IsNotWrittenOrCounted()
    {
        var il = new StackTrackingEncoder(returnsValue: false, omitsUnreachable: true);
        var skipped = il.DefineLabel();
        il.OpCode(ILOpCode.Ldnull);
        il.OpCode(ILOpCode.Throw);
        var end = il.Offset;

        var region = il.BeginTry();
        il.LoadConstantI4(1);
        il.LoadConstantI8(1);
        il.LoadConstantR4(1);
        il.LoadConstantR8(1);
        il.LoadString(default);
        il.LoadLocal(0);
        il.LoadLocalAddress(0);
        il.StoreLocal(0);
        il.LoadArgument(0);
        il.LoadArgumentAddress(0);
        il.StoreArgument(0);
        var target = new CallTarget(default(MethodDefinitionHandle), ParameterCount: 0, ReturnsValue: true);
        il.Call(target);
        il.CallVirtual(target, constrainedType: default(TypeReferenceHandle));
        il.NewObject(target);
        il.OpCode(ILOpCode.Ldsfld);
        il.Token(default(FieldDefinitionHandle));
        il.Branch(ILOpCode.Leave, skipped);
        il.BeginCatch(region, MetadataTokens.TypeReferenceHandle(1));
        il.OpCode(ILOpCode.Throw);
        il.EndTry(region);
        il.MarkLabel(skipped);
        il.OpCode(ILOpCode.Ret);

        Assert.Equal((end, 0, 1), (il.Offset, il.Depth, il.MaxDepth));
        Assert.False(il.IsReachable);
        Assert.False(il.EndsUnreachable);
    }

    [Fact]
    public void PoppingAnEmptyStack_Throws()
    {
        var il = new StackTrackingEncoder(returnsValue: false);

        var error = Assert.Throws<InvalidOperationException>(() => il.OpCode(ILOpCode.Pop));
        Assert.Equal("The instruction at IL offset 0 pops 1 value(s), but the stack holds 0.", error.Message);
    }

    [Fact]
    public void RetWithValuesBelowTheReturnValue_Throws()
    {
        var il = new StackTrackingEncoder(returnsValue: true);
        il.LoadConstantI4(1);
        il.LoadConstantI4(2);

        var error = Assert.Throws<InvalidOperationException>(() => il.OpCode(ILOpCode.Ret));
        Assert.Equal("'ret' at IL offset 2 leaves 2 value(s) on the stack, but the method returns one.", error.Message);
    }

    [Fact]
    public void RetWithAValueFromAVoidMethod_Throws()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.LoadConstantI4(1);

        var error = Assert.Throws<InvalidOperationException>(() => il.OpCode(ILOpCode.Ret));
        Assert.Equal("'ret' at IL offset 1 leaves 1 value(s) on the stack, but the method returns none.", error.Message);
    }

    public static TheoryData<string> AddressSources => [.. AddressInstructions.Keys];

    private static readonly Dictionary<string, Action<StackTrackingEncoder>> AddressInstructions = new()
    {
        ["local"] = static il => il.LoadLocalAddress(0),
        ["argument"] = static il => il.LoadArgumentAddress(0),
        ["reference in a local"] = static il => il.LoadLocal(0, isAddress: true),
        ["reference in an argument"] = static il => il.LoadArgument(1, isAddress: true),
        ["self"] = static il => il.LoadSelfAddress(),
        ["static field"] = static il => il.OpCode(ILOpCode.Ldsflda),
        ["field"] = static il =>
        {
            il.LoadLocal(0);
            il.OpCode(ILOpCode.Ldflda);
        },
        ["element"] = static il =>
        {
            il.LoadLocal(0);
            il.LoadConstantI4(0);
            il.OpCode(ILOpCode.Ldelema);
        },
    };

    [Theory]
    [MemberData(nameof(AddressSources))]
    public void BranchWithAnAddressOnTheStack_Throws(string source)
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        AddressInstructions[source](il);
        il.LoadConstantI4(1);

        var error = Assert.Throws<InvalidOperationException>(() => il.Branch(ILOpCode.Brtrue, il.DefineLabel()));
        Assert.EndsWith(" leaves the address of a variable on the stack.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BranchAfterAnAddressIsUsed_IsAllowed()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var end = il.DefineLabel();
        il.LoadConstantI4(1);
        il.LoadArgument(0, isAddress: true);
        il.OpCode(ILOpCode.Ldfld);
        il.Branch(ILOpCode.Beq, end);
        il.LoadLocal(0, isAddress: true);
        il.OpCode(ILOpCode.Pop);
        il.LoadConstantI4(1);
        il.Branch(ILOpCode.Brtrue, end);
        il.MarkLabel(end);

        Assert.Equal(0, il.Depth);
    }

    [Fact]
    public void PathsReachingALabelAtDifferentDepths_Throw()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var end = il.DefineLabel();
        il.LoadConstantI4(1);
        il.Branch(ILOpCode.Brfalse, end);
        il.LoadConstantI4(2);

        var error = Assert.Throws<InvalidOperationException>(() => il.MarkLabel(end));
        Assert.Equal("A path reaches a label at IL offset 7 with 1 value(s) on the stack, but another reaches it with 0.", error.Message);
    }

    [Fact]
    public void BranchBackToALabelInUnreachableCode_Throws()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var skip = il.DefineLabel();
        var dead = il.DefineLabel();
        il.Branch(ILOpCode.Br, skip);
        il.MarkLabel(dead);
        il.MarkLabel(skip);

        var error = Assert.Throws<InvalidOperationException>(() => il.Branch(ILOpCode.Br, dead));
        Assert.Equal("A branch at IL offset 5 jumps back to a label in code that was emitted as unreachable.", error.Message);
    }

    [Fact]
    public void OpCodeWithUnknownStackEffect_Throws()
    {
        var il = new StackTrackingEncoder(returnsValue: false);

        var error = Assert.Throws<InvalidOperationException>(() => il.OpCode(ILOpCode.Ldlen));
        Assert.Equal("The stack effect of 'Ldlen' is not known.", error.Message);
    }

    [Fact]
    public void Leave_EmptiesTheStackOfItsLabel()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var end = il.DefineLabel();
        var region = il.BeginTry();
        il.LoadConstantI4(1);
        il.LoadConstantI4(2);
        il.Branch(ILOpCode.Leave, end);
        Assert.False(il.IsReachable);

        il.BeginCatch(region, MetadataTokens.TypeReferenceHandle(1));
        Assert.True(il.IsReachable);
        Assert.Equal(1, il.Depth);
        il.OpCode(ILOpCode.Throw);

        il.EndTry(region);
        il.MarkLabel(end);
        Assert.True(il.IsReachable);
        Assert.Equal(0, il.Depth);
    }

    [Fact]
    public void Rethrow_PopsNothingAndNeverFallsThrough()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var end = il.DefineLabel();
        var region = il.BeginTry();
        il.Branch(ILOpCode.Leave, end);

        il.BeginCatch(region, MetadataTokens.TypeReferenceHandle(1));
        il.OpCode(ILOpCode.Pop);
        il.OpCode(ILOpCode.Rethrow);
        Assert.False(il.IsReachable);

        il.EndTry(region);
        il.MarkLabel(end);
        Assert.Equal((true, 0, 1), (il.IsReachable, il.Depth, il.MaxDepth));
    }

    [Fact]
    public void Finally_StartsAndEndsWithAnEmptyStack()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var end = il.DefineLabel();
        var region = il.BeginTry();
        il.Branch(ILOpCode.Leave, end);

        il.BeginFinally(region);
        Assert.True(il.IsReachable);
        Assert.Equal(0, il.Depth);
        il.OpCode(ILOpCode.Endfinally);
        Assert.False(il.IsReachable);

        il.EndTry(region);
        il.MarkLabel(end);
        Assert.True(il.IsReachable);
    }

    [Fact]
    public void TryOnANonEmptyStack_Throws()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        il.LoadConstantI4(1);

        var exception = Assert.Throws<InvalidOperationException>(() => il.BeginTry());
        Assert.Equal("The 'try' at IL offset 1 starts with 1 value(s) on the stack.", exception.Message);
    }

    [Fact]
    public void FallingOutOfAProtectedBlock_Throws()
    {
        var il = new StackTrackingEncoder(returnsValue: false);
        var region = il.BeginTry();

        var exception = Assert.Throws<InvalidOperationException>(() => il.BeginCatch(region, default(TypeReferenceHandle)));
        Assert.Equal("Control falls out of a protected block at IL offset 0.", exception.Message);
    }
}
