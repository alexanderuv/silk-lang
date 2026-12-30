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
/// The members that a type inherits from its base classes, and which of them one of the type overrides or hides.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// What the errors call a .NET event.
    /// </summary>
    public const string EventKindName = "event";

    /// <summary>
    /// Finds the closest member that <paramref name="type"/> inherits and that <paramref name="member"/>, a method,
    /// property or nested type of it, would hide: one with the same name, except that a method hides only a
    /// method with the same parameter types, and that a nested type can have the name of another. What is nullable in the parameters
    /// does not count, because .NET cannot tell such methods apart. A member that the type cannot use does not count (see
    /// <see cref="IsInherited(Visibility, DeclaredTypeSymbol, DeclaredTypeSymbol)"/>),
    /// and neither does a .NET one that a subclass in another assembly cannot use. A property that should override the
    /// inherited one has been reported.
    /// </summary>
    /// <returns>
    /// The type that declares the member, the member itself if it is a method or property, or a nested type of the program, and its
    /// kind, or <see langword="null"/> if there is none.
    /// </returns>
    public (TypeSymbol Declaring, Symbol? Member, string Kind)? FindMemberHiddenBy(DeclaredTypeSymbol type, Symbol member)
    {
        const string Method = "method";
        const string Type = "type";
        var name = member.Name;
        foreach (var declaring in _types.HierarchyOf(NamedTypeOf(type)).Skip(1))
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                if (declared.FindProperty(name) is { } property && IsInherited(property, type))
                {
                    return member is PropertySymbol && FindReasonNotToOverride(property) is null
                        ? null
                        : (declared, property, property.KindName);
                }

                if (declared.Methods.FirstOrDefault(method => method.Name == name && IsInherited(method, type) && Hides(method)) is { } hidden)
                    return (declared, hidden, Method);
                if (member is not TypeSymbol && _types.BodyOf(declared).LookupLocalType(name) is DeclaredTypeSymbol nested && IsInherited(nested.Visibility, declared, type))
                    return (declared, nested, Type);
                continue;
            }

            foreach (var owner in declaring.Levels.SelectMany(static level => level))
            {
                if (owner.Methods.Concat(owner.ProtectedMethods).FirstOrDefault(method => method.IsNamed(name) && Hides(method) && IsInheritedIfLeftOut(declaring, method)) is { } hiddenInDotNet)
                    return (owner.SilkType, hiddenInDotNet, Method);
                if (owner.FindOtherMember(name) is not { Kind: not MetadataMemberKind.Method } other || !other.IsPublic && other.Visibility != Visibility.Protected.Keyword)
                    continue;

                switch (other.Kind)
                {
                    case MetadataMemberKind.Event:
                        return (owner.SilkType, null, EventKindName);
                    case MetadataMemberKind.PropertyOrField when owner.FindValueMember(name) is { } value && IsInheritedIfLeftOut(declaring, value):
                        return member is PropertySymbol && FindReasonNotToOverride(value) is null ? null : (owner.SilkType, value, value.KindName);
                    case MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType when member is not TypeSymbol:
                        return (owner.SilkType, null, Type);
                }
            }
        }

        if (type.AllInterfaces.OfType<MetadataTypeSymbol>()
            .FirstOrDefault(inherited => inherited.FindOtherMember(name) is { Kind: MetadataMemberKind.Event, IsPublic: true }) is { } withEvent)
        {
            return (withEvent, null, EventKindName);
        }

        if (FindStaticHiddenBy(type, member) is { } @static)
            return (@static.ContainingType!, @static, @static is FunctionSymbol ? Method : ((ValueMemberSymbol)@static).KindName);

        if (type is InterfaceSymbol
            && ProgramTypes.InterfacesWith(type.AllInterfaces, name, _types.MembersOf(type)).FirstOrDefault(
                inherited => inherited.FindOtherMember(name) is { Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType }) is { } around)
        {
            return (around, null, Type);
        }

        List<ValueSymbol> ofInterfaces = [.. InheritedFromInterfaces(type, name).Where(inherited => !IsHiddenInDotNet(type, inherited))];
        var ofInterface = ofInterfaces.Find(inherited => IsHiddenInInterface(inherited, member)) ?? WithoutOverridden(ofInterfaces).Find(IsLikeButForNull);
        return ofInterface is null ? null : (OwnerOf(ofInterface), ofInterface, ofInterface is FunctionSymbol ? Method : "property");

        bool Hides(FunctionSymbol inherited)
            => member is not FunctionSymbol method || MemberSignatures.HaveSameParameters(inherited, method, LookupLevels.Of(type));

        // A class or struct that lacks an implementation of an abstract one is reported for that.
        bool IsLikeButForNull(ValueSymbol inherited)
            => member is FunctionSymbol method
                && inherited is FunctionSymbol other
                && (type is InterfaceSymbol || !IsAbstractIn(type, other))
                && MemberSignatures.DifferOnlyInNull(other, method, LookupLevels.Of(type));
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> of a type would hide <paramref name="inherited"/>, one of an interface with its
    /// name. An interface declares no nested types. A member of the kind of the inherited one implements it instead, or must be marked
    /// <c>override</c> to do so.
    /// </summary>
    public bool IsHiddenInInterface(ValueSymbol inherited, Symbol member)
        => member is TypeSymbol || inherited is FunctionSymbol != member is FunctionSymbol;

    /// <summary>
    /// Gets whether <paramref name="type"/> can use a member of <paramref name="declaring"/>, one of its base classes,
    /// that has <paramref name="visibility"/>. Only a class nested in that one can use a <c>private</c> member.
    /// Another class ignores it, and may have a member of the same name.
    /// </summary>
    private bool IsInherited(Visibility visibility, DeclaredTypeSymbol declaring, DeclaredTypeSymbol type)
        => visibility != Visibility.Private || IsVisibleWithoutInheritance(visibility, declaring, _types.MembersOf(type));

    /// <summary>
    /// Gets whether <paramref name="type"/> can use <paramref name="method"/>, one of a base class.
    /// </summary>
    private bool IsInherited(MethodSymbol method, DeclaredTypeSymbol type) => IsInherited(method.Visibility, method.DeclaringType, type);

    /// <inheritdoc cref="IsInherited(MethodSymbol, DeclaredTypeSymbol)"/>
    /// <param name="property">The property.</param>
    /// <param name="type">The type that inherits it.</param>
    public bool IsInherited(PropertySymbol property, DeclaredTypeSymbol type) => IsInherited(property.Visibility, property.DeclaringType!, type);

    /// <summary>
    /// Finds the closest method that <paramref name="type"/> inherits from a base class and that .NET cannot tell from
    /// <paramref name="method"/>, one of that type: their parameters differ at most in what may be null.
    /// </summary>
    public FunctionSymbol? FindInheritedInDotNet(MethodSymbol method, DeclaredTypeSymbol type)
        => InheritedMethodsOf(type, method.Name).FirstOrDefault(inherited => MemberSignatures.HaveSameParameters(inherited, method, LookupLevels.Of(type)));

    /// <summary>
    /// Gets the methods <paramref name="name"/> that <paramref name="type"/> inherits, from the closest base class out,
    /// without those that it cannot use (see <see cref="IsInherited(MethodSymbol, DeclaredTypeSymbol)"/>). The .NET ones that a subclass in another
    /// assembly cannot use are not among them either.
    /// </summary>
    public IEnumerable<FunctionSymbol> InheritedMethodsOf(DeclaredTypeSymbol type, string name)
    {
        var bases = _types.HierarchyOf(NamedTypeOf(type)).Skip(1);
        // A .NET class is there with those that it extends itself.
        if (type is not ClassSymbol { DotNetBaseClass: not null })
            bases = bases.Append(NamedTypeOf(TypeSymbol.Any));

        return bases.SelectMany(declaring => declaring.Type is DeclaredTypeSymbol declared
            ? declared.Methods.Where(method => method.Name == name && IsInherited(method, type))
            : declaring.Levels
                .SelectMany(static level => level)
                .SelectMany(static owner => owner.Methods.Concat(owner.ProtectedMethods))
                .Where(method => method.IsNamed(name) && IsInheritedIfLeftOut(declaring, method))
                .AsEnumerable<FunctionSymbol>());
    }

    /// <summary>
    /// Gets whether a member of type <paramref name="actual"/> can override one of the supertype <paramref name="expected"/>:
    /// a value of it is already one of the other, without boxing or a <c>Nullable</c>. A struct that
    /// <see cref="ProgramTypes.ListsClass"/> may be meant to be a class.
    /// </summary>
    public bool IsSubtypeForOverride(TypeSymbol actual, TypeSymbol expected)
        => actual.HasValue && (!actual.IsValueType || _types.ListsClass(actual.NonNullable)) && (_core.IsSubtypeWithNull(actual, expected) || _types.MayDeriveFrom(actual, expected));

    /// <summary>
    /// Gets the properties <paramref name="name"/> of the base classes of <paramref name="type"/> in the program that it can use, the closest
    /// first.
    /// </summary>
    private IEnumerable<PropertySymbol> InheritedPropertiesOfProgram(DeclaredTypeSymbol type, string name)
        => _types.HierarchyOf(NamedTypeOf(type)).Skip(1)
            .Select(declaring => (declaring.Type as DeclaredTypeSymbol)?.FindProperty(name))
            .OfType<PropertySymbol>()
            .Where(property => IsInherited(property, type));

    /// <summary>
    /// Gets the properties <paramref name="name"/> that <paramref name="type"/> inherits, from the closest base class out:
    /// each a <see cref="PropertySymbol"/>, or a <see cref="MetadataProperty"/>, which is the last. Those that it cannot
    /// use (see <see cref="IsInherited(PropertySymbol, DeclaredTypeSymbol)"/>) are not among them, and neither are the
    /// .NET ones that a subclass in another assembly cannot use.
    /// </summary>
    private IEnumerable<ValueMemberSymbol> InheritedPropertiesOf(DeclaredTypeSymbol type, string name)
    {
        foreach (var property in InheritedPropertiesOfProgram(type, name))
            yield return property;

        // The base classes of .NET come after those of the program.
        foreach (var declaring in _types.HierarchyOf(NamedTypeOf(type)).Where(static declaring => declaring.Type is not DeclaredTypeSymbol))
        {
            // A use means the property of an interface or a base class instead, but the override is one of both.
            if (declaring.Definition?.LeftOutMembers.FirstOrDefault(member => member.Name == name && IsInheritedIfLeftOut(declaring, member)) is MetadataProperty leftOut)
            {
                yield return leftOut;
            }
            else if (_members.FindMember(declaring, name, new UseSite(_types.MembersOf(type), type)) is { Declaring: var owner, Member.Kind: MetadataMemberKind.PropertyOrField }
                && owner.FindValueMember(name) is MetadataProperty { IsVisibleToDerivedTypes: true } dotNet)
            {
                yield return dotNet;
                yield break;
            }
        }
    }
}
