using System.Collections.Frozen;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Syntax;

/// <param name="Compound">
/// The operator that a compound assignment applies, or <see langword="null"/> for <c>=</c>.
/// </param>
internal sealed record AssignmentOperatorInfo(
    AssignmentOperatorKind Kind,
    string Spelling,
    ImmutableArray<TokenKind> TokenSequence,
    BinaryOperatorKind? Compound);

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

    public static IReadOnlyDictionary<AssignmentOperatorKind, AssignmentOperatorInfo> ByKind => _byKind;

    private static AssignmentOperatorInfo Compound(AssignmentOperatorKind kind, BinaryOperatorKind binary)
    {
        var info = BinaryOperatorTable.ByKind[binary];
        return new(kind, info.Spelling + "=", [.. info.TokenSequence, TokenKind.Equals], binary);
    }
}
