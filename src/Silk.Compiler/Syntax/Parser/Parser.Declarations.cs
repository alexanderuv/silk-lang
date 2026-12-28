using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    /// <summary>
    /// Parses the namespace directive, the imports and the top-level declarations. A misplaced
    /// directive is reported and kept with the others, so that the names it makes available
    /// cause no further errors. A directive that fails is an error node with the declarations,
    /// and so are a second namespace directive and a run of tokens that starts nothing.
    /// </summary>
    private CompilationUnit ParseCompilationUnit()
    {
        NamespaceDirective? namespaceDirective = null;
        var imports = ImmutableArray.CreateBuilder<ImportDirective>();
        var semicolons = ImmutableArray.CreateBuilder<Token>();
        var declarations = ImmutableArray.CreateBuilder<SyntaxNode>();
        var (hasImport, hasDeclaration) = (false, false);

        while (!IsAtEnd)
        {
            var start = _position;
            _topLevelStart = start;
            _takenCloseBraces.Clear();
            _missingOpenBraces.Clear();
            ForgetKeywordsOfValues(isInType: false);
            _body = new EnclosingBody(BodyKind.Members, null, start, start);
            var keyword = Current.Span;
            SyntaxNode node;
            switch (Current.Kind)
            {
                case TokenKind.NamespaceKeyword:
                    node = ParseDeclarationOrRecover(ParseNamespaceDirective, RecoveryScope.TopLevel);
                    break;
                case TokenKind.ImportKeyword:
                    hasImport = true;
                    node = ParseDeclarationOrRecover(ParseImportDirective, RecoveryScope.TopLevel);
                    break;
                case var kind when IsModifier(kind) || IsDeclarationKeyword(kind):
                    hasDeclaration |= IsDeclarationKeyword(PeekPastModifiers());
                    node = ParseDeclarationOrRecover(() => ParseDeclaration(), RecoveryScope.TopLevel);
                    break;
                default:
                    node = SkipRun(RecoveryScope.TopLevel, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
                    break;
            }

            switch (node)
            {
                case NamespaceDirective directive when namespaceDirective is null:
                    if (hasImport || hasDeclaration)
                        Report(DiagnosticDescriptors.Parser.NamespaceNotFirst, keyword);
                    namespaceDirective = directive;
                    break;
                case NamespaceDirective second:
                    declarations.Add(new ErrorNode(
                        second.Span, Report(DiagnosticDescriptors.Parser.SecondNamespace, keyword), TokensFrom(start)));
                    break;
                case ImportDirective import:
                    if (hasDeclaration)
                        Report(DiagnosticDescriptors.Parser.ImportAfterDeclaration, keyword);
                    imports.Add(import);
                    break;
                default:
                    AddDeclaration(declarations, semicolons, node, start, RecoveryScope.TopLevel);
                    EndDeclaration(semicolons, node, RecoveryScope.TopLevel);
                    continue;
            }

            if (Check(TokenKind.Semicolon))
                semicolons.Add(Advance());
            else if (!IsAtEnd && !IsAtStartOfLine())
                ParseAfterDirective(declarations);
        }

        return new CompilationUnit(
            _lexer.Source, namespaceDirective, imports.ToImmutable(), semicolons.ToImmutable(), declarations.ToImmutable(), Advance());
    }

    /// <summary>
    /// Reports what follows a directive on its line without a <c>;</c>. A directive or a
    /// declaration is left to be parsed, and anything else is skipped as an error node.
    /// </summary>
    private void ParseAfterDirective(ImmutableArray<SyntaxNode>.Builder declarations)
    {
        if (Current.Kind is TokenKind.NamespaceKeyword or TokenKind.ImportKeyword)
            Report(DiagnosticDescriptors.Parser.MissingSeparator, Current.Span, "directives");
        else if (IsAtTopLevelDeclarationStart())
            Report(DiagnosticDescriptors.Parser.MissingSeparator, Current.Span, NounOf(RecoveryScope.TopLevel));
        else
            declarations.Add(SkipRun(RecoveryScope.TopLevel, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent()));
    }

    /// <summary>
    /// Takes the <c>;</c> that ends <paramref name="node"/>, a declaration or member that was just parsed. Without
    /// one, another declaration on its line is reported (rule 4.3.7) and left to be parsed. Nothing is reported
    /// after a broken declaration, because the separator may be part of what is broken, or before one that the
    /// body of <paramref name="owner"/> cannot have, because that is an error of its own.
    /// </summary>
    private void EndDeclaration(ImmutableArray<Token>.Builder semicolons, SyntaxNode node, RecoveryScope scope, TokenKind? owner = null)
    {
        if (Check(TokenKind.Semicolon))
            semicolons.Add(Advance());
        else if (node is not ErrorNode && !IsAtStartOfLine() && MayStartIn(scope, PeekPastModifiers(), owner))
            Report(DiagnosticDescriptors.Parser.MissingSeparator, Current.Span, NounOf(scope));
    }

    /// <summary>
    /// Whether <paramref name="kind"/> is a keyword that a declaration in <paramref name="scope"/> starts with. For
    /// a member, <paramref name="owner"/> is the keyword of the type whose body it is in: only a class or object
    /// can have an extension block, and an interface or extension block cannot have an <c>object</c>.
    /// </summary>
    private static bool IsKeywordIn(RecoveryScope scope, TokenKind kind, TokenKind? owner) => kind switch
    {
        _ when scope != RecoveryScope.TypeMember => IsDeclarationKeyword(kind),
        TokenKind.ObjectKeyword => owner is not (TokenKind.InterfaceKeyword or TokenKind.ExtensionKeyword),
        TokenKind.ExtensionKeyword => owner is TokenKind.ClassKeyword or TokenKind.ObjectKeyword,
        _ => IsMemberKeyword(kind),
    };

    /// <summary>
    /// Whether a declaration whose keyword is <paramref name="kind"/> may start at the current token, in
    /// <paramref name="scope"/>: the body can have it (<see cref="IsKeywordIn"/>), or may have ended before it,
    /// because a <c>}</c> is missing (<see cref="IsInUnclosedDeclaration"/>).
    /// </summary>
    private bool MayStartIn(RecoveryScope scope, TokenKind kind, TokenKind? owner)
        => IsKeywordIn(scope, kind, owner) || (IsDeclarationKeyword(kind) && IsInUnclosedDeclaration());

    /// <summary>
    /// What a missing separator is reported between in <paramref name="scope"/>.
    /// </summary>
    private static string NounOf(RecoveryScope scope) => scope switch
    {
        RecoveryScope.Statement => "statements",
        RecoveryScope.TypeMember => "members",
        _ => "declarations",
    };

    private NamespaceDirective ParseNamespaceDirective()
    {
        var namespaceKeyword = Advance(); // namespace
        var name = ParseQualifiedName();
        // A second one is an error itself.
        if (_afterNamespace < 0)
            _afterNamespace = _position;
        return new NamespaceDirective(namespaceKeyword, name);
    }

    /// <summary>
    /// Parses: "import" qualifiedName [ "as" IDENTIFIER ], with the <c>as</c> on the line the name ends on.
    /// </summary>
    private ImportDirective ParseImportDirective()
    {
        var importKeyword = Advance(); // import
        var name = ParseQualifiedName();
        if (!Check(TokenKind.AsKeyword) || IsAtStartOfLine())
            return new ImportDirective(importKeyword, name, null, null);

        var asKeyword = Advance(); // as
        var alias = ExpectIdentifier([TokenKind.EndOfFile], DiagnosticDescriptors.Parser.ExpectedName, "alias");
        return new ImportDirective(importKeyword, name, asKeyword, alias);
    }

    private QualifiedName ParseQualifiedName()
    {
        var parts = ImmutableArray.CreateBuilder<Token>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        parts.Add(ExpectIdentifier(AfterNamePart, DiagnosticDescriptors.Parser.ExpectedIdentifier));

        while (Check(TokenKind.Dot))
        {
            separators.Add(Advance()); // .
            parts.Add(ExpectIdentifier(AfterNamePart, DiagnosticDescriptors.Parser.ExpectedIdentifierAfterDot));
        }

        return new QualifiedName(parts.ToImmutable(), separators.ToImmutable());
    }

    /// <summary>
    /// Parses a declaration at a modifier or a declaration keyword.
    /// </summary>
    /// <param name="isInBlock">Whether it is in a block, where a <c>let</c> or <c>var</c> is a local.</param>
    private SyntaxNode ParseDeclaration(bool isInBlock = false)
    {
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
            TokenKind.LetKeyword or TokenKind.VarKeyword => ParsePropertyDeclaration(modifiers, isLocal: isInBlock),
            _ => throw Error(DiagnosticDescriptors.Parser.ExpectedDeclarationAfterModifiers),
        };
    }

    /// <summary>
    /// Parses the modifiers at the current token. Those of a parameter end before a
    /// modifier with a <c>:</c> after it, which is the parameter's name.
    /// </summary>
    private ImmutableArray<Modifier> ParseModifiers(bool ofParameter = false)
    {
        var modifiers = ImmutableArray.CreateBuilder<Modifier>();

        while (!(ofParameter && Peek(1).Kind == TokenKind.Colon)
            && TryParseModifier(out var modifier))
        {
            modifiers.Add(modifier);
        }

        return modifiers.ToImmutable();
    }

    private bool TryParseModifier([NotNullWhen(true)] out Modifier? modifier)
    {
        if (ModifierKindOf(Current.Kind) is { } kind)
        {
            modifier = new Modifier(Advance(), kind);
            return true;
        }

        modifier = null;
        return false;
    }

    internal static bool IsModifier(TokenKind kind) => ModifierKindOf(kind) is not null;

    private static ModifierKind? ModifierKindOf(TokenKind kind) => kind switch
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
        _ => null
    };

    /// <param name="modifiers">The modifiers before the <c>func</c>.</param>
    /// <param name="isMember">Whether it is in the body of a type, so that an interface can stand before its name.</param>
    private FunctionDeclaration ParseFunctionDeclaration(ImmutableArray<Modifier> modifiers, bool isMember = false)
    {
        var outer = EnterNested("function");
        var funcKeyword = Advance(); // func
        var explicitInterface = isMember ? ParseExplicitInterface() : null;
        var name = ExpectNameAfter(
            explicitInterface, "function", IsAtOtherMember(explicitInterface) ? [] : [TokenKind.OpenParen, TokenKind.LessThan]);

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // Parameters
        var openParen = Expect(TokenKind.OpenParen);
        var parameters = ParseParameterList();
        var closeParen = Expect(TokenKind.CloseParen);
        _afterParameters = _position;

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
            body = ParseBlockFunctionBody(funcKeyword);
        }
        else if (Check(TokenKind.Equals))
        {
            body = ParseExpressionFunctionBody();
        }

        var depth = _nesting.Deepest - outer.Current;
        LeaveNested(outer);
        return new FunctionDeclaration(
            modifiers,
            funcKeyword,
            explicitInterface,
            name,
            typeParameters,
            openParen,
            parameters,
            closeParen,
            colon,
            returnType,
            constraints,
            body)
        {
            NestingDepth = depth,
        };
    }

    /// <summary>
    /// Parses the interface and the dot before the name of a member (rule 4.10.6), or returns <see langword="null"/> if
    /// there is none: { IDENTIFIER [ typeArguments ] "." }.
    /// </summary>
    private ExplicitInterface? ParseExplicitInterface()
    {
        if (Peek(1).Kind == TokenKind.Dot && IsAtKeywordOfType())
            UseKeyword(isType: true);

        if (!IsAtInterfaceName())
            return null;

        var outer = EnterNested("type");
        var start = _position;
        TypeSyntax type = ParseInterfaceName();
        var dot = Advance();
        while (IsAtInterfaceName())
        {
            NestParsed("type", start);
            type = new QualifiedTypeSyntax(type, dot, ParseInterfaceName());
            dot = Advance();
        }

        LeaveNested(outer);
        return new ExplicitInterface(type, dot);
    }

    /// <summary>
    /// Whether the current token is a name with a <c>.</c> after it, or after its type arguments.
    /// </summary>
    private bool IsAtInterfaceName()
    {
        if (!IsAtIdentifier())
            return false;
        if (Peek(1).Kind != TokenKind.LessThan)
            return Peek(1).Kind == TokenKind.Dot;

        _position++;
        var end = PeekPastTypeArguments();
        _position--;
        return end is { } offset && Peek(offset + 1).Kind == TokenKind.Dot;
    }

    private SimpleTypeSyntax ParseInterfaceName()
        => new(Advance(), Check(TokenKind.LessThan) ? ParseTypeArgumentList() : null);

    /// <summary>
    /// Takes the name of a member after <paramref name="explicitInterface"/>, or reports that there is none.
    /// </summary>
    private Token ExpectNameAfter(ExplicitInterface? explicitInterface, string kind, ReadOnlySpan<TokenKind> next)
        => explicitInterface is null
            ? ExpectIdentifier(next, DiagnosticDescriptors.Parser.ExpectedName, kind)
            : ExpectIdentifier(next, DiagnosticDescriptors.Parser.ExpectedIdentifierAfterDot);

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

        var name = ExpectIdentifier([TokenKind.Comma, TokenKind.GreaterThan], DiagnosticDescriptors.Parser.ExpectedName, "type parameter");
        return new TypeParameter(inKeyword, outKeyword, name);
    }

    private SeparatedList<Parameter> ParseParameterList()
    {
        if (Check(TokenKind.CloseParen))
            return SeparatedList<Parameter>.Empty;

        return ParseSeparatedList(ParseParameter, TokenKind.Comma);
    }

    /// <summary>
    /// Parses: [ "vararg" ] name ":" [ "ref" ] type [ "=" expression ]
    /// </summary>
    private Parameter ParseParameter()
    {
        var varargModifier = ParseVarargModifier();

        var name = ExpectParameterName();

        var colon = ExpectAfter(TokenKind.Colon, "parameter name");

        var refModifier = Check(TokenKind.RefKeyword) ? new Modifier(Advance(), ModifierKind.Ref) : null;

        var type = ParseParameterType();

        // Default value
        Token? equalsToken = null;
        Expression? defaultValue = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            defaultValue = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        return new Parameter(varargModifier, name, colon, refModifier, type, equalsToken, defaultValue);
    }

    private Modifier? ParseVarargModifier()
        => IsAtVarargModifier() ? new Modifier(Advance(), ModifierKind.Vararg) : null;

    /// <summary>
    /// Whether the current token, where a parameter's name or its <c>vararg</c> is due, is
    /// the modifier. A <c>vararg</c> with the parameter's <c>:</c> after it is the name.
    /// </summary>
    private bool IsAtVarargModifier() => Check(TokenKind.VarargKeyword) && Peek(1).Kind != TokenKind.Colon;

    private Token ExpectParameterName()
        => IsAtVarargModifier()
            ? throw Error(DiagnosticDescriptors.Parser.ExpectedName, "parameter")
            : ExpectIdentifier([TokenKind.Colon], DiagnosticDescriptors.Parser.ExpectedName, "parameter");

    /// <summary>
    /// Parses a parameter's type. A <c>vararg</c> with a type after it is a modifier in the
    /// wrong place, as in <c>a: vararg Int</c>, and not the name of the type.
    /// </summary>
    private TypeSyntax ParseParameterType()
        => Check(TokenKind.VarargKeyword)
            && (IsIdentifier(Peek(1).Kind) || Peek(1).Kind is TokenKind.RefKeyword or TokenKind.OpenParen)
            ? throw Error(DiagnosticDescriptors.Parser.ExpectedType, DescribeCurrent())
            : ParseFullTypeSyntax();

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
        var typeParameter = ExpectIdentifier([TokenKind.Colon], DiagnosticDescriptors.Parser.ExpectedName, "type parameter");
        var colon = ExpectAfter(TokenKind.Colon, "type parameter");

        // Check for class/struct constraints
        if (Check(TokenKind.ClassKeyword))
        {
            var classKeyword = Advance();
            return new TypeConstraint(typeParameter, colon, [], [], classKeyword, null);
        }

        if (Check(TokenKind.StructKeyword))
        {
            var structKeyword = Advance();
            return new TypeConstraint(typeParameter, colon, [], [], null, structKeyword);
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

    private BlockFunctionBody ParseBlockFunctionBody(Token keyword)
    {
        var block = ParseBlock(keyword);
        return new BlockFunctionBody(block);
    }

    private ExpressionFunctionBody ParseExpressionFunctionBody()
    {
        var equalsToken = Advance(); // =
        var expression = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new ExpressionFunctionBody(equalsToken, expression);
    }
}
