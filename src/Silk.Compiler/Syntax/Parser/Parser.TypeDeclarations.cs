using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    private ClassDeclaration ParseClassDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var classKeyword = Advance(); // class
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "class");

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // Primary constructor
        var primaryConstructor = Check(TokenKind.OpenParen) ? ParsePrimaryConstructor() : null;

        // Delegation specifiers (inheritance)
        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers();
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = OpenDelimiter(TokenKind.CloseBrace);
            members = ParseTypeMembers();
            closeBrace = ExpectCloser(openBrace.Value, TokenKind.CloseBrace);
        }

        return new ClassDeclaration(
            modifiers, classKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, closeBrace);
    }

    private StructDeclaration ParseStructDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var structKeyword = Advance(); // struct
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "struct");

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // Primary constructor
        var primaryConstructor = Check(TokenKind.OpenParen) ? ParsePrimaryConstructor() : null;

        // Delegation specifiers (interfaces)
        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers();
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = OpenDelimiter(TokenKind.CloseBrace);
            members = ParseTypeMembers();
            closeBrace = ExpectCloser(openBrace.Value, TokenKind.CloseBrace);
        }

        return new StructDeclaration(
            modifiers, structKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, closeBrace);
    }

    private InterfaceDeclaration ParseInterfaceDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var interfaceKeyword = Advance(); // interface
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "interface");

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // Base interfaces
        Token? colon = null;
        var baseInterfaces = SeparatedList<TypeSyntax>.Empty;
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
        ImmutableArray<SyntaxNode> members = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = OpenDelimiter(TokenKind.CloseBrace);
            members = ParseTypeMembers();
            closeBrace = ExpectCloser(openBrace.Value, TokenKind.CloseBrace);
        }

        return new InterfaceDeclaration(
            modifiers, interfaceKeyword, name, typeParameters,
            colon, baseInterfaces, constraints, openBrace, members, closeBrace);
    }

    private ObjectDeclaration ParseObjectDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var objectKeyword = Advance(); // object
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "object");

        // Delegation specifiers
        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers();
        }

        // Body (optional)
        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = OpenDelimiter(TokenKind.CloseBrace);
            members = ParseTypeMembers();
            closeBrace = ExpectCloser(openBrace.Value, TokenKind.CloseBrace);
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
        var conformances = SeparatedList<TypeSyntax>.Empty;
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
        var openBrace = ExpectOpener(TokenKind.OpenBrace, TokenKind.CloseBrace);
        var members = openBrace.IsMissing ? [] : ParseTypeMembers();
        var closeBrace = ExpectCloser(openBrace, TokenKind.CloseBrace);

        return new ExtensionDeclaration(
            modifiers, extensionKeyword, extendedType,
            colon, conformances, constraints, openBrace, members, closeBrace);
    }

    private EnumDeclaration ParseEnumDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var enumKeyword = Advance(); // enum
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "enum");

        // Underlying type (optional)
        Token? colon = null;
        TypeSyntax? underlyingType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            underlyingType = ParseFullTypeSyntax();
        }

        // Body
        var openBrace = ExpectOpener(TokenKind.OpenBrace, TokenKind.CloseBrace);
        var members = openBrace.IsMissing
            ? SeparatedList<EnumMember>.Empty
            : ParseEnumMembers().WithSkipped(SkipToCloser(openBrace));
        var closeBrace = ExpectCloser(openBrace, TokenKind.CloseBrace);

        return new EnumDeclaration(
            modifiers, enumKeyword, name, colon, underlyingType,
            openBrace, members, closeBrace);
    }

    private SeparatedList<EnumMember> ParseEnumMembers()
    {
        if (Check(TokenKind.CloseBrace))
            return SeparatedList<EnumMember>.Empty;

        return ParseSeparatedList(ParseEnumMember, TokenKind.Comma, TokenKind.CloseBrace);
    }

    private EnumMember ParseEnumMember()
    {
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "enum member");

        Token? equalsToken = null;
        Expression? value = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            value = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        return new EnumMember(name, equalsToken, value);
    }

    private PropertyDeclaration ParsePropertyDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var keyword = Advance(); // let or var
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "property");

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
            initializer = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        // Property accessors (optional)
        PropertyAccessors? accessors = null;
        if (Check(TokenKind.OpenBrace) && Peek(1).Kind is TokenKind.GetKeyword or TokenKind.SetKeyword)
        {
            accessors = ParsePropertyAccessors();
        }

        return new PropertyDeclaration(modifiers, keyword, name, colon, type, equalsToken, initializer, accessors);
    }

    private PropertyAccessors ParsePropertyAccessors()
    {
        var openBrace = ExpectOpener(TokenKind.OpenBrace, TokenKind.CloseBrace);
        PropertyAccessor? getter = null;
        PropertyAccessor? setter = null;

        // Anything but an accessor not yet written ends the accessors, and is skipped up to
        // their '}'.
        while (!openBrace.IsMissing && AccessorKeywordAhead() is { } accessorKind
            && (accessorKind == TokenKind.GetKeyword ? getter : setter) is null)
        {
            var accessorMods = ParseModifiers();
            var keyword = Advance(); // get or set
            FunctionBody? body = null;
            if (Check(TokenKind.OpenBrace))
                body = ParseBlockFunctionBody();
            else if (Check(TokenKind.Equals))
                body = ParseExpressionFunctionBody();

            var accessor = new PropertyAccessor(accessorMods, keyword, body);
            if (keyword.Kind == TokenKind.GetKeyword)
                getter = accessor;
            else
                setter = accessor;
        }

        var skipped = SkipToCloser(openBrace);
        var closeBrace = ExpectCloser(openBrace, TokenKind.CloseBrace);
        return new PropertyAccessors(openBrace, getter, setter, skipped, closeBrace);
    }

    /// <summary>
    /// The <c>get</c> or <c>set</c> keyword of the accessor that starts at the current token,
    /// after any modifiers, or <see langword="null"/> when no accessor starts here.
    /// </summary>
    private TokenKind? AccessorKeywordAhead()
    {
        var offset = 0;
        while (IsModifierKeyword(Peek(offset).Kind))
            offset++;
        return Peek(offset).Kind is TokenKind.GetKeyword or TokenKind.SetKeyword ? Peek(offset).Kind : null;
    }

    private PrimaryConstructor ParsePrimaryConstructor()
    {
        var openParen = OpenDelimiter(TokenKind.CloseParen);
        var parameters = ParsePrimaryConstructorParameterList()
            .WithSkipped(SkipToCloser(openParen));
        var closeParen = ExpectCloser(openParen, TokenKind.CloseParen);

        return new PrimaryConstructor(openParen, parameters, closeParen);
    }

    private SeparatedList<PrimaryConstructorParameter> ParsePrimaryConstructorParameterList()
    {
        if (Check(TokenKind.CloseParen))
            return SeparatedList<PrimaryConstructorParameter>.Empty;

        return ParseSeparatedList(ParsePrimaryConstructorParameter, TokenKind.Comma, TokenKind.CloseParen);
    }

    private PrimaryConstructorParameter ParsePrimaryConstructorParameter()
    {
        var paramModifiers = ParseModifiers();

        // Check for let/var (property declaration)
        Token? letOrVar = null;
        if (Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword)
            letOrVar = Advance();

        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "parameter");
        var colonToken = ExpectAfter(TokenKind.Colon, "parameter name");
        var type = ParseFullTypeSyntax();

        // Default value
        Token? equalsToken = null;
        Expression? defaultValue = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            defaultValue = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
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
            var openParen = OpenDelimiter(TokenKind.CloseParen);
            var arguments = ParseArgumentList(openParen, TokenKind.CloseParen, ExpressionContext.Default.EnteringBrackets());
            var closeParen = ExpectCloser(openParen, TokenKind.CloseParen);
            return new ConstructorDelegation(type, openParen, arguments, closeParen);
        }

        // Check for delegation: Type by expr
        Token? byKeyword = null;
        Expression? delegateTarget = null;
        if (Check(TokenKind.ByKeyword))
        {
            byKeyword = Advance();
            delegateTarget = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        return new InterfaceDelegation(type, byKeyword, delegateTarget);
    }

    /// <summary>
    /// Parses the members of a type body whose <c>{</c> has been consumed, up to its
    /// <c>}</c>. Each run of tokens that starts no member is skipped into one error node,
    /// reported once as an expected member declaration.
    /// </summary>
    private ImmutableArray<SyntaxNode> ParseTypeMembers()
    {
        var members = ImmutableArray.CreateBuilder<SyntaxNode>();

        while (!IsAtEnd && !IsAtAwaitedCloser())
        {
            members.Add(IsAtTypeMemberStart(this)
                ? ParseTypeMember()
                : SkipToErrorNode(IsAtTypeMemberStart, DiagnosticDescriptors.Parser.ExpectedMemberDeclaration));
        }

        return members.ToImmutable();
    }

    /// <summary>
    /// Whether the current token starts a type member: a modifier or a member keyword.
    /// Tokens skipped in a type body stop here.
    /// </summary>
    private static bool IsAtTypeMemberStart(Parser parser) =>
        IsModifierKeyword(parser.Current.Kind) || IsTypeMemberKeyword(parser.Current.Kind);

    /// <summary>
    /// Whether <paramref name="kind"/> is a keyword <see cref="ParseTypeMember"/> parses a
    /// member at.
    /// </summary>
    private static bool IsTypeMemberKeyword(TokenKind kind) =>
        kind is TokenKind.FuncKeyword or TokenKind.LetKeyword or TokenKind.VarKeyword
            or TokenKind.InitKeyword or TokenKind.DeinitKeyword or TokenKind.SubscriptKeyword
            or TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
            or TokenKind.EnumKeyword;

    private SyntaxNode ParseTypeMember()
    {
        var modifiers = ParseModifiers();
        if (!IsTypeMemberKeyword(Current.Kind))
            return CreateErrorDeclaration(modifiers, IsAtTypeMemberStart, DiagnosticDescriptors.Parser.ExpectedMemberDeclaration);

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
            _ => throw new UnreachableException("A type member keyword always parses as a member."),
        };
    }

    private InitializerDeclaration ParseInitializerDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var initKeyword = Advance(); // init
        var openParen = ExpectOpener(TokenKind.OpenParen, TokenKind.CloseParen);
        var parameters = ParseParameterList(openParen);
        var closeParen = ExpectCloser(openParen, TokenKind.CloseParen);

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

        var openParen = ExpectOpener(TokenKind.OpenParen, TokenKind.CloseParen);
        var parameters = ParseParameterList(openParen);
        var closeParen = ExpectCloser(openParen, TokenKind.CloseParen);

        var colon = ExpectAfter(TokenKind.Colon, "'subscript' parameters");
        var returnType = ParseFullTypeSyntax();
        var accessors = ParsePropertyAccessors();

        return new SubscriptDeclaration(modifiers, subscriptKeyword, openParen, parameters, closeParen, colon, returnType, accessors);
    }
}
