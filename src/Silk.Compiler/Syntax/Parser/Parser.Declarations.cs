using System.Collections.Immutable;
using System.Diagnostics;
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
            declarations.Add(IsAtTopLevelDeclarationStart(this)
                ? ParseDeclaration()
                : SkipToErrorNode(IsAtTopLevelDeclarationStart, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent()));
        }

        return declarations.ToImmutable();
    }

    /// <summary>
    /// Whether the current token starts a top-level declaration: a modifier or a
    /// declaration keyword. Tokens skipped at top level stop here.
    /// </summary>
    private static bool IsAtTopLevelDeclarationStart(Parser parser) =>
        IsModifierKeyword(parser.Current.Kind) || IsDeclarationKeyword(parser.Current.Kind);

    private SyntaxNode ParseDeclaration()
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
            _ => CreateErrorDeclaration(modifiers, IsAtTopLevelDeclarationStart, DiagnosticDescriptors.Parser.ExpectedDeclarationAfterModifiers),
        };
    }

    /// <summary>
    /// Reports that no declaration follows <paramref name="modifiers"/>, of which there is at
    /// least one, and returns an error node holding them and the tokens skipped after them,
    /// up to <paramref name="isInRecoverySet"/>. The diagnostic spans the skipped tokens, or, when
    /// there are none, is at the end of the modifiers, where the declaration is missing.
    /// </summary>
    private ErrorNode CreateErrorDeclaration(
        ImmutableArray<Modifier> modifiers, Func<Parser, bool> isInRecoverySet, DiagnosticDescriptor descriptor)
    {
        Debug.Assert(!modifiers.IsEmpty, "A declaration start with no modifiers is a declaration keyword the switch parses.");
        if (IsAtRecoverySet(isInRecoverySet))
            return new ErrorNode(TextSpan.FromBounds(modifiers[0].Span.Start, PreviousTokenEnd), ReportMissing(descriptor), [.. modifiers], []);

        var (skipped, span, message) = SkipRun(isInRecoverySet, descriptor);
        return new ErrorNode(TextSpan.FromBounds(modifiers[0].Span.Start, span.End), message, [.. modifiers], skipped);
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
        var openParen = ExpectOpener(TokenKind.OpenParen);
        var parameters = ParseParameterList(openParen);
        var closeParen = ExpectCloser(openParen);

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

    /// <summary>
    /// Parses the parameters after <paramref name="openParen"/>, up to its <c>)</c>. Tokens
    /// left before the <c>)</c> are skipped up to it when the source gives it one (see
    /// <see cref="SkipToCloser"/>); otherwise nothing is skipped and the <c>)</c> is missing.
    /// </summary>
    private SeparatedList<Parameter> ParseParameterList(Token openParen)
    {
        if (openParen.IsMissing)
            return SeparatedList<Parameter>.Empty;

        return ParseSeparatedList(ParseParameter, TokenKind.Comma, TokenKind.CloseParen)
            .WithSkipped(SkipToCloser(openParen));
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
