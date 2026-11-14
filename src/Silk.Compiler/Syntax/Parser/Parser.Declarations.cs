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
        var namespaceDirective = Check(TokenKind.NamespaceKeyword) ? ParseNamespaceDirective() : null;
        var imports = ParseImports();
        var declarations = ParseDeclarations();
        var eof = Expect(TokenKind.EndOfFile);

        return new CompilationUnit(namespaceDirective, imports, declarations, eof);
    }

    private NamespaceDirective ParseNamespaceDirective()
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

        parts.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedIdentifier));

        while (Check(TokenKind.Dot))
        {
            separators.Add(Advance()); // .
            parts.Add(Expect(TokenKind.Identifier, DiagnosticDescriptors.Parser.ExpectedIdentifierAfterDot));
        }

        return new QualifiedName(parts.ToImmutable(), separators.ToImmutable());
    }

    private ImmutableArray<SyntaxNode> ParseDeclarations()
    {
        var declarations = ImmutableArray.CreateBuilder<SyntaxNode>();

        while (!IsAtEnd)
        {
            var declaration = ParseDeclaration();
            if (declaration is not null)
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
            _ when modifiers.Length > 0 => CreateErrorDeclaration(DiagnosticDescriptors.Parser.ExpectedDeclarationAfterModifiers),
            _ => SkipUnknownToken()
        };
    }

    private SyntaxNode? SkipUnknownToken()
    {
        // Report error and skip unknown tokens to prevent infinite loops
        if (!IsAtEnd)
        {
            ReportError(DiagnosticDescriptors.Parser.UnexpectedToken, Current.Kind);
            Advance();
        }
        return null;
    }

    private SyntaxNode CreateErrorDeclaration(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var message = ReportError(descriptor, args);
        Advance();
        return new ErrorNode(Current.Span, message, [], []);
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
        ModifierKind? modifierKind = Current.Kind switch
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

        if (modifierKind is { } kind)
        {
            modifier = new Modifier(Advance(), kind);
            return true;
        }

        modifier = null;
        return false;
    }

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

        // A label may come before the modifiers (to ref x: Int) or after them (ref to x: Int).
        SkipExternalParameterLabel(inPrimaryConstructor: false);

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

        SkipExternalParameterLabel(inPrimaryConstructor: false);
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

    /// <summary>
    /// Reports and skips an external label, so the parameter still parses under its name.
    /// </summary>
    /// <param name="inPrimaryConstructor">
    /// Whether the parameter belongs to a primary constructor, where any modifier and
    /// <c>let</c> or <c>var</c> may stand between a label and the name. Elsewhere only
    /// the parameter modifiers <c>ref</c>, <c>vararg</c> and <c>mutating</c> may.
    /// </param>
    private void SkipExternalParameterLabel(bool inPrimaryConstructor)
    {
        if (!IsAtExternalParameterLabel(inPrimaryConstructor))
            return;

        ReportError(DiagnosticDescriptors.Parser.ExternalParameterLabel);
        Advance();
    }

    /// <summary>
    /// Whether the current token is an external label: an identifier, <c>_</c> or a
    /// keyword that is not a modifier, a declaration keyword, <c>ref</c>, <c>self</c>
    /// or <c>super</c>. It must be followed by the modifiers that
    /// <paramref name="inPrimaryConstructor"/> allows, and then a parameter name.
    /// The name must be followed by <c>:</c>, or by another identifier when the
    /// colon is missing (<c>to x Int</c>).
    /// </summary>
    private bool IsAtExternalParameterLabel(bool inPrimaryConstructor)
    {
        var kind = Current.Kind;
        var isCandidate = kind == TokenKind.Identifier
            || (IsKeywordKind(kind) && !IsModifierKeyword(kind) && !IsDeclarationKeyword(kind)
                && kind is not (TokenKind.RefKeyword or TokenKind.SelfKeyword or TokenKind.SuperKeyword));
        if (!isCandidate)
            return false;

        var offset = 1;
        while (Peek(offset).Kind is var next
            && (next is TokenKind.RefKeyword or TokenKind.VarargKeyword or TokenKind.MutatingKeyword
                || (inPrimaryConstructor && (IsModifierKeyword(next) || next is TokenKind.LetKeyword or TokenKind.VarKeyword))))
            offset++;

        return Peek(offset).Kind == TokenKind.Identifier
            && Peek(offset + 1).Kind is TokenKind.Colon or TokenKind.Identifier;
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
