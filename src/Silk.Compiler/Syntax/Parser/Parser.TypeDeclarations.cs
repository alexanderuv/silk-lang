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
        var classKeyword = Advance();
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "class");

        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        var primaryConstructor = Check(TokenKind.OpenParen) ? ParsePrimaryConstructor() : null;

        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers(TokenKind.ClassKeyword);
        }

        var constraints = ParseTypeConstraints();

        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        ImmutableArray<Token> semicolons = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            (members, semicolons) = ParseTypeMembers(classKeyword.Kind);
            closeBrace = ExpectCloseBrace();
        }

        return new ClassDeclaration(
            modifiers, classKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace);
    }

    private StructDeclaration ParseStructDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var structKeyword = Advance();
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "struct");

        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        var primaryConstructor = Check(TokenKind.OpenParen) ? ParsePrimaryConstructor() : null;

        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers(TokenKind.StructKeyword);
        }

        var constraints = ParseTypeConstraints();

        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        ImmutableArray<Token> semicolons = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            (members, semicolons) = ParseTypeMembers(structKeyword.Kind);
            closeBrace = ExpectCloseBrace();
        }

        return new StructDeclaration(
            modifiers, structKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace);
    }

    private InterfaceDeclaration ParseInterfaceDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var interfaceKeyword = Advance();
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "interface");

        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // An interface has no constructor, which the binder reports.
        var primaryConstructor = Check(TokenKind.OpenParen) ? ParsePrimaryConstructor() : null;

        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers(TokenKind.InterfaceKeyword);
        }

        var constraints = ParseTypeConstraints();

        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        ImmutableArray<Token> semicolons = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            (members, semicolons) = ParseTypeMembers(interfaceKeyword.Kind);
            closeBrace = ExpectCloseBrace();
        }

        return new InterfaceDeclaration(
            modifiers, interfaceKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace);
    }

    private ObjectDeclaration ParseObjectDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var objectKeyword = Advance();
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "object");

        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers(TokenKind.ObjectKeyword);
        }

        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        ImmutableArray<Token> semicolons = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            (members, semicolons) = ParseTypeMembers(objectKeyword.Kind);
            closeBrace = ExpectCloseBrace();
        }

        return new ObjectDeclaration(
            modifiers, objectKeyword, name, colon, delegationSpecifiers,
            openBrace, members, semicolons, closeBrace);
    }

    private ExtensionDeclaration ParseExtensionDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var extensionKeyword = Advance();
        var extendedType = ParseFullTypeSyntax();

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

        var constraints = ParseTypeConstraints();

        var openBrace = Expect(TokenKind.OpenBrace);
        var (members, semicolons) = ParseTypeMembers(extensionKeyword.Kind);
        var closeBrace = ExpectCloseBrace();

        return new ExtensionDeclaration(
            modifiers, extensionKeyword, extendedType,
            colon, conformances, constraints, openBrace, members, semicolons, closeBrace);
    }

    private EnumDeclaration ParseEnumDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var enumKeyword = Advance();
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "enum");

        Token? colon = null;
        TypeSyntax? underlyingType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            underlyingType = ParseFullTypeSyntax();
        }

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

    /// <summary>Parses a property, or a local, which is written like one.</summary>
    /// <param name="isMember">
    /// Whether it is in the body of a type, so that an interface can stand before its name.
    /// </param>
    private PropertyDeclaration ParsePropertyDeclaration(ImmutableArray<Modifier> modifiers, bool isMember = false)
    {
        // Measured on its own, because the deepest node so far may be in what is before it.
        var outer = _nesting;
        _nesting = outer with { Deepest = outer.Current };

        var keyword = Advance(); // let or var
        var explicitInterface = isMember ? ParseExplicitInterface() : null;
        var name = ExpectNameAfter(explicitInterface, "property");

        Token? colon = null;
        TypeSyntax? type = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            type = ParseFullTypeSyntax();
        }

        Token? byKeyword = null;
        Expression? delegateTarget = null;
        Token? equalsToken = null;
        Expression? initializer = null;
        PropertyAccessors? accessors = null;
        if (type is not null && Check(TokenKind.ByKeyword))
        {
            byKeyword = Advance();
            delegateTarget = ParsePropertyDelegate();
        }
        else
        {
            if (Check(TokenKind.Equals))
            {
                equalsToken = Advance();
                initializer = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
            }

            accessors = ParsePropertyAccessors();
        }

        var depth = _nesting.Deepest - outer.Current + 1;
        LeaveNested(outer);
        return new PropertyDeclaration(modifiers, keyword, explicitInterface, name, colon, type, equalsToken, initializer, byKeyword, delegateTarget, accessors)
        {
            NestingDepth = depth,
        };
    }

    /// <summary>
    /// Parses the expression after the <c>by</c> of a property. A <c>{</c> after it starts a trailing lambda, as in
    /// <c>by lazy { 1 }</c>, because a property has no body.
    /// </summary>
    private Expression ParsePropertyDelegate()
    {
        var start = _tokens.Position;
        var target = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        if (!Check(TokenKind.OpenBrace))
            return target;

        NestParsed("expression", start);
        return ParseTrailingLambdaCall(target);
    }

    private PropertyAccessors? ParsePropertyAccessors()
    {
        if (!IsAtAccessor())
            return null;

        var accessors = ParseAccessors();
        if (IsAtAccessor())
            throw Error(DiagnosticDescriptors.Parser.RepeatedAccessor, PeekPastModifiers() == TokenKind.GetKeyword ? "get" : "set");
        return new PropertyAccessors(null, accessors, null);
    }

    /// <summary>
    /// Parses the accessors of a subscript in their braces. Anything else in them is reported where the <c>}</c> is
    /// expected.
    /// </summary>
    private PropertyAccessors ParseSubscriptAccessors()
    {
        var openBrace = Expect(TokenKind.OpenBrace);
        var accessors = ParseAccessors();
        var closeBrace = ExpectCloseBrace();
        return new PropertyAccessors(openBrace, accessors, closeBrace);
    }

    private bool IsAtAccessor() => PeekPastModifiers() is TokenKind.GetKeyword or TokenKind.SetKeyword;

    /// <summary>Parses a getter, a setter or both, in either order, up to a second one of a kind.</summary>
    private ImmutableArray<PropertyAccessor> ParseAccessors()
    {
        if (!IsAtAccessor())
            return [];

        var first = ParseAccessor();
        return IsAtAccessor() && PeekPastModifiers() != first.Keyword.Kind ? [first, ParseAccessor()] : [first];
    }

    private PropertyAccessor ParseAccessor()
    {
        var modifiers = ParseModifiers();
        var keyword = Advance(); // get or set
        if (Current.Kind is not (TokenKind.OpenParen or TokenKind.OpenBrace or TokenKind.Equals))
            return new PropertyAccessor(modifiers, keyword, null, null, null, null);

        var openParen = Expect(TokenKind.OpenParen);
        var parameter = keyword.Kind == TokenKind.SetKeyword ? ParseSetterParameter() : null;
        var closeParen = Expect(TokenKind.CloseParen);
        FunctionBody body = Check(TokenKind.Equals) ? ParseExpressionFunctionBody() : ParseBlockFunctionBody();
        return new PropertyAccessor(modifiers, keyword, openParen, parameter, closeParen, body);
    }

    private SetterParameter ParseSetterParameter()
    {
        var name = ExpectIdentifier(DiagnosticDescriptors.Parser.ExpectedName, "parameter");
        if (!Check(TokenKind.Colon))
            return new SetterParameter(name, null, null);

        var colon = Advance();
        return new SetterParameter(name, colon, ParseFullTypeSyntax());
    }

    private PrimaryConstructor ParsePrimaryConstructor()
    {
        var openParen = Advance();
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

    private PrimaryConstructorParameter ParsePrimaryConstructorParameter()
    {
        var paramModifiers = ParseModifiers(ofParameter: true);
        var varargModifier = ParseVarargModifier();

        Token? letOrVar = null;
        if (Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword && Peek(1).Kind != TokenKind.Colon)
            letOrVar = Advance();

        // Only a member of the body can have an interface before its name. The binder reports one here.
        var explicitInterface = letOrVar is null ? null : ParseExplicitInterface();
        var name = explicitInterface is null ? ExpectParameterName() : ExpectNameAfter(explicitInterface, "parameter");
        var colonToken = ExpectAfter(TokenKind.Colon, "parameter name");
        var type = ParseParameterType();

        Token? equalsToken = null;
        Expression? defaultValue = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            defaultValue = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        return new PrimaryConstructorParameter(paramModifiers, varargModifier, letOrVar, explicitInterface, name, colonToken, type, equalsToken, defaultValue);
    }

    /// <summary>
    /// Parses the base types after a <c>:</c>. Constructor arguments, and the <c>by</c> of a struct, are parsed even
    /// where they are an error, so that the binder reports them and still checks the rest of the type.
    /// </summary>
    private SeparatedList<DelegationSpecifier> ParseDelegationSpecifiers(TokenKind keyword)
    {
        return ParseSeparatedList(() => ParseDelegationSpecifier(keyword), TokenKind.Comma);
    }

    private DelegationSpecifier ParseDelegationSpecifier(TokenKind keyword)
    {
        var type = ParseFullTypeSyntax();
        // These types can have neither arguments nor a 'by', so on a new line either one starts a statement.
        if (keyword is TokenKind.StructKeyword or TokenKind.InterfaceKeyword && IsAtStartOfLine())
            return new InterfaceDelegation(type, null, null);

        if (Check(TokenKind.OpenParen))
        {
            var openParen = Advance();
            var arguments = ParseArgumentList(TokenKind.CloseParen, ExpressionContext.Default.EnteringBrackets());
            var closeParen = Expect(TokenKind.CloseParen);
            return new ConstructorDelegation(type, openParen, arguments, closeParen);
        }

        Token? byKeyword = null;
        Expression? delegateTarget = null;
        if (keyword != TokenKind.InterfaceKeyword && Check(TokenKind.ByKeyword))
        {
            byKeyword = Advance();
            delegateTarget = ParseConditionExpression();
        }

        return new InterfaceDelegation(type, byKeyword, delegateTarget);
    }

    private (ImmutableArray<SyntaxNode> Members, ImmutableArray<Token> Semicolons) ParseTypeMembers(TokenKind keyword)
    {
        var members = ImmutableArray.CreateBuilder<SyntaxNode>();
        var semicolons = ImmutableArray.CreateBuilder<Token>();

        while (!IsAtBodyEnd)
        {
            var member = IsModifier(Current.Kind) || IsAtMemberStart()
                ? ParseDeclarationOrRecover(() => ParseTypeMember(keyword), RecoveryScope.TypeMember)
                : SkipRun(RecoveryScope.TypeMember, DiagnosticDescriptors.Parser.ExpectedMemberDeclaration);
            members.Add(member);
            EndDeclaration(semicolons, member, RecoveryScope.TypeMember, keyword);
        }

        return (members.ToImmutable(), semicolons.ToImmutable());
    }

    private SyntaxNode ParseTypeMember(TokenKind owner)
    {
        var outer = EnterNested("type member");
        var modifiers = ParseModifiers();

        SyntaxNode member = Current.Kind switch
        {
            var kind when !CanBeIn(owner, kind) => throw Expected(DiagnosticDescriptors.Parser.ExpectedMemberDeclaration),
            TokenKind.FuncKeyword => ParseFunctionDeclaration(modifiers, isMember: true),
            TokenKind.LetKeyword or TokenKind.VarKeyword => ParsePropertyDeclaration(modifiers, isMember: true),
            TokenKind.InitKeyword => ParseInitializer(modifiers),
            TokenKind.SubscriptKeyword => ParseSubscriptDeclaration(modifiers),
            TokenKind.ClassKeyword => ParseClassDeclaration(modifiers),
            TokenKind.StructKeyword => ParseStructDeclaration(modifiers),
            TokenKind.InterfaceKeyword => ParseInterfaceDeclaration(modifiers),
            TokenKind.ObjectKeyword => ParseObjectDeclaration(modifiers),
            TokenKind.ExtensionKeyword => ParseExtensionDeclaration(modifiers),
            TokenKind.EnumKeyword => ParseEnumDeclaration(modifiers),
            _ => throw Expected(DiagnosticDescriptors.Parser.ExpectedMemberDeclaration),
        };
        LeaveNested(outer);
        return member;
    }

    private Declaration ParseInitializer(ImmutableArray<Modifier> modifiers)
    {
        var initKeyword = Advance();
        if (Check(TokenKind.OpenBrace))
            return new InitializerBlock(modifiers, initKeyword, ParseBlock());

        var openParen = Expect(TokenKind.OpenParen);
        var parameters = ParseParameterList();
        var closeParen = Expect(TokenKind.CloseParen);
        Token? colon = null;
        ConstructorCall? call = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            call = ParseConstructorCall();
        }

        return new ConstructorDeclaration(modifiers, initKeyword, openParen, parameters, closeParen, colon, call, ParseBlock());
    }

    /// <summary>
    /// Parses a <c>self(...)</c> or <c>super(...)</c>. A <c>{</c> after it opens the body of the constructor and is no
    /// trailing lambda.
    /// </summary>
    private ConstructorCall ParseConstructorCall()
    {
        if (Current.Kind is not (TokenKind.SelfKeyword or TokenKind.SuperKeyword))
            throw Expected(DiagnosticDescriptors.Parser.ExpectedToken, "'self' or 'super'");

        var keyword = Advance();
        var openParen = Expect(TokenKind.OpenParen);
        var arguments = ParseArgumentList(TokenKind.CloseParen, ExpressionContext.Default.EnteringBrackets());
        var closeParen = Expect(TokenKind.CloseParen);
        return new ConstructorCall(keyword, openParen, arguments, closeParen);
    }

    private SubscriptDeclaration ParseSubscriptDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var subscriptKeyword = Advance();

        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        var openParen = Expect(TokenKind.OpenParen);
        var parameters = ParseParameterList();
        var closeParen = Expect(TokenKind.CloseParen);

        var colon = ExpectAfter(TokenKind.Colon, "'subscript' parameters");
        var returnType = ParseFullTypeSyntax();
        var accessors = ParseSubscriptAccessors();

        return new SubscriptDeclaration(modifiers, subscriptKeyword, openParen, parameters, closeParen, colon, returnType, accessors);
    }
}
