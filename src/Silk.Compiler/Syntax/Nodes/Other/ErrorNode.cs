using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Text with a syntax error where a declaration or member should be. What it was meant to declare is not known.
/// </summary>
internal sealed class ErrorNode(TextSpan span, string message, ImmutableArray<Token> skippedTokens) : SyntaxNode
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;

    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    public override string Description => "invalid syntax";
}
