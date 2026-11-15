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

        /// <summary>
        /// The contents of a delimiter that holds a list or an expression rather than a body:
        /// parentheses, square brackets, an enum body or property accessors. Besides its
        /// closer, the <c>{</c> of a body or a declaration that can follow it ends what it skips.
        /// </summary>
        Delimited,

        /// <summary>The expression of a <c>${...}</c> interpolation; only its closer ends what it skips.</summary>
        Interpolation,

        /// <summary>
        /// What stands where a label's loop belongs: the rest of the line, up to a token that
        /// ends the enclosing construct (<c>,</c>, <c>:</c>, <c>;</c>, a <c>when</c> entry's
        /// <c>-&gt;</c> or an assignment operator).
        /// </summary>
        LoopLabel,

        /// <summary>As <see cref="LoopLabel"/>, in a condition, where the body's <c>{</c> also ends it.</summary>
        LoopLabelInCondition,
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
            RecoveryConstruct.Delimited => Check(TokenKind.OpenBrace) || IsAtTopLevelDeclarationStart() || IsAtTypeMemberStart(),
            RecoveryConstruct.Interpolation => false,
            RecoveryConstruct.LoopLabel => IsAtLoopLabelTargetEnd(),
            RecoveryConstruct.LoopLabelInCondition => IsAtLoopLabelTargetEnd() || Check(TokenKind.OpenBrace),
            _ => throw new ArgumentOutOfRangeException(nameof(construct), construct, null),
        };

    /// <summary>
    /// True if what stands where a label's loop belongs ends at the current token.
    /// </summary>
    private bool IsAtLoopLabelTargetEnd() =>
        IsAtStartOfLine()
        || Current.Kind is TokenKind.Comma or TokenKind.Colon or TokenKind.Semicolon
        || MatchInfixOperator() is { Parse: null }; // an assignment operator or '->'

    /// <summary>
    /// Skips the tokens from the current one up to the next token in the recovery set of
    /// <paramref name="construct"/>, and returns them for the caller to gather into one error
    /// node with one diagnostic. A delimiter the skipped tokens open is skipped whole, the
    /// recovery set not applying inside it: a closer it awaits is skipped with it, and a closer
    /// an enclosing construct awaits ends the run, since the run did not open it. A closer that
    /// nothing awaits is stray and skipped. A multi-token operator is skipped whole, so the
    /// <c>=</c> that ends <c>&lt;=</c> or <c>!=</c> is not taken for an assignment.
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
            if (MatchInfixOperator() is { Tokens.Length: > 1 } op)
            {
                skipped.AddRange(AdvanceTokens(op.Tokens.Length));
                continue;
            }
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

    /// <summary>
    /// The one place a construct whose opener may be missing parses its contents: an opener
    /// that is missing opened nothing, so the contents are what <paramref name="whenMissing"/>
    /// builds, and the closer is left to <see cref="ExpectClosing"/>, which reports it missing too.
    /// </summary>
    private T ParseDelimitedContents<T>(Token opener, Func<T> parseContents, Func<T> whenMissing) =>
        opener.IsMissing ? whenMissing() : parseContents();

    /// <summary>
    /// Parses the items of a list delimited by <paramref name="opener"/> and
    /// <paramref name="closer"/>, separated by commas. Tokens after the items outside the
    /// <see cref="RecoveryConstruct.Delimited"/> recovery set are skipped into the list's
    /// <see cref="SeparatedList{T}.Skipped"/> error node.
    /// </summary>
    private SeparatedList<T> ParseDelimitedList<T>(Token opener, Func<T> parseItem, TokenKind closer) where T : SyntaxNode =>
        ParseDelimitedContents(opener, () =>
        {
            var list = ParseSeparatedList(parseItem, TokenKind.Comma, closer);
            return new SeparatedList<T>(list.Items, list.Separators, SkipToCloser(closer));
        }, () => SeparatedList<T>.Empty);

    /// <summary>
    /// Parses the expression delimited by <paramref name="opener"/>, a missing expression when
    /// the opener is missing. Tokens after the expression outside the recovery set of
    /// <paramref name="construct"/> are skipped into one error expression that holds it.
    /// </summary>
    private Expression ParseDelimitedExpression(Token opener, Func<Expression> parseExpression, RecoveryConstruct construct = RecoveryConstruct.Delimited) =>
        ParseDelimitedContents(opener, () =>
        {
            var expression = parseExpression();
            return SkipToCloser(ClosingKindOf(opener.Kind)!.Value, construct) is { } skipped
                ? new ErrorExpression(TextSpan.FromBounds(expression.Span.Start, skipped.Span.End), skipped.Message, skipped.SkippedTokens, [expression])
                : expression;
        }, MissingExpression);

    /// <summary>
    /// Skips the tokens before <paramref name="closer"/>, the closer of a delimited construct,
    /// into one error node, or returns null when the current token is in the recovery set of
    /// <paramref name="construct"/>. The closer is reported expected where the skipped tokens
    /// start.
    /// </summary>
    private ErrorNode? SkipToCloser(TokenKind closer, RecoveryConstruct construct = RecoveryConstruct.Delimited)
    {
        if (IsInRecoverySet(construct))
            return null;

        var (_, message) = ReportMissing(DiagnosticDescriptors.Parser.ExpectedToken, TokenSpelling.Of(closer), DescribeCurrent());
        var skipped = SkipToRecoverySet(construct);
        return new ErrorNode(TextSpan.FromBounds(skipped[0].Span.Start, skipped[^1].Span.End), message, [], skipped);
    }
}
