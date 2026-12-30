using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>A statement that was abandoned, or the rest of a line that was skipped after one.</summary>
internal sealed class ErrorExpression(TextSpan span, string message, ImmutableArray<Token> skippedTokens) : Expression
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;

    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    public override string Description => "invalid expression";
}
