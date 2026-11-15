using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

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
            openBrace = Advance();
            members = ParseTypeMembers(openBrace.Value);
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
            members = ParseTypeMembers(openBrace.Value);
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
            members = ParseTypeMembers(openBrace.Value);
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
            members = ParseTypeMembers(openBrace.Value);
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
        var skipsBody = SkipsBody(openBrace);
        var members = skipsBody ? [] : ParseTypeMembers(openBrace);
        var closeBrace = skipsBody ? MissingBodyCloseBrace(openBrace) : ExpectBodyCloseBrace(openBrace);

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
        var skipsBody = SkipsBody(openBrace);
        var members = skipsBody ? SeparatedList<EnumMember>.Empty : ParseEnumMembers();
        var closeBrace = skipsBody ? MissingBodyCloseBrace(openBrace) : ExpectBodyCloseBrace(openBrace);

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

    /// <summary>
    /// Parses the members of a type body after <paramref name="openBrace"/> up to its <c>}</c>,
    /// the end of the file, or, when the <c>{</c> is missing, a closer an enclosing construct awaits.
    /// </summary>
    private ImmutableArray<SyntaxNode> ParseTypeMembers(Token openBrace)
    {
        var members = ImmutableArray.CreateBuilder<SyntaxNode>();

        while (!IsAtBodyEnd(openBrace))
        {
            var start = _position;
            var modifiers = ParseModifiers();
            members.Add(ParseTypeMember(modifiers) ?? SkipToTypeMember(start, modifiers, openBrace));
        }

        return members.ToImmutable();
    }

    /// <summary>
    /// Skips the tokens from the current one up to the next member, the type's <c>}</c> or the
    /// end of the file, and builds one error node over them and the <paramref name="modifiers"/>
    /// before them, which start at token <paramref name="start"/>. When the body's
    /// <paramref name="openBrace"/> is missing, a closer an enclosing construct awaits also ends
    /// the run, unless a delimiter the run opened awaits it and no brace or string opened
    /// inside that delimiter is still open, or it is inside a brace or string the run opened.
    /// </summary>
    private ErrorNode SkipToTypeMember(int start, ImmutableArray<Modifier> modifiers, Token openBrace)
    {
        // Brackets, braces and strings in the run are skipped whole, so the parameters and
        // body of a malformed member, or a keyword in an interpolation, do not split the run
        // or end the type at their '}'. The delimiters the run opens are those it adds to
        // the awaited closers, and a closer one of them awaits ends it with everything opened
        // inside it, unless a brace or string opened inside it is still open: a closer there
        // is stray. Inside parentheses or square brackets, a member that starts a line still
        // ends the run, in case the bracket was never closed; inside braces or strings
        // nothing does.
        var skipped = ImmutableArray.CreateBuilder<Token>();
        var openDelimiters = _awaitedClosers.Count;
        while (!IsAtEnd)
        {
            if (IsClosingDelimiter(Current.Kind)
                && _awaitedClosers.LastIndexOf(Current.Kind) is var awaitedAt && awaitedAt >= openDelimiters
                && !IsInBraceOrStringOpenedAbove(awaitedAt + 1))
            {
                skipped.Add(TakeExpected(Current.Kind));
                continue;
            }

            if (!IsInBraceOrStringOpenedAbove(openDelimiters))
            {
                // With no brace or string of the run open, any delimiter it still has open
                // is a parenthesis or square bracket.
                var bracketOpen = _awaitedClosers.Count > openDelimiters;
                if (Check(TokenKind.CloseBrace)
                    || EndsBodyWithoutOpenBrace(openBrace)
                    || skipped.Count > 0 && IsAtSkippedRunEnd(bracketOpen))
                {
                    break;
                }
            }

            skipped.Add(Advance());
        }
        CloseDelimitersAbove(openDelimiters);

        var end = _tokens[_position - 1].Span.End;

        // A first token an earlier error already reported, such as a ')' a missing type
        // stopped at, is not reported again; the tokens after it are. With nothing left to
        // report, the node carries the earlier error's message.
        var reportFrom = IsReportedAt(start) ? start + 1 : start;
        var message = reportFrom < _position
            ? ReportAbout(reportFrom, DiagnosticDescriptors.Parser.ExpectedMemberDeclaration, TextSpan.FromBounds(_tokens[reportFrom].Span.Start, end))
            : _lastReportedMessage;

        return new ErrorNode(TextSpan.FromBounds(_tokens[start].Span.Start, end), message, [.. modifiers], skipped.ToImmutable());
    }

    /// <summary>
    /// True if a skipped run in a type body ends at the current token: a member starts there,
    /// and on a new line when <paramref name="bracketOpen"/>, a parenthesis or square bracket
    /// the run opened being still open.
    /// </summary>
    private bool IsAtSkippedRunEnd(bool bracketOpen) =>
        IsAtTypeMemberStart() && (!bracketOpen || IsAtStartOfLine());

    /// <summary>
    /// True if a brace or string opened after the first <paramref name="depth"/> awaited
    /// closers is still open, so nothing but its closer can end what is inside it.
    /// </summary>
    private bool IsInBraceOrStringOpenedAbove(int depth)
    {
        for (var i = depth; i < _awaitedClosers.Count; i++)
        {
            if (_awaitedClosers[i] is TokenKind.CloseBrace or TokenKind.StringEnd or TokenKind.InterpolationEnd)
                return true;
        }
        return false;
    }

    /// <summary>
    /// True if a type member starts at the current token, with or without modifiers.
    /// </summary>
    private bool IsAtTypeMemberStart() =>
        ModifierKindOf(Current.Kind) is not null || IsTypeMemberKeyword(Current.Kind);

    /// <summary>
    /// Whether a token of <paramref name="kind"/> starts a type member after its modifiers.
    /// <see cref="ParseTypeMember"/> dispatches on exactly these kinds.
    /// </summary>
    private static bool IsTypeMemberKeyword(TokenKind kind) => kind is
        TokenKind.FuncKeyword or TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.InitKeyword
        or TokenKind.DeinitKeyword or TokenKind.SubscriptKeyword or TokenKind.ClassKeyword
        or TokenKind.StructKeyword or TokenKind.InterfaceKeyword or TokenKind.EnumKeyword;

    /// <summary>
    /// Parses the member that <paramref name="modifiers"/> introduce, or returns null if no
    /// member starts at the current token.
    /// </summary>
    private SyntaxNode? ParseTypeMember(ImmutableArray<Modifier> modifiers)
    {
        if (!IsTypeMemberKeyword(Current.Kind))
            return null;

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
            _ => throw new UnreachableException($"IsTypeMemberKeyword admits {Current.Kind}, but no member parses from it."),
        };
    }

    private InitializerDeclaration ParseInitializerDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var initKeyword = Advance(); // init
        var openParen = Expect(TokenKind.OpenParen);
        var parameters = ParseParameterList();
        var closeParen = ExpectClosing(openParen, TokenKind.CloseParen);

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
        var closeParen = ExpectClosing(openParen, TokenKind.CloseParen);

        var colon = ExpectAfter(TokenKind.Colon, "'subscript' parameters");
        var returnType = ParseFullTypeSyntax();
        var accessors = ParsePropertyAccessors();

        return new SubscriptDeclaration(modifiers, subscriptKeyword, openParen, parameters, closeParen, colon, returnType, accessors);
    }
}
