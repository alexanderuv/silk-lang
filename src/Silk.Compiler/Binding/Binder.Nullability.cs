using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using static Silk.Compiler.Symbols.NullableTypeSymbol;

namespace Silk.Compiler.Binding;

/// <summary>
/// Nullable types and <c>null</c>, and what cannot be done with a value that may be null.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets the notes of an error about <paramref name="value"/>, whose type the error calls <paramref name="type"/>, where
    /// <paramref name="target"/> is needed: that the value may be null, if it would convert otherwise. Where the elements of an
    /// array may be null too, no operator helps, so only a .NET member that says nothing about that is named.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNull(BoundExpression value, string type, TypeSymbol target)
        => ConvertsUnlessNull(value, target) ? NotesOnNull((value, type))
            : IsImplicitConversion(value.Type.WithoutNulls, target) ? NotesOnUnannotated(value)
            : [];

    /// <summary>
    /// Gets whether <paramref name="value"/> may be null and would convert to <paramref name="target"/> if it were not.
    /// </summary>
    private bool ConvertsUnlessNull(BoundExpression value, TypeSymbol target)
        => AsEachType(value).Any(typed => typed.Type is NullableTypeSymbol { UnderlyingType: var underlying } && IsImplicitConversion(underlying, target));

    /// <summary>
    /// Gets a note at each of the <see cref="ResultsOf"/> each of <paramref name="values"/> that may be null, for an error that only null
    /// causes. Each value comes with the name that the error has for its type.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNull(params ReadOnlySpan<(BoundExpression Value, string Type)> values) => NotesOnNull(Precedence.None, values);

    /// <summary>
    /// Gets the notes for <paramref name="values"/>, the operands of an operator of the precedence <paramref name="operator"/>.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNull(Precedence @operator, params ReadOnlySpan<(BoundExpression Value, string Type)> values)
    {
        List<DiagnosticNote> notes = [];
        foreach (var (value, type) in values)
        {
            foreach (var result in ResultsOf(value).Where(static result => result.Type is NullableTypeSymbol))
                notes.AddRange([NoteOnNull(result, result.Type == value.Type ? type : result.Type.Name, @operator), .. NotesOnDeclaration(result)]);
        }

        // Both can come from one 'let'.
        return [.. notes.Distinct()];
    }

    /// <summary>
    /// Gets the note that <paramref name="value"/>, whose type the error calls <paramref name="type"/>, may be null. No operator makes a
    /// literal <c>null</c>, as in a branch, another value. A <c>??</c> beside an <paramref name="operator"/> that binds tighter would take the
    /// whole operation as its operand.
    /// </summary>
    private DiagnosticNote NoteOnNull(BoundExpression value, string type, Precedence @operator)
        => new(value.Syntax!.Span, IsNull(value) ? $"'null' makes the type '{type}'; write a value here instead"
            : $"'{type}' may be null; use '??'{(@operator > Precedence.NullCoalescing ? " in parentheses" : "")}, '!!' or {HowToCheck(value)}") { IsAboutNull = true };

    /// <summary>Gets how an error says to check <paramref name="value"/> for null: only a check of a value that it smart-casts helps.</summary>
    private string HowToCheck(BoundExpression value) => CanBeSmartCast(value) ? "check for null first" : "copy it into a 'let' local and check the copy";

    /// <summary>
    /// Gets the ways to use <paramref name="syntax"/>, a member or element of <paramref name="receiver"/>, which may be null, as the end of the
    /// error: with <paramref name="safeOperator"/>, except in the operand of a <c>++</c> or <c>--</c>, with <c>!!</c>, or after a check.
    /// </summary>
    private string WaysToUse(BoundExpression receiver, string safeOperator, Expression syntax, BindingContext context)
    {
        return $"{(IsPartOf(context.Incremented) ? "" : $"'{safeOperator}', ")}'!!' or {HowToCheck(receiver)}";

        // Arguments and subscripts are values of their own, and '!!' ends a safe call.
        bool IsPartOf(Expression? target) => target is not null && (target == syntax || IsPartOf(target switch
        {
            ParenthesizedExpression parenthesized => parenthesized.Expression,
            MemberAccessExpression member => member.Target,
            IndexExpression index => index.Target,
            CallExpression call => call.Callee,
            _ => null,
        }));
    }

    /// <summary>
    /// Gets what <see cref="NoteOnNull"/> does for <paramref name="target"/>, that of a compound assignment, a <c>++</c> or a <c>--</c>.
    /// Only <c>=</c> can assign it then: <c>x!!</c> is no target, and a check proves nothing about one.
    /// </summary>
    private static DiagnosticNote NoteOnNullTarget(Expression target, string type)
        => new(target.Span, $"'{type}' may be null; use '=' with '??' or '!!' instead") { IsAboutNull = true };

    private bool IsOnSeveralLines(Expression syntax) => _source.GetText(syntax.Span).AsSpan().ContainsAny('\r', '\n');

    /// <summary>
    /// Gets a note at <paramref name="value"/>, which is used as a <c>Bool</c>, if it may be null and is no <c>Bool</c> if it is not.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNullTest(BoundExpression value)
        => value.Type is NullableTypeSymbol && value.Type != TypeSymbol.Null && AsEachType(value).All(static typed => typed.Type.NonNullable != TypeSymbol.Bool)
            ? [NoteOnNullTest(value.Syntax!)] : [];

    /// <summary>Gets the note at <paramref name="tested"/>, a value that is meant to be tested for null.</summary>
    private static DiagnosticNote NoteOnNullTest(SyntaxNode tested) => new(tested.Span, "compare it with 'null'");

    /// <summary>
    /// Gets whether <paramref name="syntax"/>, a member of <paramref name="receiver"/> used in <paramref name="context"/>, is an
    /// <c>x.HasValue</c>, which tests a value of a value type for null in C#. It is no test if it is assigned, and may be none if the type
    /// has a member of that name itself.
    /// </summary>
    private bool IsHasValue(MemberAccessExpression syntax, BoundExpression receiver, BindingContext context)
        => syntax.Name == "HasValue"
            && IsMissingInValueType(syntax, receiver, context.Scope)
            && UseOf(syntax, context) is null or UseKind.Call;

    /// <summary>
    /// Gets whether <paramref name="receiver"/> may be null and is of a value type that has no member that <paramref name="syntax"/> can
    /// name in <paramref name="scope"/>, so that one of .NET's <c>Nullable&lt;T&gt;</c> may be meant.
    /// </summary>
    private bool IsMissingInValueType(MemberAccessExpression syntax, BoundExpression receiver, Scope scope)
        => receiver.Type is NullableTypeSymbol { IsValueType: true, UnderlyingType: var type } && !_members.HasMemberOfObject(NamedTypeOf(type), syntax.Name, scope);

    /// <summary>
    /// Adds a note to the first error after <paramref name="count"/> diagnostics if that says that <paramref name="syntax"/>, a member of
    /// <paramref name="receiver"/>, does not exist, and a <c>T?</c> of a value type has it in C#: what Silk has for it.
    /// </summary>
    private void NoteMemberOfNullable(int count, MemberAccessExpression syntax, BoundExpression receiver, BindingContext context)
    {
        if (syntax.Name is not ("Value" or "GetValueOrDefault") || !IsMissingInValueType(syntax, WithoutSmartCast(receiver), context.Scope)
            || _diagnostics.Skip(count).FirstOrDefault(static error => error.Severity == DiagnosticSeverity.Error)?.Descriptor is not { } error
            || error != DiagnosticDescriptors.Binder.UnknownMember && error != DiagnosticDescriptors.Binder.UnknownMemberOfHidingValue)
        {
            return;
        }

        // To assign 'x.Value' is to assign 'x', and after a check for null, 'x' is the value.
        var advice = receiver.Type is not NullableTypeSymbol || UseOf(syntax, context) is not (null or UseKind.Call) ? "use the value itself"
            : syntax.Name == "Value" ? "use '!!' to get the value"
            : "use '??' instead";
        _diagnostics.AddNoteToErrorAfter(count, new(syntax.Target.Span, advice));
    }

    /// <summary>
    /// Gets the notes that say what the declaration of <paramref name="value"/>, which may be null, has to do with that: why a check
    /// for null does not help, and <see cref="NotesOnUnannotated"/>.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnDeclaration(BoundExpression value)
        => WhyNotSmartCast(value) is { } reason ? [new(value.Syntax!.Span, reason), .. NotesOnUnannotated(value)] : NotesOnUnannotated(value);

    /// <summary>
    /// Gets a note for each of the <see cref="ResultsOf"/> <paramref name="value"/> that names the .NET member that the result comes from,
    /// directly or through a <c>let</c>, if it may be null only because the member says nothing about that.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnUnannotated(BoundExpression value)
        => [.. ResultsOf(value).Select(NoteOnUnannotated).OfType<DiagnosticNote>().Distinct()];

    /// <summary>
    /// Gets the note of <see cref="NotesOnUnannotated"/> for <paramref name="value"/>, which is no conditional. A test for a nullable type
    /// leaves that as it is.
    /// </summary>
    private static DiagnosticNote? NoteOnUnannotated(BoundExpression value)
    {
        if (value.Type is NullableTypeSymbol)
            value = WithoutSmartCast(value);

        var member = value switch
        {
            BoundFieldExpression { Field: MetadataField { IsUnannotated: true } field } => $"{field.DeclaringType.SilkName}.{field.Name}",
            // The getter of an override can be that of the property it overrides.
            BoundCallExpression { Function: MetadataMethod { IsUnannotated: true } method, Property: var property }
                => property is not null ? $"{method.DeclaringType.SilkName}.{property.MemberName}" : method.DisplayName,
            _ => null,
        };
        if (member is not null)
            return NoteOnUnannotated(value.Syntax!, member);

        return value switch
        {
            BoundVariableExpression { Variable: var variable } => variable.NoteOnNull,
            BoundCallExpression { Function: AccessorSymbol { Property: var property } } => property.NoteOnNull,
            BoundFieldExpression { Field: BackingFieldSymbol { Property: var property } } => property.NoteOnNull,
            _ => null,
        };
    }

    private static DiagnosticNote NoteOnUnannotated(SyntaxNode syntax, string member) => new(syntax.Span, $"the .NET member '{member}' says nothing about null");

    /// <summary>
    /// Gets the precedence of binary operator <paramref name="kind"/> in <paramref name="syntax"/>. The value of a compound assignment is an
    /// expression of its own.
    /// </summary>
    private static Precedence PrecedenceIn(SyntaxNode syntax, BinaryOperatorKind kind)
        => syntax is AssignmentStatement ? Precedence.None : BinaryOperatorTable.ByKind[kind].Precedence;

    /// <summary>
    /// Gets the operands of binary operator <paramref name="kind"/> that must not be null for the operator to be defined, if that is all it
    /// takes. Each operand comes with the name that the error has for its type.
    /// </summary>
    private static (BoundExpression Value, string Type)[] OperandsThatMustNotBeNull(
        SyntaxNode syntax, BinaryOperatorKind kind, (BoundExpression Value, string Type) left, (BoundExpression Value, string Type) right)
    {
        if (OperatorTable.ApplyBinary(syntax, kind, OperatorTable.WithoutNull(left.Value), OperatorTable.WithoutNull(right.Value)).Expression is null)
            return [];

        // What a 'String' is added to may be null.
        var isRightFree = OperatorTable.ApplyBinary(syntax, kind, OperatorTable.WithoutNull(left.Value), right.Value).Expression is not null;
        return isRightFree ? [left] : [left, right];
    }

    /// <summary>
    /// Gives <paramref name="null"/>, which has the type <c>Nothing?</c>, the type <paramref name="targetType"/>, or reports
    /// that only a nullable type can hold it, unless the type has no nullable one.
    /// </summary>
    private BoundExpression BindNullConversion(BoundExpression @null, TypeSymbol targetType)
    {
        if (targetType is NullableTypeSymbol)
            return @null is BoundTypedConstantExpression literal
                ? new BoundTypedConstantExpression(literal.Syntax, value: null, targetType)
                : new BoundConversionExpression(@null, targetType);

        // A type without a value takes nothing else either.
        if (targetType.HasValue)
            _diagnostics.ReportAboutNull(DiagnosticDescriptors.Binder.NullToNonNullable, @null.Syntax!.Span, notes: [], targetType.Name, "; only a nullable type can hold it");
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.NullToNonNullable, @null.Syntax!.Span, targetType.Name, "");
        return new BoundErrorExpression(@null.Syntax);
    }

    /// <summary>
    /// Binds <c>a!!</c>, which has the type of <c>a</c> without its <c>?</c>, or reports that <c>a</c> has no value or type.
    /// </summary>
    private BoundExpression BindNotNull(UnaryExpression syntax, BindingContext context)
    {
        var operand = BindExpression(syntax.Operand, context);
        if (operand.Type == TypeSymbol.Error || !CheckHasOwnType(operand))
            return new BoundErrorExpression(syntax);

        CheckNullOperator(operand.Type, "!!", SpanOf(syntax.OperatorTokens));
        RecordAssertion(syntax, syntax.Operand, operand, operand.Type.NonNullable, context);
        return operand is BoundCastExpression { Kind: CastKind.Known, Type: not NullableTypeSymbol, Operand: var read, OtherTypes: var others }
                ? new BoundCastExpression(syntax, read, operand.Type) { OtherTypes = others }
            : IsCertainlyNotNull(operand) ? operand
            : new BoundNotNullExpression(syntax, AsNullable(operand));
    }

    /// <summary>
    /// Warns at <paramref name="span"/> that <paramref name="operator"/>, one of those for null, is not needed for a value of
    /// <paramref name="type"/> if that is never null.
    /// </summary>
    private void CheckNullOperator(TypeSymbol type, string @operator, TextSpan span)
    {
        if (type is not NullableTypeSymbol)
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnneededNullOperator, span, @operator, type.Name);
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> needs no check for null: it is <c>self</c> or of a value type, or a test has ruled null
    /// out. Any other value whose type is not nullable can still be null in a few cases, such as when .NET code
    /// gives null against its annotations or a property is read before its initializer has run.
    /// </summary>
    private static bool IsCertainlyNotNull(BoundExpression value)
        => value.Type is not NullableTypeSymbol && (value.Type.IsValueType || value is BoundSelfExpression or BoundCastExpression { Kind: CastKind.Known });

    /// <summary>
    /// Converts <paramref name="value"/> to a nullable type if it has none, so that the operators for null take it and keep
    /// their meaning.
    /// </summary>
    private static BoundExpression AsNullable(BoundExpression value)
        => value.Type is NullableTypeSymbol ? value : new BoundConversionExpression(value, MadeNullable(value.Type));

    /// <summary>
    /// Returns <paramref name="value"/>, which the operator <paramref name="kind"/> compares with <c>null</c>, as one of a nullable type,
    /// and warns that the result is always the same if it has none. A value that the operator cannot compare, or
    /// that has an error, is left as it is.
    /// </summary>
    private BoundExpression ComparedWithNull(BinaryOperatorKind kind, TextSpan comparison, BoundExpression value)
    {
        if (!value.Type.HasValue || value.Type is NullableTypeSymbol
            || OperatorTable.IsReferenceEquality(kind) && !OperatorTable.HasReferenceEquality(value.Type))
        {
            return value;
        }

        var result = kind is BinaryOperatorKind.Equals or BinaryOperatorKind.ReferenceEquals ? "false" : "true";
        _diagnostics.Report(DiagnosticDescriptors.Binder.NullComparisonAlwaysSame, comparison, result, value.Type.Name);
        return AsNullable(value);
    }

    /// <summary>
    /// Checks that <paramref name="value"/> has a value and a type of its own, or reports that it has none. Nothing gives
    /// <c>null</c> a type where this is asked.
    /// </summary>
    private bool CheckHasOwnType(BoundExpression value)
    {
        if (value.Type != TypeSymbol.Null)
            return CheckHasValue(value);

        _diagnostics.ReportAboutNull(DiagnosticDescriptors.Binder.NullWithoutType, value.Syntax!.Span, notes: []);
        return false;
    }

    /// <summary>
    /// Binds <paramref name="syntax"/>, a statement or a branch of one, whose value is discarded, and reports a <c>null</c>, which
    /// nothing gives a type there, unless the statement has another error.
    /// </summary>
    private BoundExpression BindDiscarded(Expression syntax, BindingContext context)
    {
        var count = _diagnostics.Count;
        var value = BindExpression(syntax, context, ExpressionUse.Discarded);
        if (value.Type == TypeSymbol.Null && !_diagnostics.HasErrorsAfter(count))
            _ = CheckHasOwnType(value);
        return value;
    }

    /// <summary>
    /// Checks that a type can be inferred from <paramref name="value"/>, which gives <paramref name="name"/> its type, or
    /// reports to <paramref name="diagnostics"/> that <c>null</c> says nothing about it.
    /// </summary>
    private static bool CheckCanInferFrom(BoundExpression value, string name, DiagnosticBag diagnostics)
    {
        if (value.Type != TypeSymbol.Null)
            return true;

        diagnostics.ReportAboutNull(DiagnosticDescriptors.Binder.TypeInferredFromNull, value.Syntax!.Span, notes: [], name);
        return false;
    }

    /// <summary>
    /// Checks that <paramref name="syntax"/>, a member of <paramref name="receiver"/>, can be used, or reports that the receiver has no value
    /// or may be null.
    /// </summary>
    private bool CheckCanUseMember(BoundExpression receiver, MemberAccessExpression syntax, BindingContext context)
    {
        if (!CheckHasOwnType(receiver))
            return false;
        if (receiver.Type is not NullableTypeSymbol)
            return true;

        _diagnostics.ReportAboutNull(DiagnosticDescriptors.Binder.MemberOfNullable, syntax.MemberName.Span, NotesOnDeclaration(receiver), syntax.Name, receiver.Type.Name,
            WaysToUse(receiver, "?.", syntax, context));
        return false;
    }

    /// <summary>
    /// Reports the error that <paramref name="use"/>, a member or element of <paramref name="receiver"/>, would have on a value that is not
    /// null, if the receiver may be null and the member itself is the reason, or a struct in the receiver that the use would
    /// change in place. Neither <c>?</c> nor <c>!!</c> nor a check for null helps then.
    /// </summary>
    /// <param name="use">The member or element with what is before it, but without the arguments of a call.</param>
    /// <param name="target">What is before the member or element, which is bound to the receiver.</param>
    /// <param name="receiver">Its value.</param>
    /// <param name="check">Reports why a value that is not null cannot be used in that way, if it cannot.</param>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportUseThatNoCheckAllows(Expression use, Expression target, BoundExpression receiver, Action<BoundExpression> check)
    {
        if (receiver.Type is not NullableTypeSymbol || receiver.Type == TypeSymbol.Null)
            return false;

        var trial = _body.Try(() =>
        {
            var present = PresentOf(receiver, target);
            check(present);
            return present;
        }, mayReport: true);

        // An error that is further right, such as one about a member of the member, is another question.
        if (trial.Diagnostics.FirstOrDefault(error => error.Severity == DiagnosticSeverity.Error
                && error.Span.End <= (error.Descriptor == DiagnosticDescriptors.Binder.CannotChangeNullable ? target : use).Span.End) is not { } error)
        {
            return false;
        }

        _diagnostics.Add(error);
        return true;
    }

    /// <summary>
    /// Checks that a binary operator may be applied to its operands as far as null is concerned, or reports that it is not
    /// supported yet for a value that may be null, or that nothing gives <c>null</c> a type. Most operators take no nullable
    /// operand, which is left to the operator table.
    /// </summary>
    private bool CheckNullableOperands(BinaryOperatorKind kind, TextSpan operatorSpan, BoundExpression left, BoundExpression right)
    {
        if (left.Type is not NullableTypeSymbol && right.Type is not NullableTypeSymbol)
            return true;

        if (IsEquality(kind))
            return left.Type != TypeSymbol.Null || right.Type != TypeSymbol.Null || CheckHasOwnType(left);

        return kind == BinaryOperatorKind.Add && left.Type == TypeSymbol.String ? CheckHasValue(right) : CheckHasOwnType(left) && CheckHasOwnType(right);
    }
}
