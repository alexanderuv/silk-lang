using System.Collections.Immutable;
using System.Diagnostics;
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
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether <paramref name="type"/> itself has a member <paramref name="name"/> that <see cref="DeclareFailedMember"/>
    /// declared. A use of the name may mean that one, whatever other members have it.
    /// </summary>
    private bool HasFailedMember(DeclaredTypeSymbol type, string name) => _failedMembers.Contains((type, name));

    /// <summary>
    /// Gets whether <paramref name="type"/> or one of its supertypes has a failed member <paramref name="name"/> (see
    /// <see cref="HasFailedMember"/>), so that what a use of the name on the type means is not known.
    /// </summary>
    private bool MayMeanFailedMember(DeclaredTypeSymbol type, string name)
        => _failedMembers.Count > 0 && _types.SelfAndSupertypesOf(type).Any(declaring => HasFailedMember(declaring, name));

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of a value or before a dot, may have a failed member <paramref name="name"/>.
    /// On <c>super</c>, one of the code's own type counts too.
    /// </summary>
    private bool MayMeanFailedMember(NamedType type, string name)
        => InheritingTypeOf(type) is DeclaredTypeSymbol inheriting && MayMeanFailedMember(inheriting, name);

    /// <summary>
    /// Gets whether the member <paramref name="name"/> of <paramref name="type"/>, used at <paramref name="span"/>, may be a
    /// failed one, or on <c>super</c> one that a type above leaves out or must choose, so that nothing is reported about the use.
    /// Until that is known for every type, a use on <c>super</c> is also recorded (see <see cref="ForgetErrorsOfUndecidedMembers"/>).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="span">The name in the program, or the whole call, whose arguments are compared with the parameters.</param>
    private bool MayMeanFailedMember(NamedType type, string name, TextSpan span)
    {
        if (type.IsSuper)
            _earlyUsesOnSuper?.Add((type, name, span));
        return MayMeanFailedMember(type, name) || type.IsSuper && IsUndecidedOnSuper(type, name);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of <c>super</c>, or one of its supertypes has been reported for the member
    /// <paramref name="name"/> because it leaves it out or must choose one. The type that the code is in does not count.
    /// </summary>
    private bool IsUndecidedOnSuper(NamedType type, string name)
    {
        if (_undecidedMembers.Count == 0)
            return false;

        var above = type.PlainSuperOf is { } user ? _types.SelfAndSupertypesOf(user).Skip(1)
            : type.Type is DeclaredTypeSymbol listed ? _types.SelfAndSupertypesOf(listed)
            : [];
        return above.Any(inherited => _undecidedMembers.Contains((inherited, name)));
    }

    /// <summary>
    /// Gets whether nothing is reported about how the members <paramref name="name"/> of <paramref name="type"/> go with each
    /// other and with what the type inherits: one of them has failed, there or in a supertype, or the header of the type or of a
    /// supertype has an error, so that the type may inherit anything.
    /// </summary>
    private bool IsUnchecked(DeclaredTypeSymbol type, string name) => type.HasUnknownSupertypes || MayMeanFailedMember(type, name);

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member <paramref name="name"/> that is not known,
    /// from a type that is an error, or one that is an error itself. A struct does not
    /// inherit static ones unless it <see cref="ProgramTypes.ListsClass"/>, but an interface may have those of a .NET one.
    /// </summary>
    private bool MayInheritUnknownMember(DeclaredTypeSymbol type, string name, bool isStatic)
        => type.HasUnknownSupertypes && (!isStatic || type is not StructSymbol || _types.ListsClass(type))
            || _types.MayMeanTypeInInterface(type, name)
            || _failedMembers.Count > 0 && _types.SelfAndSupertypesOf(type).Any(inherited => inherited != type && HasFailedMember(inherited, name));

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member <paramref name="name"/> that is not known, and that no type which
    /// <paramref name="hides"/> it has from there. A class does not inherit the static members of an interface, so only a base class
    /// that is not known may have one for it.
    /// </summary>
    private bool MayInheritUnknownMember(DeclaredTypeSymbol type, string name, bool isStatic, Func<DeclaredTypeSymbol, bool> hides)
        => MayInheritUnknownMember(type, name, isStatic: false)
            && MayInheritFrom(type, hides, source => source is ClassSymbol @class
                ? @class.HasUnknownBaseClass || !isStatic && source.ListsUnknownTypes || source != type && HasFailedMember(source, name)
                : (!isStatic || type is InterfaceSymbol) && (source.ListsUnknownTypes || source != type && HasFailedMember(source, name)));

    /// <summary>
    /// Gets whether the simple name <paramref name="name"/> at <paramref name="context"/> may mean a
    /// member that the type around it inherits and that is not known, or a type (see
    /// <see cref="ProgramTypes.MayInheritUnknownType(string, Scope)"/>). Where there is no <c>self</c> yet, the name can mean only a static one.
    /// </summary>
    private bool MayInheritUnknownMember(string name, BindingContext context)
        => context.EnclosingType is { } type && MayInheritUnknownMember(type, name, isStatic: context.RunsBeforeObject)
            || _types.MayInheritUnknownType(name, context.Scope);

    /// <summary>
    /// Gets whether <paramref name="name"/>, which means nothing in the type around
    /// <paramref name="context"/>, may still mean a member that is not known there: one that the type
    /// inherits, or one of a class around it that has been reported itself.
    /// </summary>
    private bool MayMeanUnknownMember(string name, BindingContext context)
    {
        if (MayInheritUnknownMember(name, context))
            return true;

        for (var outer = context.EnclosingType?.DeclaringType; outer is not null; outer = outer.DeclaringType)
        {
            if (HasFailedMember(outer, name))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gets whether a call of <paramref name="name"/> on <paramref name="type"/>, or on a value of it, may mean a method that
    /// <paramref name="type"/> inherits and that is not known, whatever else has the name.
    /// </summary>
    private bool MayCallUnknownMethod(DeclaredTypeSymbol type, string name, bool isStatic)
        => MayInheritUnknownMember(type, name, isStatic, hiding => HidesInheritedMethods(hiding, name));

    /// <summary>
    /// Gets whether a call of <paramref name="name"/> on <paramref name="type"/>, that of a value or before a dot, may mean a method that is
    /// inherited and not known.
    /// </summary>
    private bool MayCallUnknownMethod(NamedType type, string name, bool isStatic)
        => InheritingTypeOf(type) is DeclaredTypeSymbol inheriting && MayCallUnknownMethod(inheriting, name, isStatic);

    /// <summary>
    /// Gets whether the simple name <paramref name="name"/>, called at <paramref name="context"/>, may mean a method that the
    /// type around it inherits and that is not known, or the constructor of a type that a class or interface around it inherits so.
    /// </summary>
    private bool MayCallUnknownMethod(string name, BindingContext context)
    {
        if (context.EnclosingType is { } type && MayCallUnknownMethod(type, name, isStatic: context.RunsBeforeObject))
            return true;

        // The names of nested types take long to look up, and nearly every program knows all its base classes.
        if (!context.Scope.TypesWithNestedAround.Any(around => _types.HierarchyOf(NamedTypeOf(around)).Any(static declaring => ExtendsUnknownClass(declaring.Type))))
            return false;

        foreach (var around in context.Scope.TypesWithNestedAround)
        {
            // A nested type that is known hides those of the name further out.
            if (_types.HierarchyOf(NamedTypeOf(around)).Any(declaring => _types.FindOwnNestedType(declaring, name, context.Scope) is not null))
                return false;
            if (MayInheritFrom(around, hiding => HidesInheritedMethods(hiding, name), ExtendsUnknownClass))
                return true;
        }

        return false;

        static bool ExtendsUnknownClass(TypeSymbol type) => type is ClassSymbol { HasUnknownBaseClass: true };
    }

    /// <summary>
    /// Gets whether a call on <paramref name="type"/>, or on a value of it, may mean a method that is not known instead of
    /// <paramref name="chosen"/>, because an unknown supertype may have one that fits better or returns a closer type. A constructor is not
    /// inherited, and a method that the type does not have was found further out if the call is one of a name alone, so these are known. On
    /// <c>super</c>, what the code's own type lists beside the base class counts only if that does not have the method.
    /// </summary>
    private bool MayCallUnknownInsteadOf(FunctionSymbol chosen, NamedType type)
    {
        if (!IsMethod(chosen))
            return false;

        var declaring = NamedTypeOf(chosen.ContainingType!).Type;
        var calledOn = type.PlainSuperOf is { } user && !_core.IsSubtype(type.Type, declaring) ? user : type.Type as DeclaredTypeSymbol;
        return calledOn is not null
            && (type.Receiver is not null || _core.IsSubtype(calledOn, declaring))
            && MayInheritUnknownMember(calledOn, chosen.Name, chosen.IsStatic, hiding => hiding == declaring);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member from it or a supertype of the program that
    /// <paramref name="mayGive"/> accepts, because no type that also has it from there <paramref name="hides"/> it.
    /// </summary>
    private bool MayInheritFrom(DeclaredTypeSymbol type, Func<DeclaredTypeSymbol, bool> hides, Func<DeclaredTypeSymbol, bool> mayGive)
    {
        DeclaredTypeSymbol[] types = [.. _types.SelfAndSupertypesOf(type)];
        return types.Any(source => mayGive(source) && !types.Any(hiding => hides(hiding) && _types.SelfAndSupertypesOf(hiding).Contains(source)));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> itself declares a property or a nested type <paramref name="name"/>, with which it
    /// would be an error if it inherited a method of the name. An <c>override</c> hides none in an interface, nor in a
    /// class where it overrides a property of a base class, or may override one of a base class that is not known.
    /// </summary>
    private bool HidesInheritedMethods(DeclaredTypeSymbol type, string name)
    {
        if (HasFailedMember(type, name))
            return false;
        if (type.FindProperty(name) is not { } property)
            return _types.BodyOf(type).LookupLocalType(name) is DeclaredTypeSymbol;

        return !property.IsOverride
            || type is not InterfaceSymbol
                && property.Overridden is null
                && !_types.SelfAndSupertypesOf(type).Any(static inherited => inherited is ClassSymbol { HasUnknownBaseClass: true });
    }
}
