using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members that a class inherits, used on <c>super</c> without dispatching to an override (rule 5.5.9), and the
/// labels of <c>self@T</c> and <c>super@T</c> (rule 5.5.10).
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

        if (type is not ClassSymbol @class)
        {
            // It reaches only the defaults of interfaces. One that the struct lists has been reported, and so has every
            // part of an interface that has code.
            if (type is not InterfaceSymbol && !type.HasUnknownSupertypes)
                ReportUnsupported(syntax.Span, $"'super' in a {type.KindName}");
            return error;
        }

        var baseType = BaseTypeOf(@class);
        if (syntax.BaseType is { } listed)
        {
            var named = BindType(listed, context.Scope);
            if (named == TypeSymbol.Error)
                return error;

            if (named is InterfaceSymbol @interface && @class.Interfaces.Contains(@interface))
            {
                baseType = named;
            }
            // A class that lists no base class extends 'Any', which it cannot list.
            else if (named != baseType || @class.BaseSpecifier is null)
            {
                if (!@class.HasUnknownSupertypes)
                {
                    var (current, other) = TypeNames.Of(@class, named);
                    _diagnostics.Report(DiagnosticDescriptors.Binder.SuperTypeNotListed, listed.Span, current, other);
                }

                return error;
            }
        }

        return baseType == TypeSymbol.Error ? error : new BoundSelfExpression(syntax, @class, isMutable: false) { SuperType = baseType };
    }

    /// <summary>
    /// Checks that <paramref name="label"/>, the <c>T</c> of <c>self@T</c> or <c>super@T</c>, if there is one, names
    /// <paramref name="type"/>, whose member the code is in, or reports why it cannot be used. No object of another type
    /// around the code is available there, because a nested class holds none (rule 4.6.6).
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

        _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownTypeLabel, span, name);
        return false;
    }

    /// <summary>
    /// Gets the type whose members are used on <paramref name="receiver"/>: its own type, or for <c>super</c> the base class
    /// or the interface between its angle brackets.
    /// </summary>
    private NamedType TypeOfMembers(ValueMeaning receiver)
        => receiver.Value is BoundSelfExpression { SuperType: { } baseType }
            ? NamedTypeOf(baseType) with { IsSuper = true, IsPlainSuper = receiver.Value.Syntax is SuperExpression { BaseType: null } }
            : NamedTypeOf(receiver.Value.Type) with { HiddenByValue = receiver.Hidden };

    /// <summary>
    /// Gets the type whose member <paramref name="name"/> is used, if <paramref name="type"/> is the base class that a
    /// <c>super</c> without a type means (see <see cref="NamedType.IsPlainSuper"/>): an interface that the class lists if it
    /// has the member and the base class has none (rule 5.5.9). One where the name is a property comes first, because a call
    /// considers the methods of all of them (see <see cref="MethodsOfListedInterfaces"/>). Any other type is returned as it is.
    /// </summary>
    private NamedType WithMemberOfSuper(NamedType type, string name, BindingContext context)
    {
        var site = new UseSite(context.Scope, Receiver: null);
        if (!type.IsPlainSuper || context.EnclosingType is not { } user || HasVisibleMember(type, name, site))
            return type;

        var listed = user.Interfaces.Select(NamedTypeOf)
            .Where(listed => HasVisibleMember(listed, name, site))
            .OrderBy(listed => HasMethod(FindOwner(listed, name, site), name, site))
            .FirstOrDefault();
        return listed is null ? type : listed with { IsSuper = true, IsPlainSuper = true };
    }

    /// <summary>
    /// Gets the methods <paramref name="name"/> of the interfaces that the type around <paramref name="context"/> lists, which
    /// a call on <c>super</c> can mean if the base class has none. Of several with the same parameters it is the first,
    /// because none of them has an implementation yet, so the call is an error whichever is meant.
    /// </summary>
    private ImmutableArray<FunctionSymbol> MethodsOfListedInterfaces(string name, BindingContext context)
    {
        List<FunctionSymbol> found = [];
        foreach (var listed in context.EnclosingType!.Interfaces)
        {
            foreach (var method in MethodsOf(NamedTypeOf(listed), name, isStatic: false, context.Scope).SelectMany(static level => level))
            {
                if (!found.Exists(other => HaveSameSignature(other, method)))
                    found.Add(method);
            }
        }

        return [.. found];
    }

    /// <summary>
    /// Checks that <paramref name="function"/>, which a call at <paramref name="name"/> chose, has an implementation to
    /// run if <paramref name="receiver"/> is <c>super</c>, or reports that it has none or that it needs an unsupported feature.
    /// </summary>
    private bool CheckMethodOfSuper(FunctionSymbol function, BoundExpression? receiver, TextSpan name)
    {
        if (receiver is not BoundSelfExpression { SuperType: { } superType })
            return true;

        switch (function)
        {
            // A value of an interface has these members, but the interface has no implementation of them.
            case not MethodSymbol when superType is InterfaceSymbol:
                ReportUnsupported(name, "Using a member of 'Any' on 'super' of an interface");
                return false;
            case MethodSymbol { IsAbstract: true } method:
                _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberOfSuper, name, method.DeclaringType.Name, method.Name);
                return false;
            // A virtual call would run the override that no program can name, but this one would skip it.
            case MetadataMethod { NamedBy: { Obstacle: { } obstacle } implementation }:
                ReportObstacle(name, implementation.DeclaringType, implementation.MemberName, obstacle);
                return false;
            case MetadataMethod { IsAbstract: true } method:
                _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberOfSuper, name, method.DeclaringType.SilkName, method.Name);
                return false;
            default:
                return true;
        }
    }

    /// <summary>
    /// Checks that <paramref name="member"/>, used at <paramref name="name"/>, has accessors to run if it is a property of
    /// the program and <paramref name="receiver"/> is <c>super</c>, or reports that it is <c>abstract</c>.
    /// </summary>
    private bool CheckPropertyOfSuper(ValueMemberSymbol member, BoundExpression? receiver, TextSpan name)
    {
        if (receiver is not BoundSelfExpression { SuperType: not null } || member is not PropertySymbol { IsAbstract: true, DeclaringType: { } type })
            return true;

        _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberOfSuper, name, type.Name, member.Name);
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
        if (receiver is not BoundSelfExpression { SuperType: not null })
            return true;

        for (var property = member as MetadataProperty; property is not null; property = property.Overridden)
        {
            if (accessorOf(property) is not { Method: { } method } || method.DeclaringType != property.DeclaringType)
                continue;

            if (method.Obstacle is { } obstacle)
                ReportObstacle(name, property.DeclaringType, property.MemberName, obstacle);
            else if (method.IsAbstract)
                _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberOfSuper, name, property.DeclaringType.SilkName, property.MemberName);
            else
                return true;

            return false;
        }

        return true;
    }
}
