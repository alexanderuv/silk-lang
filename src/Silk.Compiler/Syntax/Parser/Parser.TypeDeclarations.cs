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
        var name = ExpectIdentifier(AfterTypeName, DiagnosticDescriptors.Parser.ExpectedName, "class");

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
            delegationSpecifiers = ParseDelegationSpecifiers(TokenKind.ClassKeyword);
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        ImmutableArray<Token> semicolons = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            (members, semicolons) = ParseTypeMembers(classKeyword, name);
            closeBrace = ExpectCloseBrace();
        }
        else
        {
            EndTypeHeader();
        }

        return new ClassDeclaration(
            modifiers, classKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace);
    }

    private StructDeclaration ParseStructDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var structKeyword = Advance(); // struct
        var name = ExpectIdentifier(AfterTypeName, DiagnosticDescriptors.Parser.ExpectedName, "struct");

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
            delegationSpecifiers = ParseDelegationSpecifiers(TokenKind.StructKeyword);
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        ImmutableArray<Token> semicolons = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            (members, semicolons) = ParseTypeMembers(structKeyword, name);
            closeBrace = ExpectCloseBrace();
        }
        else
        {
            EndTypeHeader();
        }

        return new StructDeclaration(
            modifiers, structKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace);
    }

    private InterfaceDeclaration ParseInterfaceDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var interfaceKeyword = Advance(); // interface
        var name = ExpectIdentifier(AfterTypeName, DiagnosticDescriptors.Parser.ExpectedName, "interface");

        // Type parameters
        var typeParameters = Check(TokenKind.LessThan) ? ParseTypeParameterList() : null;

        // An interface has no constructor, which the binder reports.
        var primaryConstructor = Check(TokenKind.OpenParen) ? ParsePrimaryConstructor() : null;

        // Delegation specifiers (interfaces)
        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers(TokenKind.InterfaceKeyword);
        }

        // Type constraints
        var constraints = ParseTypeConstraints();

        // Body (optional)
        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        ImmutableArray<Token> semicolons = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            (members, semicolons) = ParseTypeMembers(interfaceKeyword);
            closeBrace = ExpectCloseBrace();
        }
        else
        {
            EndTypeHeader();
        }

        return new InterfaceDeclaration(
            modifiers, interfaceKeyword, name, typeParameters, primaryConstructor,
            colon, delegationSpecifiers, constraints, openBrace, members, semicolons, closeBrace);
    }

    private ObjectDeclaration ParseObjectDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var objectKeyword = Advance(); // object
        var name = ExpectIdentifier(AfterTypeName, DiagnosticDescriptors.Parser.ExpectedName, "object");

        // Delegation specifiers
        Token? colon = null;
        var delegationSpecifiers = SeparatedList<DelegationSpecifier>.Empty;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            delegationSpecifiers = ParseDelegationSpecifiers(TokenKind.ObjectKeyword);
        }

        // Body (optional)
        Token? openBrace = null;
        ImmutableArray<SyntaxNode> members = [];
        ImmutableArray<Token> semicolons = [];
        Token? closeBrace = null;
        if (Check(TokenKind.OpenBrace))
        {
            openBrace = Advance();
            (members, semicolons) = ParseTypeMembers(objectKeyword);
            closeBrace = ExpectCloseBrace();
        }
        else
        {
            EndTypeHeader();
        }

        return new ObjectDeclaration(
            modifiers, objectKeyword, name, colon, delegationSpecifiers,
            openBrace, members, semicolons, closeBrace);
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
        var openBrace = ExpectTypeBody();
        var (members, semicolons) = ParseTypeMembers(extensionKeyword);
        var closeBrace = ExpectCloseBrace();

        return new ExtensionDeclaration(
            modifiers, extensionKeyword, extendedType,
            colon, conformances, constraints, openBrace, members, semicolons, closeBrace);
    }

    private EnumDeclaration ParseEnumDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var enumKeyword = Advance(); // enum
        var name = ExpectIdentifier(AfterTypeName, DiagnosticDescriptors.Parser.ExpectedName, "enum");

        // Underlying type (optional)
        Token? colon = null;
        TypeSyntax? underlyingType = null;
        if (Check(TokenKind.Colon))
        {
            colon = Advance();
            underlyingType = ParseFullTypeSyntax();
        }

        // Body
        var openBrace = ExpectTypeBody();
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
        var name = ExpectIdentifier([TokenKind.Comma, TokenKind.CloseBrace, TokenKind.Equals], DiagnosticDescriptors.Parser.ExpectedName, "enum member");

        Token? equalsToken = null;
        Expression? value = null;
        if (Check(TokenKind.Equals))
        {
            equalsToken = Advance();
            value = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        return new EnumMember(name, equalsToken, value);
    }

    /// <summary>
    /// Parses a property, or a local, which is written like one.
    /// </summary>
    /// <param name="modifiers">The modifiers before the <c>let</c> or <c>var</c>.</param>
    /// <param name="isMember">Whether it is in the body of a type, so that an interface can stand before its name.</param>
    /// <param name="isLocal">Whether it is a local.</param>
    private PropertyDeclaration ParsePropertyDeclaration(ImmutableArray<Modifier> modifiers, bool isMember = false, bool isLocal = false)
    {
        // Measured on its own, because the deepest node so far may be in what is before it.
        var outer = _nesting;
        _nesting = outer with { Deepest = outer.Current };

        var keyword = Advance(); // let or var
        var explicitInterface = isMember ? ParseExplicitInterface() : null;
        var name = ExpectNameAfter(explicitInterface, "property", [TokenKind.Colon, TokenKind.Equals]);

        // Type annotation (optional)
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
            // A delegation takes the place of an initializer and accessors.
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

            if (!isLocal && IsAtBracedAccessors())
            {
                var advice = AreOnlyBracesWrong(modifiers, keyword, type is not null, initializer is not null) ? "; remove the '{' and '}' around them" : "";
                throw Error(DiagnosticDescriptors.Parser.AccessorsInBraces, advice);
            }

            accessors = ParsePropertyAccessors(isLocal);
        }

        var depth = _nesting.Deepest - outer.Current + 1;
        LeaveNested(outer);
        return new PropertyDeclaration(modifiers, keyword, explicitInterface, name, colon, type, equalsToken, initializer, byKeyword, delegateTarget, accessors)
        {
            NestingDepth = depth,
        };
    }

    /// <summary>
    /// Parses the expression after the <c>by</c> of a property. A <c>{</c> after it can only start a
    /// trailing lambda, as in <c>by lazy { 1 }</c>: the property has no body. Elsewhere, a lambda after a
    /// plain name is not parsed yet (#12).
    /// </summary>
    private Expression ParsePropertyDelegate()
    {
        var start = _position;
        var target = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        if (!Check(TokenKind.OpenBrace))
            return target;

        NestParsed("expression", start);
        return ParseTrailingLambdaCall(target);
    }

    /// <summary>
    /// Parses the accessors of a property, or returns <see langword="null"/> if it has none. They have no
    /// braces around them (rule 4.22.8), and braces abandon the property.
    /// </summary>
    /// <param name="isLocal">Whether it is a local, which cannot have accessors yet, also not in braces or without parentheses.</param>
    private PropertyAccessors? ParsePropertyAccessors(bool isLocal)
    {
        if (IsAtBracedAccessors())
        {
            // The statement ends after the braces, also if they are on a new line.
            var error = UnsupportedLocalAccessors(Current);
            Advance();
            throw error;
        }

        // On a new line after a local, 'set.Clear()' or 'get = 1' may use a variable of that name.
        if (!IsAtAccessor() || (isLocal && IsAtStartOfLine() && (Peek(1).Kind != TokenKind.OpenParen || IsDeclaredKeyword(isType: false)) && IsAtKeywordOfValue()))
            return null;

        var accessors = ParseAccessors(isLocal);
        if (IsAtAccessor())
            throw Error(DiagnosticDescriptors.Parser.RepeatedAccessor, PeekPastModifiers() == TokenKind.GetKeyword ? "get" : "set");
        return new PropertyAccessors(null, accessors, null);
    }

    /// <summary>
    /// Parses the accessors of a subscript, which are in braces. Anything else before the <c>}</c>, such
    /// as a repeated accessor or modifiers with no accessor after them, is reported where the <c>}</c>
    /// is expected.
    /// </summary>
    private PropertyAccessors ParseSubscriptAccessors()
    {
        var openBrace = Expect(TokenKind.OpenBrace);
        var accessors = ParseAccessors();
        var closeBrace = ExpectCloseBrace();
        return new PropertyAccessors(openBrace, accessors, closeBrace);
    }

    /// <summary>
    /// Whether the current token starts a <c>get</c> or <c>set</c>, on the line before it or on a new one (rule 4.22.8).
    /// </summary>
    private bool IsAtAccessor() => PeekPastModifiers() is TokenKind.GetKeyword or TokenKind.SetKeyword;

    /// <summary>
    /// Parses a getter, a setter or both, in either order, up to a second one of a kind.
    /// </summary>
    private ImmutableArray<PropertyAccessor> ParseAccessors(bool isLocal = false)
    {
        if (!IsAtAccessor())
            return [];

        var first = ParseAccessor(isLocal);
        return IsAtAccessor() && PeekPastModifiers() != first.Keyword.Kind ? [first, ParseAccessor(isLocal)] : [first];
    }

    /// <summary>
    /// Parses: modifiers "get" [ "(" ")" functionBody ] | modifiers "set" [ "(" setterParameter ")" functionBody ]
    /// </summary>
    private PropertyAccessor ParseAccessor(bool isLocal = false)
    {
        var modifiers = ParseModifiers();
        var keyword = Advance(); // get or set
        if (Current.Kind is not (TokenKind.OpenParen or TokenKind.OpenBrace or TokenKind.Equals))
            return new PropertyAccessor(modifiers, keyword, null, null, null, null);

        if (!Check(TokenKind.OpenParen))
            throw isLocal ? UnsupportedLocalAccessors(keyword) : MissingParenthesesOfAccessor();

        var openParen = Advance();
        var parameter = keyword.Kind == TokenKind.SetKeyword ? ParseSetterParameter() : null;
        var closeParen = Expect(TokenKind.CloseParen);
        FunctionBody body = Check(TokenKind.Equals) ? ParseExpressionFunctionBody() : ParseBlockFunctionBody(keyword);
        return new PropertyAccessor(modifiers, keyword, openParen, parameter, closeParen, body);
    }

    /// <summary>
    /// Parses: IDENTIFIER [ ":" type ]
    /// </summary>
    private SetterParameter ParseSetterParameter()
    {
        var name = ExpectIdentifier([TokenKind.CloseParen, TokenKind.Colon], DiagnosticDescriptors.Parser.ExpectedName, "parameter");
        if (!Check(TokenKind.Colon))
            return new SetterParameter(name, null, null);

        var colon = Advance();
        return new SetterParameter(name, colon, ParseFullTypeSyntax());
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
    /// Parses: modifiers [ "vararg" ] [ ( "let" | "var" ) [ explicitInterface ] ] name ":" type [ "=" expression ]
    /// </summary>
    private PrimaryConstructorParameter ParsePrimaryConstructorParameter()
    {
        var paramModifiers = ParseModifiers(ofParameter: true);
        var varargModifier = ParseVarargModifier();

        // Check for let/var (property declaration)
        Token? letOrVar = null;
        if (Current.Kind is TokenKind.LetKeyword or TokenKind.VarKeyword && Peek(1).Kind != TokenKind.Colon)
            letOrVar = Advance();

        // Only a member of the body can implement one of an interface explicitly, which the binder reports.
        var explicitInterface = letOrVar is null ? null : ParseExplicitInterface();
        var name = explicitInterface is null ? ExpectParameterName() : ExpectNameAfter(explicitInterface, "parameter", [TokenKind.Colon]);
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

        return new PrimaryConstructorParameter(paramModifiers, varargModifier, letOrVar, explicitInterface, name, colonToken, type, equalsToken, defaultValue);
    }

    /// <summary>
    /// Parses the base types after a <c>:</c>, of which there is at least one. Those of a struct or an interface
    /// can only be interfaces, but constructor arguments on the line of the type, and in a struct a <c>by</c>,
    /// are parsed, so that the binder reports them and the rest of the type is still checked.
    /// On a new line they start a statement.
    /// </summary>
    /// <param name="keyword">The keyword of the declaration that lists them.</param>
    private SeparatedList<DelegationSpecifier> ParseDelegationSpecifiers(TokenKind keyword)
    {
        return ParseSeparatedList(() => ParseDelegationSpecifier(keyword), TokenKind.Comma);
    }

    private DelegationSpecifier ParseDelegationSpecifier(TokenKind keyword)
    {
        var type = ParseFullTypeSyntax();
        if (keyword is TokenKind.StructKeyword or TokenKind.InterfaceKeyword && IsAtStartOfLine())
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
        if (keyword != TokenKind.InterfaceKeyword && Check(TokenKind.ByKeyword))
        {
            byKeyword = Advance();
            delegateTarget = ParseConditionExpression();
        }

        return new InterfaceDelegation(type, byKeyword, delegateTarget);
    }

    /// <summary>
    /// Parses the members of a type body up to its end (<see cref="IsAtBodyEnd"/>). A run
    /// of tokens that starts no member is one error node with one diagnostic. Only the body
    /// of a class or object can have an extension block, and that of an interface or extension
    /// block cannot have an <c>object</c>, unless the <c>}</c> of the body is missing (<see cref="MayStartIn"/>).
    /// The binder reports one in a struct, as every other type there.
    /// The <c>;</c> written after the members are returned with them.
    /// </summary>
    /// <param name="keyword">The keyword of the declaration or expression that the body belongs to.</param>
    /// <param name="name">The name of a class or struct. No other body can have constructors.</param>
    private (ImmutableArray<SyntaxNode> Members, ImmutableArray<Token> Semicolons) ParseTypeMembers(Token keyword, Token? name = null)
    {
        var outerName = _constructedTypeName;
        _constructedTypeName = name?.Value as string;
        _isAccessorDue = false;
        var members = ImmutableArray.CreateBuilder<SyntaxNode>();
        var semicolons = ImmutableArray.CreateBuilder<Token>();
        var outerBody = _body;
        _body = _body.Enter(BodyKind.Members, keyword, _position);
        var indentation = IndentationOfOwner(_body);

        while (!IsAtBodyEnd)
        {
            var start = _position;
            _body = _body with { Construct = start };
            ForgetKeywordsOfValues(isInType: true);
            var member = IsModifier(Current.Kind) || IsMemberKeyword(Current.Kind)
                ? ParseDeclarationOrRecover(() => ParseTypeMember(keyword.Kind), RecoveryScope.TypeMember, keyword.Kind)
                : SkipRun(RecoveryScope.TypeMember, DiagnosticDescriptors.Parser.ExpectedMemberDeclaration);
            if (member is ErrorNode broken)
                member = TakeCloseBraces(broken, start, indentation);
            AddDeclaration(members, semicolons, member, start, RecoveryScope.TypeMember);
            EndDeclaration(semicolons, member, RecoveryScope.TypeMember, keyword.Kind);
        }

        (_constructedTypeName, _body) = (outerName, outerBody);
        return (members.ToImmutable(), semicolons.ToImmutable());
    }

    /// <summary>
    /// Parses a type member at a modifier or a member keyword.
    /// </summary>
    private SyntaxNode ParseTypeMember(TokenKind owner)
    {
        var outer = EnterNested("type member");
        var modifiers = ParseModifiers();

        SyntaxNode member = Current.Kind switch
        {
            var kind when !MayStartIn(RecoveryScope.TypeMember, kind, owner) => throw Error(DiagnosticDescriptors.Parser.ExpectedMemberDeclaration),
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
            _ => throw new UnreachableException("Every keyword of a member has its own case."),
        };
        LeaveNested(outer);
        return member;
    }

    /// <summary>
    /// Parses: "init" block | modifiers "init" "(" [ parameters ] ")" [ ":" constructorCall ] block
    /// </summary>
    private Declaration ParseInitializer(ImmutableArray<Modifier> modifiers)
    {
        var initKeyword = Advance(); // init
        if (Check(TokenKind.OpenBrace))
            return new InitializerBlock(modifiers, initKeyword, ParseBlock(initKeyword));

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

        return new ConstructorDeclaration(modifiers, initKeyword, openParen, parameters, closeParen, colon, call, ParseBlock(initKeyword));
    }

    /// <summary>
    /// Parses: ( "self" | "super" ) "(" [ arguments ] ")". A <c>{</c> after it opens the body of the constructor
    /// and is not a trailing lambda.
    /// </summary>
    private ConstructorCall ParseConstructorCall()
    {
        if (Current.Kind is not (TokenKind.SelfKeyword or TokenKind.SuperKeyword))
            throw Error(DiagnosticDescriptors.Parser.ExpectedToken, "'self' or 'super'", DescribeCurrent());

        var keyword = Advance();
        var openParen = Expect(TokenKind.OpenParen);
        var arguments = ParseArgumentList(TokenKind.CloseParen, ExpressionContext.Default.EnteringBrackets());
        var closeParen = Expect(TokenKind.CloseParen);
        return new ConstructorCall(keyword, openParen, arguments, closeParen);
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
        var accessors = ParseSubscriptAccessors();

        return new SubscriptDeclaration(modifiers, subscriptKeyword, openParen, parameters, closeParen, colon, returnType, accessors);
    }
}
