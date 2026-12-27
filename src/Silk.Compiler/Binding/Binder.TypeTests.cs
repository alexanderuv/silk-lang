using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Type tests with <c>is</c> and <c>!is</c>, also in a <c>when</c>, and casts with <c>as</c> (section 3.7).
/// </summary>
internal sealed partial class Binder
{
    private BoundExpression BindIsExpression(IsExpression syntax, BindingContext context)
        => BindTypeTest(syntax, BindExpression(syntax.Expression, context), syntax.BangToken, syntax.IsKeyword, syntax.Type, context);

    /// <summary>
    /// Binds the test of <paramref name="value"/> for a type: an <c>is</c> or <c>!is</c> expression, or such a
    /// condition of a <c>when</c>. Reports one that can never succeed, or that always has the same result (rule 3.15.2).
    /// </summary>
    /// <param name="syntax">The expression or condition.</param>
    /// <param name="value">The value.</param>
    /// <param name="bang">The <c>!</c> of <c>!is</c>, or <see langword="null"/>.</param>
    /// <param name="isKeyword">The <c>is</c>.</param>
    /// <param name="typeSyntax">The type.</param>
    /// <param name="context">The context of the test.</param>
    /// <param name="coveredTypes">
    /// The types that earlier <c>is</c> conditions of the <c>when</c> test the value for, to which that of this one is
    /// added, or <see langword="null"/> outside a <c>when</c>.
    /// </param>
    private BoundExpression BindTypeTest(
        SyntaxNode syntax, BoundExpression value, Token? bang, Token isKeyword, TypeSyntax typeSyntax, BindingContext context, List<TypeSymbol>? coveredTypes = null)
    {
        var isNegated = bang is not null;
        var operatorSpan = TextSpan.FromBounds((bang ?? isKeyword).Span.Start, isKeyword.Span.End);
        var hasValue = CheckHasOwnType(value);
        var type = BindTestedType(typeSyntax, isNegated ? "!is" : "is", context.Scope);
        if (!hasValue || value.Type == TypeSymbol.Error || type == TypeSymbol.Error || ReportNullableOperand(value, operatorSpan) || !CheckMayBe(value.Type, type, operatorSpan))
            return new BoundErrorExpression(syntax);

        if (!isNegated && coveredTypes?.Exists(covered => _core.IsSubtype(type, covered)) is true)
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateWhenValue, syntax.Span, $"is {type.Name}");
        else if (_core.IsSubtype(value.Type, type) && !IsPlatformValue(value))
            _diagnostics.Report(DiagnosticDescriptors.Binder.TypeTestAlwaysSame, operatorSpan, isNegated ? "false" : "true");
        if (!isNegated)
            coveredTypes?.Add(type);

