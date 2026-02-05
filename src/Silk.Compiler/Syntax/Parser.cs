using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Internal;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Parses Silk source code into an AST.
/// Uses recursive descent for declarations and Pratt parsing for expressions.
/// </summary>
public sealed class Parser
{
    private readonly Lexer.Lexer _lexer;
    private readonly List<Token> _tokens = new();
    private readonly DiagnosticBag _diagnostics = new();
    private int _position;

    /// <summary>
    /// Creates a new parser for the given lexer.
    /// </summary>
    public Parser(Lexer.Lexer lexer)
    {
        _lexer = lexer;
    }

    /// <summary>
    /// Gets the diagnostics collected during parsing.
    /// </summary>
    public DiagnosticBag Diagnostics => _diagnostics;

    /// <summary>
    /// Parses the source into a compilation unit.
    /// </summary>
    public CompilationUnit Parse()
    {
        // Collect all tokens first
        foreach (var token in _lexer.Tokenize())
        {
            _tokens.Add(token);
        }

        // Add lexer diagnostics
        _diagnostics.AddRange(_lexer.Diagnostics);

        return ParseCompilationUnit();
    }

    #region Token Access

    private Token Current => Peek(0);
    private bool IsAtEnd => Current.Kind == TokenKind.EndOfFile;

    private Token Peek(int offset)
    {
        var index = _position + offset;
        if (index >= _tokens.Count)
            return _tokens[^1]; // Return EOF
        return _tokens[index];
    }

    private Token Advance()
    {
        var token = Current;
        if (!IsAtEnd)
            _position++;
        return token;
    }

    private bool Check(TokenKind kind) => Current.Kind == kind;

    private bool Match(TokenKind kind)
    {
        if (Check(kind))
        {
            Advance();
            return true;
        }
        return false;
    }

    private Token Expect(TokenKind kind, string? message = null)
    {
        if (Check(kind))
            return Advance();

        ReportError(message ?? $"Expected {kind}, got {Current.Kind}");
        return Current;
    }

    #endregion

    #region Compilation Unit

    private CompilationUnit ParseCompilationUnit()
    {
        // TODO: Implement full compilation unit parsing
        // For now, return a minimal compilation unit
        var namespaceDirective = Check(TokenKind.NamespaceKeyword) ? ParseNamespaceDirective() : null;
        var imports = ParseImports();
        var declarations = ParseDeclarations();
        var eof = Expect(TokenKind.EndOfFile);

        return new CompilationUnit(namespaceDirective, imports, declarations, eof);
    }

    private NamespaceDirective? ParseNamespaceDirective()
    {
        // TODO: Implement
        return null;
    }

    private ImmutableArray<ImportDirective> ParseImports()
    {
        // TODO: Implement
        return ImmutableArray<ImportDirective>.Empty;
    }

    private ImmutableArray<SyntaxNode> ParseDeclarations()
    {
        // TODO: Implement
        return ImmutableArray<SyntaxNode>.Empty;
    }

    #endregion

    #region Expression Parsing (Pratt Parser)

    /// <summary>
    /// Parses an expression using the Pratt parsing algorithm.
    /// </summary>
    public Expression ParseExpression(int minPrecedence = 0)
    {
        // TODO: Implement Pratt parser
        // 1. Parse prefix (literal, identifier, unary, grouping)
        var left = ParsePrefixExpression();

        // 2. Parse infix operators while they bind tighter
        while (GetInfixPrecedence(Current) > minPrecedence)
        {
            left = ParseInfixExpression(left);
        }

        return left;
    }

    private Expression ParsePrefixExpression()
    {
        // TODO: Implement prefix expression parsing
        // - Literals (int, string, bool, null)
        // - Identifiers
        // - Unary operators (-, !, ++, --)
        // - Parenthesized expressions
        // - if/when expressions
        // - self/super
        // - lambda expressions

        return Current.Kind switch
        {
            TokenKind.IntegerLiteral or TokenKind.LongLiteral or
            TokenKind.FloatLiteral or TokenKind.DoubleLiteral or
            TokenKind.CharacterLiteral or TokenKind.StringLiteral or
            TokenKind.RawStringLiteral or TokenKind.TrueKeyword or
            TokenKind.FalseKeyword or TokenKind.NullKeyword
                => ParseLiteralExpression(),

            TokenKind.Identifier
                => ParseIdentifierExpression(),

            TokenKind.OpenParen
                => ParseParenthesizedOrGroupedExpression(),

            _ => CreateErrorExpression($"Unexpected token {Current.Kind}")
        };
    }

    private Expression ParseInfixExpression(Expression left)
    {
        // TODO: Implement infix expression parsing
        // - Binary operators (+, -, *, /, etc.)
        // - Comparison operators (<, >, ==, etc.)
        // - Logical operators (&&, ||)
        // - Assignment operators (=, +=, etc.)
        // - Member access (., ?.)
        // - Call expressions
        // - Index expressions
        // - Type check (is, !is, as, as?)
        // - Range (..., ..<)

        return left; // Placeholder
    }

    private int GetInfixPrecedence(Token token)
    {
        // TODO: Implement precedence lookup
        return 0;
    }

    private Expression ParseLiteralExpression()
    {
        var token = Advance();
        var (kind, value) = token.Kind switch
        {
            TokenKind.IntegerLiteral => (LiteralKind.Integer, token.Value),
            TokenKind.LongLiteral => (LiteralKind.Long, token.Value),
            TokenKind.FloatLiteral => (LiteralKind.Float, token.Value),
            TokenKind.DoubleLiteral => (LiteralKind.Double, token.Value),
            TokenKind.CharacterLiteral => (LiteralKind.Character, token.Value),
            TokenKind.StringLiteral => (LiteralKind.String, token.Value),
            TokenKind.RawStringLiteral => (LiteralKind.RawString, token.Value),
            TokenKind.TrueKeyword => (LiteralKind.True, (object?)true),
            TokenKind.FalseKeyword => (LiteralKind.False, (object?)false),
            TokenKind.NullKeyword => (LiteralKind.Null, null),
            _ => (LiteralKind.Null, null)
        };

        return new LiteralExpression(token, kind, value);
    }

    private Expression ParseIdentifierExpression()
    {
        var token = Advance();
        return new IdentifierExpression(token);
    }

    private Expression ParseParenthesizedOrGroupedExpression()
    {
        var openParen = Advance();
        var expression = ParseExpression();
        var closeParen = Expect(TokenKind.CloseParen);
        return new ParenthesizedExpression(openParen, expression, closeParen);
    }

    #endregion

    #region Error Handling

    private static readonly DiagnosticDescriptor SyntaxErrorDescriptor = new(
        "SILK1001", "Syntax error", "{0}", DiagnosticSeverity.Error);

    private void ReportError(string message)
    {
        _diagnostics.Report(SyntaxErrorDescriptor, Current.Span, message);
    }

    private ErrorExpression CreateErrorExpression(string message)
    {
        ReportError(message);
        var token = Advance();
        return new ErrorExpression(token.Span, message, ImmutableArray.Create(token));
    }

    #endregion
}
