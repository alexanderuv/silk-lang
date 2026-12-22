using System.Collections.Immutable;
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
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "class");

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
            openBrace = Advance();
            members = ParseTypeMembers();
            closeBrace = ExpectCloseBrace();
        }

        return new ClassDeclaration(
            modifiers, classKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, closeBrace);
    }

    private StructDeclaration ParseStructDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var structKeyword = Advance(); // struct
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "struct");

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
            delegationSpecifiers = ParseDelegationSpecifiers(ofStruct: true);
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            members = ParseTypeMembers(ofStruct: true);
            closeBrace = ExpectCloseBrace();
        }

        return new StructDeclaration(
            modifiers, structKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, closeBrace);
    }

    private InterfaceDeclaration ParseInterfaceDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var interfaceKeyword = Advance(); // interface
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "interface");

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
            openBrace = Advance();
            members = ParseTypeMembers();
            closeBrace = ExpectCloseBrace();
        }

        return new InterfaceDeclaration(
            modifiers, interfaceKeyword, name, typeParameters,
            colon, baseInterfaces, constraints, openBrace, members, closeBrace);
    }

    private ObjectDeclaration ParseObjectDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var objectKeyword = Advance(); // object
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "object");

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
            openBrace = Advance();
            members = ParseTypeMembers();
            closeBrace = ExpectCloseBrace();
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
        var openBrace = Expect(TokenKind.OpenBrace);
        var members = ParseTypeMembers();
        var closeBrace = ExpectCloseBrace();

        return new ExtensionDeclaration(
            modifiers, extensionKeyword, extendedType,
            colon, conformances, constraints, openBrace, members, closeBrace);
    }

    private EnumDeclaration ParseEnumDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var enumKeyword = Advance(); // enum
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "enum");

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
        var closeBrace = ExpectCloseBrace();

        return new EnumDeclaration(
            modifiers, enumKeyword, name, colon, underlyingType,
            openBrace, members, closeBrace);
    }

    private SeparatedList<EnumMember> ParseEnumMembers()
    {
        return ParseSeparatedList(ParseEnumMember, TokenKind.Comma, TokenKind.CloseBrace, TokenKind.InterpolationEnd);
    }

    private EnumMember ParseEnumMember()
    {
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "enum member");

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
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "property");

        // Type annotation (optional)
        Token? colon = null;
        TypeSyntax? type = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            type = ParseFullTypeSyntax();

            // Check for delegation: name: Type by expr. It takes the place of an initializer and accessors.
            if (Check(TokenKind.ByKeyword))
            {
                var byKeyword = Advance();
                var delegateTarget = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
                return new PropertyDeclaration(modifiers, keyword, name, colon, type, null, null, byKeyword, delegateTarget, null);
            }
        }

        // Initializer (optional)
        Token? equalsToken = null;
        Expression? initializer = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            initializer = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        // Property accessors (optional), also when their interpolation ends just after the '{'
        PropertyAccessors? accessors = null;
        if (Check(TokenKind.OpenBrace)
            && Peek(1).Kind is TokenKind.GetKeyword or TokenKind.SetKeyword or TokenKind.InterpolationEnd)
        {
            accessors = ParsePropertyAccessors();
        }

        return new PropertyDeclaration(modifiers, keyword, name, colon, type, equalsToken, initializer, null, null, accessors);
    }

    /// <summary>
    /// Parses <c>{ getter [ setter ] }</c> or <c>{ setter [ getter ] }</c>. Anything else
    /// before the <c>}</c>, such as a repeated accessor or modifiers with no accessor after
    /// them, is reported where the <c>}</c> is expected.
    /// </summary>
    private PropertyAccessors ParsePropertyAccessors()
    {
        var openBrace = Advance();
        PropertyAccessor? getter = null;
        PropertyAccessor? setter = null;

        while (PeekPastModifiers() is var kind
            && (kind == TokenKind.GetKeyword && getter is null || kind == TokenKind.SetKeyword && setter is null))
        {
            var accessor = ParsePropertyAccessor();
            if (kind == TokenKind.GetKeyword)
                getter = accessor;
            else
                setter = accessor;
        }

        var closeBrace = ExpectCloseBrace();
        return new PropertyAccessors(openBrace, getter, setter, closeBrace);
    }

    private PropertyAccessor ParsePropertyAccessor()
    {
        var modifiers = ParseModifiers();
        var keyword = Advance(); // get or set
        FunctionBody? body = null;
        if (Check(TokenKind.OpenBrace))
            body = ParseBlockFunctionBody();
        else if (Check(TokenKind.Equals))
            body = ParseExpressionFunctionBody();
        return new PropertyAccessor(modifiers, keyword, body);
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
            return SeparatedList<PrimaryConstructorParameter>.Empty;

        return ParseSeparatedList(ParsePrimaryConstructorParameter, TokenKind.Comma);
    }

    /// <summary>
    /// Parses: modifiers [ "vararg" ] [ "let" | "var" ] name ":" type [ "=" expression ]
    /// </summary>
    private PrimaryConstructorParameter ParsePrimaryConstructorParameter()
    {
        var paramModifiers = ParseModifiers(ofParameter: true);
        var varargModifier = ParseVarargModifier();

        // Check for let/var (property declaration)
        Token? letOrVar = null;
        if (Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword)
            letOrVar = Advance();

        var name = ExpectParameterName();
        var colonToken = ExpectAfter(TokenKind.Colon, "parameter name");
        var type = ParseParameterType();

        // Default value
        Token? equalsToken = null;
        Expression? defaultValue = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            defaultValue = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        return new PrimaryConstructorParameter(paramModifiers, varargModifier, letOrVar, name, colonToken, type, equalsToken, defaultValue);
    }

    /// <summary>
    /// Parses the base types after a <c>:</c>. Those of a struct can only be interfaces, but
    /// constructor arguments or a <c>by</c> on the line of the type are parsed, so that the binder
    /// reports them and the rest of the struct is still checked. On a new line they start a statement.
    /// </summary>
    private SeparatedList<DelegationSpecifier> ParseDelegationSpecifiers(bool ofStruct = false)
    {
        return ParseSeparatedList(
            () => ParseDelegationSpecifier(ofStruct),
            TokenKind.Comma,
            TokenKind.WhereKeyword, TokenKind.OpenBrace, TokenKind.EndOfFile);
    }

    private DelegationSpecifier ParseDelegationSpecifier(bool ofStruct)
    {
        var type = ParseFullTypeSyntax();
        if (ofStruct && IsAtStartOfLine())
            return new InterfaceDelegation(type, null, null);

        // Check for constructor call: Type(args)
        if (Check(TokenKind.OpenParen))
        {
            var openParen = Advance();
            var arguments = ParseArgumentList(TokenKind.CloseParen, ExpressionContext.Default.EnteringBrackets());
            var closeParen = Expect(TokenKind.CloseParen);
            return new ConstructorDelegation(type, openParen, arguments, closeParen);
        }

        // Check for delegation: Type by expr, also with 'by' on a new line
        Token? byKeyword = null;
        Expression? delegateTarget = null;
        if (Check(TokenKind.ByKeyword))
        {
            byKeyword = Advance();
            delegateTarget = ParseConditionExpression();
        }

        return new InterfaceDelegation(type, byKeyword, delegateTarget);
    }

    /// <summary>
    /// Parses the members of a type body up to its end (<see cref="IsAtBodyEnd"/>). A run
    /// of tokens that starts no member is one error node with one diagnostic. The body of a
    /// struct cannot have a <c>deinit</c>.
    /// </summary>
    private ImmutableArray<SyntaxNode> ParseTypeMembers(bool ofStruct = false)
    {
        var members = ImmutableArray.CreateBuilder<SyntaxNode>();

        while (!IsAtBodyEnd)
        {
            members.Add(IsModifier(Current.Kind) || IsMemberKeyword(Current.Kind)
                ? ParseDeclarationOrRecover(() => ParseTypeMember(ofStruct), RecoveryScope.TypeMember)
                : SkipRun(RecoveryScope.TypeMember, DiagnosticDescriptors.Parser.ExpectedMemberDeclaration));
        }

        return members.ToImmutable();
    }

    /// <summary>
    /// Parses a type member at a modifier or a member keyword.
    /// </summary>
    private SyntaxNode ParseTypeMember(bool ofStruct)
    {
        var outer = EnterNested("type member");
        var modifiers = ParseModifiers();

        SyntaxNode member = Current.Kind switch
        {
            TokenKind.FuncKeyword => ParseFunctionDeclaration(modifiers),
            TokenKind.LetKeyword or TokenKind.VarKeyword => ParsePropertyDeclaration(modifiers),
            TokenKind.InitKeyword => ParseInitializerDeclaration(modifiers),
            TokenKind.DeinitKeyword when !ofStruct => ParseDeinitializerDeclaration(modifiers),
            TokenKind.SubscriptKeyword => ParseSubscriptDeclaration(modifiers),
            TokenKind.ClassKeyword => ParseClassDeclaration(modifiers),
            TokenKind.StructKeyword => ParseStructDeclaration(modifiers),
            TokenKind.InterfaceKeyword => ParseInterfaceDeclaration(modifiers),
            TokenKind.EnumKeyword => ParseEnumDeclaration(modifiers),
            _ => throw Error(DiagnosticDescriptors.Parser.ExpectedMemberDeclaration),
        };
        LeaveNested(outer);
        return member;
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

        var colon = ExpectAfter(TokenKind.Colon, "'subscript' parameters");
        var returnType = ParseFullTypeSyntax();
        var accessors = ParsePropertyAccessors();

        return new SubscriptDeclaration(modifiers, subscriptKeyword, openParen, parameters, closeParen, colon, returnType, accessors);
    }
}
