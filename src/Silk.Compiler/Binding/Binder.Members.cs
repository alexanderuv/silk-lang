using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.SimilarNameNotes;
using static Silk.Compiler.Binding.SmartCastValues;
using static Silk.Compiler.Binding.UnusableMembers;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// Members of types and values: reads of their properties, fields and constants, calls of
/// their methods and constructors, and why any other member cannot be used.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds a member used as a value: a property, field or constant. A type or a namespace is no value.
    /// </summary>
    private BoundExpression BindMemberAccessExpression(MemberAccessExpression syntax, BindingContext context)
    {
        switch (ResolveMember(syntax, memberName: null, context))
        {
            case null:
                return new BoundErrorExpression(syntax);
            case (NamedType or NamespaceMeaning) and var meaning:
                ReportNotAValue(meaning, syntax, context);
                return new BoundErrorExpression(syntax);
            case var member:
                return ReadMemberAfterDot(syntax, member, context);
        }
    }

    /// <summary>
    /// Reads <paramref name="member"/>, which <paramref name="syntax"/> was found to mean, or reports why it has no value.
    /// </summary>
    private BoundExpression ReadMemberAfterDot(MemberAccessExpression syntax, Meaning member, BindingContext context)
    {
        var receiver = member switch
        {
            ValueMemberMeaning read => read.Receiver,
            MethodMeaning method => method.Receiver,
            _ => null,
        };
        return UseName(syntax, receiver, context, () => BindMemberRead(syntax, syntax.MemberName.Span, member, context));
    }

    /// <summary>
    /// Reads the member that <paramref name="syntax"/>, which names it at <paramref name="name"/>, was
    /// found to mean, or reports why it has no value.
    /// </summary>
    private BoundExpression BindMemberRead(Expression syntax, TextSpan name, Meaning meaning, BindingContext context)
    {
        switch (meaning)
        {
            case ValueMemberMeaning { Member: PropertySymbol property, Receiver: var receiver }:
                return BindPropertyRead(syntax, property, receiver, context);
            case ValueMemberMeaning { Member: MetadataValueMember member, Receiver: var receiver }:
                if (!CheckCanRead(name, member, receiver, context))
                    return new BoundErrorExpression(syntax);

                ReportUsageNotices(member, name, isRead: true, isAssigned: false);
                return ReadMember(syntax, member, receiver);
            case MethodMeaning { Method: var method, Receiver: var owner }:
                _diagnostics.Report(DiagnosticDescriptors.Binder.FunctionUsedAsValue, name, method.DisplayName, method.IsMethod || owner is not null ? "method" : "function");
                return new BoundErrorExpression(syntax);
            default:
                throw new UnreachableException($"Unexpected meaning '{meaning}' of a member.");
        }
    }

    /// <summary>
    /// Checks that <paramref name="member"/> of <paramref name="receiver"/>, used at <paramref name="name"/>,
    /// can be read, or reports why not. The receiver of a static one is <see langword="null"/>.
    /// </summary>
    private bool CheckCanRead(TextSpan name, MetadataValueMember member, BoundExpression? receiver, BindingContext context)
    {
        if (!CheckAccessorOfSuper(name, member, receiver, static property => property.Getter))
            return false;

        var site = UseSite.Of(receiver, context.Scope);
        var reason = member switch
        {
            MetadataProperty { Getter: null } => "it has no getter",
            MetadataProperty property when !IsAccessorVisible(property.GetMethod, site)
                => $"its getter is {DescribeVisibility(property, static declared => (declared as MetadataProperty)?.Getter?.Visibility, site)}",
            _ => null,
        };
        if (reason is not null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotReadMember, name, member.DeclaringType.SilkName, member.MemberName, reason);
            return false;
        }

        if (member.GetMethod is not { Obstacle: { } obstacle, ContainingType: { } blocked })
            return true;

        ReportObstacle(name, blocked, member.MemberName, obstacle);
        return false;
    }

    /// <summary>
    /// Reports what <paramref name="member"/>, used at <paramref name="name"/>, and those of its
    /// accessors that are called tell a program that uses them.
    /// </summary>
    private void ReportUsageNotices(MetadataValueMember member, TextSpan name, bool isRead, bool isAssigned)
    {
        var property = member as MetadataProperty;
        var getter = isRead ? property?.Getter?.Method : null;
        var setter = isAssigned ? property?.Setter?.Method : null;
        ReportUsageNotices(member.UsageNotices.Union(getter?.UsageNotices ?? []).Union(setter?.UsageNotices ?? []), name, member.MemberName);
    }

    /// <summary>
    /// Reads <paramref name="member"/>, which can be read, of <paramref name="receiver"/>. A
    /// property is read by a call of its getter.
    /// </summary>
    private static BoundExpression ReadMember(SyntaxNode syntax, ValueMemberSymbol member, BoundExpression? receiver) => member switch
    {
        PropertySymbol property => new BoundCallExpression(syntax, property.Getter, [], receiver: receiver),
        IFieldSymbol field => new BoundFieldExpression(syntax, field, receiver),
        MetadataProperty { Getter.Method: { } getter } property => new BoundCallExpression(syntax, getter, [], receiver: receiver) { Property = property },
        _ => throw new UnreachableException($"'{member.Name}' cannot be read."),
    };

    /// <summary>
    /// Finds the member of <paramref name="type"/> that <paramref name="syntax"/>, which is not
    /// called, names: a property, field or constant, or the methods of the name. A type nested in
    /// <paramref name="type"/> is not looked for.
    /// </summary>
    /// <param name="syntax">The member and what is before its dot.</param>
    /// <param name="type">The type that is before the dot, or that the value there has.</param>
    /// <param name="receiver">The value before the dot, or <see langword="null"/> if it is the type.</param>
    /// <param name="context">The context of the member.</param>
    /// <returns>
    /// The member, or <see langword="null"/> after reporting that there is none, that no program
    /// can use it, or that it is static where one of a value is needed, or the other way around. Nothing is
    /// reported if one that is not known may be meant.
    /// </returns>
    private Meaning? ResolveMemberOfType(MemberExpression syntax, NamedType type, BoundExpression? receiver, BindingContext context)
    {
        var isStatic = receiver is null;
        if (isStatic && ReportTypeKeyword(syntax))
            return null;

        var name = syntax.MemberName.Span;
        _unknownMembers.AddUseOnSuper(type, syntax.Name, name);
        switch (UseMember(_members.LookUpMemberOfType(type, syntax.Name, isStatic, context.Scope), new MemberUse(type, syntax.Name, name, isStatic, context)))
        {
            case FunctionSymbol method:
                return new MethodMeaning(method, receiver);
            case ValueMemberSymbol member when syntax.TypeArguments is not null:
                _diagnostics.Report(DiagnosticDescriptors.Binder.UnexpectedTypeArguments, name, syntax.Name, member.KindName);
                return null;
            case ValueMemberSymbol member:
                var used = receiver is null ? null : OnObject(member, receiver);
                return CheckPropertyOfSuper(member, receiver, name) && CheckDefaultOnStruct(member, used, name, context)
                    ? new ValueMemberMeaning(member, used)
                    : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// Gets the member that <paramref name="lookup"/> found for <paramref name="use"/>, or reports why there is none, unless that is not
    /// known.
    /// </summary>
    private ValueSymbol? UseMember(MemberLookup lookup, in MemberUse use)
    {
        if (!Report(lookup, use) && lookup is MemberLookup.Found { Member: var member })
        {
            // Only a use that means the property depends on its type, which may have to be inferred.
            if (member is PropertySymbol property)
                _ = TypeOfUsed(property, use.Span, use.Context);
            return member;
        }

        return null;
    }

    /// <summary>
    /// Reports why <paramref name="lookup"/> found no member for <paramref name="use"/>, or several, if that is so.
    /// </summary>
    /// <returns>Whether it is.</returns>
    private bool Report(MemberLookup lookup, in MemberUse use)
    {
        switch (lookup)
        {
            case MemberLookup.Missing { Reason: var reason }:
                _diagnostics.Add(MissingMemberError(reason, use));
                return true;
            case MemberLookup.Ambiguous { Members: var members }:
                _diagnostics.Add(AmbiguousError(members, use));
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Gets the error that <paramref name="use"/> means no member that it can use, for <paramref name="reason"/>.
    /// </summary>
    private Diagnostic MissingMemberError(MissingMember reason, in MemberUse use) => reason switch
    {
        MissingMember.NotFound => UnknownMemberError(use),
        MissingMember.OfOtherKind { IsStatic: var isStatic } => WrongKindError(use.Name, use.Span, use.Type, !isStatic, use.Context),
        MissingMember.Inaccessible { Member: var member, Site: var site } => InaccessibleError(use.Span, use.Name, member, site),
        MissingMember.Unusable { Declaring: var declaring, Name: var name, Obstacle: var obstacle } => ObstacleError(use.Span, declaring, name, obstacle),
        MissingMember.OnlyInInterfaces { Members: var members } => OnlyInInterfacesError(
            members, use.Type.InheritingType ?? use.Type.Definition!, use.Name, use.Type.IsSuper, use.Type.Receiver, use.Span, use.Context),
        _ => throw new UnreachableException($"Unexpected reason '{reason}'."),
    };

    /// <summary>
    /// Gets the error that <paramref name="use"/> can mean each of <paramref name="members"/>, those of interfaces.
    /// </summary>
    private Diagnostic AmbiguousError(ImmutableArray<MemberSymbol> members, MemberUse use)
        => use.Type.IsSuper ? AmbiguousSuperError(use.Type, use.Name, members, use.Span, UseSite.Of(use.Type, use.IsStatic, use.Context.Scope))
            : use.IsStatic ? AmbiguousStaticError(
                use.Name, use.Span, members[0].ContainingType!, members[1].ContainingType!, declaring => FindNameIn(_types, declaring.SilkType, use.Context.Scope, HiddenNamesAt(use.Context)))
            : AmbiguousMemberError(members[0], members[1], use.Span, use.Context.Scope);

    /// <summary>
    /// Finds what <see cref="ResolveMemberOfType"/> does for the member of <paramref name="receiver"/>, which may only have it as
    /// <paramref name="used"/>, of type <paramref name="type"/>, or reports that there is none or that the receiver may be null.
    /// </summary>
    private Meaning? ResolveMemberOfValue(MemberAccessExpression syntax, NamedType type, BoundExpression receiver, BoundExpression used, BindingContext context)
    {
        var count = _diagnostics.Count;
        var member = !ReportUseThatNoCheckAllows(syntax, syntax.Target, receiver, present => CanUseMember(syntax, present, context.Use, context, type.HiddenByValue))
            && CheckCanUseMember(receiver, syntax, context) ? ResolveMemberOfType(syntax, type, used, context) : null;
        if (member is null)
        {
            if (IsHasValue(syntax, receiver, context))
                RecordMistakenTest(count, syntax, syntax.Target, receiver, isTestForNull: false, context);
            NoteMemberOfNullable(count, syntax, receiver, context);
        }

        return member;
    }

    /// <summary>
    /// Gets the error that the member <paramref name="name"/> of <paramref name="type"/> is static but used through
    /// a value, or the other way around.
    /// </summary>
    private Diagnostic WrongKindError(string name, TextSpan span, NamedType type, bool isStatic, BindingContext context)
    {
        // The type of a value is written where only a type can be meant.
        var written = isStatic ? FindNameIn(_types, type.Type, context.Scope) : FindNameBeforeDot(type, context);
        if (!isStatic && type.HiddenByValue is var (hiddenName, kind))
        {
            return new(DiagnosticDescriptors.Binder.StaticMemberOfHidingValue, span, notes: [], written ?? type.FullName, name, hiddenName, kind);
        }

        return new(
            isStatic ? DiagnosticDescriptors.Binder.MemberIsNotStatic : DiagnosticDescriptors.Binder.MemberIsStatic,
            span,
            notes: [],
            written ?? type.Name,
            name,
            written is null ? "" : $"; use it through {(isStatic ? "a value of type" : "the type")} '{TokenSpelling.InCode(written)}'");
    }

    /// <summary>
    /// Reports <c>Type.self</c>, the type's <c>System.Type</c> object, and <c>Type.init</c>, its
    /// constructor, which are not members of the type and not yet supported.
    /// </summary>
    /// <returns>Whether <paramref name="syntax"/>, a member of a type, is one of them.</returns>
    private bool ReportTypeKeyword(MemberExpression syntax)
    {
        if (!IsTypeKeyword(syntax.Name))
            return false;

        ReportUnsupported(syntax.Span, $"'Type.{syntax.Name}'");
        return true;
    }

    private static bool IsTypeKeyword(string name) => name is "self" or "init";

    /// <summary>
    /// Binds a call whose callee is the member <paramref name="callee"/> of a value, type or
    /// namespace: a method, or the constructors of the type of that name.
    /// </summary>
    private BoundExpression BindCallOfMember(CallExpression syntax, MemberAccessExpression callee, BindingContext context)
    {
        _body.Forget(callee, context);
        var inCallee = context with { Use = new(syntax, UseKind.Call) };
        var count = _diagnostics.Count;
        var target = callee.IsSafeNavigation ? ResolveSafeTarget(callee.Target, callee.OperatorToken, inCallee, callee.Name, isCall: true) : ResolveTarget(callee, inCallee);
        RecordEnd(callee, target is null ? TypeSymbol.Error : TypeSymbol.Unit, context);
        context = callee.IsSafeNavigation ? AfterPresent(callee.Target, context) : After(callee.Target, context);
        if (target is ValueOrTypeMeaning both)
        {
            // Of an interface, a method comes before the constructor of a nested type.
            var methods = both.Type.Type.IsInterface || _types.FindNestedType(both.Type, callee.Name, context.Scope) is null
                ? _members.MethodsOf(both.Type, callee.Name, isStatic: null, context.Scope).SelectMany(static level => level).ToList()
                : [];
            if (methods.Exists(static method => method.IsStatic))
                return BindMethodCall(syntax, callee, both.Type, receiver: null, context, typeOrValue: both);

            // Beside a static property, only the value has a method that is not static.
            target = methods.Count > 0 ? ReadValue(both.Syntax, context) : ChooseByMember(both, callee.Name, context);
        }

        // The name before the dot may also mean a member that is not known.
        var mayMeanUnknown = target is NamedType && StartsWithUnknownName(callee.Target, context);
        switch (target)
        {
            case NamespaceMeaning @namespace:
                switch (UseName(callee, receiver: null, context, () => ResolveInNamespace(@namespace, callee, memberName: null, context)))
                {
                    case NamedType type:
                        return BindConstructorCall(syntax, callee.MemberName.Span, type, context, StartsWithUnknownName(callee, context));
                    case { } meaning:
                        ReportNotAValue(meaning, callee, context);
                        break;
                }

                break;
            case NamedType type when _types.FindNestedType(type, callee.Name, context.Scope) is { } nested && !(type.Type.IsInterface && _members.HasStaticMethod(type, callee.Name, context.Scope)):
                if (nested.Type != TypeSymbol.Error && CheckTypeIsNotGeneric(callee) && !_writtenTypes.ReportAmbiguousNestedType(_diagnostics, type, nested, callee.MemberName.Span, context.Scope, HiddenNamesAt(context)))
                    return BindConstructorCall(syntax, callee.MemberName.Span, nested, context, mayMeanUnknown);
                break;
            case NamedType type:
                return BindMethodCall(syntax, callee, type, receiver: null, context, mayMeanUnknown: mayMeanUnknown);
            case ValueMeaning { Value: var nullable } when callee.IsSafeNavigation:
                return BindSafeMethodCall(syntax, callee, nullable, context);
            case null:
                BindArgumentsOfUnknown(count, syntax.Arguments, context);
                break;
            case ValueMeaning { Value: var receiver } value:
                value = value with { Value = WithMember(receiver, callee.Name, context.Scope, isCall: true) };
                return BindMethodCallOnValue(syntax, callee, TypeOfMembers(value), receiver, value.Value, context);
        }

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Binds a call of the method that <paramref name="callee"/> names, of <paramref name="receiver"/>, which may only have it as
    /// <paramref name="used"/>, of type <paramref name="type"/>, or reports that the receiver may be null.
    /// </summary>
    private BoundExpression BindMethodCallOnValue(
        CallExpression syntax, MemberAccessExpression callee, NamedType type, BoundExpression receiver, BoundExpression used, BindingContext context)
    {
        var count = _diagnostics.Count;
        var call = !ReportUseThatNoCheckAllows(callee, callee.Target, receiver, present => CheckCanCall(syntax, callee, present, type.HiddenByValue, context))
            && CheckCanUseMember(receiver, callee, context) ? BindMethodCall(syntax, callee, type, used, context) : new BoundErrorExpression(syntax);
        if (call.Type == TypeSymbol.Error)
        {
            if (receiver.Type is NullableTypeSymbol && receiver.Type != TypeSymbol.Null && callee.Name == "Equals" && syntax.Arguments is [{ Expression: var other }] && IsNullLiteral(other))
                RecordMistakenTest(count, syntax, callee.Target, receiver, isTestForNull: true, context);

            NoteMemberOfNullable(count, callee, receiver, context);
        }

        return call;
    }

    /// <summary>
    /// Reports why <paramref name="present"/>, a value that is not null, has no method that <paramref name="callee"/> can call, if that is
    /// so. Whether the arguments of <paramref name="syntax"/>, the call, fit is another question. The value before the dot hides
    /// <paramref name="hidden"/>, if anything.
    /// </summary>
    private void CheckCanCall(CallExpression syntax, MemberAccessExpression callee, BoundExpression present, HiddenMeaning? hidden, BindingContext context)
    {
        var count = _diagnostics.Count;
        if (CanUseMember(callee, present, new(syntax, UseKind.Call), context) || _diagnostics.HasErrorsAfter(count))
            return;

        var type = TypeOfMembers(new ValueMeaning(WithMember(present, callee.Name, context.Scope, isCall: true)) { Hidden = hidden });
        var candidates = LookUpMethods(type, callee, isStatic: false, context.Scope, IsCallable);
        if (candidates.IsKnownToHaveNone)
            ReportNoMethod(syntax, callee, type, isStatic: false, candidates, context, IsCallable);
    }

    /// <summary>
    /// Gets whether <paramref name="method"/> can be called on a value, because no .NET member that cannot be hides it: a static one, or one
    /// that no program can use.
    /// </summary>
    private static bool IsCallable(FunctionSymbol method)
        => method is not MetadataFunction { Hiders: var hiders } || hiders.All(static hider => !hider.IsStatic && hider.Obstacle is null);

    /// <summary>
    /// Binds a call of the method that <paramref name="callee"/> names, of <paramref name="receiver"/> or of the type itself.
    /// </summary>
    /// <param name="syntax">The call.</param>
    /// <param name="callee">The method and what is before its dot.</param>
    /// <param name="type">The type of the receiver, or the type that is before the dot.</param>
    /// <param name="receiver">The value the method is called on, or <see langword="null"/> for a static method.</param>
    /// <param name="context">The context at the call.</param>
    /// <param name="isCandidate">Gets whether a method can be a candidate, or <see langword="null"/> if all can.</param>
    /// <param name="typeOrValue">
    /// What is before the dot if it is both a type and a value of it, and the type has static methods of the name. Its
    /// other methods are then candidates too, and there is no <paramref name="receiver"/> yet.
    /// </param>
    /// <param name="mayMeanUnknown">Whether the name of the type may also mean a member that is not known.</param>
    private BoundExpression BindMethodCall(
        CallExpression syntax,
        MemberExpression callee,
        NamedType type,
        BoundExpression? receiver,
        BindingContext context,
        Func<FunctionSymbol, bool>? isCandidate = null,
        ValueOrTypeMeaning? typeOrValue = null,
        bool mayMeanUnknown = false)
    {
        var isStatic = receiver is null;
        if (isStatic && !mayMeanUnknown && ReportTypeKeyword(callee))
            return new BoundErrorExpression(syntax);
        _unknownMembers.AddUseOnSuper(type, callee.Name, syntax.Span);

        // Where the name before the dot is also a value, an instance method may be meant.
        var candidates = LookUpMethods(type, callee, typeOrValue is null ? isStatic : null, context.Scope, isCandidate);
        if (candidates.MayMeanFailed)
            return BindCallOfFailed(syntax, context);

        candidates = candidates with { MayMissInherited = mayMeanUnknown || candidates.MayMissInherited };
        if (candidates.IsKnownToHaveNone)
        {
            var count = _diagnostics.Count;
            ReportNoMethod(syntax, callee, type, isStatic, candidates, context, isCandidate);
            BindArgumentsOfUnknown(count, syntax.Arguments, context);
            return new BoundErrorExpression(syntax);
        }

        if (receiver is not null)
            candidates = WithThoseOnOtherTypes(candidates, receiver, callee, context.Scope);
        return BindCallOfCandidates(syntax, callee.MemberName.Span, candidates, receiver, context, typeOrValue);
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> that a call on <paramref name="type"/>, or on a value of it, can mean.
    /// </summary>
    /// <param name="type">The type of the value, or the one before the dot.</param>
    /// <param name="name">The name.</param>
    /// <param name="isStatic">Whether they are static, or <see langword="null"/> if they can be of either kind.</param>
    /// <param name="scope">The scope of the call.</param>
    /// <param name="isCandidate">Gets whether a method can be meant, or <see langword="null"/> if all can.</param>
    private Candidates LookUpMethods(NamedType type, string name, bool? isStatic, Scope scope, Func<FunctionSymbol, bool>? isCandidate = null)
    {
        var methods = _members.MethodsOf(type, name, isStatic, scope)
            .Select(level => level.Where(method => (isStatic is null || method.IsStatic == isStatic) && isCandidate?.Invoke(method) != false));
        return CandidatesOn(type, SplitCandidates(methods), name, UseSite.Of(type, isStatic ?? false, scope)) with
        {
            MayMeanFailed = _unknownMembers.MayMeanFailedOrUndecided(type, name),
            MayMissInherited = _unknownMembers.MayCall(type, name, isStatic is true),
        };
    }

    /// <summary>
    /// Gets the methods that a call of <paramref name="callee"/> can mean: only generic ones if it has type arguments.
    /// </summary>
    private Candidates LookUpMethods(NamedType type, MemberExpression callee, bool? isStatic, Scope scope, Func<FunctionSymbol, bool>? isCandidate = null)
        => LookUpMethods(type, callee.Name, isStatic, scope, callee.TypeArguments is null ? isCandidate : method => method.Arity > 0 && isCandidate?.Invoke(method) != false);

    /// <summary>
    /// Reports why a call of <paramref name="callee"/> on <paramref name="type"/>, or on a value of it, can mean no method that
    /// <paramref name="isCandidate"/> accepts. No argument is bound, so a trial of it costs the same however deep calls are nested.
    /// </summary>
    private void ReportNoMethod(
        CallExpression syntax,
        MemberExpression callee,
        NamedType type,
        bool isStatic,
        Candidates candidates,
        BindingContext context,
        Func<FunctionSymbol, bool>? isCandidate)
    {
        var (name, span, site) = (callee.Name, callee.MemberName.Span, UseSite.Of(type, isStatic, context.Scope));
        if (!candidates.Unusable.IsEmpty)
        {
            ReportUnusableCandidates(ArgumentList.Of(syntax, span), candidates.Unusable);
            return;
        }

        // On a value, 'init' may be a member of that name.
        if (callee.MemberName.Kind == TokenKind.InitKeyword
            && type.Type is DeclaredTypeSymbol created
            && _members.FindVisible(type, name, site) is null
            && !_members.FindHiddenMembers(type, name, site).Any())
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorCalledOutsideHeader, span, AdviceToCreate(created, context));
            return;
        }

        List<FunctionSymbol> methods = [.. _members.MethodsOf(type, name, isStatic, context.Scope).SelectMany(static level => level)];
        if (callee.TypeArguments is not null && methods.Exists(method => method.IsStatic == isStatic && isCandidate?.Invoke(method) != false))
            ReportUnsupported(span, "A generic method");
        else if (methods.Count > 0)
            _diagnostics.Add(WrongKindError(name, span, type, isStatic, context));
        else if (UseMember(_members.LookUpMemberOfType(type, name, isStatic, context.Scope, isCall: true), new MemberUse(type, name, span, isStatic, context))
            is ValueMemberSymbol member && member.Type != TypeSymbol.Error)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, span, member.Name, member.KindName, member.Type.Name);
        }
    }

    /// <summary>
    /// Adds to <paramref name="candidates"/> what the interfaces of <paramref name="type"/> say about them. They are those of a call
    /// of <paramref name="name"/> on the type, or without a receiver in the code of the type.
    /// </summary>
    private Candidates CandidatesOn(NamedType type, Candidates candidates, string name, UseSite site)
    {
        candidates = type.InheritingType is { } inheritor
            ? WithDeclarations(candidates, [.. _inherited.EffectiveMembersOf(inheritor, name, type.IsSuper, site).OfType<FunctionSymbol>()], type.IsSuper)
            : type.IsSuper ? candidates : WithOneForSeveralInterfaces(candidates);
        if (type.IsSuper)
            candidates = candidates.Select(static candidate => candidate with { IsDefaultOnSuper = candidate.InterfaceMethods is [{ IsAbstract: false }, ..] });

        // A static method implements nothing.
        if (!site.IsThroughType && _inherited.FindInheritedDefaults(type, name, site) is { } defaults)
        {
            // One that stands for an override which no program can use has the default values of the override.
            candidates = candidates.Select(candidate
                => candidate with { InheritedDefaults = defaults.GetValueOrDefault((candidate.Function as MetadataFunction)?.NamedBy ?? candidate.Function) });
        }

        return candidates with { CalledOn = type };
    }

    /// <summary>
    /// Gets <paramref name="candidates"/> of a call of <paramref name="callee"/> on <paramref name="receiver"/>, with those that it has through
    /// each other type if it is a smart-cast value. If one of those may be unknown, a call that no candidate accepts is not reported.
    /// </summary>
    private Candidates WithThoseOnOtherTypes(Candidates candidates, BoundExpression receiver, MemberExpression callee, Scope scope)
    {
        HashSet<FunctionSymbol> known = [.. candidates.Functions];
        List<(BoundExpression, Candidates)> others = [];
        var mayMissInherited = candidates.MayMissInherited;
        foreach (var other in AsEachType(receiver).Skip(1))
        {
            var onOther = LookUpMethods(NamedTypeOf(other.Type), callee, isStatic: false, scope);
            mayMissInherited |= onOther.MayMeanFailed || onOther.MayMissInherited || onOther.Functions.Any(HasErrorInDeclaration);
            if (!onOther.MayMeanFailed && !onOther.Functions.All(known.Contains))
                others.Add((other, onOther));
        }

        return candidates with { MayMissInherited = mayMissInherited, OnOtherTypes = others };
    }

    /// <summary>
    /// Binds a call of a constructor of <paramref name="type"/>, which the call names at
    /// <paramref name="name"/>. Nothing is reported about the type if the name <paramref name="mayMeanUnknown"/>, a member that is
    /// not known, and the type does not fit the call.
    /// </summary>
    private BoundExpression BindConstructorCall(CallExpression syntax, TextSpan name, NamedType type, BindingContext context, bool mayMeanUnknown = false)
    {
        if (mayMeanUnknown && !CanCreate(type, syntax.Arguments.Count))
            return BindCallOfFailed(syntax, context);

        if (type.Definition?.Obstacle is { } obstacle)
        {
            ReportUnsupported(name, DescribeType(obstacle));
            return new BoundErrorExpression(syntax);
        }

        if (FindReasonNotToCreate(type, syntax.Arguments.Count) is { } reason)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotCreateType, name, type.Name, reason);
            return new BoundErrorExpression(syntax);
        }

        var constructors = SplitCandidates([VisibleConstructorsOf(type, context.Scope)]) with { MayMissConstructors = mayMeanUnknown };
        if (!constructors.IsKnownToHaveNone)
            return BindCallOfCandidates(syntax, name, constructors, receiver: null, context);

        if (type.Type is not DeclaredTypeSymbol declared)
            ReportUnusableCandidates(ArgumentList.Of(syntax, name), constructors.Unusable);
        else
            ReportInaccessible(name, type.Name, declared.Constructors[0].Visibility);
        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets the functions that a call of <paramref name="name"/> alone can mean, and where there is one, or one may be unknown, the
    /// constructors of <paramref name="types"/>, the types of the name.
    /// </summary>
    private Candidates LookUpFunctions(string name, TypeLookup? types, int argumentCount, BindingContext context)
    {
        if (context.EnclosingType is { } enclosing && _unknownMembers.MayMeanFailed(enclosing, name) || context.Scope.MayMeanFailedFunction(name))
            return new([], []) { MayMeanFailed = true };

        var functions = LookupFunctionLevels(name, context);
        var mayMissInherited = _unknownMembers.MayHide(name, context);
        if (functions.Count == 0 && !mayMissInherited)
            return new([], []);

        // A type that the call cannot create says nothing where a method that is not known may be meant.
        if (mayMissInherited && types is { IsErroneous: false } && !(types is { Types: [var only] } && CanCreate(only, argumentCount)))
            types = null;

        // Where the constructors of the type are not known, a call that no function further in accepts may be one of them.
        if (types is { IsErroneous: true } unknown)
            functions = functions.FindAll(level => level.Level.CompareTo(unknown.Level) < 0);

        var candidates = types is { } sameName ? CandidatesOf(functions, sameName, context.Scope) : SplitCandidates(functions.Select(static level => level.Functions));
        if (context.EnclosingType is { } type)
            candidates = CandidatesOn(NamedTypeOf(type), candidates, name, new UseSite(context.Scope, type));
        return candidates with { MayMissInherited = mayMissInherited };
    }

    /// <summary>
    /// Gets the candidates of a call of a name that both <paramref name="functions"/> and
    /// <paramref name="types"/> have: the functions, and the constructors at the level where the
    /// type is found that are visible in <paramref name="scope"/>.
    /// </summary>
    private static Candidates CandidatesOf(IEnumerable<FunctionLevel> functions, TypeLookup types, Scope scope)
        => SplitCandidates(functions
            .Append(new FunctionLevel(types.Level, types.Types.SelectMany(type => VisibleConstructorsOf(type, scope))))
            .OrderBy(static level => level.Level)
            .GroupBy(static level => level.Level, static level => level.Functions, static (_, functions) => functions.SelectMany(static f => f))) with
        {
            UnresolvedType = types.IsAmbiguous || types.IsErroneous ? types : null,
        };

    /// <summary>
    /// Gets the <see cref="ConstructorsOf"/> <paramref name="type"/> that are visible in <paramref name="scope"/>.
    /// </summary>
    private static IEnumerable<FunctionSymbol> VisibleConstructorsOf(NamedType type, Scope scope)
        => ConstructorsOf(type).Where(constructor => IsConstructorVisible(constructor, scope));

    /// <summary>
    /// Gets the constructors of <paramref name="type"/>, visible or not. Those of a .NET type are its
    /// public ones, also those that no program can use, or none if the type cannot be created. A .NET
    /// struct that declares none without parameters has one that gives its zero value,
    /// unless it is one of Silk.
    /// </summary>
    private static IEnumerable<FunctionSymbol> ConstructorsOf(NamedType type)
    {
        if (type.Type is DeclaredTypeSymbol declaredType)
            return declaredType is ClassSymbol { IsAbstract: true } or InterfaceSymbol ? [] : declaredType.Constructors;

        if (type.Definition is not { Obstacle: null, Kind: MetadataTypeKind.Class or MetadataTypeKind.Struct } definition)
            return [];

        var declared = definition.Methods.Where(static method => method.IsConstructor);
        return HasZeroValueConstructor(type) && !definition.HasRequiredMembers ? [.. declared, new ZeroValueConstructor(definition)] : declared;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> is a struct that declares no constructor without
    /// parameters, but neither a primitive type nor one of a Silk assembly.
    /// </summary>
    private static bool HasZeroValueConstructor(NamedType type)
        => type is { Type: MetadataTypeSymbol, Definition: { Kind: MetadataTypeKind.Struct, Assembly.IsSilk: false } definition }
            && !definition.Methods.Any(static method => method is { IsConstructor: true, Parameters: [] });

    /// <summary>
    /// Gets whether a call with <paramref name="argumentCount"/> arguments may create <paramref name="type"/>.
    /// </summary>
    private static bool CanCreate(NamedType type, int argumentCount)
        => type is { Type: DeclaredTypeSymbol } or { Definition: { Obstacle: null } } && FindReasonNotToCreate(type, argumentCount) is null;

    /// <summary>
    /// Gets why <paramref name="type"/> cannot be created with <paramref name="argumentCount"/>
    /// arguments, whatever they are, or <see langword="null"/> if it may be.
    /// </summary>
    private static string? FindReasonNotToCreate(NamedType type, int argumentCount)
    {
        const string NoConstructor = "it has no public constructor";
        const string Abstract = "it is an abstract class";
        const string Interface = "it is an interface";
        if (type.Type is DeclaredTypeSymbol)
            return type.Type is InterfaceSymbol ? Interface : type.Type is ClassSymbol { IsAbstract: true } ? Abstract : null;

        if (type.Definition is not { } definition)
            return NoConstructor;

        switch (definition.Kind)
        {
            case MetadataTypeKind.Interface:
                return Interface;
            case MetadataTypeKind.StaticClass:
                return "it is a static class";
            case MetadataTypeKind.AbstractClass:
                return Abstract;
            case MetadataTypeKind.Enum:
                return "it is an enum";
        }

        // The zero value of a struct with required members does not have them set.
        var hasConstructor = ConstructorsOf(type).Any();
        if (definition.HasRequiredMembers && HasZeroValueConstructor(type) && (argumentCount == 0 || !hasConstructor))
            return MemberObstacle.RequiredMembers.Text;

        return hasConstructor ? null : NoConstructor;
    }

    /// <summary>
    /// Splits the functions of each lookup level into those that can be called, without the
    /// levels that have none, and the .NET methods or indexers that no program can use.
    /// </summary>
    private static Candidates SplitCandidates(IEnumerable<IEnumerable<FunctionSymbol>> levels)
    {
        var unusable = ImmutableArray.CreateBuilder<FunctionSymbol>();
        var usable = ImmutableArray.CreateBuilder<ImmutableArray<Candidate>>();
        foreach (var level in levels)
        {
            var candidates = ImmutableArray.CreateBuilder<Candidate>();
            foreach (var function in level)
            {
                if (function.Obstacle is not null)
                    unusable.Add(function);
                else
                    candidates.Add(new(function));
            }

            if (candidates.Count > 0)
                usable.Add(candidates.DrainToImmutable());
        }

        return new Candidates(usable.DrainToImmutable(), unusable.DrainToImmutable());
    }

    /// <summary>
    /// Reports a call or a subscript for which there are only methods or indexers that no program
    /// can use. Its arguments say nothing more than the missing feature does, so they are not bound.
    /// </summary>
    private void ReportUnusableCandidates(ArgumentList list, ImmutableArray<FunctionSymbol> unusable)
    {
        var fitting = FittingByArityAndNames(unusable, ArgumentNames(list.Arguments));
        var blocked = LeastBlocked(fitting.Count > 0 ? fitting.Select(static fit => fit.Function) : unusable);
        ReportObstacle(list.Name, blocked.ContainingType!, blocked.MemberName, blocked.Obstacle!);
    }

    /// <summary>
    /// Gets the error that the type has no member of the name that <paramref name="use"/> gives, and,
    /// where the type or namespace that has it is hidden by the value before the dot, that the name there means the value.
    /// A type that shares its simple name with the value has its full name in that message.
    /// </summary>
    private Diagnostic UnknownMemberError(MemberUse use)
    {
        var (type, name, span, isStatic, context) = use;
        if (type.HiddenByValue is var (hiddenName, kind))
            return new(DiagnosticDescriptors.Binder.UnknownMemberOfHidingValue, span, notes: [], type.Name == hiddenName ? type.FullName : type.Name, name, hiddenName, kind);

        // A smart cast has the members of several types.
        NamedType[] types = [type, .. type.Receiver is { } receiver ? AsEachType(receiver).Skip(1).Select(typed => NamedTypeOf(typed.Type.NonNullable)) : []];
        var notes = NotesOnSimilar(
            _diagnostics,
            span,
            name,
            types.Append(type.NamedByValue ?? type).SelectMany(_members.NamesOf),
            other => types.Any(each => _members.LookUpMemberOfType(each, other, isStatic, context.Scope) is not MemberLookup.Missing)
                || isStatic && _types.FindNestedType(type, other, context.Scope) is not null
                || type.NamedByValue is { } named && IsUsedThroughType(named, other, context.Scope));
        return new(DiagnosticDescriptors.Binder.UnknownMember, span, notes, type.Name, name);
    }

    /// <summary>
    /// Reports that no program can use <paramref name="member"/> of <paramref name="type"/>.
    /// </summary>
    private void ReportObstacle(TextSpan name, NamedTypeSymbol type, string member, MemberObstacle obstacle)
        => _diagnostics.Add(ObstacleError(name, type, member, obstacle));

    /// <summary>
    /// Reports that what is at <paramref name="span"/> needs a type that the references do not have.
    /// </summary>
    private void ReportMissingType(TextSpan span, MemberObstacle missing) => _diagnostics.Add(MissingTypeError(span, missing));

    /// <summary>
    /// Gets whether <paramref name="function"/> is a method that is called on a value.
    /// </summary>
    private static bool IsInstanceMethod(FunctionSymbol function) => function.IsMethod && !function.IsStatic;
}
