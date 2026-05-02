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
    private bool _tokensInitialized;

    /// <summary>
    /// When true, expression parsing stops at '{' and doesn't parse trailing lambdas.
    /// Used when parsing conditions for if/while/for where '{' starts the body.
    /// </summary>
    private bool _stopAtBrace;

    /// <summary>
    /// Number of currently open expression brackets ('(' or '['). When > 0, leading
    /// newlines on the current token do NOT terminate the surrounding expression
    /// (so multi-line argument lists / array literals work).
    /// </summary>
    private int _exprBracketDepth;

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
        EnsureTokensInitialized();
        return ParseCompilationUnit();
    }

    /// <summary>
    /// Ensures tokens are loaded from the lexer.
    /// </summary>
    private void EnsureTokensInitialized()
    {
        if (_tokensInitialized)
            return;

        foreach (var token in _lexer.Tokenize())
        {
            _tokens.Add(token);
        }

        _diagnostics.AddRange(_lexer.Diagnostics);
        _tokensInitialized = true;
    }

    #region Token Access

    private Token Current => Peek(0);
    private bool IsAtEnd => Current.Kind == TokenKind.EndOfFile;

    private Token Peek(int offset)
    {
        var index = _position + offset;
        if (index < 0 || _tokens.Count == 0)
            return new Token(TokenKind.EndOfFile, new TextSpan(0, 0), null, ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty);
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

    /// <summary>
    /// True if there is a newline between the previous token and the current one.
    /// The lexer puts EndOfLine into the TRAILING trivia of the preceding token
    /// (it breaks at the first newline), and any extra newlines spill into the
    /// LEADING trivia of the next token, so we must check both sides.
    /// </summary>
    private bool IsAtStartOfLine()
    {
        foreach (var trivia in Current.LeadingTrivia)
        {
            if (trivia.Kind == SyntaxTriviaKind.EndOfLine)
                return true;
        }
        if (_position > 0)
        {
            foreach (var trivia in _tokens[_position - 1].TrailingTrivia)
            {
                if (trivia.Kind == SyntaxTriviaKind.EndOfLine)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// True if the current token acts as a soft statement terminator: it begins a
    /// new line and we are not inside an open '(' or '[' (which suppresses the rule
    /// so multi-line argument lists / array literals work).
    /// </summary>
    private bool CurrentIsSoftTerminator() =>
        _exprBracketDepth == 0 && IsAtStartOfLine();

    private bool CheckSequence(params TokenKind[] kinds)
    {
        for (var i = 0; i < kinds.Length; i++)
        {
            if (Peek(i).Kind != kinds[i])
                return false;
        }
        return true;
    }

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

    /// <summary>
    /// Checks if the current token can be used as a name (identifier or contextual keyword).
    /// Keywords are valid as member names after '.'.
    /// </summary>
    private bool IsNameToken()
    {
        var kind = Current.Kind;
        // Identifier
        if (kind == TokenKind.Identifier)
            return true;
        // Hard keywords (AbstractKeyword to WhileKeyword)
        if (kind >= TokenKind.AbstractKeyword && kind <= TokenKind.WhileKeyword)
            return true;
        // Soft keywords (ByKeyword to VarargKeyword)
        if (kind >= TokenKind.ByKeyword && kind <= TokenKind.VarargKeyword)
            return true;
        return false;
    }

    /// <summary>
    /// Expects a name token (identifier or keyword) for use as a member name.
    /// </summary>
    private Token ExpectName(string message)
    {
        if (IsNameToken())
            return Advance();

        ReportError(message);
        return Current;
    }

    #endregion

    #region Compilation Unit

    private CompilationUnit ParseCompilationUnit()
    {
        var namespaceDirective = Check(TokenKind.NamespaceKeyword) ? ParseNamespaceDirective() : null;
        var imports = ParseImports();
        var declarations = ParseDeclarations();
        var eof = Expect(TokenKind.EndOfFile);

        return new CompilationUnit(namespaceDirective, imports, declarations, eof);
    }

    private NamespaceDirective? ParseNamespaceDirective()
    {
        var namespaceKeyword = Advance(); // namespace
        var name = ParseQualifiedName();
        return new NamespaceDirective(namespaceKeyword, name);
    }

    private ImmutableArray<ImportDirective> ParseImports()
    {
        var imports = ImmutableArray.CreateBuilder<ImportDirective>();
        while (Check(TokenKind.ImportKeyword))
        {
            var importKeyword = Advance(); // import
            var name = ParseQualifiedName();
            imports.Add(new ImportDirective(importKeyword, name, null, null));
        }
        return imports.ToImmutable();
    }

    private QualifiedName ParseQualifiedName()
    {
        var parts = ImmutableArray.CreateBuilder<Token>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        parts.Add(Expect(TokenKind.Identifier, "Expected identifier"));

        while (Check(TokenKind.Dot))
        {
            separators.Add(Advance()); // .
            parts.Add(Expect(TokenKind.Identifier, "Expected identifier after '.'"));
        }

        return new QualifiedName(parts.ToImmutable(), separators.ToImmutable());
    }

    private ImmutableArray<SyntaxNode> ParseDeclarations()
    {
        var declarations = ImmutableArray.CreateBuilder<SyntaxNode>();

        while (!IsAtEnd)
        {
            var declaration = ParseDeclaration();
            if (declaration != null)
                declarations.Add(declaration);
        }

        return declarations.ToImmutable();
    }

    private SyntaxNode? ParseDeclaration()
    {
        // Parse modifiers first
        var modifiers = ParseModifiers();

        return Current.Kind switch
        {
            TokenKind.FuncKeyword => ParseFunctionDeclaration(modifiers),
            TokenKind.ClassKeyword => ParseClassDeclaration(modifiers),
            TokenKind.StructKeyword => ParseStructDeclaration(modifiers),
            TokenKind.InterfaceKeyword => ParseInterfaceDeclaration(modifiers),
            TokenKind.ObjectKeyword => ParseObjectDeclaration(modifiers),
            TokenKind.ExtensionKeyword => ParseExtensionDeclaration(modifiers),
            TokenKind.EnumKeyword => ParseEnumDeclaration(modifiers),
            TokenKind.LetKeyword or TokenKind.VarKeyword => ParsePropertyDeclaration(modifiers),
            _ when modifiers.Length > 0 => CreateErrorDeclaration("Expected declaration after modifiers"),
            _ => SkipUnknownToken()
        };
    }

    private SyntaxNode? SkipUnknownToken()
    {
        // Report error and skip unknown tokens to prevent infinite loops
        if (!IsAtEnd)
        {
            ReportError($"Unexpected token '{Current.Kind}'");
            Advance();
        }
        return null;
    }

    private SyntaxNode CreateErrorDeclaration(string message)
    {
        ReportError(message);
        Advance();
        return new ErrorNode(Current.Span, message, ImmutableArray<SyntaxNode>.Empty, ImmutableArray<Token>.Empty);
    }

    #endregion

    #region Declaration Parsing

    private ImmutableArray<Modifier> ParseModifiers()
    {
        var modifiers = ImmutableArray.CreateBuilder<Modifier>();

        while (TryParseModifier(out var modifier))
        {
            modifiers.Add(modifier);
        }

        return modifiers.ToImmutable();
    }

    private bool TryParseModifier(out Modifier modifier)
    {
        var kind = Current.Kind;
        ModifierKind? modifierKind = kind switch
        {
            TokenKind.PublicKeyword => ModifierKind.Public,
            TokenKind.PrivateKeyword => ModifierKind.Private,
            TokenKind.ProtectedKeyword => ModifierKind.Protected,
            TokenKind.InternalKeyword => ModifierKind.Internal,
            TokenKind.AbstractKeyword => ModifierKind.Abstract,
            TokenKind.FinalKeyword => ModifierKind.Final,
            TokenKind.OpenKeyword => ModifierKind.Open,
            TokenKind.SealedKeyword => ModifierKind.Sealed,
            TokenKind.OverrideKeyword => ModifierKind.Override,
            TokenKind.ConstKeyword => ModifierKind.Const,
            TokenKind.MutatingKeyword => ModifierKind.Mutating,
            TokenKind.LocalKeyword => ModifierKind.Local,
            TokenKind.OperatorKeyword => ModifierKind.Operator,
            TokenKind.InfixKeyword => ModifierKind.Infix,
            TokenKind.RefKeyword => ModifierKind.Ref,
            TokenKind.VarargKeyword => ModifierKind.Vararg,
            _ => null
        };

        if (modifierKind.HasValue)
        {
            var token = Advance();
            modifier = new Modifier(token, modifierKind.Value);
            return true;
        }

        modifier = default!;
        return false;
    }

    private FunctionDeclaration ParseFunctionDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var funcKeyword = Advance(); // func
        var name = Expect(TokenKind.Identifier, "Expected function name");

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // Parameters
        var openParen = Expect(TokenKind.OpenParen);
        var parameters = ParseParameterList();
        var closeParen = Expect(TokenKind.CloseParen);

        // Return type
        Token? colon = null;
        TypeSyntax? returnType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            returnType = ParseFullTypeSyntax();
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body
        FunctionBody? body = null;
        if (Check(TokenKind.OpenBrace))
        {
            body = ParseBlockFunctionBody();
        }
        else if (Check(TokenKind.Equals))
        {
            body = ParseExpressionFunctionBody();
        }

        return new FunctionDeclaration(
            modifiers,
            funcKeyword,
            name,
            typeParameters,
            openParen,
            parameters,
            closeParen,
            colon,
            returnType,
            constraints,
            body);
    }

    private TypeParameterList ParseTypeParameterList()
    {
        var lessThan = Advance(); // <
        var parameters = ParseSeparatedList(
            ParseTypeParameter,
            TokenKind.Comma,
            TokenKind.GreaterThan);
        var greaterThan = Expect(TokenKind.GreaterThan);

        return new TypeParameterList(lessThan, parameters, greaterThan);
    }

    private TypeParameter ParseTypeParameter()
    {
        Token? inKeyword = null;
        Token? outKeyword = null;

        if (Check(TokenKind.InKeyword))
            inKeyword = Advance();
        else if (Check(TokenKind.OutKeyword))
            outKeyword = Advance();

        var name = Expect(TokenKind.Identifier, "Expected type parameter name");
        return new TypeParameter(inKeyword, outKeyword, name);
    }

    private SeparatedList<Parameter> ParseParameterList()
    {
        if (Check(TokenKind.CloseParen))
            return new SeparatedList<Parameter>(ImmutableArray<Parameter>.Empty, ImmutableArray<Token>.Empty);

        return ParseSeparatedList(ParseParameter, TokenKind.Comma, TokenKind.CloseParen);
    }

    private Parameter ParseParameter()
    {
        var paramModifiers = ImmutableArray<Modifier>.Empty;

        // Check for parameter modifiers (ref, vararg)
        if (Check(TokenKind.RefKeyword) || Check(TokenKind.VarargKeyword) || Check(TokenKind.MutatingKeyword))
        {
            var modBuilder = ImmutableArray.CreateBuilder<Modifier>();
            while (Check(TokenKind.RefKeyword) || Check(TokenKind.VarargKeyword) || Check(TokenKind.MutatingKeyword))
            {
                if (TryParseModifier(out var mod))
                    modBuilder.Add(mod);
            }
            paramModifiers = modBuilder.ToImmutable();
        }

        // Check for label (either _ or identifier followed by identifier)
        Token? label = null;
        Token name;

        if (Check(TokenKind.Identifier))
        {
            var first = Advance();

            // If next token is also an identifier, first was the label
            if (Check(TokenKind.Identifier))
            {
                label = first;
                name = Advance();
            }
            // If next is : or ), first is the name (no label)
            else
            {
                name = first;
            }
        }
        else
        {
            // Handle missing identifier
            name = Expect(TokenKind.Identifier, "Expected parameter name");
        }

        var colon = Expect(TokenKind.Colon, "Expected ':' after parameter name");

        // Check for ref/vararg after colon (e.g., a: ref T)
        if (Check(TokenKind.RefKeyword) || Check(TokenKind.VarargKeyword) || Check(TokenKind.MutatingKeyword))
        {
            var modBuilder = paramModifiers.IsEmpty
                ? ImmutableArray.CreateBuilder<Modifier>()
                : paramModifiers.ToBuilder();
            while (Check(TokenKind.RefKeyword) || Check(TokenKind.VarargKeyword) || Check(TokenKind.MutatingKeyword))
            {
                if (TryParseModifier(out var mod))
                    modBuilder.Add(mod);
            }
            paramModifiers = modBuilder.ToImmutable();
        }

        var type = ParseFullTypeSyntax();

        // Default value
        Token? equalsToken = null;
        Expression? defaultValue = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            defaultValue = ParseExpressionCore((int)Precedence.None);
        }

        return new Parameter(paramModifiers, label, name, colon, type, equalsToken, defaultValue);
    }

    private ImmutableArray<TypeConstraintClause> ParseTypeConstraints()
    {
        var clauses = ImmutableArray.CreateBuilder<TypeConstraintClause>();

        while (Check(TokenKind.WhereKeyword))
        {
            clauses.Add(ParseTypeConstraintClause());
        }

        return clauses.ToImmutable();
    }

    /// <summary>
    /// Parses: "where" typeConstraint { "," typeConstraint }
    /// </summary>
    private TypeConstraintClause ParseTypeConstraintClause()
    {
        var whereKeyword = Advance(); // where

        var constraints = ParseSeparatedList(
            ParseTypeConstraint,
            TokenKind.Comma,
            // Stop at: where (next clause), { (body), = (expression body), or end
            TokenKind.WhereKeyword, TokenKind.OpenBrace, TokenKind.Equals, TokenKind.EndOfFile);

        return new TypeConstraintClause(whereKeyword, constraints);
    }

    /// <summary>
    /// Parses: IDENTIFIER ":" typeBound
    /// where typeBound = type { "&amp;" type } | "class" | "struct"
    /// </summary>
    private TypeConstraint ParseTypeConstraint()
    {
        var typeParameter = Expect(TokenKind.Identifier, "Expected type parameter name");
        var colon = Expect(TokenKind.Colon, "Expected ':' after type parameter");

        // Check for class/struct constraints
        if (Check(TokenKind.ClassKeyword))
        {
            var classKeyword = Advance();
            return new TypeConstraint(typeParameter, colon, ImmutableArray<TypeSyntax>.Empty, ImmutableArray<Token>.Empty, classKeyword, null);
        }

        if (Check(TokenKind.StructKeyword))
        {
            var structKeyword = Advance();
            return new TypeConstraint(typeParameter, colon, ImmutableArray<TypeSyntax>.Empty, ImmutableArray<Token>.Empty, null, structKeyword);
        }

        // Parse type bounds: type { "&" type }
        var typeBounds = ImmutableArray.CreateBuilder<TypeSyntax>();
        var ampersands = ImmutableArray.CreateBuilder<Token>();

        typeBounds.Add(ParseFullTypeSyntax());

        while (Check(TokenKind.Ampersand))
        {
            ampersands.Add(Advance()); // &
            typeBounds.Add(ParseFullTypeSyntax());
        }

        return new TypeConstraint(typeParameter, colon, typeBounds.ToImmutable(), ampersands.ToImmutable(), null, null);
    }

    private BlockFunctionBody ParseBlockFunctionBody()
    {
        var block = ParseBlock();
        return new BlockFunctionBody(block);
    }

    private ExpressionFunctionBody ParseExpressionFunctionBody()
    {
        var equalsToken = Advance(); // =
        var expression = ParseExpressionCore((int)Precedence.None);
        return new ExpressionFunctionBody(equalsToken, expression);
    }

    private Block ParseBlock()
    {
        var openBrace = Expect(TokenKind.OpenBrace);
        var statements = ImmutableArray.CreateBuilder<SyntaxNode>();

        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var positionBefore = _position;
            var statement = ParseStatement();
            if (statement != null)
                statements.Add(statement);

            // Statement terminator: explicit ';', a newline before the next token,
            // or end of block. Two statements on one line without ';' is an error.
            if (Check(TokenKind.Semicolon))
            {
                Advance();
            }
            else if (!Check(TokenKind.CloseBrace) && !IsAtEnd && !IsAtStartOfLine())
            {
                ReportError("Consecutive statements on a line must be separated by ';' or a newline");
            }

            // Defensive: if ParseStatement made no progress, advance to avoid an
            // infinite loop on malformed input.
            if (_position == positionBefore && !IsAtEnd)
                Advance();
        }

        var closeBrace = Expect(TokenKind.CloseBrace);
        return new Block(openBrace, statements.ToImmutable(), closeBrace);
    }

    private SyntaxNode? ParseStatement()
    {
        // Check for declarations (let, var, func, class, struct, etc.)
        if (IsAtDeclarationStart())
        {
            return ParseDeclaration();
        }

        // Check for loop statements
        if (Check(TokenKind.ForKeyword))
            return ParseForStatement(null, null);
        if (Check(TokenKind.WhileKeyword))
            return ParseWhileStatement(null, null);
        if (Check(TokenKind.DoKeyword))
            return ParseDoWhileStatement(null, null);

        // Parse the expression (could be target of assignment)
        var expr = ParseExpressionCore((int)Precedence.None);

        // Check for assignment (assignments are statements, not expressions)
        if (IsAssignmentOperator())
        {
            return ParseAssignmentStatement(expr);
        }

        return new ExpressionStatement(expr, null);
    }

    private bool IsAssignmentOperator()
    {
        var kind = Current.Kind;
        if (kind == TokenKind.Equals && !CheckSequence(TokenKind.Equals, TokenKind.Equals))
            return true; // = but not == or ===
        if (kind == TokenKind.Plus && CheckSequence(TokenKind.Plus, TokenKind.Equals))
            return true; // +=
        if (kind == TokenKind.Minus && CheckSequence(TokenKind.Minus, TokenKind.Equals))
            return true; // -=
        if (kind == TokenKind.Star && CheckSequence(TokenKind.Star, TokenKind.Equals))
            return true; // *=
        if (kind == TokenKind.Slash && CheckSequence(TokenKind.Slash, TokenKind.Equals))
            return true; // /=
        if (kind == TokenKind.Percent && CheckSequence(TokenKind.Percent, TokenKind.Equals))
            return true; // %=
        return false;
    }

    private ExpressionStatement ParseAssignmentStatement(Expression target)
    {
        var kind = Current.Kind;
        AssignmentOperatorKind opKind;
        int tokenCount;

        if (kind == TokenKind.Equals)
        {
            opKind = AssignmentOperatorKind.Assign;
            tokenCount = 1;
        }
        else if (kind == TokenKind.Plus)
        {
            opKind = AssignmentOperatorKind.AddAssign;
            tokenCount = 2;
        }
        else if (kind == TokenKind.Minus)
        {
            opKind = AssignmentOperatorKind.SubtractAssign;
            tokenCount = 2;
        }
        else if (kind == TokenKind.Star)
        {
            opKind = AssignmentOperatorKind.MultiplyAssign;
            tokenCount = 2;
        }
        else if (kind == TokenKind.Slash)
        {
            opKind = AssignmentOperatorKind.DivideAssign;
            tokenCount = 2;
        }
        else // Percent
        {
            opKind = AssignmentOperatorKind.ModuloAssign;
            tokenCount = 2;
        }

        var tokens = ImmutableArray.CreateBuilder<Token>(tokenCount);
        for (var i = 0; i < tokenCount; i++)
            tokens.Add(Advance());

        // Parse the value (assignments are NOT expressions, so value cannot be another assignment)
        var value = ParseExpressionCore((int)Precedence.None);

        var assignment = new AssignmentExpression(target, tokens.ToImmutable(), opKind, value);
        return new ExpressionStatement(assignment, null);
    }

    private bool IsAtDeclarationStart()
    {
        var kind = Current.Kind;

        // Direct declaration keywords
        if (kind is TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.FuncKeyword
            or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
            or TokenKind.ObjectKeyword or TokenKind.ExtensionKeyword or TokenKind.EnumKeyword)
        {
            return true;
        }

        // Check for modifier followed by declaration
        if (IsModifierKeyword(kind))
        {
            // Look ahead to see if this leads to a declaration
            var pos = _position;
            while (pos < _tokens.Count && IsModifierKeyword(_tokens[pos].Kind))
                pos++;
            if (pos < _tokens.Count)
            {
                var afterModifiers = _tokens[pos].Kind;
                return afterModifiers is TokenKind.LetKeyword or TokenKind.VarKeyword
                    or TokenKind.FuncKeyword or TokenKind.ClassKeyword or TokenKind.StructKeyword
                    or TokenKind.InterfaceKeyword or TokenKind.ObjectKeyword
                    or TokenKind.ExtensionKeyword or TokenKind.EnumKeyword;
            }
        }

        return false;
    }

    private bool IsModifierKeyword(TokenKind kind)
    {
        return kind is TokenKind.PublicKeyword or TokenKind.PrivateKeyword
            or TokenKind.ProtectedKeyword or TokenKind.InternalKeyword
            or TokenKind.OpenKeyword or TokenKind.FinalKeyword
            or TokenKind.AbstractKeyword or TokenKind.OverrideKeyword
            or TokenKind.SealedKeyword or TokenKind.ConstKeyword
            or TokenKind.OperatorKeyword or TokenKind.InfixKeyword
            or TokenKind.MutatingKeyword or TokenKind.VarargKeyword
            or TokenKind.LocalKeyword;
    }

    private ClassDeclaration ParseClassDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var classKeyword = Advance(); // class
        var name = Expect(TokenKind.Identifier, "Expected class name");

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // Primary constructor
        var primaryConstructor = Check(TokenKind.OpenParen) ? ParsePrimaryConstructor() : null;

        // Delegation specifiers (inheritance)
        Token? colon = null;
        var delegationSpecifiers = new SeparatedList<DelegationSpecifier>(
            ImmutableArray<DelegationSpecifier>.Empty, ImmutableArray<Token>.Empty);
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers();
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        var members = ImmutableArray<SyntaxNode>.Empty;
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            members = ParseTypeMembers();
            closeBrace = Expect(TokenKind.CloseBrace);
        }

        return new ClassDeclaration(
            modifiers, classKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, closeBrace);
    }

    private StructDeclaration ParseStructDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var structKeyword = Advance(); // struct
        var name = Expect(TokenKind.Identifier, "Expected struct name");

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // Primary constructor
        var primaryConstructor = Check(TokenKind.OpenParen) ? ParsePrimaryConstructor() : null;

        // Delegation specifiers (interfaces)
        Token? colon = null;
        var delegationSpecifiers = new SeparatedList<DelegationSpecifier>(
            ImmutableArray<DelegationSpecifier>.Empty, ImmutableArray<Token>.Empty);
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers();
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        var members = ImmutableArray<SyntaxNode>.Empty;
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            members = ParseTypeMembers();
            closeBrace = Expect(TokenKind.CloseBrace);
        }

        return new StructDeclaration(
            modifiers, structKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, closeBrace);
    }

    private InterfaceDeclaration ParseInterfaceDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var interfaceKeyword = Advance(); // interface
        var name = Expect(TokenKind.Identifier, "Expected interface name");

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // Base interfaces
        Token? colon = null;
        var baseInterfaces = new SeparatedList<TypeSyntax>(
            ImmutableArray<TypeSyntax>.Empty, ImmutableArray<Token>.Empty);
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            baseInterfaces = ParseSeparatedList(
                ParseFullTypeSyntax,
                TokenKind.Comma,
                TokenKind.WhereKeyword, TokenKind.OpenBrace, TokenKind.EndOfFile);
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        var members = ImmutableArray<SyntaxNode>.Empty;
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            members = ParseTypeMembers();
            closeBrace = Expect(TokenKind.CloseBrace);
        }

        return new InterfaceDeclaration(
            modifiers, interfaceKeyword, name, typeParameters,
            colon, baseInterfaces, constraints, openBrace, members, closeBrace);
    }

    private ObjectDeclaration ParseObjectDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var objectKeyword = Advance(); // object
        var name = Expect(TokenKind.Identifier, "Expected object name");

        // Delegation specifiers
        Token? colon = null;
        var delegationSpecifiers = new SeparatedList<DelegationSpecifier>(
            ImmutableArray<DelegationSpecifier>.Empty, ImmutableArray<Token>.Empty);
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers();
        }

        // Body (optional)
        Token? openBrace = null;
        var members = ImmutableArray<SyntaxNode>.Empty;
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            members = ParseTypeMembers();
            closeBrace = Expect(TokenKind.CloseBrace);
        }

        return new ObjectDeclaration(
            modifiers, objectKeyword, name, colon, delegationSpecifiers,
            openBrace, members, closeBrace);
    }

    private ExtensionDeclaration ParseExtensionDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var extensionKeyword = Advance(); // extension
        var extendedType = ParseFullTypeSyntax();

        // Conformances (interfaces to implement)
        Token? colon = null;
        var conformances = new SeparatedList<TypeSyntax>(
            ImmutableArray<TypeSyntax>.Empty, ImmutableArray<Token>.Empty);
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            conformances = ParseSeparatedList(
                ParseFullTypeSyntax,
                TokenKind.Comma,
                TokenKind.WhereKeyword, TokenKind.OpenBrace, TokenKind.EndOfFile);
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body
        var openBrace = Expect(TokenKind.OpenBrace);
        var members = ParseTypeMembers();
        var closeBrace = Expect(TokenKind.CloseBrace);

        return new ExtensionDeclaration(
            modifiers, extensionKeyword, extendedType,
            colon, conformances, constraints, openBrace, members, closeBrace);
    }

    private EnumDeclaration ParseEnumDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var enumKeyword = Advance(); // enum
        var name = Expect(TokenKind.Identifier, "Expected enum name");

        // Underlying type (optional)
        Token? colon = null;
        TypeSyntax? underlyingType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            underlyingType = ParseFullTypeSyntax();
        }

        // Body
        var openBrace = Expect(TokenKind.OpenBrace);
        var members = ParseEnumMembers();
        var closeBrace = Expect(TokenKind.CloseBrace);

        return new EnumDeclaration(
            modifiers, enumKeyword, name, colon, underlyingType,
            openBrace, members, closeBrace);
    }

    private SeparatedList<EnumMember> ParseEnumMembers()
    {
        if (Check(TokenKind.CloseBrace))
            return new SeparatedList<EnumMember>(ImmutableArray<EnumMember>.Empty, ImmutableArray<Token>.Empty);

        return ParseSeparatedList(ParseEnumMember, TokenKind.Comma, TokenKind.CloseBrace);
    }

    private EnumMember ParseEnumMember()
    {
        var name = Expect(TokenKind.Identifier, "Expected enum member name");

        Token? equalsToken = null;
        Expression? value = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            value = ParseExpressionCore((int)Precedence.None);
        }

        return new EnumMember(name, equalsToken, value);
    }

    private PropertyDeclaration ParsePropertyDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var keyword = Advance(); // let or var
        var name = Expect(TokenKind.Identifier, "Expected property name");

        // Type annotation (optional)
        Token? colon = null;
        TypeSyntax? type = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            type = ParseFullTypeSyntax();
        }

        // Initializer (optional)
        Token? equalsToken = null;
        Expression? initializer = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            initializer = ParseExpressionCore((int)Precedence.None);
        }

        // Property accessors (optional)
        PropertyAccessors? accessors = null;
        if (Check(TokenKind.OpenBrace) && (Peek(1).Kind == TokenKind.GetKeyword || Peek(1).Kind == TokenKind.SetKeyword))
        {
            accessors = ParsePropertyAccessors();
        }

        return new PropertyDeclaration(modifiers, keyword, name, colon, type, equalsToken, initializer, accessors);
    }

    private PropertyAccessors ParsePropertyAccessors()
    {
        var openBrace = Advance();
        PropertyAccessor? getter = null;
        PropertyAccessor? setter = null;

        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var accessorMods = ParseModifiers();
            if (Check(TokenKind.GetKeyword))
            {
                var getKeyword = Advance();
                FunctionBody? body = null;
                if (Check(TokenKind.OpenBrace))
                    body = ParseBlockFunctionBody();
                else if (Check(TokenKind.Equals))
                    body = ParseExpressionFunctionBody();
                getter = new PropertyAccessor(accessorMods, getKeyword, body);
            }
            else if (Check(TokenKind.SetKeyword))
            {
                var setKeyword = Advance();
                FunctionBody? body = null;
                if (Check(TokenKind.OpenBrace))
                    body = ParseBlockFunctionBody();
                else if (Check(TokenKind.Equals))
                    body = ParseExpressionFunctionBody();
                setter = new PropertyAccessor(accessorMods, setKeyword, body);
            }
            else
            {
                break;
            }
        }

        var closeBrace = Expect(TokenKind.CloseBrace);
        return new PropertyAccessors(openBrace, getter, setter, closeBrace);
    }

    private PrimaryConstructor ParsePrimaryConstructor()
    {
        var openParen = Advance(); // (
        var parameters = ParsePrimaryConstructorParameterList();
        var closeParen = Expect(TokenKind.CloseParen);

        return new PrimaryConstructor(openParen, parameters, closeParen);
    }

    private SeparatedList<PrimaryConstructorParameter> ParsePrimaryConstructorParameterList()
    {
        if (Check(TokenKind.CloseParen))
            return new SeparatedList<PrimaryConstructorParameter>(
                ImmutableArray<PrimaryConstructorParameter>.Empty, ImmutableArray<Token>.Empty);

        return ParseSeparatedList(ParsePrimaryConstructorParameter, TokenKind.Comma, TokenKind.CloseParen);
    }

    private PrimaryConstructorParameter ParsePrimaryConstructorParameter()
    {
        var paramModifiers = ImmutableArray<Modifier>.Empty;

        // Check for modifiers
        if (TryParseModifier(out var mod))
        {
            var modBuilder = ImmutableArray.CreateBuilder<Modifier>();
            modBuilder.Add(mod);
            while (TryParseModifier(out mod))
                modBuilder.Add(mod);
            paramModifiers = modBuilder.ToImmutable();
        }

        // Check for let/var (property declaration)
        Token? letOrVar = null;
        if (Check(TokenKind.LetKeyword) || Check(TokenKind.VarKeyword))
            letOrVar = Advance();

        var name = Expect(TokenKind.Identifier, "Expected parameter name");
        var colonToken = Expect(TokenKind.Colon, "Expected ':' after parameter name");
        var type = ParseFullTypeSyntax();

        // Default value
        Token? equalsToken = null;
        Expression? defaultValue = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            defaultValue = ParseExpressionCore((int)Precedence.None);
        }

        return new PrimaryConstructorParameter(paramModifiers, letOrVar, name, colonToken, type, equalsToken, defaultValue);
    }

    private SeparatedList<DelegationSpecifier> ParseDelegationSpecifiers()
    {
        return ParseSeparatedList(
            ParseDelegationSpecifier,
            TokenKind.Comma,
            TokenKind.WhereKeyword, TokenKind.OpenBrace, TokenKind.EndOfFile);
    }

    private DelegationSpecifier ParseDelegationSpecifier()
    {
        var type = ParseFullTypeSyntax();

        // Check for constructor call: Type(args)
        if (Check(TokenKind.OpenParen))
        {
            var openParen = Advance();
            var arguments = ParseArgumentList(TokenKind.CloseParen);
            var closeParen = Expect(TokenKind.CloseParen);
            return new ConstructorDelegation(type, openParen, arguments, closeParen);
        }

        // Check for delegation: Type by expr
        Token? byKeyword = null;
        Expression? delegateTarget = null;
        if (Check(TokenKind.ByKeyword))
        {
            byKeyword = Advance();
            delegateTarget = ParseExpressionCore((int)Precedence.None);
        }

        return new InterfaceDelegation(type, byKeyword, delegateTarget);
    }

    private ImmutableArray<SyntaxNode> ParseTypeMembers()
    {
        var members = ImmutableArray.CreateBuilder<SyntaxNode>();

        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var member = ParseTypeMember();
            if (member != null)
                members.Add(member);
            else if (!IsAtEnd && !Check(TokenKind.CloseBrace))
                Advance(); // Skip unknown token
        }

        return members.ToImmutable();
    }

    private SyntaxNode? ParseTypeMember()
    {
        var modifiers = ParseModifiers();

        return Current.Kind switch
        {
            TokenKind.FuncKeyword => ParseFunctionDeclaration(modifiers),
            TokenKind.LetKeyword or TokenKind.VarKeyword => ParsePropertyDeclaration(modifiers),
            TokenKind.InitKeyword => ParseInitializerDeclaration(modifiers),
            TokenKind.DeinitKeyword => ParseDeinitializerDeclaration(modifiers),
            TokenKind.SubscriptKeyword => ParseSubscriptDeclaration(modifiers),
            TokenKind.ClassKeyword => ParseClassDeclaration(modifiers),
            TokenKind.StructKeyword => ParseStructDeclaration(modifiers),
            TokenKind.InterfaceKeyword => ParseInterfaceDeclaration(modifiers),
            TokenKind.EnumKeyword => ParseEnumDeclaration(modifiers),
            TokenKind.LocalKeyword when Peek(1).Kind == TokenKind.StructKeyword => ParseLocalStruct(modifiers),
            _ when modifiers.Length > 0 => CreateErrorDeclaration("Expected member declaration"),
            _ => null
        };
    }

    private SyntaxNode ParseLocalStruct(ImmutableArray<Modifier> modifiers)
    {
        // local struct ...
        var localMod = new Modifier(Advance(), ModifierKind.Local);
        var allModifiers = modifiers.Add(localMod);
        return ParseStructDeclaration(allModifiers);
    }

    private InitializerDeclaration ParseInitializerDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var initKeyword = Advance(); // init
        var openParen = Expect(TokenKind.OpenParen);
        var parameters = ParseParameterList();
        var closeParen = Expect(TokenKind.CloseParen);

        // Optional delegation (: self(...) or : super(...))
        InitializerDelegation? delegation = null;
        // TODO: Parse delegation if needed

        Block? body = null;
        if (Check(TokenKind.OpenBrace))
            body = ParseBlock();

        return new InitializerDeclaration(modifiers, initKeyword, openParen, parameters, closeParen, delegation, body);
    }

    private DeinitializerDeclaration ParseDeinitializerDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var deinitKeyword = Advance(); // deinit
        var body = ParseBlock();

        return new DeinitializerDeclaration(deinitKeyword, body);
    }

    private SubscriptDeclaration ParseSubscriptDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var subscriptKeyword = Advance(); // subscript

        // Type parameters (optional)
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        var openParen = Expect(TokenKind.OpenParen);
        var parameters = ParseParameterList();
        var closeParen = Expect(TokenKind.CloseParen);

        var colon = Expect(TokenKind.Colon, "Expected ':' after subscript parameters");
        var returnType = ParseFullTypeSyntax();
        var accessors = ParsePropertyAccessors();

        return new SubscriptDeclaration(modifiers, subscriptKeyword, openParen, parameters, closeParen, colon, returnType, accessors);
    }

    #endregion

    #region Type Syntax Parsing

    private TypeSyntax ParseFullTypeSyntax()
    {
        var type = ParsePrimaryTypeSyntax();

        // Handle qualified types (A.B.C)
        while (Check(TokenKind.Dot) && Peek(1).Kind == TokenKind.Identifier)
        {
            var dot = Advance();
            var rightName = Advance();
            var typeArgs = Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null;
            var right = new SimpleTypeSyntax(rightName, typeArgs);
            type = new QualifiedTypeSyntax(type, dot, right);
        }

        // Handle nullable types (T?)
        if (Check(TokenKind.Question))
        {
            var questionToken = Advance();
            type = new NullableTypeSyntax(type, questionToken);
        }

        return type;
    }

    private TypeSyntax ParsePrimaryTypeSyntax()
    {
        // Function type: (params) -> return OR receiver.(params) -> return
        if (Check(TokenKind.OpenParen))
        {
            return ParseFunctionTypeSyntax(null);
        }

        // Simple type with optional type arguments
        if (Check(TokenKind.Identifier))
        {
            var name = Advance();
            var typeArgs = Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null;
            var simpleType = new SimpleTypeSyntax(name, typeArgs);

            // Check for function type with receiver: Type.() -> Return
            if (Check(TokenKind.Dot) && Peek(1).Kind == TokenKind.OpenParen)
            {
                return ParseFunctionTypeSyntax(simpleType);
            }

            return simpleType;
        }

        ReportError($"Expected type, got {Current.Kind}");
        return new ErrorTypeSyntax(Current.Span, $"Expected type, got {Current.Kind}", ImmutableArray<Token>.Empty);
    }

    private TypeSyntax ParseFunctionTypeSyntax(TypeSyntax? receiverType)
    {
        // Skip dot if receiver type
        Token? receiverDot = null;
        if (receiverType != null && Check(TokenKind.Dot))
            receiverDot = Advance();

        var openParen = Advance(); // (
        var paramTypes = ImmutableArray.CreateBuilder<TypeSyntax>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        if (!Check(TokenKind.CloseParen))
        {
            paramTypes.Add(ParseFullTypeSyntax());
            while (Check(TokenKind.Comma))
            {
                separators.Add(Advance());
                paramTypes.Add(ParseFullTypeSyntax());
            }
        }

        var closeParen = Expect(TokenKind.CloseParen);

        // Expect ->
        if (!CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
        {
            // It's a parenthesized type, not a function type
            if (paramTypes.Count == 1 && receiverType == null)
            {
                return new ParenthesizedTypeSyntax(openParen, paramTypes[0], closeParen);
            }
            ReportError("Expected '->' for function type");
            // Return error type
            return new ErrorTypeSyntax(
                TextSpan.FromBounds(openParen.Span.Start, closeParen.Span.End),
                "Expected '->' for function type",
                ImmutableArray<Token>.Empty);
        }

        var arrowMinus = Advance(); // -
        Advance(); // >
        // Use the minus token as the arrow representative (the span covers just '-' but that's acceptable)

        var returnType = ParseFullTypeSyntax();
        var paramList = new SeparatedList<TypeSyntax>(paramTypes.ToImmutable(), separators.ToImmutable());
        return new FunctionTypeSyntax(receiverType, receiverDot, openParen, paramList, closeParen, arrowMinus, returnType);
    }

    private TypeArgumentList ParseTypeArgumentList()
    {
        var lessThan = Advance(); // <
        var args = ParseSeparatedList(
            ParseFullTypeSyntax,
            TokenKind.Comma,
            TokenKind.GreaterThan);
        var greaterThan = Expect(TokenKind.GreaterThan);

        return new TypeArgumentList(lessThan, args, greaterThan);
    }

    #endregion

    #region Helper Methods

    private SeparatedList<T> ParseSeparatedList<T>(
        Func<T> parseItem,
        TokenKind separator,
        params TokenKind[] endTokens)
        where T : SyntaxNode
    {
        var items = ImmutableArray.CreateBuilder<T>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        if (endTokens.Any(t => Check(t)))
            return new SeparatedList<T>(items.ToImmutable(), separators.ToImmutable());

        items.Add(parseItem());

        while (Check(separator))
        {
            separators.Add(Advance());
            if (endTokens.Any(t => Check(t)))
                break;
            items.Add(parseItem());
        }

        return new SeparatedList<T>(items.ToImmutable(), separators.ToImmutable());
    }

    #endregion

    #region Expression Parsing (Pratt Parser)

    /// <summary>
    /// Parses an expression using the Pratt parsing algorithm.
    /// </summary>
    public Expression ParseExpression(int minPrecedence = 0)
    {
        EnsureTokensInitialized();
        return ParseExpressionCore(minPrecedence);
    }

    /// <summary>
    /// Core Pratt parser loop.
    /// </summary>
    private Expression ParseExpressionCore(int minPrecedence)
    {
        // 1. Parse prefix (literal, identifier, unary, grouping)
        var left = ParsePrefixExpression();

        // 2. Parse infix operators while they bind tighter
        while (GetInfixPrecedence() > minPrecedence)
        {
            left = ParseInfixExpression(left);
        }

        return left;
    }

    /// <summary>
    /// Parses an expression in a condition context (if/while/for).
    /// Stops at '{' to avoid consuming the body as a trailing lambda.
    /// </summary>
    private Expression ParseConditionExpression()
    {
        var savedStopAtBrace = _stopAtBrace;
        _stopAtBrace = true;
        try
        {
            return ParseExpressionCore((int)Precedence.None);
        }
        finally
        {
            _stopAtBrace = savedStopAtBrace;
        }
    }

    /// <summary>
    /// Gets the precedence of the current token as an infix operator.
    /// Returns 0 if not an infix operator.
    /// </summary>
    private int GetInfixPrecedence()
    {
        var kind = Current.Kind;

        // When parsing conditions (if/while/for), stop at '{' which starts the body
        if (_stopAtBrace && kind == TokenKind.OpenBrace)
            return 0;

        // Swift-style asymmetric line continuation: an operator at the START of a
        // new line does NOT continue the previous expression. This means
        //   a +    becomes one expression (operator at end of line),
        //     b
        // but
        //   a      becomes two statements ('a', then '+b').
        //   + b
        // Suppressed inside '(' / '[' so multi-line argument lists work.
        if (CurrentIsSoftTerminator())
            return 0;

        // Check for multi-token operators first
        // NOTE: Assignment operators (=, +=, -=, etc.) are NOT expressions in Silk.
        // They are statements only. They return 0 here so they don't parse as infix operators.
        if (kind == TokenKind.Equals)
        {
            // Could be ==, ===, or plain = (plain = is not an expression)
            if (CheckSequence(TokenKind.Equals, TokenKind.Equals, TokenKind.Equals))
                return (int)Precedence.Equality; // ===
            if (CheckSequence(TokenKind.Equals, TokenKind.Equals))
                return (int)Precedence.Equality; // ==
            return 0; // = is not an expression operator
        }

        if (kind == TokenKind.Plus)
        {
            if (CheckSequence(TokenKind.Plus, TokenKind.Equals))
                return 0; // += is not an expression operator
            if (CheckSequence(TokenKind.Plus, TokenKind.Plus))
                return (int)Precedence.Postfix; // ++ (postfix)
            return (int)Precedence.Additive; // +
        }

        if (kind == TokenKind.Minus)
        {
            if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
                return 0; // -> is arrow, not subtraction
            if (CheckSequence(TokenKind.Minus, TokenKind.Equals))
                return 0; // -= is not an expression operator
            if (CheckSequence(TokenKind.Minus, TokenKind.Minus))
                return (int)Precedence.Postfix; // -- (postfix)
            return (int)Precedence.Additive; // -
        }

        if (kind == TokenKind.Star)
        {
            if (CheckSequence(TokenKind.Star, TokenKind.Equals))
                return 0; // *= is not an expression operator
            return (int)Precedence.Multiplicative; // *
        }

        if (kind == TokenKind.Slash)
        {
            if (CheckSequence(TokenKind.Slash, TokenKind.Equals))
                return 0; // /= is not an expression operator
            return (int)Precedence.Multiplicative; // /
        }

        if (kind == TokenKind.Percent)
        {
            if (CheckSequence(TokenKind.Percent, TokenKind.Equals))
                return 0; // %= is not an expression operator
            return (int)Precedence.Multiplicative; // %
        }

        // Comparison operators
        if (kind == TokenKind.LessThan)
        {
            if (CheckSequence(TokenKind.LessThan, TokenKind.Equals))
                return (int)Precedence.Comparison; // <=
            return (int)Precedence.Comparison; // <
        }

        if (kind == TokenKind.GreaterThan)
        {
            if (CheckSequence(TokenKind.GreaterThan, TokenKind.Equals))
                return (int)Precedence.Comparison; // >=
            return (int)Precedence.Comparison; // >
        }

        // Equality operators (!=, !==)
        if (kind == TokenKind.Bang)
        {
            if (CheckSequence(TokenKind.Bang, TokenKind.Equals, TokenKind.Equals))
                return (int)Precedence.Equality; // !==
            if (CheckSequence(TokenKind.Bang, TokenKind.Equals))
                return (int)Precedence.Equality; // !=
            if (CheckSequence(TokenKind.Bang, TokenKind.Bang))
                return (int)Precedence.Postfix; // !! (not-null assertion)
            if (CheckSequence(TokenKind.Bang, TokenKind.IsKeyword))
                return (int)Precedence.TypeCheck; // !is
            if (CheckSequence(TokenKind.Bang, TokenKind.InKeyword))
                return (int)Precedence.Containment; // !in
            return 0; // Just ! is not infix
        }

        // Logical operators
        if (kind == TokenKind.Ampersand)
        {
            if (CheckSequence(TokenKind.Ampersand, TokenKind.Ampersand))
                return (int)Precedence.Conjunction; // &&
            return 0;
        }

        if (kind == TokenKind.Pipe)
        {
            if (CheckSequence(TokenKind.Pipe, TokenKind.Pipe))
                return (int)Precedence.Disjunction; // ||
            return 0;
        }

        // Elvis operator
        if (kind == TokenKind.Question)
        {
            if (CheckSequence(TokenKind.Question, TokenKind.Colon))
                return (int)Precedence.Elvis; // ?:
            if (CheckSequence(TokenKind.Question, TokenKind.Dot))
                return (int)Precedence.Call; // ?.
            if (CheckSequence(TokenKind.Question, TokenKind.OpenBracket))
                return (int)Precedence.Call; // ?[
            return 0;
        }

        // Range operators
        if (kind == TokenKind.Dot)
        {
            if (CheckSequence(TokenKind.Dot, TokenKind.Dot, TokenKind.Dot))
                return (int)Precedence.Range; // ...
            if (CheckSequence(TokenKind.Dot, TokenKind.Dot, TokenKind.LessThan))
                return (int)Precedence.Range; // ..<
            return (int)Precedence.Call; // .
        }

        // Type operators
        if (kind == TokenKind.IsKeyword)
            return (int)Precedence.TypeCheck;

        if (kind == TokenKind.AsKeyword)
            return (int)Precedence.TypeCast;

        if (kind == TokenKind.InKeyword)
            return (int)Precedence.Containment;

        // Call and index
        if (kind == TokenKind.OpenParen)
            return (int)Precedence.Call;

        if (kind == TokenKind.OpenBracket)
            return (int)Precedence.Call;

        // Note: We DON'T include OpenBrace here because trailing lambda
        // should only be parsed after explicit calls or member access.
        // Handling it here would make `if a { b }` parse incorrectly.

        return 0;
    }

    private Expression ParsePrefixExpression()
    {
        var kind = Current.Kind;

        // Unary prefix operators - parse operand at Prefix precedence
        // This ensures call/member/index bind to the operand: -foo() => -(foo())
        if (kind == TokenKind.Plus)
        {
            // Check for ++
            if (CheckSequence(TokenKind.Plus, TokenKind.Plus))
            {
                var token1 = Advance();
                var token2 = Advance();
                var operand = ParseExpressionCore((int)Precedence.Prefix);
                return new UnaryExpression(
                    UnaryOperatorKind.PrefixIncrement,
                    operand,
                    ImmutableArray.Create(token1, token2),
                    isPostfix: false);
            }
            // Unary +
            var plusToken = Advance();
            var plusOperand = ParseExpressionCore((int)Precedence.Prefix);
            return new UnaryExpression(
                UnaryOperatorKind.Plus,
                plusOperand,
                ImmutableArray.Create(plusToken),
                isPostfix: false);
        }

        if (kind == TokenKind.Minus)
        {
            // Check for --
            if (CheckSequence(TokenKind.Minus, TokenKind.Minus))
            {
                var token1 = Advance();
                var token2 = Advance();
                var operand = ParseExpressionCore((int)Precedence.Prefix);
                return new UnaryExpression(
                    UnaryOperatorKind.PrefixDecrement,
                    operand,
                    ImmutableArray.Create(token1, token2),
                    isPostfix: false);
            }
            // Unary -
            var minusToken = Advance();
            var minusOperand = ParseExpressionCore((int)Precedence.Prefix);
            return new UnaryExpression(
                UnaryOperatorKind.Minus,
                minusOperand,
                ImmutableArray.Create(minusToken),
                isPostfix: false);
        }

        if (kind == TokenKind.Bang)
        {
            // Logical NOT (prefix !)
            var bangToken = Advance();
            var bangOperand = ParseExpressionCore((int)Precedence.Prefix);
            return new UnaryExpression(
                UnaryOperatorKind.Not,
                bangOperand,
                ImmutableArray.Create(bangToken),
                isPostfix: false);
        }

        // Primary expressions - these are the base cases
        return ParsePrimaryExpression();
    }

    private Expression ParsePrimaryExpression()
    {
        var kind = Current.Kind;

        // Check for labeled statement first: identifier @ for/while/do
        if (kind == TokenKind.Identifier && Peek(1).Kind == TokenKind.At)
        {
            return ParseLabeledStatement();
        }

        return kind switch
        {
            // Literals
            TokenKind.IntegerLiteral or TokenKind.LongLiteral or
            TokenKind.FloatLiteral or TokenKind.DoubleLiteral or
            TokenKind.CharacterLiteral or TokenKind.RawStringLiteral or
            TokenKind.TrueKeyword or TokenKind.FalseKeyword or TokenKind.NullKeyword
                => ParseLiteralExpression(),

            // String literals
            TokenKind.StringStart => ParseStringExpression(),

            // Control flow expressions
            TokenKind.IfKeyword => ParseIfExpression(),
            TokenKind.WhenKeyword => ParseWhenExpression(),
            TokenKind.TryKeyword => ParseTryExpression(),

            // Jump expressions
            TokenKind.ReturnKeyword => ParseReturnExpression(),
            TokenKind.BreakKeyword => ParseBreakExpression(),
            TokenKind.ContinueKeyword => ParseContinueExpression(),
            TokenKind.ThrowKeyword => ParseThrowExpression(),

            // Loop expressions
            TokenKind.ForKeyword => ParseForStatement(null, null),
            TokenKind.WhileKeyword => ParseWhileStatement(null, null),
            TokenKind.DoKeyword => ParseDoWhileStatement(null, null),

            // Self/super expressions
            TokenKind.SelfKeyword => ParseSelfExpression(),
            TokenKind.SuperKeyword => ParseSuperExpression(),

            // Object literal expression
            TokenKind.ObjectKeyword => ParseObjectLiteralExpression(),

            // Stackalloc expression
            TokenKind.StackallocKeyword => ParseStackallocExpression(),

            // Key path expression
            TokenKind.Backslash => ParseKeyPathExpression(),

            // Lambda/block expression
            TokenKind.OpenBrace => ParseLambdaOrBlockExpression(),

            // Identifier
            TokenKind.Identifier => ParseIdentifierExpression(),

            // Parenthesized expression
            TokenKind.OpenParen => ParseParenthesizedOrGroupedExpression(),

            _ => CreateErrorExpression($"Unexpected token {kind}")
        };
    }

    private Expression ParseStringExpression()
    {
        var startToken = Advance(); // StringStart

        // Check if it's an empty string
        if (Check(TokenKind.StringEnd))
        {
            var endToken = Advance();
            return new LiteralExpression(startToken, LiteralKind.String, "");
        }

        // Simple string: StringStart + StringContent + StringEnd
        if (Check(TokenKind.StringContent) && Peek(1).Kind == TokenKind.StringEnd)
        {
            var contentToken = Advance();
            var endToken = Advance();
            return new LiteralExpression(contentToken, LiteralKind.String, contentToken.Value);
        }

        // Interpolated string: StringStart + (StringContent | InterpolatedIdentifier | InterpolationStart...InterpolationEnd)* + StringEnd
        var parts = ImmutableArray.CreateBuilder<InterpolatedStringPart>();

        while (!Check(TokenKind.StringEnd) && !IsAtEnd)
        {
            switch (Current.Kind)
            {
                case TokenKind.StringContent:
                    var textToken = Advance();
                    parts.Add(new InterpolatedStringText(textToken));
                    break;

                case TokenKind.InterpolatedIdentifier:
                    // Simple $identifier interpolation
                    var identToken = Advance();
                    var identExpr = new IdentifierExpression(identToken);
                    parts.Add(new InterpolatedStringInterpolation(null, identExpr, null));
                    break;

                case TokenKind.InterpolationStart:
                    // Complex ${expression} interpolation
                    var interpStart = Advance();
                    var expr = ParseExpressionCore((int)Precedence.None);
                    var interpEnd = Check(TokenKind.InterpolationEnd) ? Advance() : (Token?)null;
                    parts.Add(new InterpolatedStringInterpolation(interpStart, expr, interpEnd));
                    break;

                default:
                    // Skip unexpected tokens to avoid infinite loop
                    Advance();
                    break;
            }
        }

        var stringEnd = Check(TokenKind.StringEnd) ? Advance() : Current;
        return new InterpolatedStringExpression(startToken, parts.ToImmutable(), stringEnd);
    }

    private Expression ParseInfixExpression(Expression left)
    {
        var kind = Current.Kind;

        // Assignment operators
        if (kind == TokenKind.Equals)
        {
            // Check for ===
            if (CheckSequence(TokenKind.Equals, TokenKind.Equals, TokenKind.Equals))
            {
                return ParseBinaryExpression(left, BinaryOperatorKind.ReferenceEquals, 3, Precedence.Equality);
            }
            // Check for ==
            if (CheckSequence(TokenKind.Equals, TokenKind.Equals))
            {
                return ParseBinaryExpression(left, BinaryOperatorKind.Equals, 2, Precedence.Equality);
            }
            // Simple assignment
            return ParseAssignmentExpression(left, AssignmentOperatorKind.Assign, 1);
        }

        // Compound assignments
        if (kind == TokenKind.Plus)
        {
            if (CheckSequence(TokenKind.Plus, TokenKind.Equals))
                return ParseAssignmentExpression(left, AssignmentOperatorKind.AddAssign, 2);
            if (CheckSequence(TokenKind.Plus, TokenKind.Plus))
                return ParsePostfixIncrement(left);
            return ParseBinaryExpression(left, BinaryOperatorKind.Add, 1, Precedence.Additive);
        }

        if (kind == TokenKind.Minus)
        {
            if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
                return left; // -> is arrow, not subtraction
            if (CheckSequence(TokenKind.Minus, TokenKind.Equals))
                return ParseAssignmentExpression(left, AssignmentOperatorKind.SubtractAssign, 2);
            if (CheckSequence(TokenKind.Minus, TokenKind.Minus))
                return ParsePostfixDecrement(left);
            return ParseBinaryExpression(left, BinaryOperatorKind.Subtract, 1, Precedence.Additive);
        }

        if (kind == TokenKind.Star)
        {
            if (CheckSequence(TokenKind.Star, TokenKind.Equals))
                return ParseAssignmentExpression(left, AssignmentOperatorKind.MultiplyAssign, 2);
            return ParseBinaryExpression(left, BinaryOperatorKind.Multiply, 1, Precedence.Multiplicative);
        }

        if (kind == TokenKind.Slash)
        {
            if (CheckSequence(TokenKind.Slash, TokenKind.Equals))
                return ParseAssignmentExpression(left, AssignmentOperatorKind.DivideAssign, 2);
            return ParseBinaryExpression(left, BinaryOperatorKind.Divide, 1, Precedence.Multiplicative);
        }

        if (kind == TokenKind.Percent)
        {
            if (CheckSequence(TokenKind.Percent, TokenKind.Equals))
                return ParseAssignmentExpression(left, AssignmentOperatorKind.ModuloAssign, 2);
            return ParseBinaryExpression(left, BinaryOperatorKind.Modulo, 1, Precedence.Multiplicative);
        }

        // Comparison operators
        if (kind == TokenKind.LessThan)
        {
            if (CheckSequence(TokenKind.LessThan, TokenKind.Equals))
                return ParseBinaryExpression(left, BinaryOperatorKind.LessThanOrEqual, 2, Precedence.Comparison);
            return ParseBinaryExpression(left, BinaryOperatorKind.LessThan, 1, Precedence.Comparison);
        }

        if (kind == TokenKind.GreaterThan)
        {
            if (CheckSequence(TokenKind.GreaterThan, TokenKind.Equals))
                return ParseBinaryExpression(left, BinaryOperatorKind.GreaterThanOrEqual, 2, Precedence.Comparison);
            return ParseBinaryExpression(left, BinaryOperatorKind.GreaterThan, 1, Precedence.Comparison);
        }

        // Equality operators
        if (kind == TokenKind.Bang)
        {
            if (CheckSequence(TokenKind.Bang, TokenKind.Equals, TokenKind.Equals))
                return ParseBinaryExpression(left, BinaryOperatorKind.ReferenceNotEquals, 3, Precedence.Equality);
            if (CheckSequence(TokenKind.Bang, TokenKind.Equals))
                return ParseBinaryExpression(left, BinaryOperatorKind.NotEquals, 2, Precedence.Equality);
            if (CheckSequence(TokenKind.Bang, TokenKind.Bang))
                return ParseNotNullAssertion(left);
            if (CheckSequence(TokenKind.Bang, TokenKind.IsKeyword))
                return ParseIsExpression(left, negated: true);
            if (CheckSequence(TokenKind.Bang, TokenKind.InKeyword))
                return ParseInExpression(left, negated: true);
        }

        // Logical operators
        if (kind == TokenKind.Ampersand && CheckSequence(TokenKind.Ampersand, TokenKind.Ampersand))
        {
            return ParseBinaryExpression(left, BinaryOperatorKind.And, 2, Precedence.Conjunction);
        }

        if (kind == TokenKind.Pipe && CheckSequence(TokenKind.Pipe, TokenKind.Pipe))
        {
            return ParseBinaryExpression(left, BinaryOperatorKind.Or, 2, Precedence.Disjunction);
        }

        // Elvis operator
        if (kind == TokenKind.Question)
        {
            if (CheckSequence(TokenKind.Question, TokenKind.Colon))
                return ParseBinaryExpression(left, BinaryOperatorKind.Elvis, 2, Precedence.Elvis, rightAssociative: true);
            if (CheckSequence(TokenKind.Question, TokenKind.Dot))
                return ParseSafeMemberAccess(left);
            if (CheckSequence(TokenKind.Question, TokenKind.OpenBracket))
                return ParseSafeIndexExpression(left);
        }

        // Range operators
        if (kind == TokenKind.Dot)
        {
            if (CheckSequence(TokenKind.Dot, TokenKind.Dot, TokenKind.Dot))
                return ParseRangeExpression(left, inclusive: true);
            if (CheckSequence(TokenKind.Dot, TokenKind.Dot, TokenKind.LessThan))
                return ParseRangeExpression(left, inclusive: false);
            return ParseMemberAccess(left);
        }

        // Type operators
        if (kind == TokenKind.IsKeyword)
            return ParseIsExpression(left, negated: false);

        if (kind == TokenKind.AsKeyword)
            return ParseAsExpression(left);

        if (kind == TokenKind.InKeyword)
            return ParseInExpression(left, negated: false);

        // Call and index
        if (kind == TokenKind.OpenParen)
            return ParseCallExpression(left);

        if (kind == TokenKind.OpenBracket)
            return ParseIndexExpression(left);

        return left;
    }

    private Expression ParseBinaryExpression(Expression left, BinaryOperatorKind opKind, int tokenCount, Precedence precedence, bool rightAssociative = false)
    {
        var tokens = ImmutableArray.CreateBuilder<Token>(tokenCount);
        var spanStart = Current.Span.Start;

        for (var i = 0; i < tokenCount; i++)
            tokens.Add(Advance());

        var spanEnd = tokens[^1].Span.End;
        var op = new BinaryOperator(opKind, TextSpan.FromBounds(spanStart, spanEnd), tokens.ToImmutable());

        // For right-associative operators, use precedence-1 to capture same-precedence operators on the right
        // For left-associative operators, use precedence to stop at same-precedence operators
        var nextPrecedence = rightAssociative ? (int)precedence - 1 : (int)precedence;
        var right = ParseExpressionCore(nextPrecedence);

        return new BinaryExpression(left, op, right);
    }

    private Expression ParseAssignmentExpression(Expression target, AssignmentOperatorKind kind, int tokenCount)
    {
        var tokens = ImmutableArray.CreateBuilder<Token>(tokenCount);

        for (var i = 0; i < tokenCount; i++)
            tokens.Add(Advance());

        // Assignment is right-associative
        var value = ParseExpressionCore((int)Precedence.Assignment);

        return new AssignmentExpression(target, tokens.ToImmutable(), kind, value);
    }

    private Expression ParsePostfixIncrement(Expression operand)
    {
        var token1 = Advance();
        var token2 = Advance();
        return new UnaryExpression(
            UnaryOperatorKind.PostfixIncrement,
            operand,
            ImmutableArray.Create(token1, token2),
            isPostfix: true);
    }

    private Expression ParsePostfixDecrement(Expression operand)
    {
        var token1 = Advance();
        var token2 = Advance();
        return new UnaryExpression(
            UnaryOperatorKind.PostfixDecrement,
            operand,
            ImmutableArray.Create(token1, token2),
            isPostfix: true);
    }

    private Expression ParseNotNullAssertion(Expression operand)
    {
        var token1 = Advance();
        var token2 = Advance();
        return new UnaryExpression(
            UnaryOperatorKind.NotNull,
            operand,
            ImmutableArray.Create(token1, token2),
            isPostfix: true);
    }

    private Expression ParseMemberAccess(Expression target)
    {
        var dotToken = Advance(); // .
        var memberName = ExpectName("Expected member name");
        var result = new MemberAccessExpression(target, dotToken, null, memberName);

        // Check for trailing lambda: obj.method { ... }
        // Don't parse trailing lambda in condition context (if/while/for) - the brace is the body
        if (!_stopAtBrace && Check(TokenKind.OpenBrace))
        {
            return ParseTrailingLambdaCall(result);
        }

        return result;
    }

    private Expression ParseSafeMemberAccess(Expression target)
    {
        var questionToken = Advance(); // ?
        var dotToken = Advance(); // .
        var memberName = ExpectName("Expected member name");
        var result = new MemberAccessExpression(target, dotToken, questionToken, memberName);

        // Check for trailing lambda: obj?.method { ... }
        // Don't parse trailing lambda in condition context (if/while/for) - the brace is the body
        if (!_stopAtBrace && Check(TokenKind.OpenBrace))
        {
            return ParseTrailingLambdaCall(result);
        }

        return result;
    }

    private Expression ParseCallExpression(Expression callee)
    {
        var openParen = Advance(); // (
        _exprBracketDepth++;
        SeparatedList<Argument> arguments;
        Token closeParen;
        try
        {
            arguments = ParseArgumentList(TokenKind.CloseParen);
            closeParen = Expect(TokenKind.CloseParen);
        }
        finally
        {
            _exprBracketDepth--;
        }

        // Check for trailing lambda
        // Don't parse trailing lambda in condition context (if/while/for) - the brace is the body
        LambdaExpression? trailingLambda = null;
        if (!_stopAtBrace && Check(TokenKind.OpenBrace))
        {
            trailingLambda = ParseLambdaOrBlockExpression() as LambdaExpression;
        }

        return new CallExpression(callee, openParen, arguments, closeParen, trailingLambda);
    }

    private Expression ParseTrailingLambdaCall(Expression callee)
    {
        // Call with only trailing lambda (no parentheses): foo { ... }
        var trailingLambda = ParseLambdaOrBlockExpression() as LambdaExpression;

        // Create synthetic tokens for paren positions using the callee's span end
        var syntheticToken = new Token(TokenKind.OpenParen, new TextSpan(callee.Span.End, 0), null,
            ImmutableArray<SyntaxTrivia>.Empty, ImmutableArray<SyntaxTrivia>.Empty);

        return new CallExpression(
            callee,
            syntheticToken, // synthetic open paren
            new SeparatedList<Argument>(ImmutableArray<Argument>.Empty, ImmutableArray<Token>.Empty),
            syntheticToken, // synthetic close paren
            trailingLambda);
    }

    private Expression ParseIndexExpression(Expression target)
    {
        var openBracket = Advance(); // [
        _exprBracketDepth++;
        SeparatedList<Argument> arguments;
        Token closeBracket;
        try
        {
            arguments = ParseArgumentList(TokenKind.CloseBracket);
            closeBracket = Expect(TokenKind.CloseBracket);
        }
        finally
        {
            _exprBracketDepth--;
        }
        return new IndexExpression(target, null, openBracket, arguments, closeBracket);
    }

    private Expression ParseSafeIndexExpression(Expression target)
    {
        var questionToken = Advance(); // ?
        var openBracket = Advance(); // [
        _exprBracketDepth++;
        SeparatedList<Argument> arguments;
        Token closeBracket;
        try
        {
            arguments = ParseArgumentList(TokenKind.CloseBracket);
            closeBracket = Expect(TokenKind.CloseBracket);
        }
        finally
        {
            _exprBracketDepth--;
        }
        return new IndexExpression(target, questionToken, openBracket, arguments, closeBracket);
    }

    private SeparatedList<Argument> ParseArgumentList(TokenKind endToken)
    {
        var items = ImmutableArray.CreateBuilder<Argument>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        if (Check(endToken))
            return new SeparatedList<Argument>(items.ToImmutable(), separators.ToImmutable());

        items.Add(ParseArgument());

        while (Check(TokenKind.Comma))
        {
            separators.Add(Advance()); // ,
            items.Add(ParseArgument());
        }

        return new SeparatedList<Argument>(items.ToImmutable(), separators.ToImmutable());
    }

    private Argument ParseArgument()
    {
        // Check for named argument: identifier + colon
        if (Check(TokenKind.Identifier) && Peek(1).Kind == TokenKind.Colon)
        {
            var label = Advance();
            var colon = Advance();
            var expression = ParseExpressionCore((int)Precedence.None);
            return new Argument(label, colon, expression);
        }

        var expr = ParseExpressionCore((int)Precedence.None);
        return new Argument(null, null, expr);
    }

    private Expression ParseRangeExpression(Expression start, bool inclusive)
    {
        var tokens = ImmutableArray.CreateBuilder<Token>(3);
        tokens.Add(Advance()); // .
        tokens.Add(Advance()); // .
        tokens.Add(Advance()); // . or <

        var end = ParseExpressionCore((int)Precedence.Range + 1);
        return new RangeExpression(start, tokens.ToImmutable(), !inclusive, end);
    }

    private Expression ParseIsExpression(Expression expression, bool negated)
    {
        Token? bangToken = null;
        if (negated)
            bangToken = Advance(); // !

        var isKeyword = Advance(); // is
        var type = ParseTypeSyntax();
        return new IsExpression(expression, bangToken, isKeyword, type);
    }

    private Expression ParseAsExpression(Expression expression)
    {
        var asKeyword = Advance(); // as
        Token? questionToken = null;
        if (Check(TokenKind.Question))
            questionToken = Advance(); // ?

        var type = ParseTypeSyntax();
        return new AsExpression(expression, asKeyword, questionToken, type);
    }

    private Expression ParseInExpression(Expression element, bool negated)
    {
        Token? bangToken = null;
        if (negated)
            bangToken = Advance(); // !

        var inKeyword = Advance(); // in
        var container = ParseExpressionCore((int)Precedence.Containment + 1);
        return new InExpression(element, bangToken, inKeyword, container);
    }

    private TypeSyntax ParseTypeSyntax()
    {
        // Simple type parsing for now
        if (Check(TokenKind.Identifier))
        {
            var name = Advance();
            return new SimpleTypeSyntax(name, null);
        }

        ReportError($"Expected type, got {Current.Kind}");
        return new ErrorTypeSyntax(Current.Span, $"Expected type, got {Current.Kind}", ImmutableArray<Token>.Empty);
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
        _exprBracketDepth++;
        Expression expression;
        Token closeParen;
        try
        {
            expression = ParseExpressionCore((int)Precedence.None);
            closeParen = Expect(TokenKind.CloseParen);
        }
        finally
        {
            _exprBracketDepth--;
        }
        return new ParenthesizedExpression(openParen, expression, closeParen);
    }

    #endregion

    #region Control Flow Parsing

    private IfExpression ParseIfExpression()
    {
        var ifKeyword = Advance(); // if
        var condition = ParseConditionExpression();
        var thenBranch = ParseBlock();

        Token? elseKeyword = null;
        SyntaxNode? elseBranch = null;

        if (Check(TokenKind.ElseKeyword))
        {
            elseKeyword = Advance();
            // else if ...
            if (Check(TokenKind.IfKeyword))
            {
                elseBranch = ParseIfExpression();
            }
            else
            {
                elseBranch = ParseBlock();
            }
        }

        return new IfExpression(ifKeyword, condition, thenBranch, elseKeyword, elseBranch);
    }

    private WhenExpression ParseWhenExpression()
    {
        var whenKeyword = Advance(); // when

        // Optional subject
        Expression? subject = null;
        if (!Check(TokenKind.OpenBrace))
        {
            subject = ParseConditionExpression();
        }

        var openBrace = Expect(TokenKind.OpenBrace);
        var entries = ImmutableArray.CreateBuilder<WhenEntry>();

        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            entries.Add(ParseWhenEntry());
            // Consume optional semicolon between entries
            if (Check(TokenKind.Semicolon))
                Advance();
        }

        var closeBrace = Expect(TokenKind.CloseBrace);

        return new WhenExpression(whenKeyword, subject, openBrace, entries.ToImmutable(), closeBrace);
    }

    private WhenEntry ParseWhenEntry()
    {
        // Check for else entry
        if (Check(TokenKind.ElseKeyword))
        {
            var elseKeyword = Advance();
            var arrow = ExpectArrow();
            var body = ParseWhenBody();
            return new WhenEntry(ImmutableArray<WhenCondition>.Empty, arrow, body, isElse: true, elseKeyword);
        }

        // Parse conditions (comma-separated)
        var conditions = ImmutableArray.CreateBuilder<WhenCondition>();
        conditions.Add(ParseWhenCondition());

        while (Check(TokenKind.Comma) && !IsArrowNext())
        {
            Advance(); // ,
            conditions.Add(ParseWhenCondition());
        }

        var arrowToken = ExpectArrow();
        var entryBody = ParseWhenBody();

        return new WhenEntry(conditions.ToImmutable(), arrowToken, entryBody, isElse: false, null);
    }

    private bool IsArrowNext()
    {
        return CheckSequence(TokenKind.Minus, TokenKind.GreaterThan);
    }

    private Token ExpectArrow()
    {
        if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
        {
            var minus = Advance();
            Advance(); // >
            return minus;
        }
        ReportError("Expected '->'");
        return Current;
    }

    private WhenCondition ParseWhenCondition()
    {
        // is Type or !is Type
        if (Check(TokenKind.IsKeyword) || (Check(TokenKind.Bang) && Peek(1).Kind == TokenKind.IsKeyword))
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var isKeyword = Advance();
            var type = ParseTypeSyntax();
            return new IsWhenCondition(bangToken, isKeyword, type);
        }

        // in expression or !in expression
        if (Check(TokenKind.InKeyword) || (Check(TokenKind.Bang) && Peek(1).Kind == TokenKind.InKeyword))
        {
            Token? bangToken = null;
            if (Check(TokenKind.Bang))
                bangToken = Advance();
            var inKeyword = Advance();
            var range = ParseExpressionCore((int)Precedence.Containment + 1);
            return new InWhenCondition(bangToken, inKeyword, range);
        }

        // Expression condition
        var expression = ParseExpressionCore((int)Precedence.None);
        return new ExpressionWhenCondition(expression);
    }

    private SyntaxNode ParseWhenBody()
    {
        if (Check(TokenKind.OpenBrace))
            return ParseBlock();
        // Parse at precedence above Containment (80) to avoid consuming 'in' that starts the next when entry.
        // This means 'x in list' as a when body must be wrapped in braces: { x in list }
        return ParseExpressionCore((int)Precedence.Containment + 1);
    }

    private TryExpression ParseTryExpression()
    {
        var tryKeyword = Advance(); // try
        var body = ParseBlock();

        var catchClauses = ImmutableArray.CreateBuilder<CatchClause>();
        while (Check(TokenKind.CatchKeyword))
        {
            catchClauses.Add(ParseCatchClause());
        }

        FinallyClause? finallyClause = null;
        if (Check(TokenKind.FinallyKeyword))
        {
            var finallyKeyword = Advance();
            var finallyBody = ParseBlock();
            finallyClause = new FinallyClause(finallyKeyword, finallyBody);
        }

        return new TryExpression(tryKeyword, body, catchClauses.ToImmutable(), finallyClause);
    }

    private CatchClause ParseCatchClause()
    {
        var catchKeyword = Advance(); // catch

        Token? name = null;
        Token? colon = null;
        TypeSyntax? exceptionType = null;

        // Check for parameter: name: Type or just { for catch-all
        if (Check(TokenKind.Identifier))
        {
            name = Advance();
            colon = Expect(TokenKind.Colon, "Expected ':' after catch parameter name");
            exceptionType = ParseTypeSyntax();
        }

        var body = ParseBlock();

        return new CatchClause(catchKeyword, name, colon, exceptionType, body);
    }

    private ReturnExpression ParseReturnExpression()
    {
        var returnKeyword = Advance(); // return

        // Check if there's a value (not followed by }, ;, or end of expression context)
        Expression? value = null;
        if (!Check(TokenKind.CloseBrace) && !Check(TokenKind.Semicolon) && !IsAtEnd &&
            !Check(TokenKind.ElseKeyword) && !Check(TokenKind.CatchKeyword) && !Check(TokenKind.FinallyKeyword))
        {
            value = ParseExpressionCore((int)Precedence.None);
        }

        return new ReturnExpression(returnKeyword, value);
    }

    private BreakExpression ParseBreakExpression()
    {
        var breakKeyword = Advance(); // break

        Token? atToken = null;
        Token? label = null;

        // Check for @label
        if (Check(TokenKind.At))
        {
            atToken = Advance();
            label = Expect(TokenKind.Identifier, "Expected label name after '@'");
        }

        return new BreakExpression(breakKeyword, atToken, label);
    }

    private ContinueExpression ParseContinueExpression()
    {
        var continueKeyword = Advance(); // continue

        Token? atToken = null;
        Token? label = null;

        // Check for @label
        if (Check(TokenKind.At))
        {
            atToken = Advance();
            label = Expect(TokenKind.Identifier, "Expected label name after '@'");
        }

        return new ContinueExpression(continueKeyword, atToken, label);
    }

    private ThrowExpression ParseThrowExpression()
    {
        var throwKeyword = Advance(); // throw
        var expression = ParseExpressionCore((int)Precedence.None);
        return new ThrowExpression(throwKeyword, expression);
    }

    private SelfExpression ParseSelfExpression()
    {
        var selfKeyword = Advance(); // self
        return new SelfExpression(selfKeyword);
    }

    private SuperExpression ParseSuperExpression()
    {
        var superKeyword = Advance(); // super
        return new SuperExpression(superKeyword);
    }

    private ObjectLiteralExpression ParseObjectLiteralExpression()
    {
        var objectKeyword = Advance(); // object

        // Optional base types
        Token? colon = null;
        var baseTypes = SeparatedList<TypeSyntax>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance(); // :
            baseTypes = ParseSeparatedTypeList();
        }

        // Parse body
        var openBrace = Expect(TokenKind.OpenBrace, "Expected '{' after object");
        var members = ParseTypeMembers();
        var closeBrace = Expect(TokenKind.CloseBrace, "Expected '}' after object body");

        return new ObjectLiteralExpression(objectKeyword, colon, baseTypes, openBrace, members, closeBrace);
    }

    private SeparatedList<TypeSyntax> ParseSeparatedTypeList()
    {
        var types = ImmutableArray.CreateBuilder<TypeSyntax>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        types.Add(ParseTypeSyntax());

        while (Check(TokenKind.Comma))
        {
            separators.Add(Advance()); // ,
            types.Add(ParseTypeSyntax());
        }

        return new SeparatedList<TypeSyntax>(types.ToImmutable(), separators.ToImmutable());
    }

    private StackallocExpression ParseStackallocExpression()
    {
        var stackallocKeyword = Advance(); // stackalloc
        var elementType = ParseTypeSyntax();
        var openBracket = Expect(TokenKind.OpenBracket, "Expected '[' after stackalloc type");
        var size = ParseExpressionCore((int)Precedence.None);
        var closeBracket = Expect(TokenKind.CloseBracket, "Expected ']' after stackalloc size");
        return new StackallocExpression(stackallocKeyword, elementType, openBracket, size, closeBracket);
    }

    private KeyPathExpression ParseKeyPathExpression()
    {
        var backslash = Advance(); // \

        // Optional type
        TypeSyntax? type = null;
        if (Check(TokenKind.Identifier))
        {
            type = ParseTypeSyntax();
        }

        // Parse components (.member, .member, ...)
        var components = ImmutableArray.CreateBuilder<KeyPathComponent>();
        while (Check(TokenKind.Dot))
        {
            var dot = Advance();
            var member = Expect(TokenKind.Identifier, "Expected member name after '.' in key path");
            components.Add(new KeyPathComponent(dot, member));
        }

        return new KeyPathExpression(backslash, type, components.ToImmutable());
    }

    private Expression ParseLabeledStatement()
    {
        var label = Advance(); // identifier
        var atToken = Advance(); // @

        return Current.Kind switch
        {
            TokenKind.ForKeyword => ParseForStatement(label, atToken),
            TokenKind.WhileKeyword => ParseWhileStatement(label, atToken),
            TokenKind.DoKeyword => ParseDoWhileStatement(label, atToken),
            _ => CreateErrorExpression($"Expected 'for', 'while', or 'do' after label, got {Current.Kind}")
        };
    }

    private ForStatement ParseForStatement(Token? label, Token? atToken)
    {
        var forKeyword = Advance(); // for
        var variableName = Expect(TokenKind.Identifier, "Expected variable name");

        Token? colon = null;
        TypeSyntax? variableType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            variableType = ParseFullTypeSyntax();
        }

        var inKeyword = Expect(TokenKind.InKeyword, "Expected 'in' after variable");
        var iterable = ParseConditionExpression();
        var body = ParseBlock();

        return new ForStatement(label, atToken, forKeyword, variableName, colon, variableType, inKeyword, iterable, body);
    }

    private WhileStatement ParseWhileStatement(Token? label, Token? atToken)
    {
        var whileKeyword = Advance(); // while
        var condition = ParseConditionExpression();
        var body = ParseBlock();

        return new WhileStatement(label, atToken, whileKeyword, condition, body);
    }

    private DoWhileStatement ParseDoWhileStatement(Token? label, Token? atToken)
    {
        var doKeyword = Advance(); // do
        var body = ParseBlock();
        var whileKeyword = Expect(TokenKind.WhileKeyword, "Expected 'while' after do block");
        var condition = ParseExpressionCore((int)Precedence.None);

        return new DoWhileStatement(label, atToken, doKeyword, body, whileKeyword, condition);
    }

    private Expression ParseLambdaOrBlockExpression()
    {
        // Lookahead to determine if this is a lambda or a block
        // Lambda patterns:
        // { x -> ... }
        // { x, y -> ... }
        // { x: Type -> ... }
        // { -> ... } (no params)
        // { ... } (implicit 'it' parameter, treated as lambda with no explicit params)

        var openBrace = Advance(); // {

        // Empty lambda
        if (Check(TokenKind.CloseBrace))
        {
            var closeBrace = Advance();
            return new LambdaExpression(openBrace, ImmutableArray<LambdaParameter>.Empty, null,
                new Block(openBrace, ImmutableArray<SyntaxNode>.Empty, closeBrace), closeBrace);
        }

        // Check for lambda with arrow
        if (IsLambdaStart())
        {
            return ParseLambdaExpressionBody(openBrace);
        }

        // Otherwise it's treated as a lambda with implicit 'it' parameter
        // Parse the body as statements/expressions
        var statements = ImmutableArray.CreateBuilder<SyntaxNode>();
        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var expr = ParseExpressionCore((int)Precedence.None);
            statements.Add(new ExpressionStatement(expr, null));
            if (Check(TokenKind.Semicolon))
                Advance();
        }

        var closeBraceToken = Expect(TokenKind.CloseBrace);
        var blockBody = new Block(openBrace, statements.ToImmutable(), closeBraceToken);

        // Return as lambda with implicit 'it' (no explicit parameters)
        return new LambdaExpression(openBrace, ImmutableArray<LambdaParameter>.Empty, null, blockBody, closeBraceToken);
    }

    private bool IsLambdaStart()
    {
        // Save position for lookahead
        var savedPos = _position;

        // Check patterns:
        // identifier ->
        // identifier, ...
        // identifier: Type ->
        // ->

        // Check for immediate arrow
        if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
            return true;

        // Check for identifier patterns
        if (Check(TokenKind.Identifier))
        {
            Advance();

            // identifier ->
            if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
            {
                _position = savedPos;
                return true;
            }

            // identifier, ... -> (multiple params)
            if (Check(TokenKind.Comma))
            {
                // Skip ahead to find ->
                while (!IsAtEnd && !Check(TokenKind.CloseBrace))
                {
                    if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
                    {
                        _position = savedPos;
                        return true;
                    }
                    Advance();
                }
                _position = savedPos;
                return false;
            }

            // identifier: Type ->
            if (Check(TokenKind.Colon))
            {
                // Skip type and check for ->
                Advance(); // :
                while (!IsAtEnd && !Check(TokenKind.CloseBrace))
                {
                    if (CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
                    {
                        _position = savedPos;
                        return true;
                    }
                    if (Check(TokenKind.Comma))
                    {
                        Advance();
                        continue;
                    }
                    Advance();
                }
                _position = savedPos;
                return false;
            }
        }

        _position = savedPos;
        return false;
    }

    private LambdaExpression ParseLambdaExpressionBody(Token openBrace)
    {
        var parameters = ImmutableArray.CreateBuilder<LambdaParameter>();
        Token? arrowToken = null;

        // Check for immediate arrow (no params)
        if (!CheckSequence(TokenKind.Minus, TokenKind.GreaterThan))
        {
            // Parse parameters
            parameters.Add(ParseLambdaParameter());
            while (Check(TokenKind.Comma))
            {
                Advance(); // ,
                parameters.Add(ParseLambdaParameter());
            }
        }

        // Expect arrow
        arrowToken = ExpectArrow();

        // Parse body (statements/expression)
        var statements = ImmutableArray.CreateBuilder<SyntaxNode>();
        while (!Check(TokenKind.CloseBrace) && !IsAtEnd)
        {
            var expr = ParseExpressionCore((int)Precedence.None);
            statements.Add(new ExpressionStatement(expr, null));
            if (Check(TokenKind.Semicolon))
                Advance();
        }

        var closeBrace = Expect(TokenKind.CloseBrace);
        var body = new Block(openBrace, statements.ToImmutable(), closeBrace);

        return new LambdaExpression(openBrace, parameters.ToImmutable(), arrowToken, body, closeBrace);
    }

    private LambdaParameter ParseLambdaParameter()
    {
        var name = Expect(TokenKind.Identifier, "Expected parameter name");

        Token? colon = null;
        TypeSyntax? type = null;

        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            type = ParseTypeSyntax();
        }

        return new LambdaParameter(name, colon, type);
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
