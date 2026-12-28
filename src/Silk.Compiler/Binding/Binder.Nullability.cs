using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Nullable types and <c>null</c> (chapter 7), and what cannot be done with a value that may be null.
/// </summary>
internal sealed partial class Binder
{
    // What 'CheckOverridesUnlikeInterfaces' reports at each class that it has looked at.
    private readonly Dictionary<ClassSymbol, List<(ValueSymbol Member, TextSpan Reported, string Note)>> _overridesUnlikeInterfaces = [];

    // The operands of the operators that bind tighter than '??', without their parentheses, each with its operator (see OperatorAround).
    private Dictionary<Expression, Expression>? _tightOperands;

    // The operand of the '++' or '--' that is being bound.
    private Expression? _incremented;

    // The '?.', '?[' or '??' at the end of the initial value of each variable without a written type, or of its branches, if no
    // other branch makes the type nullable.
    private readonly Dictionary<ValueSymbol, ImmutableArray<TextSpan>> _initialNullOperators = [];

    // Those of variables that are assigned a value that may be null.
    private readonly HashSet<ImmutableArray<TextSpan>> _operatorsMeantForNull = [];

    // The first expression of each body without its braces, for which the parser has reported an error.
    private readonly HashSet<Expression> _statementsWithoutBraces = [];

    /// <summary>
    /// Binds <c>T?</c>, which is <c>T</c> if that is nullable already (rule 3.7.2).
    /// </summary>
    private TypeSymbol BindNullableType(NullableTypeSyntax syntax, Scope scope)
    {
        var type = BindElementType(syntax, scope);
        return type == TypeSymbol.Error || type is NullableTypeSymbol ? type : new NullableTypeSymbol(type);
    }

    /// <summary>
    /// Binds the <c>T</c> of <c>T?</c>, or reports that it cannot be made nullable, as <c>Unit</c> and <c>Nothing</c> (rule 3.7.1).
    /// </summary>
    private TypeSymbol BindElementType(NullableTypeSyntax syntax, Scope scope)
    {
        var element = WithoutParentheses(syntax.ElementType);
        if (NamesOf(element) is not { } names)
            return BindType(element, scope);

        var types = FindNamedTypes(element, names, scope);
        if (types is not [.., { Type: var named }] || named != TypeSymbol.Unit && named != TypeSymbol.Nothing)
            return UseNamedType(element, names, types);

        _diagnostics.Report(DiagnosticDescriptors.Binder.TypeCannotBeNullable, syntax.Span, named.Name);
        return TypeSymbol.Error;
    }

    /// <summary>
    /// Gets the type in the parentheses around <paramref name="syntax"/>, which mean nothing themselves.
    /// </summary>
    private static TypeSyntax WithoutParentheses(TypeSyntax syntax)
    {
        while (syntax is ParenthesizedTypeSyntax parenthesized)
            syntax = parenthesized.InnerType;
        return syntax;
    }

    /// <summary>
    /// Gets the notes of an error about <paramref name="value"/>, whose type the error calls <paramref name="type"/>, where
    /// <paramref name="target"/> is needed: that the value may be null, if it would convert otherwise. Where the elements of an
    /// array may be null too, no operator helps, so only a .NET member that says nothing about that is named.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNull(BoundExpression value, string type, TypeSymbol target)
        => ConvertsUnlessNull(value, target) ? NotesOnNull((value, type))
            : IsImplicitConversion(WithoutNulls(value.Type), target) ? NotesOnUnannotated(value)
            : [];

    /// <summary>
    /// Gets whether <paramref name="value"/> may be null and would convert to <paramref name="target"/> if it were not.
    /// </summary>
    private bool ConvertsUnlessNull(BoundExpression value, TypeSymbol target)
        => AsEachType(value).Any(typed => typed.Type is NullableTypeSymbol { UnderlyingType: var underlying } && IsImplicitConversion(underlying, target));

    /// <summary>
    /// Gets whether <paramref name="values"/> may be null only because an error hides what a test before them tests: each of their
    /// <see cref="ResultsOf"/> that may be null is one of the <see cref="_untestedReads"/>.
    /// </summary>
    private bool IsNullOnlyIfUntested(params IEnumerable<BoundExpression> values)
        => values.SelectMany(ResultsOf).Where(static result => result.Type is NullableTypeSymbol).ToList() is { Count: > 0 } nullable
            && nullable.TrueForAll(result => _untestedReads.Contains(WithoutSmartCast(result)));

    /// <summary>
    /// Marks the first error after <paramref name="count"/> diagnostics as one that only null among <paramref name="values"/> causes. It is left out
    /// of the result if there may be none: another error hides what a test before them tests.
    /// </summary>
    private void MarkCausedByNull(int count, params IEnumerable<BoundExpression> values)
        => _diagnostics.MarkCausedByNullAfter(count, mayFollowFromAnother: IsNullOnlyIfUntested(values));

    /// <summary>
    /// Does what <see cref="MarkCausedByNull(int, IEnumerable{BoundExpression})"/> does for the error that <paramref name="value"/> does not
    /// convert to <paramref name="target"/>, if only null causes it.
    /// </summary>
    private void MarkCausedByNull(int count, BoundExpression value, TypeSymbol target)
    {
        if (ConvertsUnlessNull(value, target))
            MarkCausedByNull(count, value);
    }

    /// <summary>
    /// Gets a note at each of the <see cref="ResultsOf"/> each of <paramref name="values"/> that may be null, for an error that only null
    /// causes. Each value comes with the name that the error has for its type.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNull(params ReadOnlySpan<(BoundExpression Value, string Type)> values)
    {
        List<DiagnosticNote> notes = [];
        foreach (var (value, type) in values)
        {
            foreach (var result in ResultsOf(value).Where(static result => result.Type is NullableTypeSymbol))
                notes.AddRange([NoteOnNull(result, result.Type == value.Type ? type : result.Type.Name), .. NotesOnUnannotated(result)]);
        }

        // Both can come from one 'let'.
        return [.. notes.Distinct()];
    }