        // A test that always has the same result is done all the same. The value may be null where .NET code breaks what
        // it says, or gave it to a Silk variable that is not checked yet (rule 7.17), and null is of no type (rule 3.15.1).
        BoundExpression test = new BoundTypeTestExpression(syntax, ToObject(value), type);
        return isNegated && OperatorTable.ApplyUnary(syntax, UnaryOperatorKind.Not, test) is { } negated ? negated : test;
    }

    /// <summary>
    /// Binds <c>x as T</c>. An <c>as?</c> is not yet supported.
    /// </summary>
    private BoundExpression BindAsExpression(AsExpression syntax, BindingContext context)
    {
        if (syntax.IsSafe)
            return BindUnsupportedExpression(syntax);

        var value = BindExpression(syntax.Expression, context);
        var hasValue = CheckHasValue(value);
        var type = BindTestedType(syntax.Type, "as", context.Scope);
        var operatorSpan = syntax.AsKeyword.Span;
        if (!hasValue || value.Type == TypeSymbol.Error || type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax);
        if (value.Type == TypeSymbol.Null)
            return BindNullConversion(value, type);
        if (ReportNullableOperand(value, operatorSpan))
            return new BoundErrorExpression(syntax);

        if (value.Type.IsNumeric && type.IsNumeric && value.Type != type)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CastBetweenNumbers, operatorSpan, NumericConversion.NameFor(type), value.Type.Name, type.Name);
            return new BoundErrorExpression(syntax);
        }

        if (!CheckMayBe(value.Type, type, operatorSpan))
            return new BoundErrorExpression(syntax);

        if (!value.Type.IsValueType)
            return new BoundCastExpression(syntax, value, type, isChecked: true);

        // A value cannot be null, and it has the type or converts to it by boxing.
        if (value.Type != type)
            return new BoundConversionExpression(value, type, syntax);

        // The result is a copy, and no literal that adapts to its context. The value of a block is that already.
        return value as BoundBlockExpression ?? new BoundBlockExpression(syntax, [], value);
    }

    /// <summary>
    /// Reports that testing or casting <paramref name="value"/> at <paramref name="operatorSpan"/> is not yet supported if it
    /// may be null.
    /// </summary>
    private bool ReportNullableOperand(BoundExpression value, TextSpan operatorSpan)
    {
        if (value.Type is not NullableTypeSymbol)
            return false;

        ReportUnsupported(operatorSpan, "A type test or cast of a value that may be null");
        return true;
    }

    /// <summary>
    /// Returns <paramref name="value"/> as an object, boxed if it is not one.
    /// </summary>
    private static BoundExpression ToObject(BoundExpression value)
        => value.Type.IsValueType ? new BoundConversionExpression(value, TypeSymbol.Any) : value;

    /// <summary>
    /// Binds the type after <paramref name="operator"/>, which is <c>is</c>, <c>!is</c> or <c>as</c>. It must be one that
    /// has values (rule 3.15.2).
    /// </summary>
    private TypeSymbol BindTestedType(TypeSyntax syntax, string @operator, Scope scope)
    {
        syntax = WithoutParentheses(syntax);
        if (syntax is NullableTypeSyntax nullable)
        {
            if (BindElementType(nullable, scope) != TypeSymbol.Error)
                ReportUnsupported(syntax.Span, "A nullable type");
            return TypeSymbol.Error;
        }

        if (NamesOf(syntax) is not { } names)
            return BindType(syntax, scope);

        var types = FindNamedTypes(syntax, names, scope, @operator);
        if (types is [.., var type] && IsWithoutValues(type))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.TestedTypeHasNoValues, syntax.Span, type.Name, @operator);
            return TypeSymbol.Error;
        }

        return UseNamedType(syntax, names, types);
    }

    /// <summary>
    /// Gets whether nothing is a value of <paramref name="type"/> that a test could look for.
    /// </summary>
    private static bool IsWithoutValues(NamedType type)
        => type.Type == TypeSymbol.Unit || type.Type == TypeSymbol.Nothing || type.Definition is { Kind: MetadataTypeKind.StaticClass };

    /// <summary>
    /// Checks that a value of type <paramref name="from"/> can be one of <paramref name="to"/>, or reports at
    /// <paramref name="operatorSpan"/> that it never is, or that this depends on a type that is not referenced
    /// (rule 3.15.2).
    /// </summary>
    private bool CheckMayBe(TypeSymbol from, TypeSymbol to, TextSpan operatorSpan)
    {
        if (OperatorTable.CanBeOneObject(from, to, _core))
            return true;

        if (MayBeOneObject(from, to))
            return false;

        if ((_core.FindMissingSupertype(from, to) ?? _core.FindMissingSupertype(to, from)) is { } missing)
        {
            ReportMissingType(operatorSpan, missing);
        }
        else
        {
            var (fromName, toName) = TypeNames.Of(from, to);
            _diagnostics.Report(DiagnosticDescriptors.Binder.TypeTestNeverSucceeds, operatorSpan, fromName, toName);
        }

        return false;
    }
}
