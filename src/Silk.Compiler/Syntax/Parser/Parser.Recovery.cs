using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Error recovery: the recovery set of each construct that skips tokens, and the one way
/// tokens are skipped.
/// </summary>
internal sealed partial class Parser
{
    /// <summary>
    /// A construct that skips the tokens it cannot parse, up to a token in its recovery set.
    /// </summary>
    private enum RecoveryConstruct
    {
        /// <summary>The declarations of a file.</summary>
        CompilationUnit,

        /// <summary>The members of a type body.</summary>
        TypeBody,

        /// <summary>The statements of a block.</summary>
        Block,

        /// <summary>The entries of a <c>when</c> body.</summary>
        WhenBody,

        /// <summary>The parts of an interpolated string.</summary>
        StringBody,

        /// <summary>The expression of a <c>${...}</c> interpolation.</summary>
        Interpolation,
    }

    /// <summary>
    /// True if the current token is in the recovery set of <paramref name="construct"/>: the
    /// end of the file, a closer an open delimiter awaits (the construct's own closer, or one an
    /// enclosing construct awaits), or a token that starts what can follow inside the construct.
    /// </summary>
    private bool IsInRecoverySet(RecoveryConstruct construct) =>
        IsAtEnd || IsAtAwaitedCloser() || construct switch
        {
            RecoveryConstruct.CompilationUnit => IsAtTopLevelDeclarationStart(),
            RecoveryConstruct.TypeBody => IsAtTypeMemberStart(),
            RecoveryConstruct.Block => CanStartStatement(),
            RecoveryConstruct.WhenBody => CanStartWhenEntry(),
            RecoveryConstruct.StringBody => Current.Kind is TokenKind.StringContent
                or TokenKind.InterpolatedIdentifier or TokenKind.InterpolationStart,
            RecoveryConstruct.Interpolation => false,
            _ => throw new ArgumentOutOfRangeException(nameof(construct), construct, null),
        };

    /// <summary>
    /// Skips the tokens from the current one up to the next token in the recovery set of
    /// <paramref name="construct"/>, and returns them for the caller to gather into one error
    /// node with one diagnostic. A delimiter the skipped tokens open is skipped whole, the
    /// recovery set not applying inside it: a closer it awaits is skipped with it, and a closer
    /// an enclosing construct awaits ends the run, since the run did not open it. A closer that
    /// nothing awaits is stray and skipped.
    /// </summary>
    private ImmutableArray<Token> SkipToRecoverySet(RecoveryConstruct construct)
    {
        var skipped = ImmutableArray.CreateBuilder<Token>();
        var openDelimiters = _awaitedClosers.Count;
        while (!IsAtEnd)
        {
            if (IsClosingDelimiter(Current.Kind) && _awaitedClosers.LastIndexOf(Current.Kind) is var awaitedAt and >= 0)
            {
                if (awaitedAt < openDelimiters)
                    break;
                skipped.Add(TakeExpected(Current.Kind));
                continue;
            }
            if (_awaitedClosers.Count == openDelimiters && IsInRecoverySet(construct))
                break;
            skipped.Add(Advance());
        }
        CloseDelimitersAbove(openDelimiters);
        return skipped.ToImmutable();
    }

    /// <summary>
    /// Skips the tokens up to the recovery set of <paramref name="construct"/>, which the
    /// current token is not in, into one error expression reported as unexpected.
    /// </summary>
    private ErrorExpression SkipToRecoverySetAsExpression(RecoveryConstruct construct)
    {
        Debug.Assert(!IsInRecoverySet(construct), "A skipped run starts at a token outside the recovery set.");
        var found = DescribeCurrent();
        var skipped = SkipToRecoverySet(construct);
        var span = TextSpan.FromBounds(skipped[0].Span.Start, skipped[^1].Span.End);
        var message = ReportAt(DiagnosticDescriptors.Parser.UnexpectedToken, span, found);
        return new ErrorExpression(span, message, skipped);
    }

    /// <summary>
    /// Skips the tokens up to the recovery set of <paramref name="construct"/> into one error
    /// node with the <paramref name="modifiers"/> before them, which start at token
    /// <paramref name="start"/>, and reports it with <paramref name="descriptor"/> over the node.
    /// </summary>
    private ErrorNode SkipToDeclaration(
        RecoveryConstruct construct,
        int start,
        ImmutableArray<Modifier> modifiers,
        DiagnosticDescriptor descriptor,
        params ReadOnlySpan<object> args)
    {
        var skipped = SkipToRecoverySet(construct);
        Debug.Assert(_position > start, "A declaration's modifiers, or the tokens skipped, are consumed.");
        var span = TextSpan.FromBounds(_tokens[start].Span.Start, _tokens[_position - 1].Span.End);
        var message = ReportAt(descriptor, span, args);
        return new ErrorNode(span, message, [.. modifiers], skipped);
    }
}