    /// <summary>
    /// Gets the note that <paramref name="value"/>, whose type the error calls <paramref name="type"/>, may be null. As an operand of an
    /// operator that binds tighter than <c>??</c>, it needs parentheses with that, so the note shows them. No operator makes a literal
    /// <c>null</c>, as in a branch, another value.
    /// </summary>
    private DiagnosticNote NoteOnNull(BoundExpression value, string type)
    {
        var syntax = value.Syntax!;
        if (IsNull(value))
            return new(syntax.Span, $"'null' makes the type '{type}'; write a value here instead");

        var (coalesced, present) = ("'??'", "'!!'");
        if (syntax is Expression operand && OperatorAround(operand) is { } around)
        {
            var other = IsDivisor(operand, around) ? null : DefaultOf(value.Type.NonNullable);
            var text = other is not null && IsShortName(operand) ? TextOf(operand) : null;
            (coalesced, present) = text is null ? ("'??' in parentheses", present) : ($"'({text} ?? {other})'", $"'{text}!!'");
        }

        // A test that is there already has no effect, which another note explains.
        return new(syntax.Span, $"'{type}' may be null; use {(IsTestedWithoutEffect(value) ? $"{coalesced} or {present}" : $"{coalesced}, {present} or check for null first")}");

        // Zero would be a wrong example for a divisor, also for one with a sign.
        bool IsDivisor(Expression number, Expression? around)
        {
            while (around is UnaryExpression { Kind: UnaryOperatorKind.Plus or UnaryOperatorKind.Minus })
                (number, around) = (around, OperatorAround(around));
            return around is BinaryExpression { Operator.Kind: BinaryOperatorKind.Divide or BinaryOperatorKind.Modulo, Right: var right } && WithoutParentheses(right) == number;
        }
    }

    /// <summary>
    /// Gets a value of <paramref name="type"/> for an example, or <see langword="null"/> if there is no obvious one.
    /// </summary>
    private static string? DefaultOf(TypeSymbol type)
        => type.IsNumeric ? "0" : type == TypeSymbol.Bool ? "false" : type == TypeSymbol.String ? "\"\"" : null;

    /// <summary>
    /// Gets whether a test has ruled null out for <paramref name="value"/>, but smart casts do not apply to it (rule 7.15.2).
    /// </summary>
    private bool IsTestedWithoutEffect(BoundExpression value)
        => FindUnusedTests(value) is { Tests: var tests } && tests.Any(static test => test.Proved.Type is not NullableTypeSymbol);

