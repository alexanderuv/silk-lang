namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Kinds of assignment operators.
/// </summary>
internal enum AssignmentOperatorKind
{
    Assign,       // =
    AddAssign,    // +=
    SubtractAssign, // -=
    MultiplyAssign, // *=
    DivideAssign, // /=
    ModuloAssign, // %=
}
