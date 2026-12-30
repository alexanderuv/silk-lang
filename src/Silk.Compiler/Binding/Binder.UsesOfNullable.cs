using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Whether a use of a value that may be null would be valid if it were not, so that an error is about null only where that is the reason.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Adds to the first error after <paramref name="count"/> diagnostics, that none of <paramref name="candidates"/> accepts
    /// <paramref name="bound"/>, a note at each argument that would only have to be not null for one to accept them.
    /// </summary>
    private void NoteNullArguments(int count, SeparatedList<Argument> arguments, List<BoundExpression> bound, Candidates candidates, BindingContext context)
    {
        // Nobody reads the notes of a trial, and to find them takes more trials, which would multiply with each one around them.
        if (_body.IsTrial)
            return;

        var given = BindInOrder(arguments, context, (argument, i, afterOthers)
            => IsFlexible(argument) ? ArgumentInTrial(argument, keepsOperands: false, afterOthers) : SettledArgument(argument, bound[i]));
        foreach (var note in NotesOnUnannotated(candidates, given))
            _diagnostics.AddNoteToErrorAfter(count, note);

        // Branches that do not unify have an error of their own here, which may only follow from this one, so this one does not wait for it.
        if (given.Exists(static argument => argument.IsUntyped && !EndsInImplicitMember(argument.Syntax.Expression)))
            return;

        // The variable after a '&' can only be used as it is.
        List<int> nullable = [.. Enumerable.Range(0, given.Count).Where(i => !given[i].IsReference && bound[i].Type is NullableTypeSymbol && bound[i].Type != TypeSymbol.Null)];
        var noted = nullable.FindAll(i => AcceptsWithoutNull([i]));

        // If no single one is enough, each of several that are needed has the note.
        if (noted.Count == 0 && AcceptsWithoutNull(nullable))
            noted = nullable.FindAll(i => !AcceptsWithoutNull(nullable.FindAll(other => other != i)));
        foreach (var note in noted.SelectMany(i => NotesOnNull((bound[i], bound[i].Type.Name))))
            _diagnostics.AddNoteToErrorAfter(count, note);

        bool AcceptsWithoutNull(List<int> checkedOnes)
            => ResolveOnEachType(candidates, [.. given.Select((argument, i) => checkedOnes.Contains(i) ? SettledArgument(argument.Syntax, new BoundNotNullExpression(bound[i].Syntax!, bound[i])) : argument)])
                is OverloadResolution.Chosen or OverloadResolution.Unknown or OverloadResolution.NoneFits { IsReportedAtArguments: true };
    }

    /// <summary>
    /// Gets a note at each of <paramref name="arguments"/> that comes from a .NET member without annotations, if one of
    /// <paramref name="candidates"/> would accept them if that member gave no null.
    /// </summary>
    private IEnumerable<DiagnosticNote> NotesOnUnannotated(Candidates candidates, List<CallArgument> arguments)
    {
        var fitting = FittingByLevel(candidates, ArgumentNames(arguments.Select(static argument => argument.Syntax))).SelectMany(static fits => fits).ToList();
        var positions = Enumerable.Range(0, arguments.Count);
        return positions
            .Where(position => fitting.Exists(fit => !Accepts(fit, arguments, position) && positions.All(i => Accepts(fit, arguments, i) || WouldAccept(fit, i))))
            .SelectMany(position => NotesOnUnannotated(arguments[position].Value));

        bool WouldAccept(Fit fit, int position)
        {
            var value = arguments[position].Value;
            if (!FitsByMarker(fit, arguments, position) || NotesOnUnannotated(value).IsEmpty)
                return false;

            var parameter = fit.ParameterFor(position);
            return AsEachType(value).Select(static typed => typed.Type.NonNullable.WithoutNulls)
                .Any(type => parameter.TakesVariable ? IsExactType(type, parameter.Type) : IsImplicitConversion(type, ArgumentType(fit.Function, parameter)));
        }
    }

    /// <summary>Gets how the member or element <paramref name="syntax"/> in <paramref name="context"/> is used, or <see langword="null"/> if it is read.</summary>
    private static UseKind? UseOf(Expression syntax, BindingContext context) => context.Use is { } use && use.Part == syntax ? use.Kind : null;

    /// <summary>
    /// Gets the value whose member or element is used after <paramref name="written"/>, without the parentheses and the <c>!!</c>, which
    /// leave a struct in it where it is.
    /// </summary>
    private static Expression ValueBefore(Expression written)
    {
        var part = WithoutParentheses(written);
        while (part is UnaryExpression { Kind: UnaryOperatorKind.NotNull, Operand: var asserted })
            part = WithoutParentheses(asserted);
        return part;
    }

    /// <summary>
    /// Gets whether <paramref name="syntax"/> would find its member in <paramref name="value"/>, and could use it as <paramref name="use"/>
    /// says. A member on the way that may be null counts as if it were not.
    /// </summary>
    /// <param name="syntax">The member.</param>
    /// <param name="value">What is before the dot.</param>
    /// <param name="use">The assignment, call or <c>&amp;</c> that the member is a part of, if any.</param>
    /// <param name="context">The context of the use.</param>
    /// <param name="hidden">What the name of the value hides, if anything.</param>
    private bool CanUseMember(MemberAccessExpression syntax, BoundExpression value, EnclosingUse? use, BindingContext context, HiddenMeaning? hidden = null)
    {
        // An assignment to an element changes a struct too.
        var used = use?.Part;
        var assignedElement = used as IndexExpression;
        var target = assignedElement is not null ? ValueBefore(assignedElement.Target) : used;
        Stack<MemberAccessExpression> members = [];
        for (var part = target; part is MemberAccessExpression member && part != syntax; part = ValueBefore(member.Target))
            members.Push(member);
        if ((members.TryPeek(out var next) ? ValueBefore(next.Target) : target) != syntax)
            (members, use, target) = ([], null, null);

        // Neither a safe call nor what is in parentheses is a variable.
        if (use is { Kind: UseKind.Reference, Syntax: not (MemberAccessExpression { IsSafeNavigation: false } or IndexExpression { IsSafeNavigation: false }) })
            return false;

        members.Push(syntax);
        foreach (var member in members)
        {
            value = PresentIn(value, member.Target);
            // Another error on the way is another question.
            if (value.Type is NullableTypeSymbol || value.Type == TypeSymbol.Error)
                return member != syntax;

            var isCalled = use is { Kind: UseKind.Call } && member == target;
            value = WithMember(value, member.Name, context.Scope, isCalled);
            if (isCalled)
            {
                var methods = _members.MethodsOf(NamedTypeOf(value.Type), member.Name, isStatic: false, context.Scope)
                    .SelectMany(static level => level)
                    .Where(method => !method.IsStatic && method.Obstacle is null && !IsHiddenFromCalls(method)
                        && (member.TypeArguments is null || method.Arity > 0))
                    .ToList();
                if (methods is [MetadataMethod first, ..]
                    && methods.TrueForAll(static method => method is MetadataMethod dotNet && dotNet.UsageNotices.Any(static notice => notice.Kind == UsageNoticeKind.ObsoleteAsError)))
                {
                    ReportUsageNotices(first, member.MemberName.Span);
                }

                return methods.Count > 0 && CanCallMeant(methods, (CallExpression)use!.Value.Syntax, member, value);
            }

            var type = TypeOfMembers(new ValueMeaning(value) { Hidden = member == syntax ? hidden : null });
            if (ResolveMemberOfType(member, type, value, context) is not { } meaning)
                return member != syntax && member != target;
            if (member == target && assignedElement is null)
            {
                // That a property is no variable is reported only once the parameter is known.
                if (use is { Kind: UseKind.Reference } && meaning is not ValueMemberMeaning { Member: MetadataField })
                {
                    if (meaning is MethodMeaning)
                        _ = ReadMemberAfterDot(member, meaning, context);
                    return false;
                }

                return BindMemberTarget(member, member.MemberName.Span, meaning, isRead: use is { Kind: UseKind.Update }, context) is not null;
            }

            value = ReadMemberAfterDot(member, meaning, context);
            if (member == target)
            {
                value = PresentIn(value, assignedElement!.Target);
                if (HasIndexer(value, context.Scope))
                    return HasIndexer(value, assignedElement, use!.Value.Kind, context);
            }
        }

        return value.Type != TypeSymbol.Error;

        // Gets whether the one of the methods that the call means can be called, as far as the number and names of the arguments tell. To bind
        // the arguments would leave traces of code that is not bound again. If only their types tell, one that can be called may be meant.
        // If none can, for different reasons, it is not known which one to report.
        bool CanCallMeant(List<FunctionSymbol> methods, CallExpression call, MemberAccessExpression called, BoundExpression owner)
        {
            if (FittingByArityAndNames([.. methods], ArgumentNames(call.Arguments)) is { Count: > 0 } fitting)
                methods = fitting.ConvertAll(static fit => fit.Function);

            var trials = methods.ConvertAll(method => _body.Try(() => CanCall(method, called, owner)));
            if (trials.Exists(static trial => trial.Value) || trials.SelectMany(static trial => trial.Diagnostics).DistinctBy(static reason => reason.Message).Count() > 1)
                return true;

            trials.ForEach(trial => _diagnostics.AddRange(trial.Diagnostics));
            return false;
        }

        // A method that would change a copy of a struct cannot be called, whether it is one of the struct or a default.
        bool CanCall(FunctionSymbol method, MemberAccessExpression called, BoundExpression owner)
        {
            var (name, receiver) = (called.MemberName.Span, OnObject(method, owner));
            return (!method.IsMutating || CheckCanChange(DiagnosticDescriptors.Binder.CannotCallMutatingMethod, name, called.Name, called, receiver, context))
                && CheckDefaultOnStruct(method, receiver, name, context);
        }

        BoundExpression PresentIn(BoundExpression part, Expression written) => part.Type is NullableTypeSymbol ? PresentOf(part, written) : part;
    }
}
