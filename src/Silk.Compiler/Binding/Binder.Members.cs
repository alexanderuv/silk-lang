using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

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
        var count = _diagnostics.Count;
        var value = BindMemberRead(syntax, syntax.MemberName.Span, member, context);
        if (value.Type != TypeSymbol.Error)
            return value;

        var receiver = member switch
        {
            ValueMemberMeaning read => read.Receiver,
            MethodMeaning method => method.Receiver,
            _ => null,
        };
        ForgetErrorsOfUnknownMember(syntax, receiver, count, context);
        return value;
    }

    /// <summary>
    /// Reads the member that <paramref name="syntax"/>, which names it at <paramref name="name"/>, was
    /// found to mean, or reports why it has no value.
    /// </summary>
    private BoundExpression BindMemberRead(Expression syntax, TextSpan name, Meaning meaning, BindingContext context)
    {
        switch (meaning)
        {
            case ValueMemberMeaning { Member: PropertySymbol property, Receiver: { } receiver }:
                return BindPropertyRead(syntax, property, receiver, context);
            case ValueMemberMeaning { Member: MetadataValueMember member, Receiver: var receiver }:
                if (!CheckCanRead(name, member, receiver, context))
                    return new BoundErrorExpression(syntax);

                ReportUsageNotices(member, name, isRead: true, isAssigned: false);
                return ReadMember(syntax, member, receiver);
            case MethodMeaning { Method: var method }:
                _diagnostics.Report(DiagnosticDescriptors.Binder.FunctionUsedAsValue, name, method.DisplayName, "method");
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
            MetadataProperty { Getter: { } hidden } property when !IsVisible(hidden, site)
                => $"its getter is {DescribeVisibility(property, static declared => declared.Getter, site)}",
            _ => null,
        };
        if (reason is not null)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotReadMember, name, member.DeclaringType.SilkName, member.MemberName, reason);
            return false;
        }

        if (member is not MetadataProperty { Getter.Method: { Obstacle: { } obstacle } getter })
            return true;

        ReportObstacle(name, getter.DeclaringType, member.MemberName, obstacle);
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

        var count = _diagnostics.Count;
        var member = FindMemberOfType(syntax, type, receiver, context);
        if (member is null && _diagnostics.Count > count && MayUseUnknownMember(type, syntax.Name, isStatic, context.Scope))
            _diagnostics.RemoveIn(syntax.Span, count);
        return member;
    }

    /// <summary>
    /// Finds what <see cref="ResolveMemberOfType"/> does for the member of <paramref name="receiver"/>, which may only have it as
    /// <paramref name="used"/>, of type <paramref name="type"/>, or reports that there is none or that the receiver may be null.
    /// </summary>
    private Meaning? ResolveMemberOfValue(MemberAccessExpression syntax, NamedType type, BoundExpression receiver, BoundExpression used, BindingContext context)
    {
        var count = _diagnostics.Count;
        var member = !ReportUseThatNoCheckAllows(syntax, syntax.Target, receiver, present => CanUseMember(syntax, present, _use, isCopy: false, context, type.HiddenByValue))
            && CheckCanUseMember(receiver, syntax, context) ? ResolveMemberOfType(syntax, type, used, context) : null;
        if (member is null)
        {
            if (IsHasValue(syntax, receiver, context.Scope))
                RecordMistakenTest(count, syntax, syntax.Target, receiver, isTestForNull: false, context);
            NoteValueOfNullable(count, syntax, receiver, context);
            NoteUnusedTest(count, receiver, value => CanUseMemberOfCopy(syntax, value, _use, context));
        }

        return member;
    }

    /// <summary>
    /// Finds what <see cref="ResolveMemberOfType"/> does, or reports why nothing known fits.
    /// </summary>
    private Meaning? FindMemberOfType(MemberExpression syntax, NamedType type, BoundExpression? receiver, BindingContext context)
    {
        var isStatic = receiver is null;
        var name = syntax.MemberName.Span;
        var site = UseSite.Of(type, isStatic, context.Scope);
        var owner = FindOwner(type, syntax.Name, site);
        if (MayMeanFailedMember(type, syntax.Name, name))
            return null;

        if (HasMethod(owner, syntax.Name, site))
        {
            var method = MethodsOf(type, syntax.Name, isStatic, context.Scope).SelectMany(static level => level).FirstOrDefault(method => IsStatic(method) == isStatic);
            if (method is not null)
                return new MethodMeaning(method, receiver);
        }
        else if (FindValueMember(type, owner, syntax.Name, name, isStatic, context) is not { } member)
        {
            return null;
        }
        else if (member.IsStatic == isStatic)
        {
            if (syntax.TypeArguments is null)
            {
                var used = receiver is null ? null : OnObject(member, receiver);
                return CheckPropertyOfSuper(member, receiver, name) && CheckDefaultOnStruct(member, used, name, context)
                    ? new ValueMemberMeaning(member, used)
                    : null;
            }

            _diagnostics.Report(DiagnosticDescriptors.Binder.UnexpectedTypeArguments, name, syntax.Name, member.KindName);
            return null;
        }

        ReportWrongKind(syntax.Name, name, type, isStatic, context);
        return null;
    }

    /// <summary>
    /// Reports that the member <paramref name="name"/> of <paramref name="type"/> is static but used through
    /// a value, or the other way around (rule 5.5.11). An unknown modifier of the type may have meant that its members
    /// are static, as in <c>static class A</c>.
    /// </summary>
    private void ReportWrongKind(string name, TextSpan span, NamedType type, bool isStatic, BindingContext context)
    {
        if (isStatic && type.Type is DeclaredTypeSymbol { Declaration.HasUnknownModifier: true })
            return;

        // The type of a value is written where only a type can be meant.
        var written = isStatic ? FindNameIn(type.Type, context.Scope) : FindNameBeforeDot(type, context);
        if (!isStatic && type.HiddenByValue is var (hiddenName, kind))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.StaticMemberOfHidingValue, span, written ?? type.FullName, name, hiddenName, kind);
            return;
        }

        _diagnostics.Report(
            isStatic ? DiagnosticDescriptors.Binder.MemberIsNotStatic : DiagnosticDescriptors.Binder.MemberIsStatic,
            span,
            written ?? type.Name,
            name,
            written is null ? "" : $"; use it through {(isStatic ? "a value of type" : "the type")} '{TokenSpelling.InCode(written)}'");
    }

    /// <summary>
    /// Reports <c>Type.self</c>, the type's <c>System.Type</c> object, and <c>Type.init</c>, its
    /// constructor (rule 5.5.8), which are not members of the type and not yet supported.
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
        var around = _use;
        _use = (syntax, UseKind.Call);
        var target = callee.IsSafeNavigation ? ResolveSafeTarget(callee.Target, callee.OperatorToken, context, callee.Name, isCall: true) : ResolveTarget(callee, context);
        _use = around;
        RecordEnd(callee, target is null ? TypeSymbol.Error : TypeSymbol.Unit, context);
        context = callee.IsSafeNavigation ? AfterPresent(callee.Target, context) : After(callee.Target, context);
        if (target is ValueOrTypeMeaning both)
        {
            // Of an interface, a method comes before the constructor of a nested type.
            var methods = both.Type.Type.IsInterface || FindNestedType(both.Type, callee.Name, context.Scope) is null
                ? MethodsOf(both.Type, callee.Name, isStatic: null, context.Scope).SelectMany(static level => level).ToList()
                : [];
            if (methods.Exists(IsStatic))
                return BindMethodCall(syntax, callee, both.Type, receiver: null, context, typeOrValue: both);

            // Beside a static property, only the value has a method that is not static.
            target = methods.Count > 0 ? ReadValue(both.Syntax, context) : ChooseByMember(both, callee.Name, context);
        }

        // The name before the dot may also mean a member that is not known.
        var mayMeanUnknown = target is NamedType && StartsWithUnknownName(callee.Target, context);
        switch (target)
        {
            case NamespaceMeaning @namespace:
                var count = _diagnostics.Count;
                switch (ResolveInNamespace(@namespace, callee, memberName: null, context))
                {
                    case null:
                        ForgetErrorsOfUnknownMember(callee, receiver: null, count, context);
                        break;
                    case NamedType type:
                        return BindConstructorCall(syntax, callee.MemberName.Span, type, context, StartsWithUnknownName(callee, context));
                    case { } meaning:
                        ReportNotAValue(meaning, callee, context);
                        break;
                }

                break;
            case NamedType type when FindNestedType(type, callee.Name, context.Scope) is { } nested && !(type.Type.IsInterface && HasStaticMethod(type, callee.Name, context.Scope)):
                if (nested.Type != TypeSymbol.Error && CheckTypeIsNotGeneric(callee) && !ReportAmbiguousNestedType(type, nested, callee.MemberName.Span, context.Scope, context))
                    return BindConstructorCall(syntax, callee.MemberName.Span, nested, context, mayMeanUnknown);
                break;
            case NamedType type:
                return OrUnknownEnd(BindMethodCall(syntax, callee, type, receiver: null, context, mayMeanUnknown: mayMeanUnknown), () => MethodsNamed(type, callee.Name, context.Scope));
            case ValueMeaning { Value: var nullable } when callee.IsSafeNavigation:
                return BindSafeMethodCall(syntax, callee, nullable, context);
            // The name of a type that has been reported, or of a variable whose type is not known because of an error.
            case null when callee.Target is IdentifierExpression identifier
                && (LookUpValue(identifier, context) is VariableSymbol { Type: ErrorTypeSymbol } || LookUpType(identifier.Name, context.Scope) is { IsErroneous: true }):
                return BindCallOfFailed(syntax, context);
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
            {
                RecordMistakenTest(count, syntax, callee.Target, receiver, isTestForNull: true, context);
                _mistakenNullTests.Add(syntax);
            }

            NoteDefaultOfNullable(count, syntax, callee, receiver, context);

            // Whether the arguments fit is another question.
            NoteUnusedTest(count, receiver, value => CanUseMemberOfCopy(callee, value, (syntax, UseKind.Call), context));
        }

        var nonNull = receiver.Type is NullableTypeSymbol ? NamedTypeOf(receiver.Type.NonNullable) : type;
        return OrUnknownEnd(call, () => MethodsNamed(nonNull, callee.Name, context.Scope));
    }

    /// <summary>
    /// Gets the methods that a rejected call of <paramref name="name"/> on <paramref name="type"/> or a value of it may mean, also those
    /// of the program that <paramref name="scope"/> cannot use. They are looked up as for the type itself, which infers no types.
    /// </summary>
    private IEnumerable<FunctionSymbol> MethodsNamed(NamedType type, string name, Scope scope)
        => MethodsOf(type, name, isStatic: true, scope).SelectMany(static level => level)
            .Concat(HierarchyOf(type).Select(static declaring => declaring.Type).OfType<DeclaredTypeSymbol>().SelectMany(declared => declared.FindMethods(name)));

    /// <summary>
    /// Reports why <paramref name="present"/>, a value that is not null, has no method that <paramref name="callee"/> can call, if that is
    /// so. Whether the arguments of <paramref name="syntax"/>, the call, fit is another question. The value before the dot hides
    /// <paramref name="hidden"/>, if anything.
    /// </summary>
    private void CheckCanCall(CallExpression syntax, MemberAccessExpression callee, BoundExpression present, HiddenMeaning? hidden, BindingContext context)
    {
        var count = _diagnostics.Count;
        if (CanUseMember(callee, present, (syntax, UseKind.Call), isCopy: false, context) || _diagnostics.HasErrorsAfter(count))
            return;

        // Without a method to choose, the arguments are bound only if the call may mean one that is not known.
        var value = WithMember(present, callee.Name, context.Scope, isCall: true);
        BindMethodCall(syntax, callee, TypeOfMembers(new ValueMeaning(value) { Hidden = hidden }), value, context, static method => !IsHiddenFromCalls(method));
        if (!_diagnostics.HasErrorsAfter(count, callee.Span))
            _knownCalls.Remove(syntax);
    }

    /// <summary>
    /// Gets whether a call of <paramref name="method"/>, one of a value, means a .NET member that hides it and that cannot be called on a
    /// value: a static one, or one that no program can use.
    /// </summary>
    private static bool IsHiddenFromCalls(FunctionSymbol method)
        => method is MetadataFunction { Hiders: var hiders } && hiders.Any(static hider => IsStatic(hider) || hider is MetadataFunction { Obstacle: not null });

    /// <summary>
    /// Binds a call of the method that <paramref name="callee"/> names, of
    /// <paramref name="receiver"/> or of the type itself. The candidates are the methods of the
    /// name in the lookup levels of the type, without those of the wrong kind (rules 4.17.6 and
    /// 5.5.11), and, if the call has type arguments, without those that have no type parameters.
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
        if (MayMeanFailedMember(type, callee.Name, syntax.Span))
            return BindCallOfFailed(syntax, context);

        var site = UseSite.Of(type, isStatic, context.Scope);

        // Where the name before the dot is also a value, an instance method may be meant (rule 6.26.3).
        mayMeanUnknown |= InheritingTypeOf(type) is DeclaredTypeSymbol inheriting
            && MayCallUnknownMethod(inheriting, callee.Name, isStatic && typeOrValue is null);

        // On a value, 'init' may be a member of that name (rule 5.5.8), also one that the class inherits from a type that is
        // not known.
        if (callee.MemberName.Kind == TokenKind.InitKeyword
            && type.Type is DeclaredTypeSymbol created
            && !mayMeanUnknown
            && !HasVisibleMember(type, callee.Name, site)
            && !FindHiddenMembers(type, callee.Name, site).Any())
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorCalledOutsideHeader, callee.MemberName.Span, AdviceToCreate(created, context));
            return new BoundErrorExpression(syntax);
        }

        var methods = MethodsOf(type, callee.Name, typeOrValue is null ? isStatic : null, context.Scope);
        if (!MayHaveDotNetMembers(type.Type) && (receiver is null || !AsEachType(receiver).Any(static typed => MayHaveDotNetMembers(typed.Type.NonNullable))))
            _knownCalls.Add(syntax);

        var ofKind = methods.ConvertAll(level => level.Where(method => (typeOrValue is not null || IsStatic(method) == isStatic) && isCandidate?.Invoke(method) != false));
        var candidates = SplitCandidates(callee.TypeArguments is null ? ofKind : ofKind.Select(static level => level.Where(IsGeneric)));
        if (candidates is { Levels.IsEmpty: true, Unusable.IsEmpty: true } && ofKind.Exists(static level => level.Any()))
        {
            ReportUnsupported(callee.MemberName.Span, "A generic method");
            return new BoundErrorExpression(syntax);
        }

        if (!candidates.Levels.IsEmpty || mayMeanUnknown)
        {
            var onOtherTypes = receiver is null ? [] : MethodsOnOtherTypes(receiver, callee, methods, context.Scope, ref mayMeanUnknown);
            return BindCallOfCandidates(syntax, callee.MemberName.Span, CandidatesOn(type, candidates, callee.Name, isStatic && typeOrValue is null, site) with
            {
                MayMissInherited = mayMeanUnknown,
                OnOtherTypes = onOtherTypes,
            }, receiver, context, typeOrValue);
        }

        if (!candidates.Unusable.IsEmpty)
            ReportUnusableCandidates(ArgumentList.Of(syntax, callee.MemberName.Span), candidates.Unusable);
        else if (methods.Exists(static level => !level.IsEmpty))
            ReportWrongKind(callee.Name, callee.MemberName.Span, type, isStatic, context);
        else if (FindValueMember(type, FindOwner(type, callee.Name, site), callee.Name, callee.MemberName.Span, isStatic, context, isCall: true) is { } member && member.Type != TypeSymbol.Error)
            _diagnostics.Report(DiagnosticDescriptors.Binder.NotCallable, callee.MemberName.Span, member.Name, member.KindName, member.Type.Name);

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Completes <paramref name="candidates"/>, the methods <paramref name="name"/> that a call on <paramref name="type"/> can
    /// mean, with what the interfaces of the type say about them.
    /// </summary>
    private Candidates CandidatesOn(NamedType type, Candidates candidates, string name, bool isStatic, UseSite site)
    {
        candidates = InheritingTypeOf(type) is { } inheritor
            ? candidates with { InterfaceMembers = [.. EffectiveMembersOf(inheritor, name, type.IsSuper, site).OfType<FunctionSymbol>()] }
            : type.IsSuper ? candidates : WithOneForSeveralInterfaces(candidates);
        return candidates with
        {
            IsSuper = type.IsSuper,
            // A static method implements nothing.
            InheritedDefaults = isStatic ? null : FindInheritedDefaults(type, name, site),
            CalledOn = type,
        };
    }

    /// <summary>
    /// Gets the methods that a call of <paramref name="callee"/> on <paramref name="receiver"/>, a smart-cast value, can mean if
    /// none of <paramref name="methods"/>, those of the type it is used as, accepts the arguments: those of each other type
    /// that it has (rule 7.12.2). One of these that has an error <paramref name="mayMeanUnknown"/>.
    /// </summary>
    private List<(BoundExpression Receiver, Candidates Candidates)> MethodsOnOtherTypes(
        BoundExpression receiver, MemberExpression callee, List<ImmutableArray<FunctionSymbol>> methods, Scope scope, ref bool mayMeanUnknown)
    {
        List<(BoundExpression, Candidates)> others = [];
        foreach (var other in AsEachType(receiver).Skip(1))
        {
            var type = NamedTypeOf(other.Type);
            var ofObjects = MethodsOf(type, callee.Name, isStatic: false, scope)
                .ConvertAll(level => level.Where(method => !IsStatic(method) && (callee.TypeArguments is null || IsGeneric(method))));
            mayMeanUnknown |= MayMeanFailedMember(type, callee.Name) || MayUseUnknownMember(type, callee.Name, isStatic: false, scope) || ofObjects.Exists(level => level.Any(HasErrorInDeclaration));
            var candidates = SplitCandidates(ofObjects);
            if (candidates.Levels.Any(level => level.Any(method => !methods.Exists(known => known.Contains(method)))))
                others.Add((other, CandidatesOn(type, candidates, callee.Name, isStatic: false, UseSite.Of(type, isStatic: false, scope))));
        }

        return others;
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

        // One that the parser abandoned has been reported, and may be visible. The arguments are checked even when no other is.
        var constructors = SplitCandidates([VisibleConstructorsOf(type, context.Scope)]) with
        {
            MayMissConstructors = mayMeanUnknown || type.Type is DeclaredTypeSymbol created && MayHaveOtherConstructors(created),
        };
        if (!constructors.Levels.IsEmpty || constructors.MayMissConstructors)
            return BindCallOfCandidates(syntax, name, constructors, receiver: null, context);

        if (type.Type is not DeclaredTypeSymbol declared)
            ReportUnusableCandidates(ArgumentList.Of(syntax, name), constructors.Unusable);
        else
            ReportInaccessible(name, type.Name, declared.Constructors[0].Visibility);
        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets the candidates of a call of a name that both <paramref name="functions"/> and
    /// <paramref name="types"/> have: the functions, and the constructors at the level where the
    /// type is found that are visible in <paramref name="scope"/> (rule 6.26.2).
    /// </summary>
    private static Candidates CandidatesOf(IEnumerable<FunctionLevel> functions, TypeLookup types, Scope scope)
        => SplitCandidates(functions
            .Append(new FunctionLevel(types.Level, types.Types.SelectMany(type => VisibleConstructorsOf(type, scope))))
            .OrderBy(static level => level.Level)
            .GroupBy(static level => level.Level, static level => level.Functions, static (_, functions) => functions.SelectMany(static f => f))) with
        {
            UnresolvedType = types.IsAmbiguous || types.IsErroneous ? types : null,
            MayMissConstructors = MayHaveOtherConstructors(types),
        };

    /// <summary>
    /// Gets the <see cref="ConstructorsOf"/> <paramref name="type"/> that are visible in <paramref name="scope"/>.
    /// </summary>
    private static IEnumerable<FunctionSymbol> VisibleConstructorsOf(NamedType type, Scope scope)
        => ConstructorsOf(type).Where(constructor => IsConstructorVisible(constructor, scope));

    /// <summary>
    /// Gets the constructors of <paramref name="type"/>, visible or not. Those of a .NET type are its
    /// public ones, also those that no program can use, or none if the type cannot be created. A .NET
    /// struct that declares none without parameters has one that gives its zero value (rule 10.12.1),
    /// unless it is one of Silk.
    /// </summary>
    private static IEnumerable<FunctionSymbol> ConstructorsOf(NamedType type)
    {
        if (type.Type is DeclaredTypeSymbol declaredType)
            return declaredType is ClassSymbol { IsAbstract: true } or InterfaceSymbol ? [] : KnownConstructorsOf(declaredType);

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
        var unusable = ImmutableArray.CreateBuilder<MetadataFunction>();
        var usable = ImmutableArray.CreateBuilder<ImmutableArray<FunctionSymbol>>();
        foreach (var level in levels)
        {
            var candidates = ImmutableArray.CreateBuilder<FunctionSymbol>();
            foreach (var function in level)
            {
                if (function is MetadataFunction { Obstacle: not null } blocked)
                    unusable.Add(blocked);
                else
                    candidates.Add(function);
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
    private void ReportUnusableCandidates(ArgumentList list, ImmutableArray<MetadataFunction> unusable)
    {
        var fitting = FittingByArityAndNames(unusable, ArgumentNames(list.Arguments));
        var blocked = LeastBlocked(fitting.Count > 0 ? fitting.Select(static fit => (MetadataFunction)fit.Function) : unusable);
        ReportObstacle(list.Name, blocked.DeclaringType, blocked.MemberName, blocked.Obstacle!);
    }

    /// <summary>
    /// Finds the property, field or constant <paramref name="memberName"/> of <paramref name="type"/>, which
    /// has no visible method of the name, or reports why the program cannot use what has the name.
    /// </summary>
    /// <param name="type">The type of the value, or the type itself, that the member is used through.</param>
    /// <param name="owner">Which of it and the classes that it extends has the name, a result of <see cref="FindOwner"/>.</param>
    /// <param name="memberName">The name.</param>
    /// <param name="name">Where the program names it.</param>
    /// <param name="isStatic">Whether it is used through the type itself.</param>
    /// <param name="context">The context of the use.</param>
    /// <param name="isCall">Whether the program calls it, so that a method may be meant.</param>
    private ValueMemberSymbol? FindValueMember(
        NamedType type, NamedType owner, string memberName, TextSpan name, bool isStatic, BindingContext context, bool isCall = false)
    {
        var site = UseSite.Of(type, isStatic, context.Scope);

        // The class may also inherit it from another type that its header lists, which has been reported.
        if (type.PlainSuperOf is { } user
            && MayInheritUnknownMember(user, memberName, isStatic)
            && !HasVisibleMember(type, memberName, site))
        {
            return null;
        }

        if (owner.Type is DeclaredTypeSymbol declaringType)
        {
            // An interface can have a property of its own beside a type of an unrelated one.
            if (declaringType.FindProperty(memberName) is { } own && IsVisible(own, site) || FindOwnNestedType(owner, memberName, context.Scope) is not { } nested)
                return FindProperty(type, declaringType, memberName, name, isStatic, site, isCall, context);

            // A nested type is used through its type, like a static member. One that failed has been reported, and one with an
            // unknown modifier may be used through a value, as an 'inner class' is.
            if (nested.Type != TypeSymbol.Error && nested.Type is not DeclaredTypeSymbol { Declaration.HasUnknownModifier: true })
                ReportWrongKind(memberName, name, type, isStatic: false, context);
            return null;
        }

        if (FindMember(owner, memberName, site) is { Declaring: var declaring, Member: { } found } usage)
        {
            switch (found)
            {
                case var _ when !usage.IsUsable:
                    ReportInaccessible(name, found.Name, usage.AsHidden(), site);
                    return null;
                case { Kind: MetadataMemberKind.Event }:
                    ReportObstacle(name, declaring, found.Name, MemberObstacle.Events);
                    return null;
                case { Kind: MetadataMemberKind.GenericNestedType }:
                    ReportObstacle(name, declaring, found.Name, MemberObstacle.GenericTypes);
                    return null;
                // A nested type is used through its type, like a static member.
                case { Kind: MetadataMemberKind.NestedType }:
                    ReportWrongKind(memberName, name, type, isStatic: false, context);
                    return null;
            }

            var member = FindUsableMember(declaring, found.Name, type.IsSuper);
            if (member.Obstacle is not { } obstacle)
            {
                // A type of the program, or an interface, may have the property from several interfaces.
                var isAmbiguous = declaring.IsInterface
                    && (isStatic ? member.IsStatic && ReportAmbiguousStaticMember((NamedTypeSymbol)type.Type, member, name, context)
                        : type.IsSuper ? ReportAmbiguousSuperProperty(type, member, name, site)
                        : InheritingTypeOf(type) is { } inheriting ? ReportAmbiguousProperty(inheriting, member, name, site)
                        : type.Definition is { IsInterface: true } dotNet && ReportAmbiguousPropertyInLibrary(dotNet, member, name, site.Scope));
                return isAmbiguous ? null : member;
            }

            ReportObstacle(name, declaring, member.Name, obstacle);
            return null;
        }

        // The member may be one of a base type that the references do not have.
        if (type.Definition is { LookupLevels.Missing: { } missing } definition)
            ReportObstacle(name, definition, memberName, missing);
        // An interface of another assembly may have it only through one that it extends.
        else if ((isStatic || type.Definition is not { } dotNet || !ReportExplicitInLibrary(dotNet, memberName, type.IsSuper, isCall, type.Receiver, name, context))
            && (isStatic || InheritingTypeOf(type) is not { } inheriting || !ReportExplicitMember(inheriting, memberName, type.IsSuper, isCall, type.Receiver, name, site, context))
            && (type.PlainSuperOf is not { } around || !ReportHiddenMember(around, memberName, name, site)))
        {
            ReportUnknownMember(type, memberName, name);
        }

        return null;
    }

    /// <summary>
    /// Reports that <paramref name="type"/> has no member <paramref name="name"/> for the code at <paramref name="span"/>, and,
    /// where the type or namespace that has it is hidden by the value before the dot, that the name there means the value (rule
    /// 6.26.3). A type that shares its simple name with the value has its full name in that message.
    /// </summary>
    private void ReportUnknownMember(NamedType type, string name, TextSpan span)
    {
        if (type.HiddenByValue is var (hiddenName, kind))
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownMemberOfHidingValue, span, type.Name == hiddenName ? type.FullName : type.Name, name, hiddenName, kind);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownMember, span, type.Name, name);
    }

    /// <summary>
    /// Gets the property, field or constant <paramref name="name"/>, which <paramref name="declaring"/>
    /// declares. An override that no program can use leaves the property it overrides, whose accessors
    /// run the override, unless it is used on <c>super</c>.
    /// </summary>
    private static MetadataValueMember FindUsableMember(MetadataTypeSymbol declaring, string name, bool isSuper = false)
    {
        var member = declaring.FindValueMember(name)
            ?? throw new UnreachableException($"'{declaring.FullName}' has a member '{name}'.");
        if (member.Obstacle is null || isSuper)
            return member;

        for (var overridden = (member as MetadataProperty)?.Overridden; overridden is not null; overridden = overridden.Overridden)
        {
            if (overridden.Obstacle is null)
                return overridden;
        }

        return member;
    }

    /// <summary>
    /// Reports that no program can use <paramref name="member"/> of <paramref name="type"/>.
    /// </summary>
    private void ReportObstacle(TextSpan name, MetadataTypeSymbol type, string member, MemberObstacle obstacle)
    {
        switch (obstacle.Kind)
        {
            case MemberObstacleKind.NeedsFeature:
                _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNeedsUnsupportedFeature, name, type.SilkName, member, obstacle.Text);
                break;
            case MemberObstacleKind.CannotBeUsed:
                _diagnostics.Report(DiagnosticDescriptors.Binder.UnusableMember, name, type.SilkName, member, obstacle.Text);
                break;
            case MemberObstacleKind.CannotBeCreated:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotCreateType, name, type.SilkName, obstacle.Text);
                break;
            case MemberObstacleKind.NeedsReference or MemberObstacleKind.NeedsOtherVersion:
                ReportMissingType(name, obstacle);
                break;
            default:
                throw new UnreachableException($"Unexpected obstacle '{obstacle.Kind}'.");
        }
    }

    /// <summary>
    /// Reports that what is at <paramref name="span"/> needs a type that the references do not have.
    /// </summary>
    private void ReportMissingType(TextSpan span, MemberObstacle missing)
        => _diagnostics.Report(
            missing.Kind == MemberObstacleKind.NeedsReference
                ? DiagnosticDescriptors.Binder.TypeNotReferenced
                : DiagnosticDescriptors.Binder.TypeNotInReferencedVersion,
            span,
            missing.Text,
            missing.Assembly ?? "");

    /// <summary>
    /// Gets whether <paramref name="method"/> is called by the name <paramref name="name"/>.
    /// </summary>
    private static bool IsNamed(MetadataMethod method, string name) => method.Name == name && !method.IsSpecialName;

    /// <summary>
    /// Gets whether <paramref name="method"/>, a method of a type, is called on the type and not on a value.
    /// </summary>
    private static bool IsStatic(FunctionSymbol method) => method is MetadataMethod { IsStatic: true };

    /// <summary>
    /// Gets whether <paramref name="function"/> is a method of a type.
    /// </summary>
    private static bool IsMethod(FunctionSymbol function) => function is MethodSymbol or MetadataMethod { IsConstructor: false };

    /// <summary>
    /// Gets whether <paramref name="function"/> is a method that is called on a value.
    /// </summary>
    private static bool IsInstanceMethod(FunctionSymbol function) => IsMethod(function) && !IsStatic(function);

    /// <summary>
    /// Gets whether <paramref name="method"/> has type parameters.
    /// </summary>
    private static bool IsGeneric(FunctionSymbol method) => method is MetadataMethod { Arity: > 0 };

    /// <summary>
    /// Gets whether <paramref name="function"/> creates a value of a type.
    /// </summary>
    private static bool IsConstructor(FunctionSymbol function) => function is ConstructorSymbol or ZeroValueConstructor or MetadataMethod { IsConstructor: true };
}
