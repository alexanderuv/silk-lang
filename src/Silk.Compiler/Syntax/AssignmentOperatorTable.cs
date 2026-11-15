using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Canonical metadata for a single assignment operator.
/// </summary>
/// <param name="Kind">The operator's kind.</param>
/// <param name="Spelling">The canonical textual form of the operator.</param>
/// <param name="TokenSequence">The token kinds that spell the operator, in order.</param>
/// <param name="Compound">
/// For a compound assignment (<c>x op= e</c>, meaning <c>x = x op e</c>), the binary
/// operator it applies; <see langword="null"/> for a plain <c>=</c>.
/// </param>
internal sealed record AssignmentOperatorInfo(
    AssignmentOperatorKind Kind,
    string Spelling,
    ImmutableArray<TokenKind> TokenSequence,
    BinaryOperatorKind? Compound);

/// <summary>
/// Canonical metadata for Silk's assignment operators: the parser reads their token
/// sequences, and the binder reads their spellings and the binary operator a compound
/// assignment applies.
/// </summary>
internal static class AssignmentOperatorTable
{
    private static readonly FrozenDictionary<AssignmentOperatorKind, AssignmentOperatorInfo> _byKind = new AssignmentOperatorInfo[]
    {
        new(AssignmentOperatorKind.Assign, "=", [TokenKind.Equals], null),
        Compound(AssignmentOperatorKind.AddAssign,      BinaryOperatorKind.Add),
        Compound(AssignmentOperatorKind.SubtractAssign, BinaryOperatorKind.Subtract),
        Compound(AssignmentOperatorKind.MultiplyAssign, BinaryOperatorKind.Multiply),
        Compound(AssignmentOperatorKind.DivideAssign,   BinaryOperatorKind.Divide),
        Compound(AssignmentOperatorKind.ModuloAssign,   BinaryOperatorKind.Modulo),
    }.ToFrozenDictionary(entry => entry.Kind);

    /// <summary>
    /// Lookup of operator metadata by <see cref="AssignmentOperatorKind"/>.
    /// Every value in the enum is present exactly once.
    /// </summary>
    public static IReadOnlyDictionary<AssignmentOperatorKind, AssignmentOperatorInfo> ByKind => _byKind;

    /// <summary>
    /// A compound assignment is its binary operator's tokens followed by <c>=</c>.
    /// </summary>
    private static AssignmentOperatorInfo Compound(AssignmentOperatorKind kind, BinaryOperatorKind binary)
    {
        var info = BinaryOperatorTable.ByKind[binary];
        return new(kind, info.Spelling + "=", [.. info.TokenSequence, TokenKind.Equals], binary);
    }
}
