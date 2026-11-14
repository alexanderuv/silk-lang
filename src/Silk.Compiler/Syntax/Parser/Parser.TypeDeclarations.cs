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
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "class");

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
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "struct");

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
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "interface");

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
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "object");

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
            var openParen = Advance();
            var arguments = ParseArgumentList(TokenKind.CloseParen, ExpressionContext.Default.EnteringBrackets());
            var closeParen = Expect(TokenKind.CloseParen);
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
            _ when modifiers.Length > 0 => CreateErrorDeclaration(DiagnosticDescriptors.Parser.ExpectedMemberDeclaration),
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

        var colon = ExpectAfter(TokenKind.Colon, "subscript parameters");
        var returnType = ParseFullTypeSyntax();
        var accessors = ParsePropertyAccessors();

        return new SubscriptDeclaration(modifiers, subscriptKeyword, openParen, parameters, closeParen, colon, returnType, accessors);
    }
}
