using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members that a type inherits, used on <c>super</c> without dispatching to an override, and the
/// labels of <c>self@T</c> and <c>super@T</c>.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds <c>super</c>, or reports why it cannot be used.
    /// </summary>
    /// <param name="syntax">The <c>super</c>, with the base type and the label that it may have.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="isMemberUsed">Whether it is before the <c>.</c> of a member. Nothing else can be done with it.</param>
    /// <returns>
    /// The object that the code runs on, whose members are those of the base class or the interface (see
    /// <see cref="TypeOfMembers"/>).
    /// </returns>
    private BoundExpression BindSuperExpression(SuperExpression syntax, BindingContext context, bool isMemberUsed)
    {
        var error = new BoundErrorExpression(syntax);
        if (context.EnclosingType is not { } type)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SuperOutsideMember, syntax.Span);
            return error;
        }

        if (!CheckTypeLabel(syntax.Label, type))
            return error;

        var misuse = context switch
        {
            { DefaultOf: not null } => DiagnosticDescriptors.Binder.SuperInDefaultValue,
            { IsInDelegation: true } => DiagnosticDescriptors.Binder.SelfInDelegation,
            { IsInBaseCall: true } => DiagnosticDescriptors.Binder.SelfInBaseArguments,
            _ when !isMemberUsed => DiagnosticDescriptors.Binder.SuperWithoutMember,
            _ => null,
        };
        if (misuse is not null)
        {
            // Those about 'self' name what is used.
            _diagnostics.Report(misuse, syntax.Span, "super");
            return error;
        }

        // In a struct or an interface it reaches only the defaults of interfaces, one of which may not be known.
        var baseType = type is ClassSymbol @class ? _types.BaseTypeOf(@class) : type.HasUnknownSupertypes ? TypeSymbol.Error : TypeSymbol.Any;
        if (syntax.BaseType is { } listed)
        {
            var named = BindType(listed, context.Scope);
            if (named == TypeSymbol.Error)
                return error;

            if (named is NamedTypeSymbol { IsInterface: true } @interface && type.Interfaces.Contains(@interface))
            {
                baseType = named;
            }
            // A type that lists no base class has the members of 'Any', which it cannot list.
            else if (named != baseType || type is not ClassSymbol { BaseSpecifier: not null })
            {
                if (!type.HasUnknownSupertypes)
                {
                    var (current, other) = TypeNames.Of(type, named);
                    _diagnostics.Report(DiagnosticDescriptors.Binder.SuperTypeNotListed, listed.Span, current, other);
                }

                return error;
            }
        }

        return baseType == TypeSymbol.Error ? error : new BoundSelfExpression(syntax, type, isMutable: false) { SuperType = baseType, CanBeCast = !context.IsConstruction };
    }

    /// <summary>
    /// Checks that <paramref name="label"/>, the <c>T</c> of <c>self@T</c> or <c>super@T</c>, if there is one, names
    /// <paramref name="type"/>, whose member the code is in, or reports why it cannot be used. No object of another type
    /// around the code is available there, because a nested class holds none.
    /// </summary>
    private bool CheckTypeLabel(Token? label, DeclaredTypeSymbol type)
    {
        if (label is not { Value: string name, Span: var span } || name == type.Name)
            return true;

        for (var outer = type.DeclaringType; outer is not null; outer = outer.DeclaringType)
        {
            if (outer.Name != name)
                continue;

            _diagnostics.Report(DiagnosticDescriptors.Binder.TypeLabelWithoutObject, span, name);
            return false;
        }

        _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownTypeLabel, span, NotesOnSimilar(span, name, [type.Name]), name);
        return false;
    }

    /// <summary>
    /// Gets the type whose members are used on <paramref name="receiver"/>: its own type, or for <c>super</c> the base class
    /// or the interface between its angle brackets.
    /// </summary>
    private NamedType TypeOfMembers(ValueMeaning receiver)
        => receiver.Value is BoundSelfExpression { SuperType: { } baseType }
            ? NamedTypeOf(baseType) with { IsSuper = true, Receiver = receiver.Value, PlainSuperOf = receiver.Value.Syntax is SuperExpression { BaseType: null } ? receiver.Value.Type as DeclaredTypeSymbol : null }
            : NamedTypeOf(receiver.Value.Type) with { HiddenByValue = receiver.Hidden, NamedByValue = receiver.OfSameName, Receiver = receiver.Value };

    /// <summary>
    /// Gets the error of the use at <paramref name="span"/> of a member <paramref name="name"/> on <c>super</c>, which can mean each of
    /// <paramref name="defaults"/>. The <c>super</c> has the members of <paramref name="type"/>.
    /// </summary>
    private Diagnostic AmbiguousSuperError(NamedType type, string name, IReadOnlyList<ValueSymbol> defaults, TextSpan span, UseSite site)
    {
        var names = new TypeNames(defaults.Select(OwnerOf));
        string[] members = [.. defaults.Select(member => $"'{names.Of(OwnerOf(member))}.{name}'")];
        ImmutableArray<string> advice = type.PlainSuperOf is { } user
            ? [.. defaults
                .Select(member => FindListedWith(user, member, site))
                .OfType<NamedTypeSymbol>()
                .Select(listed => $"'super<{TokenSpelling.InCode(NameIn(_types, listed, site.Scope))}>'")]
            : [];
        return new(
            DiagnosticDescriptors.Binder.AmbiguousSuperMember,
            span,
            [.. defaults.SelectMany(member => NotesAt(DeclaredAtOf(member), names.Of(OwnerOf(member)), name))],
            name,
            ListOf([.. members], "or"),
            advice is [] ? "" : $"; name one with {ListOf(advice, "or")}");
    }

    /// <summary>
    /// Finds the base type that the header of <paramref name="type"/> lists and that <c>super&lt;T&gt;</c> can name to mean
    /// <paramref name="default"/> and no other default: its interface, or else the first type that has it from there.
    /// </summary>
    /// <returns>The type, or <see langword="null"/> if there is none.</returns>
    private NamedTypeSymbol? FindListedWith(DeclaredTypeSymbol type, ValueSymbol @default, UseSite site)
    {
        List<NamedTypeSymbol> listed = [.. type.Interfaces];
        if (type is ClassSymbol { BaseSpecifier: not null } @class && _types.BaseTypeOf(@class) is NamedTypeSymbol baseClass)
            listed.Add(baseClass);
        return listed.Find(other => other == @default.ContainingType) ?? listed.Find(HasOnlyDefault);

        bool HasOnlyDefault(NamedTypeSymbol inheriting)
        {
            var members = _inherited.EffectiveMembersOf(inheriting, @default.Name, isSuper: true, site);
            if (inheriting.IsInterface)
                members = _inherited.WithoutOverridden(members.Union(PublicMembersOf(inheriting).Where(own => own.Name == @default.Name)));
            return members
                .Where(member => !IsAbstract(member) && MemberSignatures.AreSameMember(member, @default))
                .Select(member => _inherited.NamedOnSuper(member, site))
                .Distinct()
                .ToArray() is [var only] && only == @default;
        }
    }

    /// <summary>
    /// Checks that <paramref name="function"/>, which a call at <paramref name="name"/> chose, has an implementation to
    /// run if <paramref name="receiver"/> is <c>super</c>, or reports that it has none or that it needs an unsupported feature.
    /// </summary>
    /// <param name="function">The function.</param>
    /// <param name="hiddenOverride">The override that runs instead of it, if any (see <see cref="FindHiddenOverride"/>).</param>
    /// <param name="receiver">The value that it is called on, if any.</param>
    /// <param name="name">Where the call names it.</param>
    private bool CheckMethodOfSuper(FunctionSymbol function, FunctionSymbol? hiddenOverride, BoundExpression? receiver, TextSpan name)
    {
        if (receiver is not BoundSelfExpression { SuperType: { } superType } super)
            return true;

        switch (hiddenOverride ?? function)
        {
            case MetadataMethod hidden when hidden == hiddenOverride:
                ReportHiddenOnSuper(hidden, function, super, name);
                return false;
            case MetadataMethod { DeclaringType.IsInterface: true } method when !CheckRunsOnSuper(method, super, name):
                return false;
            case MetadataMethod { DeclaringType.IsInterface: true, IsAbstract: false }:
                return true;
            // The members of 'Any' that a struct or an interface has are no defaults of an interface.
            case { ContainingType.IsInterface: not true } when receiver.Type is not ClassSymbol:
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.SuperOutsideClassReachesOnlyDefaults, name, DescribeKind((DeclaredTypeSymbol)receiver.Type), function.Name);
                return false;
            // A value of an interface has these members, but the interface has no implementation of them.
            case { ContainingType.IsInterface: not true } when superType.IsInterface:
                ReportUnsupported(name, "Using a member of 'Any' on 'super' of an interface");
                return false;
            case MethodSymbol { IsAbstract: true }:
                ReportAbstractOnSuper(super, function.EnclosingType!.Name, function.Name, name);
                return false;
            // A virtual call would run the override that no program can name, but this one would skip it.
            case MetadataMethod { NamedBy: { Obstacle: { } obstacle } implementation }:
                ReportObstacle(name, implementation.DeclaringType, implementation.MemberName, obstacle);
                return false;
            case MetadataMethod { IsAbstract: true } method:
                ReportAbstractOnSuper(super, method.DeclaringType.SilkName, method.Name, name);
                return false;
            default:
                return true;
        }
    }

    /// <summary>
    /// Checks that the body of <paramref name="method"/>, one of a .NET interface, is the one that <paramref name="super"/>
    /// means at <paramref name="name"/>, or reports that another .NET interface has one instead that no program can call.
    /// </summary>
    private bool CheckRunsOnSuper(MetadataMethod method, BoundSelfExpression super, TextSpan name)
    {
        var isReplaced = IsReplacedOnSuper(method, super);
        if (isReplaced)
            ReportUnsupported(name, "Using a member on 'super' that a .NET type implements explicitly");
        return !isReplaced;
    }

    /// <summary>
    /// Gets whether another .NET interface has a body instead of <paramref name="method"/>, one of a .NET interface, that no
    /// program can call on <paramref name="super"/>.
    /// </summary>
    private bool IsReplacedOnSuper(MetadataMethod method, BoundSelfExpression super)
    {
        return super switch
        {
            { InheritingType: { } inheriting }
                => inheriting.InterfacesOfDotNetBase.Concat(inheriting.AllInterfaces).Any(type => UnnamedOverridesOf(inheriting, type).Any(IsOfMethod)),
            // The overrides in an interface of a Silk assembly are members that the program names itself.
            { SuperType: MetadataTypeSymbol listed }
                => listed.AllInterfaces.OfType<MetadataTypeSymbol>().Prepend(listed).Any(type => !type.IsSilkInterface && type.ExplicitImplementations.Any(IsOfMethod)),
            _ => false,
        };

        bool IsOfMethod((MetadataMethod Overridden, bool IsAbstract) other) => other.Overridden == method;
    }

    /// <summary>
    /// Reports the use at <paramref name="span"/> of the member <paramref name="name"/> of <paramref name="owner"/> on
    /// <paramref name="super"/>, although it is <c>abstract</c>, unless the header of the type that the code is in has an error, so
    /// that the type may inherit an implementation.
    /// </summary>
    private void ReportAbstractOnSuper(BoundSelfExpression super, string owner, string name, TextSpan span)
    {
        if (super.Type is not DeclaredTypeSymbol { HasUnknownSupertypes: true })
            _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberOfSuper, span, owner, name);
    }

    /// <summary>
    /// Reports the use at <paramref name="name"/> of <paramref name="named"/> on <c>super</c>, where <paramref name="running"/>
    /// takes its place: an override in an interface of a library that the program cannot use, so .NET allows no call of it.
    /// </summary>
    private void ReportHiddenOnSuper(FunctionSymbol running, ValueSymbol named, BoundSelfExpression super, TextSpan name)
    {
        if (running.IsAbstract)
            ReportAbstractOnSuper(super, OwnerOf(named).Name, named.Name, name);
        else
            ReportUnsupported(name, "Using a member on 'super' that an interface which the program cannot use overrides");
    }

    /// <summary>
    /// Checks that <paramref name="member"/>, used at <paramref name="name"/>, has accessors to run if it is a property of
    /// the program and <paramref name="receiver"/> is <c>super</c>, or reports that it is <c>abstract</c>.
    /// </summary>
    private bool CheckPropertyOfSuper(ValueMemberSymbol member, BoundExpression? receiver, TextSpan name)
    {
        if (receiver is not BoundSelfExpression { SuperType: not null } super
            || member is not PropertySymbol { DeclaringType: { } type } property
            || !super.FindRunning(property.Getter).IsAbstract)
        {
            return true;
        }

        ReportAbstractOnSuper(super, type.Name, member.Name, name);
        return false;
    }

    /// <summary>
    /// Checks that <paramref name="member"/>, assigned at <paramref name="name"/>, has a getter to run if it is a .NET property
    /// without a setter and <paramref name="receiver"/> is <c>super</c>, or reports that it is <c>abstract</c>. That says more than
    /// the missing setter, as for one of the program (see <see cref="CheckPropertyOfSuper"/>).
    /// </summary>
    private bool CheckSetterlessOfSuper(MetadataValueMember member, BoundExpression? receiver, TextSpan name)
    {
        if (receiver is not BoundSelfExpression { SuperType: not null } super
            || member is not MetadataProperty { Setter: null, Getter.Method: { } getter }
            || !(InterfacesOnSuperOf(super) is { } type ? BoundSelfExpression.FindRunning(getter, type) : getter).IsAbstract
            || getter.DeclaringType.IsInterface && IsReplacedOnSuper(getter, super))
        {
            return true;
        }

        ReportAbstractOnSuper(super, member.DeclaringType.SilkName, member.MemberName, name);
        return false;
    }

    /// <summary>
    /// Checks an accessor of <paramref name="member"/>, if that is a .NET property, as <see cref="CheckMethodOfSuper"/>
    /// checks a method. The accessors of one property can come from different classes, since an override may leave one out.
    /// </summary>
    /// <param name="name">Where the program names the property.</param>
    /// <param name="member">The member.</param>
    /// <param name="receiver">The value whose member it is, or <see langword="null"/> for a static one.</param>
    /// <param name="accessorOf">Gets the accessor of a property.</param>
    private bool CheckAccessorOfSuper(
        TextSpan name, MetadataValueMember member, BoundExpression? receiver, Func<MetadataProperty, MetadataAccessor?> accessorOf)
    {
        if (receiver is not BoundSelfExpression { SuperType: not null } super)
            return true;

        // An interface that the code cannot see may override it (see 'NamedOnSuper').
        if (member is MetadataProperty { DeclaringType.IsInterface: true } ofInterface && accessorOf(ofInterface)?.Method is { } named)
        {
            var running = InterfacesOnSuperOf(super) is { } type ? BoundSelfExpression.FindRunning(named, type) : named;
            if (running is AccessorSymbol { IsAbstract: false })
                return true;
            if (running is MetadataMethod && running != named && !CanUseOwnerOf((NamedTypeSymbol)super.Type, running))
            {
                ReportHiddenOnSuper(running, member, super, name);
                return false;
            }

            if (!CheckRunsOnSuper(named, super, name))
                return false;
        }

        for (var property = member as MetadataProperty; property is not null; property = property.Overridden)
        {
            if (accessorOf(property) is not { Method: { } method } || method.DeclaringType != property.DeclaringType)
                continue;

            if (method.Obstacle is { } obstacle)
                ReportObstacle(name, property.DeclaringType, property.MemberName, obstacle);
            else if (method.IsAbstract)
                ReportAbstractOnSuper(super, property.DeclaringType.SilkName, property.MemberName, name);
            else
                return true;

            return false;
        }

        return true;
    }

    /// <summary>
    /// Finds the override that runs where the code at <paramref name="site"/> names <paramref name="function"/> on
    /// <paramref name="super"/> because it cannot see the interface of the override (see <see cref="InheritedMembers.NamedOnSuper"/>).
    /// </summary>
    /// <returns>The override, or <see langword="null"/> if <paramref name="function"/> itself runs.</returns>
    private FunctionSymbol? FindHiddenOverride(FunctionSymbol function, BoundSelfExpression super, UseSite site)
        => function.ContainingType is { IsInterface: true } && InterfacesOnSuperOf(super) is { } type
            ? _inherited.RunningOnSuper(type, function.Name, site).Find(running => running != function && _inherited.NamedOnSuper(running, site) == function)
            : null;

    /// <summary>
    /// Gets the type whose interfaces the members of <paramref name="super"/> come from (see
    /// <see cref="BoundSelfExpression.InheritingType"/>), also if it is a class of a library.
    /// </summary>
    private static NamedTypeSymbol? InterfacesOnSuperOf(BoundSelfExpression super)
        => super.InheritingType ?? (NamedTypeSymbol?)(super.SuperType as MetadataTypeSymbol);
}
