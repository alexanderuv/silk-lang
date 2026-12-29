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
/// Type tests with <c>is</c> and <c>!is</c>, also in a <c>when</c>, and casts with <c>as</c> and <c>as?</c> (section 3.7).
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
        if (!hasValue || value.Type == TypeSymbol.Error)
        {
            RecordTypeTest(syntax, value, isNegated, typeSyntax, TypeSymbol.Error, context);
            return new BoundErrorExpression(syntax);
        }

        var canSucceed = type != TypeSymbol.Error && CheckMayBe(value, type, operatorSpan);
        RecordTypeTest(syntax, value, isNegated, typeSyntax, canSucceed ? type : TypeSymbol.Error, context);
        if (!canSucceed)
            return new BoundErrorExpression(syntax);

        // Null passes the test for a nullable type and no other one, so it decides that of a value that may be null.
        var isAlwaysSame = AsEachType(value).Any(typed => _core.IsSubtype(typed.Type.NonNullable, type.NonNullable))
            && (type is NullableTypeSymbol || value.Type is not NullableTypeSymbol);

        if (!isNegated && coveredTypes?.Exists(IsCovered) is true)
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateWhenValue, syntax.Span, $"is {type.Name}");
        else if (isAlwaysSame)
            _diagnostics.Report(DiagnosticDescriptors.Binder.TypeTestAlwaysSame, operatorSpan, isNegated ? "false" : "true");
        if (!isNegated)
            coveredTypes?.Add(type);

        // A test that always has the same result is done all the same. The value may be null where .NET code breaks what
        // it says, and null is of no type (rule 3.15.1).
        BoundExpression test = new BoundTypeTestExpression(syntax, ToObject(value), type);
        return isNegated && OperatorTable.ApplyUnary(syntax, UnaryOperatorKind.Not, test) is { } negated ? negated : test;

        // Null is of a nullable type, unless an earlier condition has ruled it out.
        bool IsCovered(TypeSymbol covered)
            => _core.IsSubtype(type.NonNullable, covered.NonNullable)
                && (type is not NullableTypeSymbol || covered is NullableTypeSymbol || value.Type is not NullableTypeSymbol);
    }

    /// <summary>
    /// Binds <c>x as T</c>, or <c>x as? T</c>, whose type is <c>T?</c> (rule 7.10).
    /// </summary>
    private BoundExpression BindAsExpression(AsExpression syntax, BindingContext context)
    {
        var @operator = syntax.IsSafe ? "as?" : "as";
        var value = BindExpression(syntax.Expression, context);

        // Only 'as T?' gives null a type (rule 5.5).
        var hasValue = syntax.IsSafe ? CheckHasOwnType(value) : CheckHasValue(value);
        var type = BindTestedType(syntax.Type, @operator, context.Scope);
        if (_isInOperandAsStatement)
            _typesInOperand[syntax] = [type];
        var operatorSpan = syntax.AsKeyword.Span;
        if (!hasValue || value.Type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax);
        if (type == TypeSymbol.Error)
            return Reject();
        if (value.Type == TypeSymbol.Null)
        {
            // The block gives the result the syntax of the cast, for an error about it. One about the 'null' has been reported.
            var @null = BindNullConversion(value, type);
            return @null.Type == TypeSymbol.Error ? @null : new BoundBlockExpression(syntax, [], @null);
        }

        var (from, to) = (value.Type.NonNullable, type.NonNullable);
        if (from.IsNumeric && to.IsNumeric && from != to)
        {
            // Where a cast throws for null, so does '!!'.
            var access = value.Type is not NullableTypeSymbol ? "" : syntax.IsSafe || type is NullableTypeSymbol ? "?." : "!!.";
            var advice = LiteralFits(value, to)
                ? $"; use '{AppliedTo(WithoutParentheses(syntax.Expression), $"{access}{NumericConversion.NameFor(to)}()")}' to convert '{from.Name}' to '{to.Name}'"
                : "";
            _diagnostics.Report(DiagnosticDescriptors.Binder.CastBetweenNumbers, operatorSpan, @operator, advice);
            return new BoundErrorExpression(syntax);
        }

        if (!CheckMayBe(value, to, operatorSpan))
            return Reject();

        if (syntax.IsSafe)
            return Cast(syntax, value, MadeNullable(type), CastKind.Safe);

        RecordAssertion(syntax, syntax.Expression, value, type, context);

        // A cast to 'T?' lets null through, which then throws for 'T'.
        return value.Type is NullableTypeSymbol && type is not NullableTypeSymbol
            ? new BoundNotNullExpression(syntax, Cast(syntax, value, MadeNullable(type), CastKind.Checked))
            : Cast(syntax, value, type, CastKind.Checked);

        // The type that was meant is not known, so the uses of the value report nothing more.
        BoundErrorExpression Reject()
        {
            if (!syntax.IsSafe)
                RecordAssertion(syntax, syntax.Expression, value, TypeSymbol.Error, context);
            return new BoundErrorExpression(syntax);
        }
    }

    /// <summary>
    /// Casts <paramref name="value"/>, which may be of <paramref name="type"/>, to it. If the value may be null, the type is nullable.
    /// </summary>
    private static BoundExpression Cast(AsExpression syntax, BoundExpression value, TypeSymbol type, CastKind kind)
    {
        if (!value.Type.IsValueType)
            return new BoundCastExpression(syntax, value, type, kind);

        // A value has the type, or converts to it by boxing or by becoming nullable, and so does one that may be null.
        var result = value.Type == type ? value : new BoundConversionExpression(value, type, syntax);
        if (value.Type != type && result.ConstantValue is null)
            return result;

        // The result is a copy, and no literal, which would adapt to its context and be a constant as a default value. The value
        // of a block is that already.
        return result as BoundBlockExpression ?? new BoundBlockExpression(syntax, [], result);
    }

    /// <summary>
    /// Returns <paramref name="value"/> as an object, boxed if it is not one.
    /// </summary>
    private static BoundExpression ToObject(BoundExpression value)
        => value.Type.IsValueType ? new BoundConversionExpression(value, TypeSymbol.Any) : value;

    /// <summary>
    /// Binds the type after <paramref name="operator"/>, which is <c>is</c>, <c>!is</c>, <c>as</c> or <c>as?</c>. It must be
    /// one that has values (rule 3.15.2).
    /// </summary>
    /// <param name="syntax">The type.</param>
    /// <param name="operator">The operator.</param>
    /// <param name="scope">The scope that the type is written in.</param>
    /// <param name="nullable">The <c>T?</c> whose <c>T</c> is <paramref name="syntax"/>, or <see langword="null"/>.</param>
    private TypeSymbol BindTestedType(TypeSyntax syntax, string @operator, Scope scope, NullableTypeSyntax? nullable = null)
    {
        syntax = WithoutParentheses(syntax);
        if (syntax is NullableTypeSyntax inner)
            return MadeNullable(BindTestedType(inner.ElementType, @operator, scope, inner));

        if (NamesOf(syntax) is not { } names)
            return BindType(syntax, scope);

        var types = FindNamedTypes(syntax, names, scope, @operator);
        if (types is [.., var type] && IsWithoutValues(type))
        {
            // 'Unit' and 'Nothing' cannot be nullable anywhere (rule 3.7.1).
            if (nullable is not null && (type.Type == TypeSymbol.Unit || type.Type == TypeSymbol.Nothing))
                _diagnostics.Report(DiagnosticDescriptors.Binder.TypeCannotBeNullable, nullable.Span, type.Type.Name);
            else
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
    /// Checks for each type of <paramref name="value"/> what <see cref="CheckMayBe(BoundExpression, TypeSymbol, TypeSymbol, TextSpan)"/> does.
    /// </summary>
    private bool CheckMayBe(BoundExpression value, TypeSymbol to, TextSpan operatorSpan)
        => AsEachType(value).All(typed => CheckMayBe(value, typed.Type, to, operatorSpan));

    /// <summary>
    /// Checks that <paramref name="value"/>, as one of type <paramref name="from"/>, can be one of <paramref name="to"/>, both without their <c>?</c>,
    /// or reports at <paramref name="operatorSpan"/> that it never is, or that this depends on a type that is not referenced
    /// (rule 3.15.2).
    /// </summary>
    private bool CheckMayBe(BoundExpression value, TypeSymbol from, TypeSymbol to, TextSpan operatorSpan)
    {
        (from, to) = (from.NonNullable, to.NonNullable);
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
            _diagnostics.Report(DiagnosticDescriptors.Binder.TypeTestNeverSucceeds, operatorSpan, NotesOnNumberTest(value, to), fromName, toName);
        }

        return false;
    }
}
