using System.Reflection.Metadata;
using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Emit;

/// <summary>
/// The bodies of the methods that the compiler generates to compare structs (rule 4.4.5 and
/// runtime semantics 11.1). They use the backing fields.
/// </summary>
internal sealed partial class MethodBodyEmitter
{
    /// <summary>
    /// Emits the body of <c>Equals</c> of a struct with another value of it, which compares each
    /// property up to the first that differs.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="struct">The struct.</param>
    /// <param name="properties">The type and the backing field of each property.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitEquals(MethodBodyContext context, StructSymbol @struct, ReadOnlySpan<(TypeSymbol Type, FieldDefinitionHandle Field)> properties)
    {
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Bool, @struct);
        var il = emitter._il;
        var different = il.DefineLabel();
        foreach (var (type, field) in properties)
        {
            var equality = OperatorTable.PropertyEquality(type);
            if (equality.ComparedType is { } compared)
                il.Call(context.References.GetEqualityComparer(compared).GetDefault);
            il.LoadSelfAddress();
            il.OpCode(ILOpCode.Ldfld);
            il.Token(field);
            il.LoadArgumentAddress(1);
            il.OpCode(ILOpCode.Ldfld);
            il.Token(field);
            if (equality.BranchWhenFalse is { } branch)
            {
                il.Branch(branch, different);
            }
            else
            {
                emitter.EmitOperator(equality);
                il.Branch(ILOpCode.Brfalse, different);
            }
        }

        il.LoadConstantI4(1);
        il.OpCode(ILOpCode.Ret);
        if (!properties.IsEmpty)
        {
            il.MarkLabel(different);
            il.LoadConstantI4(0);
            il.OpCode(ILOpCode.Ret);
        }

        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of <c>Equals</c> of a struct with another value of it where the program declares the one with an object,
    /// which it calls with the boxed value (rule 4.4.6).
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="type">The struct.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitEqualsByOverride(MethodBodyContext context, StructSymbol type)
    {
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Bool, type);
        var il = emitter._il;
        il.LoadSelfAddress();
        il.LoadArgument(1);
        il.OpCode(ILOpCode.Box);
        il.Token(context.References.GetType(type));
        il.Call(context.Functions[type.ObjectEqualsMethod]);
        il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of <c>Equals</c> of a struct with an object, which only a boxed value of the
    /// same struct can equal.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="type">The struct.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitEqualsWithObject(MethodBodyContext context, StructSymbol type)
    {
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Bool, type);
        var il = emitter._il;
        var different = il.DefineLabel();
        il.LoadArgument(1);
        il.OpCode(ILOpCode.Isinst);
        il.Token(context.References.GetType(type));
        il.Branch(ILOpCode.Brfalse, different);
        il.LoadSelfAddress();
        il.LoadArgument(1);
        il.OpCode(ILOpCode.Unbox_any);
        il.Token(context.References.GetType(type));
        il.Call(context.Functions[type.EqualsMethod]);
        il.OpCode(ILOpCode.Ret);
        il.MarkLabel(different);
        il.LoadConstantI4(0);
        il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of <c>GetHashCode</c> of a struct, which combines the hash codes of its
    /// properties. <c>System.HashCode</c> takes 0 for null, and the default comparer of a type
    /// finds only values with the same hash code equal.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="struct">The struct.</param>
    /// <param name="properties">The type and the backing field of each property.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitGetHashCode(MethodBodyContext context, StructSymbol @struct, ReadOnlySpan<(TypeSymbol Type, FieldDefinitionHandle Field)> properties)
    {
        const int HashCodeSlot = 0;
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Int, @struct);
        var il = emitter._il;
        emitter._locals.Add((context.References.HashCodeType, IsReference: false));
        il.LoadLocalAddress(HashCodeSlot);
        il.OpCode(ILOpCode.Initobj);
        il.Token(context.References.GetType(context.References.HashCodeType));
        foreach (var (type, field) in properties)
        {
            il.LoadLocalAddress(HashCodeSlot);
            il.LoadSelfAddress();
            il.OpCode(ILOpCode.Ldfld);
            il.Token(field);
            il.Call(context.References.GetHashCodeAdd(type));
        }

        il.LoadLocalAddress(HashCodeSlot);
        il.Call(context.References.GetHashCodeResult());
        il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }

    /// <summary>
    /// Emits the body of the .NET operator <c>==</c> or <c>!=</c> of a struct, which calls its <c>Equals</c>.
    /// </summary>
    /// <param name="context">What the method bodies share.</param>
    /// <param name="type">The struct.</param>
    /// <param name="isEqual">Whether the operator is <c>==</c>.</param>
    /// <returns>The offset of the body in the IL stream.</returns>
    public static int EmitEqualityOperator(MethodBodyContext context, StructSymbol type, bool isEqual)
    {
        var emitter = new MethodBodyEmitter(context, TypeSymbol.Bool, selfType: null);
        var il = emitter._il;
        il.LoadArgumentAddress(0);
        il.LoadArgument(1);
        il.Call(context.Functions[type.EqualsMethod]);
        if (!isEqual)
            emitter.EmitLogicalNegation();
        il.OpCode(ILOpCode.Ret);
        return emitter.AddMethodBody();
    }
}
