namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Kinds of assignment operators.
/// </summary>
public enum AssignmentOperatorKind
{
    Assign,       // =
    AddAssign,    // +=
    SubtractAssign, // -=
    MultiplyAssign, // *=
    DivideAssign, // /=
    ModuloAssign, // %=
}