    /// <summary>
    /// Gets the ways to use <paramref name="syntax"/>, a member or element of <paramref name="receiver"/>, which may be null, as the end of the
    /// error: with <paramref name="safeOperator"/>, except in the operand of a <c>++</c> or <c>--</c>, with <c>!!</c>, or after a check. Only a value
    /// that smart casts apply to can be checked itself.
    /// </summary>
    private string WaysToUse(BoundExpression receiver, string safeOperator, Expression syntax, BindingContext context)
    {
        var operators = IsPartOf(_incremented) ? "'!!'" : $"'{safeOperator}', '!!'";
        var check = IsTestedWithoutEffect(receiver) ? null
            : FindStableValue(WithoutSmartCast(receiver), context) is not null ? "check for null first"
            : context.CanDeclareLocal ? "copy it into a 'let' local and check the copy"
            : null;
        return check is not null ? $"{operators} or {check}" : operators.Replace(", ", " or ", StringComparison.Ordinal);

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
    /// Gets whether <paramref name="expression"/> is a name or a chain of at most three such as <c>a.B.C</c>, which an example can repeat.
    /// </summary>
    private static bool IsShortName(Expression expression)
    {
        var count = 1;
        expression = WithoutParentheses(expression);
        while (expression is MemberAccessExpression { Target: var target })
            (expression, count) = (target, count + 1);
        return expression is IdentifierExpression or SelfExpression && count <= 3;
    }

    /// <summary>
    /// Gets the operator that has <paramref name="value"/>, possibly in parentheses, as an operand, if it binds tighter than <c>??</c>,
    /// or <see langword="null"/>. The first use looks through the whole program, which only one that needs such a note pays for.
    /// </summary>
    private Expression? OperatorAround(Expression value)
    {
        _tightOperands ??= FindTightOperands(_unit!);
        return _tightOperands.GetValueOrDefault(value);

        static Dictionary<Expression, Expression> FindTightOperands(SyntaxNode root)
        {
            Dictionary<Expression, Expression> found = [];
            Stack<SyntaxNode> pending = new([root]);
            while (pending.TryPop(out var node))
            {
                Expression[] operands = node switch
                {
                    UnaryExpression unary => [unary.Operand],
                    RangeExpression range => [range.Start, range.End],
                    AsExpression cast => [cast.Expression],
                    MemberAccessExpression member => [member.Target],
                    IndexExpression index => [index.Target],
                    BinaryExpression binary when BinaryOperatorTable.ByKind[binary.Operator.Kind].Precedence > Precedence.NullCoalescing => [binary.Left, binary.Right],
                    _ => [],
                };
                foreach (var operand in operands)
                    found[WithoutParentheses(operand)] = (Expression)node;
                foreach (var child in node.Children)
                    pending.Push(child);
            }

            return found;
        }
    }

    /// <summary>
    /// Gets what <see cref="NoteOnNull"/> does for the target of <paramref name="syntax"/>, whose <paramref name="left"/> value may be null.
    /// Only <c>=</c> can assign it then: <c>x!!</c> is no target, and a check proves nothing about one.
    /// </summary>
    private DiagnosticNote NoteOnNullTarget(AssignmentStatement syntax, BinaryOperatorKind kind, BoundExpression left, string type, BoundExpression right)
    {
        var (present, value) = (OperatorTable.WithoutNull(left), TextOf(syntax.Value));
        if (!BindsAsTightAsCall(syntax.Value))
            value = $"({value})";

        var result = OperatorTable.ApplyBinary(syntax, kind, present, right).Expression;
        if (result is null)
            (result, value) = (OperatorTable.ApplyBinary(syntax, kind, present, OperatorTable.WithoutNull(right)).Expression, $"{value}!!");
        var fits = result is not null && IsImplicitConversion(result.Type, left.Type);
        return NoteOnNullTarget(syntax.Target, type, fits && !IsOnSeveralLines(syntax.Value) ? $"{BinaryOperatorTable.ByKind[kind].Spelling} {value}" : null, "instead");
    }

    /// <summary>
    /// Gets the note for the operand of <paramref name="syntax"/>, a <c>++</c> or <c>--</c>, of the nullable type <paramref name="type"/>.
    /// Where the value of that is used, only an assignment before or after it can replace it.
    /// </summary>
    private DiagnosticNote NoteOnNullTarget(UnaryExpression syntax, TypeSymbol type, ExpressionUse use, BindingContext context)
        => use.IsValueUsed && !context.CanDeclareLocal ? new(syntax.Operand.Span, $"'{type.Name}' may be null")
            : NoteOnNullTarget(syntax.Operand, type.Name, type.NonNullable.IsNarrowInteger ? null : $"{OperatorOfIncrement(syntax)} 1",
                use.IsValueUsed ? "in a statement of its own" : "instead");

    /// <summary>
    /// Gets the note for <paramref name="target"/>, with an example that applies <paramref name="operation"/>, an operator and its right
    /// operand, unless there is none, or the target has an effect that would happen twice. It ends in <paramref name="place"/>.
    /// </summary>
    private DiagnosticNote NoteOnNullTarget(Expression target, string type, string? operation, string place)
    {
        var text = TextOf(target);
        var example = operation is null || !CanRepeat(target) ? "" : $", as in '{text} = {text}!! {operation}'";
        return new(target.Span, $"'{type}' may be null; use '=' with '??' or '!!' {place}{example}");
    }

    private bool IsOnSeveralLines(Expression syntax) => _source.GetText(syntax.Span).AsSpan().ContainsAny('\r', '\n');

    /// <summary>
    /// Gets a note at <paramref name="value"/>, which is used as a <c>Bool</c>, if it <see cref="IsUsedAsNullTest"/>: how to test that
    /// there is a value, or that there is none if it <paramref name="isTestForNull"/>. One of several lines is too long to show.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNullTest(BoundExpression value, bool isTestForNull = false)
        => IsUsedAsNullTest(value) ? NotesOnNullTest((Expression)value.Syntax!, isTestForNull) : [];

    /// <summary>
    /// Gets the note of <see cref="NotesOnNullTest(BoundExpression, bool)"/> at <paramref name="tested"/>, a value that is meant to be tested.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNullTest(Expression tested, bool isTestForNull)
    {
        tested = WithoutParentheses(tested);
        if (IsOnSeveralLines(tested))
            return [];

        var text = tested is TernaryExpression or IfExpression or WhenExpression or TryExpression ? $"({TextOf(tested)})" : TextOf(tested);
        return [new(tested.Span, $"compare it with 'null', as in '{text} {(isTestForNull ? "==" : "!=")} null'")];
    }

    /// <summary>
    /// Gets whether <paramref name="syntax"/>, a member of <paramref name="receiver"/> used in <paramref name="scope"/>, is an
    /// <c>x.HasValue</c>, which tests a value of a value type for null in C#. It is no test if it is assigned, and may be none if the type
    /// has a member of that name itself.
    /// </summary>
    private bool IsHasValue(MemberAccessExpression syntax, BoundExpression receiver, Scope scope)
        => syntax.Name == "HasValue"
            && IsMissingInValueType(syntax, receiver, scope)
            && UseOf(syntax) is null or UseKind.Call;

    /// <summary>
    /// Gets whether <paramref name="receiver"/> may be null and is of a value type that has no member that <paramref name="syntax"/> can
    /// name in <paramref name="scope"/>, so that one of .NET's <c>Nullable&lt;T&gt;</c> may be meant.
    /// </summary>
    private bool IsMissingInValueType(MemberAccessExpression syntax, BoundExpression receiver, Scope scope)
        => receiver.Type is NullableTypeSymbol { IsValueType: true, UnderlyingType: var type } && !HasMemberOfObject(NamedTypeOf(type), syntax.Name, scope);

    /// <summary>
    /// Adds a note to the first error after <paramref name="count"/> diagnostics if <paramref name="syntax"/>, a member of
    /// <paramref name="receiver"/>, is an <c>x.Value</c>, which gets the value of a <c>T?</c> of a value type in C#: that <c>x!!</c> does.
    /// After a check for null, <c>x</c> alone does. To assign <c>x.Value</c> is to assign <c>x</c>. There is no note where neither can take
    /// its place, because the program changes <c>x.Value</c> in another way, or a part of it.
    /// </summary>
    private void NoteValueOfNullable(int count, MemberAccessExpression syntax, BoundExpression receiver, BindingContext context)
    {
        var isChecked = receiver.Type is not NullableTypeSymbol;
        if (syntax.Name != "Value" || !IsMissingInValueType(syntax, WithoutSmartCast(receiver), context.Scope) || IsOnSeveralLines(syntax.Target)
            || !IsReportedAsMissing(syntax, count))
        {
            return;
        }

        if (UseOf(syntax) == UseKind.Assignment)
        {
            if (WithoutReports(() => BindAssignmentTarget(syntax.Target, syntax.Span, context, isRead: false) is not null))
                _diagnostics.AddNoteToErrorAfter(count, new(syntax.Target.Span, $"assign to '{TextOf(syntax.Target)}' itself"));
            return;
        }

        // The closest part of what is assigned, passed with '&' or called that is a member or an element of the value.
        Expression? around = null;
        var part = PartUsed(_use);
        while (part != syntax && part is MemberAccessExpression or IndexExpression)
        {
            around = part;
            part = ValueBefore(part is MemberAccessExpression { Target: var target } ? target : ((IndexExpression)part).Target);
        }

        var value = isChecked ? receiver : new BoundNotNullExpression(syntax.Target, receiver);
        if (part != syntax || around is MemberAccessExpression member && Fits(value => CanUseMember(member, value, _use, isCopy: !isChecked, context), value))
        {
            _diagnostics.AddNoteToErrorAfter(count, new(syntax.Target.Span,
                isChecked ? $"use '{TextOf(syntax.Target)}' itself" : $"use '!!' to get the value, as in '{TextOf(syntax.Target)}!!'"));
        }
    }

    /// <summary>
    /// Adds a note to the first error after <paramref name="count"/> diagnostics if <paramref name="syntax"/>, a call of
    /// <paramref name="callee"/>, a member of <paramref name="receiver"/>, is an <c>x.GetValueOrDefault(y)</c>, as a <c>T?</c> of a value type
    /// has in C#: <c>x ?? y</c> does the same.
    /// </summary>
    private void NoteDefaultOfNullable(int count, CallExpression syntax, MemberAccessExpression callee, BoundExpression receiver, BindingContext context)
    {
        if (callee.Name != "GetValueOrDefault" || syntax.Arguments.Count > 1 || !IsMissingInValueType(callee, receiver, context.Scope) || IsOnSeveralLines(syntax)
            || !IsReportedAsMissing(callee, count))
        {
            return;
        }

        var type = receiver.Type.NonNullable;
        var other = DefaultOf(type);
        if (syntax.Arguments is [{ Ampersand: null, Expression: var argument }])
        {
            // Nothing else binds the arguments of a method that does not exist, so another value would leave traces.
            var isLiteral = argument is LiteralExpression or UnaryExpression { Kind: UnaryOperatorKind.Minus, Operand: LiteralExpression };
            other = isLiteral && CanConvert(BindNameQuietly(argument, context), type) ? TextOf(argument) : null;
        }

        if (other is null)
            return;

        var example = $"{TextOf(callee.Target)} ?? {other}";
        _diagnostics.AddNoteToErrorAfter(count, new(callee.Target.Span, $"use '{(OperatorAround(syntax) is null ? example : $"({example})")}'"));
    }

    /// <summary>
    /// Records that the type of <paramref name="variable"/> is inferred from <paramref name="initializer"/>.
    /// </summary>
    private void RecordInferred(ValueSymbol variable, BoundExpression initializer)
    {
        List<(TypeSymbol Type, TextSpan? Operator)> results = [.. EndsOf(initializer)];
        if (results.TrueForAll(static result => result.Operator is not null || result.Type is not NullableTypeSymbol))
            _initialNullOperators[variable] = [.. results.Select(static result => result.Operator).OfType<TextSpan>()];

        IEnumerable<(TypeSymbol, TextSpan?)> EndsOf(BoundExpression value) => WithoutConversion(value) switch
        {
            BoundBlockExpression block => block.Value is { } last ? EndsOf(last) : [],
            BoundIfExpression or BoundWhenExpression or BoundTryExpression => BranchesOf(value).SelectMany(EndsOf),
            var end => [(end.Type, end.Syntax is Expression syntax ? OperatorAtEndOf(syntax) : null)],
        };

        static TextSpan? OperatorAtEndOf(Expression syntax) => WithoutParentheses(syntax) switch
        {
            BinaryExpression { Operator: { Kind: BinaryOperatorKind.NullCoalescing, Span: var span } } => span,
            CallExpression { Callee: MemberAccessExpression { IsSafeNavigation: true, OperatorToken.Span: var span } } => span,
            MemberAccessExpression { IsSafeNavigation: true, OperatorToken.Span: var span } => span,
            IndexExpression { IsSafeNavigation: true, OpenBracket.Span: var span } => span,
            _ => null,
        };
    }

    /// <summary>
    /// Records that a value that may be null is assigned to <paramref name="target"/>, which takes one.
    /// </summary>
    private void RecordNullableAssigned(AssignmentTarget target)
    {
        ValueSymbol? variable = target switch
        {
            VariableTarget { Variable: var local } => local,
            MemberTarget { Member: BackingFieldSymbol { Property: var property } } => property,
            MemberTarget { Member: var member } => member,
            _ => null,
        };
        if (variable is not null && _initialNullOperators.TryGetValue(variable, out var operators))
            _operatorsMeantForNull.Add(operators);
    }

    /// <summary>
    /// Changes each warning that an operator is not needed on a value that is never null, but gives a <c>var</c> the nullable type that a
    /// later assignment needs: without the operator, that would be an error. One in a branch does not if another branch may be null.
    /// </summary>
    private void RephraseOperatorsMeantForNull()
    {
        var unneeded = _programDiagnostics.Where(static warning => warning.Descriptor == DiagnosticDescriptors.Binder.UnneededNullOperator).ToLookup(static warning => warning.Span);
        var warnings = _operatorsMeantForNull.Where(operators => operators.All(unneeded.Contains)).SelectMany(static operators => operators)
            .SelectMany(@operator => unneeded[@operator]).ToHashSet();
        _programDiagnostics.Remove(warnings);
        foreach (var warning in warnings)
            _programDiagnostics.Add(warning.WithArgument(1, "only makes the type nullable"));
    }

    /// <summary>
    /// Gets whether <paramref name="value"/>, which is used as a <c>Bool</c>, is meant as a test for null: it may be null, and is no
    /// <c>Bool</c> if it is not, also not by an <see cref="UnusedTest"/>. One whose type is not known has been tested before.
    /// </summary>
    private bool IsUsedAsNullTest(BoundExpression value)
        => value.Type is NullableTypeSymbol && value.Type != TypeSymbol.Null && !_unknownReads.Contains(value)
            && AsEachType(AsIfSmartCast(value)).All(static typed => typed.Type.NonNullable != TypeSymbol.Bool);

    /// <summary>
    /// Gets a note for each of the <see cref="ResultsOf"/> <paramref name="value"/> that names the .NET member that the result comes from,
    /// directly or through a <c>let</c>, if it may be null only because the member says nothing about that (rule 7.16).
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

    /// <summary>
    /// Gets the type that <paramref name="type"/>, one of a .NET member without annotations, would be if the member said that nothing
    /// is null: a reference type without <c>?</c>, also for the elements of an array.
    /// </summary>
    private static TypeSymbol WithoutNulls(TypeSymbol type) => type.DotNetType is ArrayTypeSymbol array ? array.WithoutNullability : type.DotNetType;

    private static DiagnosticNote NoteOnUnannotated(SyntaxNode syntax, string member) => new(syntax.Span, $"the .NET member '{member}' says nothing about null");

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
    /// that only a nullable type can hold it (rule 5.5), unless the type has no nullable one (rule 3.7.1).
    /// </summary>
    private BoundExpression BindNullConversion(BoundExpression @null, TypeSymbol targetType)
    {
        if (targetType is NullableTypeSymbol)
            return @null is BoundTypedConstantExpression literal
                ? new BoundTypedConstantExpression(literal.Syntax, value: null, targetType)
                : new BoundConversionExpression(@null, targetType);

        _diagnostics.Report(DiagnosticDescriptors.Binder.NullToNonNullable, @null.Syntax!.Span, targetType.Name,
            targetType.HasValue ? "; only a nullable type can hold it" : "");
        return new BoundErrorExpression(@null.Syntax);
    }

    /// <summary>
    /// Binds <c>a!!</c>, which has the type of <c>a</c> without its <c>?</c> (rule 7.8), or reports that <c>a</c> has no value or type.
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
    /// <paramref name="type"/> if that is never null (rule 7.11.1).
    /// </summary>
    private void CheckNullOperator(TypeSymbol type, string @operator, TextSpan span)
    {
        if (type is not NullableTypeSymbol)
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnneededNullOperator, span, @operator, "is not needed", type.Name);
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> needs no check for null: it is <c>self</c> or of a value type, or a test has ruled null
    /// out. Any other value whose type is not nullable can still be null in a few cases (section 7.1).
    /// </summary>
    private static bool IsCertainlyNotNull(BoundExpression value)
        => value.Type is not NullableTypeSymbol && (value.Type.IsValueType || value is BoundSelfExpression or BoundCastExpression { Kind: CastKind.Known });

    /// <summary>
    /// Converts <paramref name="value"/> to a nullable type if it has none, so that the operators for null take it and keep
    /// their meaning (rule 7.11.1).
    /// </summary>
    private static BoundExpression AsNullable(BoundExpression value)
        => value.Type is NullableTypeSymbol ? value : new BoundConversionExpression(value, MadeNullable(value.Type));

    /// <summary>
    /// Returns <paramref name="value"/>, which the operator <paramref name="kind"/> compares with <c>null</c>, as one of a nullable type,
    /// and warns that the result is always the same if it has none (rule 7.11.1). A value that the operator cannot compare, or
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
    /// <c>null</c> a type where this is asked (rule 5.5).
    /// </summary>
    private bool CheckHasOwnType(BoundExpression value)
    {
        if (value.Type != TypeSymbol.Null)
            return CheckHasValue(value);

        _diagnostics.Report(DiagnosticDescriptors.Binder.NullWithoutType, value.Syntax!.Span);
        return false;
    }

    /// <summary>
    /// Binds <paramref name="syntax"/>, a statement or a branch of one, whose value is discarded, and reports a <c>null</c>, which
    /// nothing gives a type there (rule 6.1), unless the statement has another error.
    /// </summary>
    private BoundExpression BindDiscarded(Expression syntax, BindingContext context)
    {
        var count = _diagnostics.Count;
        var value = BindExpression(syntax, context, ExpressionUse.Discarded);
        if (value.Type == TypeSymbol.Null && !_diagnostics.HasErrorsAfter(count) && !_statementsWithoutBraces.Contains(syntax))
            _ = CheckHasOwnType(value);
        return value;
    }

    /// <summary>
    /// Checks that a type can be inferred from <paramref name="value"/>, which gives <paramref name="name"/> its type, or
    /// reports to <paramref name="diagnostics"/> that <c>null</c> says nothing about it (rule 5.5).
    /// </summary>
    private static bool CheckCanInferFrom(BoundExpression value, string name, DiagnosticBag diagnostics)
    {
        if (value.Type != TypeSymbol.Null)
            return true;

        diagnostics.Report(DiagnosticDescriptors.Binder.TypeInferredFromNull, value.Syntax!.Span, name);
        return false;
    }

    /// <summary>
    /// Checks that <paramref name="syntax"/>, a member of <paramref name="receiver"/>, can be used, or reports that the receiver has no value
    /// or may be null (rule 7.3.1).
    /// </summary>
    private bool CheckCanUseMember(BoundExpression receiver, MemberAccessExpression syntax, BindingContext context)
    {
        if (!CheckHasOwnType(receiver))
            return false;
        if (receiver.Type is not NullableTypeSymbol)
            return true;

        var count = _diagnostics.Count;
        _diagnostics.Report(DiagnosticDescriptors.Binder.MemberOfNullable, syntax.MemberName.Span, NotesOnUnannotated(receiver), syntax.Name, receiver.Type.Name,
            WaysToUse(receiver, "?.", syntax, context));
        MarkCausedByNull(count, receiver);
        return false;
    }

    /// <summary>
    /// Reports the error that <paramref name="use"/>, a member or element of <paramref name="receiver"/>, would have on a value that is not
    /// null, if the receiver may be null and the member itself is the reason (rule 7.3.1), or a struct in the receiver that the use would
    /// change in place (rule 4.4). Neither <c>?</c> nor <c>!!</c> nor a check for null helps then.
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

        var diagnostics = _diagnostics;
        var trial = new DiagnosticBag();
        (_diagnostics, _trialDepth) = (trial, _trialDepth + 1);
        check(PresentOf(receiver, target));
        (_diagnostics, _trialDepth) = (diagnostics, _trialDepth - 1);

        // An error that is further right, such as one about a member of the member, is another question.
        if (trial.FirstOrDefault(error => error.Severity == DiagnosticSeverity.Error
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
    /// operand (rule 5.5.3.2), which is left to the operator table.
    /// </summary>
    private bool CheckNullableOperands(BinaryOperatorKind kind, TextSpan operatorSpan, BoundExpression left, BoundExpression right)
    {
        if (left.Type is not NullableTypeSymbol && right.Type is not NullableTypeSymbol)
            return true;

        if (IsEquality(kind))
            return left.Type != TypeSymbol.Null || right.Type != TypeSymbol.Null || CheckHasOwnType(left);

        return kind == BinaryOperatorKind.Add && left.Type == TypeSymbol.String ? CheckHasValue(right) : CheckHasOwnType(left) && CheckHasOwnType(right);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> is a subtype of <paramref name="supertype"/>, where <c>T</c> is one of <c>T?</c> if
    /// it is a reference type (rule 4.9.1).
    /// </summary>
    private bool IsSubtypeWithNull(TypeSymbol type, TypeSymbol supertype)
        => (type is not NullableTypeSymbol || supertype is NullableTypeSymbol)
            && (type.DotNetType == supertype.DotNetType || _core.IsSubtype(type.DotNetType, supertype.DotNetType));

    /// <summary>
    /// Gets the types of <paramref name="member"/> and of <paramref name="implemented"/>, one of an interface that it may
    /// implement, to compare them by. What a .NET member says about null is left out: <see cref="CanImplement(ValueSymbol, ValueSymbol)"/>
    /// checks whether it may give null where none is allowed. So is what a member of Silk and a .NET interface member say, unless
    /// only the first may be null. With a setter, one that says less could be assigned null.
    /// </summary>
    private static (TypeSymbol Actual, TypeSymbol Expected) TypesToFit(ValueSymbol member, ValueSymbol implemented)
    {
        var (actual, expected) = (TypeOf(member), TypeOf(implemented));
        var leavesOutNull = IsDotNet(member) ? IsDotNet(implemented) || !HasSetter(implemented)
            : IsDotNet(implemented) && !HasSetter(implemented) && (actual is not NullableTypeSymbol || expected is NullableTypeSymbol);
        return leavesOutNull ? DotNetTypesOf(member, implemented) : (actual, expected);
    }

    /// <summary>
    /// Gets the types that .NET has for those of <paramref name="member"/> and of <paramref name="implemented"/>, one of an interface.
    /// <c>Nothing</c> counts only as itself (rule 3.4.2), except where a .NET class has the interface already: for .NET, it is only
    /// an attribute on <c>void</c>.
    /// </summary>
    private static (TypeSymbol Actual, TypeSymbol Expected) DotNetTypesOf(ValueSymbol member, ValueSymbol implemented)
    {
        var (actual, expected) = (TypeOf(member), TypeOf(implemented));
        return (actual == TypeSymbol.Nothing || expected == TypeSymbol.Nothing)
                && !(member.ContainingType is MetadataTypeSymbol type && implemented.ContainingType is MetadataTypeSymbol @interface && type.Supertypes.Types.Contains(@interface))
            ? (actual, expected)
            : (actual.DotNetType, expected.DotNetType);
    }

    /// <summary>
    /// Finds the method that .NET runs for a call with the signature of <paramref name="inherited"/> on an object of
    /// <paramref name="type"/>, which has that from its .NET base class. What this one says about null decides whether
    /// <paramref name="inherited"/> can implement a member of an interface: the closest method of Silk with the .NET parameters, or
    /// the closest one that overrides <paramref name="inherited"/> or hides it with the same signature.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="inherited">The method or accessor.</param>
    /// <param name="member">The method or accessor of an interface, which has the .NET parameters of <paramref name="inherited"/>.</param>
    private FunctionSymbol FindRunningFor(DeclaredTypeSymbol type, MetadataMethod inherited, FunctionSymbol member)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass })
            return inherited;

        for (var current = type; current is not null; current = BaseClassOf(current))
        {
            if (FunctionsNamed(current, member.Name).FirstOrDefault(IsLike) is { } own)
                return own;
        }

        return baseClass.LookupLevels.Types.SelectMany(static level => level)
            .SelectMany(static declaring => declaring.Methods)
            .FirstOrDefault(own => own == inherited
                || own is { IsStatic: false, IsLeftOut: false } && own.Name == member.Name && IsLike(own)
                    && (own.DeclaringType.Assembly.IsSilk || own.ReturnType.DotNetType == inherited.ReturnType.DotNetType || baseClass.RunTheSame(inherited, own)))
            ?? inherited;

        bool IsLike(FunctionSymbol own)
            => own.Visibility == Visibility.Public && IsAccessor(own) == IsAccessor(member) && HaveSameDotNetParameters(own, member, baseClass);
    }

    /// <summary>
    /// Finds the method that <see cref="FindRunningFor"/> does for <paramref name="inherited"/>, if it takes null in other parameters
    /// than <paramref name="member"/>, a method or accessor of an interface, so that neither implements that (rule 4.9.1). Where both
    /// are from another language, <paramref name="inherited"/> implements it all the same (rule 4.10.3). But if a member of Silk
    /// overrides one of the two, null must not reach a method that takes none.
    /// </summary>
    /// <returns>The method, or <see langword="null"/> if it fits.</returns>
    private FunctionSymbol? FindUnlikeFor(DeclaredTypeSymbol type, MetadataMethod inherited, FunctionSymbol member)
    {
        var running = FindRunningFor(type, inherited, member);
        var fits = !IsOfOtherLanguage(member) || member is not MetadataMethod slot ? TakesSameNulls(running, member)
            : !RefusesNull(running, slot) || IsOfOtherLanguage(running) && !IsOverriddenInSilk(type, slot);
        return fits ? null : running;
    }

    /// <summary>
    /// Gets whether <paramref name="own"/> takes no null where <paramref name="implemented"/>, a method or accessor of an interface
    /// with as many parameters, does.
    /// </summary>
    private static bool RefusesNull(FunctionSymbol own, MetadataMethod implemented)
    {
        // No property of Silk can say that only its setter takes null, as [AllowNull] does.
        var isSetter = IsAccessor(implemented) && implemented.Parameters.Count > 0;
        return (!isSetter || implemented.DeclaringType.FindPropertyWith(implemented) is { Type: NullableTypeSymbol }) && TakesMoreNulls(implemented, own);
    }

    /// <summary>
    /// Gets whether <paramref name="own"/> may return null where <paramref name="implemented"/>, a method or accessor of an interface,
    /// never does.
    /// </summary>
    private static bool MayReturnNullUnlike(FunctionSymbol own, MetadataMethod implemented)
        => own.ReturnType is NullableTypeSymbol { IsValueType: false } && implemented.IsNeverNull;

    /// <summary>
    /// Gets what a message says about <paramref name="own"/>, which says something else about null than <paramref name="implemented"/>.
    /// </summary>
    private static string DescribeUnlike(FunctionSymbol own, MetadataMethod implemented, TypeNames names)
    {
        var name = IsAccessor(own) ? $"{names.Of(own.ContainingType!)}.{own.Name[4..]}" : SignatureWithNames(own, names);
        string[] refused = [.. own.Parameters.Zip(implemented.Parameters)
            .Where(static pair => pair.First.Type is not NullableTypeSymbol && pair.Second.Type is NullableTypeSymbol)
            .Select(static pair => $"'{pair.First.Name}'")];
        return refused is [] ? $"'{name}' may {(IsAccessor(own) ? "be" : "return")} null"
            : $"'{name}' takes no null{(IsAccessor(own) ? "" : $" for {string.Join(" and ", refused)}")}";
    }

    /// <summary>
    /// Reports each member of <paramref name="type"/> that is the first of Silk to override one with which a class of another
    /// language implements a member of its own interface, and that takes no null where that member does, or may return null where it
    /// never does: null would come through the interface (rule 4.10.3). An explicit implementation prevents that. So does an override
    /// of the member in an interface of Silk that the type has, which is either its default or missing.
    /// </summary>
    private void CheckOverridesUnlikeInterfaces(DeclaredTypeSymbol type)
    {
        foreach (var (member, reported, note) in type is ClassSymbol @class ? OverridesUnlikeInterfacesOf(@class) : [])
            ReportNotImplemented(type, [member], reported, [new DiagnosticNote(reported, note)], toList: null, implementing: []);
    }

    /// <summary>
    /// Gets whether <see cref="CheckOverridesUnlikeInterfaces"/> reports <paramref name="member"/>, one of an interface, at a base class
    /// of <paramref name="type"/>, so that the type is not reported for it again.
    /// </summary>
    private bool IsReportedForNullInBaseClass(DeclaredTypeSymbol type, ValueSymbol member)
        => BaseClassOf(type) is { } baseClass
            && (OverridesUnlikeInterfacesOf(baseClass).Exists(found => found.Member == member) || IsReportedForNullInBaseClass(baseClass, member));

    private List<(ValueSymbol Member, TextSpan Reported, string Note)> OverridesUnlikeInterfacesOf(ClassSymbol type)
    {
        if (!_overridesUnlikeInterfaces.TryGetValue(type, out var found))
            _overridesUnlikeInterfaces.Add(type, found = [.. FindOverridesUnlikeInterfaces(type)]);
        return found;
    }

    private IEnumerable<(ValueSymbol Member, TextSpan Reported, string Note)> FindOverridesUnlikeInterfaces(ClassSymbol type)
    {
        if (type is not { DotNetBaseClass: { ClosestOutsideSilk: { } settling } baseClass })
            yield break;

        HashSet<ValueSymbol> reported = [];
        foreach (var own in type.Methods.Concat<ValueSymbol>(type.Properties).Where(static own => own is MethodSymbol { IsVirtual: true } or PropertySymbol { Overridden: not null }).SelectMany(WithTypeInferred))
        {
            // No program could override the method if it cannot name the interface, and the other language broke its own promise.
            foreach (var slot in settling.Supertypes.Types.Where(supertype => supertype.IsInterface && type.CanUse(supertype)).SelectMany(SlotsOf))
            {
                var implements = own.Overridden is MetadataMethod overridden && IsOfOtherLanguage(overridden) && settling.Runs(overridden, slot);
                if (slot.Parameters.Count == own.Parameters.Count
                    && (RefusesNull(own, slot) || MayReturnNullUnlike(own, slot))
                    && (implements || IsMatchedAgain(own, slot))
                    // The default of an interface of Silk comes before a public method of the C# class, but not before an explicit one.
                    && !IsReplacedInSilk(type, settling, slot)
                    && FindNamedMember(slot.DeclaringType, slot) is { } member
                    && !MayMeanFailedMember(type, member.Name)
                    && !IsImplementedExplicitly(slot)
                    && !IsReportedForNullInBaseClass(type, member)
                    && AdviceToImplementExplicitly(type, member, "the member", ParametersOrTypeInCode(member, type)) is { } advice
                    && reported.Add(member))
                {
                    var names = new TypeNames([type, settling, slot.DeclaringType, .. TypesIn(own), .. TypesIn(slot)]);
                    var implementing = implements ? $"'{names.Of(settling)}' implements '{names.Of(slot.DeclaringType)}' with '{member.Name}', but " : "";
                    var span = DeclaredAtOf(own is AccessorSymbol { Property: var property } ? property : own)!.Value;
                    yield return (member, span, $"{implementing}{DescribeUnlike(own, slot, names)}; {advice}");
                }
            }
        }

        // .NET takes the method of a class that lists the interface again, also if a base class implements the member explicitly.
        bool IsMatchedAgain(FunctionSymbol own, MetadataMethod slot)
            => settling.Implements(slot)
                && type.ReimplementedInterfaces.Contains(slot.DeclaringType)
                && own.Name == slot.Name
                && HasRuntimeSignatureOf(own, slot);

        static IEnumerable<FunctionSymbol> WithTypeInferred(ValueSymbol own)
        {
            _ = TypeOf(own);
            return MethodsOf(own);
        }

        bool IsImplementedExplicitly(MetadataMethod slot)
        {
            for (var current = type; current is not null; current = BaseClassOf(current))
            {
                if (current.ExplicitMembers.SelectMany(MethodsOf).Any(own => own.ExplicitlyImplemented.Contains(slot)))
                    return true;
            }

            return baseClass.LookupLevels.Types.SelectMany(static level => level).Any(declaring => declaring.Assembly.IsSilk && declaring.FindBodyOf(slot) is not null);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="dotNet"/>, a class that <paramref name="type"/> extends, runs a public method for
    /// <paramref name="slot"/> that takes no null where that does, and an interface of Silk that the type has overrides that. The member
    /// of Silk is then left to its default or to the type (rule 4.10.3).
    /// </summary>
    private static bool IsReplacedInSilk(DeclaredTypeSymbol type, MetadataTypeSymbol dotNet, MetadataMethod slot)
        => IsOverriddenInSilk(type, slot) && dotNet.FindPublicRunFor(slot) is { } run && RefusesNull(run, slot);

    /// <summary>
    /// Gets whether <paramref name="dotNet"/>, a class of another language that <paramref name="type"/> extends, implements
    /// <paramref name="member"/>, one of its own interface, with one that may be null although <paramref name="member"/> never is, and an
    /// interface of Silk overrides that, so that the type must implement it (rule 4.10.3). A method that takes no null is left to the
    /// default instead, and an override of Silk that may be null is reported itself.
    /// </summary>
    private bool MayBeNullBesideExplicitOverride(DeclaredTypeSymbol type, MetadataTypeSymbol dotNet, ValueSymbol member)
        => IsOfOtherLanguage(member)
            && SlotsOf(member).OfType<MetadataMethod>().Any(slot => dotNet.Implements(slot)
                && FindOverridingInSilk(type, slot) is { } overriding
                && DiffersInNull(type, slot, overriding, slot.IsNeverNull)
                && !IsReplacedInSilk(type, dotNet, slot))
            && MembersLike(type, member).FirstOrDefault()?.ContainingType != type
            && !IsReportedForNullInBaseClass(type, member);

    /// <summary>
    /// Gets whether an interface of Silk that <paramref name="type"/> has overrides <paramref name="slot"/>, a method or accessor of a
    /// .NET one. What implements that is a member of Silk then.
    /// </summary>
    private static bool IsOverriddenInSilk(DeclaredTypeSymbol type, MetadataMethod slot) => FindOverridingInSilk(type, slot) is not null;

    /// <summary>
    /// Finds the first interface of Silk among those of <paramref name="type"/> that overrides <paramref name="slot"/>, a method or
    /// accessor of a .NET one, or returns <see langword="null"/> if there is none.
    /// </summary>
    private static NamedTypeSymbol? FindOverridingInSilk(NamedTypeSymbol type, MetadataMethod slot)
        => type.AllInterfaces.FirstOrDefault(@interface => @interface is InterfaceSymbol declared
            ? declared.Methods.Concat<ValueSymbol>(declared.Properties).Concat(declared.ExplicitMembers).SelectMany(MethodsOf).Any(own => own.CalledThrough.Contains(slot) || own.ExplicitlyImplemented.Contains(slot))
            : @interface is MetadataTypeSymbol { Assembly.IsSilk: true } dotNet && dotNet.ExplicitImplementations.Any(own => own.Overridden == slot));

    /// <summary>
    /// Finds the defaults that <paramref name="type"/> has beside a method of a class that .NET would take for an implementation of
    /// them, although a reference type is nullable in only one of the two (rule 4.9.1). A bridge keeps the default.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesPastMethodsLikeDefaults(
        DeclaredTypeSymbol type, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
        => DefaultsLikeMethods(type).Where(static found => found.Body is not null).Select(found => (found.Slot, CalledIn((ClassSymbol)type, found.Body!, forwarders)));

    /// <summary>
    /// Reports the defaults that <see cref="BridgesPastMethodsLikeDefaults"/> would keep in <paramref name="type"/>, if no bridge
    /// can call their bodies.
    /// </summary>
    private void CheckMethodsLikeDefaults(DeclaredTypeSymbol type)
    {
        foreach (var (slot, method, body) in DefaultsLikeMethods(type))
        {
            if (body is not null)
                continue;

            var names = new TypeNames([type, slot.ContainingType!, method.ContainingType!]);
            var name = $"{names.Of(slot.ContainingType!)}.{slot.Name}";
            var advice = AdviceToImplementExplicitly(type, slot, "it") is { } way ? $"; {way}" : "";
            ReportUndeclarableMember(
                type,
                slot.ContainingType!,
                slot.Name,
                $".NET would then run '{names.Of(method.ContainingType!)}.{method.Name}' for '{name}', which differs in what is nullable{advice}",
                SpanOfListed(type, slot.ContainingType!));
        }
    }

    /// <summary>
    /// Finds the methods of interfaces that <paramref name="type"/> inherits with a default and that .NET would match with a method
    /// of a class, the closest one, only because it does not see that a reference type is nullable in one of the two. A base class
    /// that has the interface has been looked at itself. A struct inherits no such method, and an own one is an error.
    /// </summary>
    /// <returns>Each with the method of the class, and what a bridge calls, or <see langword="null"/> if none can.</returns>
    private IEnumerable<(FunctionSymbol Slot, FunctionSymbol Method, FunctionSymbol? Body)> DefaultsLikeMethods(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol @class)
            yield break;

        HashSet<NamedTypeSymbol> matched = [.. type.ReimplementedInterfaces];
        foreach (var (slot, @default) in DefaultsWhere(@class, slot => matched.Contains(slot.ContainingType!)))
        {
            if (FindMethodLike(slot) is { } method)
                yield return (slot, method, @default.Body);
        }

        FunctionSymbol? FindMethodLike(FunctionSymbol slot)
        {
            // What the class of C# runs for its own interface can also be hidden, or not virtual.
            if (slot is MetadataMethod { IsSpecialName: false } ofDotNet && @class.DotNetBaseClass is { } dotNet && IsReplacedInSilk(type, dotNet, ofDotNet))
                return dotNet.FindPublicRunFor(ofDotNet);

            return !IsAccessor(slot) && FunctionsLike(type, slot).FirstOrDefault(static own => own.IsVirtual) is { } own && !IsAccessor(own)
                && (DifferOnlyInNull(own, slot, type) || own is MetadataMethod inherited && FindUnlikeFor(type, inherited, slot) is not null) ? own : null;
        }
    }
}
