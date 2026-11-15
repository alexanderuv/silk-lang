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
    private CompilationUnit ParseCompilationUnit()
    {
        // A namespace directive or import that fails is kept as an error node with the declarations.
        var declarations = ImmutableArray.CreateBuilder<SyntaxNode>();

        NamespaceDirective? namespaceDirective = null;
        if (Check(TokenKind.NamespaceKeyword))
        {
            var directive = ParseDeclarationOrRecover(ParseNamespaceDirective, RecoveryScope.TopLevel);
            namespaceDirective = directive as NamespaceDirective;
            if (directive is ErrorNode)
                declarations.Add(directive);
        }

        var imports = ImmutableArray.CreateBuilder<ImportDirective>();
        while (Check(TokenKind.ImportKeyword))
        {
            var import = ParseDeclarationOrRecover(ParseImportDirective, RecoveryScope.TopLevel);
            if (import is ImportDirective directive)
                imports.Add(directive);
            else
                declarations.Add(import);
        }

        ParseDeclarations(declarations);
        var eof = Expect(TokenKind.EndOfFile);

        return new CompilationUnit(namespaceDirective, imports.ToImmutable(), declarations.ToImmutable(), eof);
    }

    private NamespaceDirective ParseNamespaceDirective()
    {
        var namespaceKeyword = Advance(); // namespace
        var name = ParseQualifiedName();
        return new NamespaceDirective(namespaceKeyword, name);
    }

    private ImportDirective ParseImportDirective()
    {
        var importKeyword = Advance(); // import
        var name = ParseQualifiedName();
        return new ImportDirective(importKeyword, name, null, null);
    }

    private QualifiedName ParseQualifiedName()
    {
        var parts = ImmutableArray.CreateBuilder<Token>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        parts.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedIdentifier));

        while (Check(TokenKind.Dot))
        {
            separators.Add(Advance()); // .
            parts.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedIdentifierAfterDot));
        }

        return new QualifiedName(parts.ToImmutable(), separators.ToImmutable());
    }

    /// <summary>
    /// Parses the top-level declarations into <paramref name="declarations"/>. A run of
    /// tokens that starts no declaration is one error node with one diagnostic.
    /// </summary>
    private void ParseDeclarations(ImmutableArray<SyntaxNode>.Builder declarations)
    {
        while (!IsAtEnd)
        {
            declarations.Add(IsModifier(Current.Kind) || IsDeclarationKeyword(Current.Kind)
                ? ParseDeclarationOrRecover(ParseDeclaration, RecoveryScope.TopLevel)
                : SkipRun(RecoveryScope.TopLevel, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent()));
        }
    }

    /// <summary>
    /// Parses a declaration at a modifier or a declaration keyword.
    /// </summary>
    private SyntaxNode ParseDeclaration()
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
            TokenKind.LetKeyword or TokenKind.VarKeyword => ParsePropertyDeclaration(modifiers),
            _ => throw Error(DiagnosticDescriptors.Parser.ExpectedDeclarationAfterModifiers),
        };
    }

    private ImmutableArray<Modifier> ParseModifiers()
    {
        var modifiers = ImmutableArray.CreateBuilder<Modifier>();

        while (TryParseModifier(out var modifier))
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

    private static bool IsModifier(TokenKind kind) => ModifierKindOf(kind) is not null;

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
        TokenKind.RefKeyword => ModifierKind.Ref,
        TokenKind.VarargKeyword => ModifierKind.Vararg,
        _ => null
    };

    private FunctionDeclaration ParseFunctionDeclaration(ImmutableArray<Modifier> modifiers)
    {
        var funcKeyword = Advance(); // func
        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "function");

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

        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "type parameter");
        return new TypeParameter(inKeyword, outKeyword, name);
    }

    private SeparatedList<Parameter> ParseParameterList()
    {
        if (Check(TokenKind.CloseParen))
            return SeparatedList<Parameter>.Empty;

        return ParseSeparatedList(ParseParameter, TokenKind.Comma, TokenKind.CloseParen);
    }

    private Parameter ParseParameter()
    {
        ImmutableArray<Modifier> paramModifiers = [];

        // Check for parameter modifiers (ref, vararg)
        if (IsAtParameterModifier())
        {
            var modBuilder = ImmutableArray.CreateBuilder<Modifier>();
            while (IsAtParameterModifier())
            {
                if (TryParseModifier(out var mod))
                    modBuilder.Add(mod);
            }
            paramModifiers = modBuilder.ToImmutable();
        }

        var name = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "parameter");

        var colon = ExpectAfter(TokenKind.Colon, "parameter name");

        // Check for ref/vararg after colon (e.g., a: ref T)
        if (IsAtParameterModifier())
        {
            var modBuilder = paramModifiers.ToBuilder();
            while (IsAtParameterModifier())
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
            defaultValue = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        }

        return new Parameter(paramModifiers, name, colon, type, equalsToken, defaultValue);
    }

    private bool IsAtParameterModifier() =>
        Current.Kind is TokenKind.RefKeyword or TokenKind.VarargKeyword or TokenKind.MutatingKeyword;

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
        var typeParameter = Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedName, "type parameter");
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

    private BlockFunctionBody ParseBlockFunctionBody()
    {
        var block = ParseBlock();
        return new BlockFunctionBody(block);
    }

    private ExpressionFunctionBody ParseExpressionFunctionBody()
    {
        var equalsToken = Advance(); // =
        var expression = ParseExpressionCore((int)Precedence.None, ExpressionContext.Default);
        return new ExpressionFunctionBody(equalsToken, expression);
    }
}
