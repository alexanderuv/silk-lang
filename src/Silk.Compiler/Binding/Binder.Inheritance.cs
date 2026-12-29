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

/// <summary>
/// The base class of each class and what a class inherits from it. The call of its
/// constructor is in <c>Binder.BaseConstructor.cs</c>.
/// </summary>
internal sealed partial class Binder
{
    // The errors at the subclasses and the 'open' members of each class because it cannot be extended.
    private readonly Dictionary<ClassSymbol, List<Diagnostic>> _errorsOfFinalClasses = [];
    // The classes that have been reported because they leave out members.
    private readonly HashSet<ClassSymbol> _classesThatLeaveOutMembers = [];

    /// <summary>
    /// Reports what is wrong with the base classes and the interfaces of the types of the program, before any member is declared.
    /// </summary>
    private void CheckSupertypes()
    {
        foreach (var type in _types.InOrder)
            CheckHeader(type);
        foreach (var (type, listed) in _types.Cycles)
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseTypeCycle, listed.Span, type.Name);

        foreach (var type in _types.InOrder.OfType<ClassSymbol>())
        {
            // To make a final class of a cycle 'open' would not help.
            if (_types.ListedBaseClassOf(type) is { MayBeExtended: false } listed && !_types.IsOnCycleOfClasses(type))
                ReportFinalClassExtended(type, listed);
        }

        foreach (var type in _types.InOrder)
            CheckSupertypesAreVisible(type);
        foreach (var type in _types.InOrder)
            CheckRequiredDotNetMembers(type);
    }

    private void ReportFinalClassExtended(ClassSymbol type, ClassSymbol listed)
        => AddErrorOfFinalClass(listed, _diagnostics.Report(
            DiagnosticDescriptors.Binder.FinalClassExtended, _types.WhereListed(type, listed).Span, NamedTypeOf(listed).Name, ModifierAdvice.InsteadOnClass(listed, ModifierKind.Open)));

    private void AddErrorOfFinalClass(ClassSymbol type, Diagnostic error)
    {
        if (!_errorsOfFinalClasses.TryGetValue(type, out var errors))
            _errorsOfFinalClasses.Add(type, errors = []);
        errors.Add(error);
    }

    /// <summary>
    /// Takes back that a class cannot be extended, at its subclasses and at its <c>open</c> members, if it leaves out a member:
    /// it may be meant to be <c>abstract</c>. So may each class below it, which has not been checked for what it leaves out. A
    /// class that is marked <c>final</c> is not meant to be <c>abstract</c>.
    /// </summary>
    private void ForgetErrorsOfClassesMeantToBeAbstract()
    {
        HashSet<ClassSymbol> found = [.. _classesThatLeaveOutMembers];
        Queue<ClassSymbol> pending = new(found);
        HashSet<Diagnostic> forgotten = [];
        while (pending.TryDequeue(out var type))
        {
            if (type.IsMarkedFinal)
                continue;

            forgotten.UnionWith(_errorsOfFinalClasses.GetValueOrDefault(type, []));
            foreach (var subclass in _types.InOrder.OfType<ClassSymbol>())
            {
                if (_types.ListedBaseClassOf(subclass) == type && found.Add(subclass))
                    pending.Enqueue(subclass);
            }
        }

        _programDiagnostics.Remove(forgotten);
    }

    /// <summary>
    /// Reports what is wrong with the types that the header of <paramref name="type"/> lists, each on its own and beside the others.
    /// </summary>
    private void CheckHeader(DeclaredTypeSymbol type)
    {
        HashSet<NamedTypeSymbol> interfaces = [];
        NamedTypeSymbol? baseClass = null;
        foreach (var listed in _types.HeaderOf(type))
        {
            CheckListedType(listed, type);
            if (listed is not ListedType.Supertype { Type: var supertype, Specifier: var specifier })
                continue;

            if (supertype.IsInterface)
                CheckListedInterface(supertype, specifier, isRepeated: !interfaces.Add(supertype));
            else if (baseClass is null)
                baseClass = supertype;
            else
                _diagnostics.Report(DiagnosticDescriptors.Binder.SeveralBaseClasses, specifier.Type.Span, type.Name, baseClass.Name);
        }
    }

    /// <summary>
    /// Reports why <paramref name="listed"/>, in the header of <paramref name="type"/>, is not a supertype of it, or what the types
    /// around it tell a program that uses them.
    /// </summary>
    private void CheckListedType(ListedType listed, DeclaredTypeSymbol type)
    {
        // What is wrong with a type in parentheses is reported without them.
        var scope = _types.MembersOf(type);
        var syntax = listed.Specifier.Type.WithoutParentheses();
        switch (listed)
        {
            case ListedType.Supertype { Types: var types }:
                ReportNoticesOfOuter(types);
                break;
            case ListedType.InParentheses { Types: [.., var named] types }:
                ReportNoticesOfOuter(types);
                ReportNotExtendable(listed.Specifier.Type, $"({named.Name})", "the type is in parentheses");
                break;
            case ListedType.LeadsBack:
                // This is reported once for the type.
                break;
            case ListedType.NotFound { Name: var name, Lookup: var lookup }:
                ReportTypeName(lookup, name, name.FindNames()!, scope);
                break;
            case ListedType.NoName:
                _ = BindType(syntax, scope);
                break;
            case ListedType.Nullable { Syntax: var nullable, Types: var types }:
                if (UseElementType(nullable, types) is var element && element != TypeSymbol.Error)
                    ReportNotExtendable(syntax, MadeNullable(element).Name, "no type can extend or implement a nullable type");
                break;
            case ListedType.NoInterface { Type: var named }:
                var (listing, other) = TypeNames.Of(type, named.Type);
                _diagnostics.Report(DiagnosticDescriptors.Binder.ListsOnlyInterfaces, syntax.Span, listing, other);
                break;
            case ListedType.NotExtendable { Type: var named, Reason: var reason }:
                ReportNotExtendable(syntax, named.Name, DescribeReason(reason));
                break;
            case ListedType.WithInaccessibleMember { Type: var named, Member.Name: var member }:
                ReportNotExtendable(syntax, named.Name, DescribeInaccessible(member));
                break;
            case ListedType.NotUsable { Definition.Obstacle: { } obstacle }:
                ReportUnsupported(syntax.Span, DescribeType(obstacle));
                break;
            case ListedType.NotUsable { Definition.LookupLevels.Missing: { } missing }:
                ReportMissingType(syntax.Span, missing);
                break;
            case ListedType.Delegated { Specifier: InterfaceDelegation { ByKeyword: { } by } }:
                ReportUnsupported(by.Span, "Delegation with 'by'");
                break;
            case ListedType.Constructed { Specifier: ConstructorDelegation { OpenParen: var parenthesis }, IsInterface: var isInterface }:
                _diagnostics.Report(DiagnosticDescriptors.Binder.StructListsOnlyInterfaces, parenthesis.Span, isInterface ? "; remove the parentheses" : "");
                break;
            default:
                throw new UnreachableException($"Unexpected listed type '{listed}'.");
        }

        // What the type itself tells is reported with the call of its constructor, or as an interface.
        void ReportNoticesOfOuter(ImmutableArray<NamedType> types) => ReportUsageNotices(types, syntax.FindNames()!, types.Length - 1);

        void ReportNotExtendable(TypeSyntax at, string written, string reason)
            => _diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, at.Span, written, reason);
    }

    /// <summary>
    /// Says why no class can extend a type, as the end of an error.
    /// </summary>
    private static string DescribeReason(ReasonNotToExtend reason) => reason switch
    {
        ReasonNotToExtend.AlwaysExtended => "every class already extends it",
        ReasonNotToExtend.NotAllowed => ".NET does not allow subclasses of it",
        ReasonNotToExtend.Struct => "it is a struct",
        ReasonNotToExtend.StaticClass => "it is a static .NET class",
        ReasonNotToExtend.NotOpen => ModifierAdvice.NotOpen,
        ReasonNotToExtend.Sealed => "it is a sealed .NET class",
        ReasonNotToExtend.NoConstructor => "it has no accessible constructor",
        ReasonNotToExtend.AbstractRecord => "it is an abstract C# record, which requires a member that only another C# record can have",
        _ => throw new UnreachableException($"Unexpected reason '{reason}'."),
    };

    /// <summary>Says why no type can have a .NET type as a supertype whose abstract member <paramref name="member"/> it cannot see.</summary>
    private static string DescribeInaccessible(string member) => $"its abstract member '{member}' is not accessible";

    /// <summary>
    /// Checks that <paramref name="type"/> is not more visible than its base class, or than the interfaces that it extends.
    /// </summary>
    private void CheckSupertypesAreVisible(DeclaredTypeSymbol type)
    {
        // What an interface of the class extends does not matter.
        if (type is ClassSymbol { BaseSpecifier.Type.Span: var span, BaseType: NamedTypeSymbol baseClass } && !_types.ExtendsUnknownTypes(type))
            CheckExtendedTypeIsVisible(type, baseClass, span);
        if (type is InterfaceSymbol)
        {
            foreach (var extended in type.Interfaces)
                CheckExtendedTypeIsVisible(type, extended, _types.WhereListed(type, extended).Span);
        }
    }

    /// <summary>
    /// Checks that <paramref name="type"/> is not more visible than <paramref name="extended"/>, its base class or an
    /// interface that it extends and lists at <paramref name="span"/>.
    /// </summary>
    private void CheckExtendedTypeIsVisible(DeclaredTypeSymbol type, NamedTypeSymbol extended, TextSpan span)
    {
        if (extended is DeclaredTypeSymbol { IsVisibilityKnown: false } || !type.IsVisibilityKnown || FindLessVisible(extended, type.Visibility, type.DeclaringType) is null)
            return;

        var (name, extendedName) = TypeNames.Of(type, extended);
        _diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, span, extendedName, $"it is less visible than '{name}'");
    }

    /// <summary>
    /// Gets the class of the program that <paramref name="type"/> extends, or <see langword="null"/> if there is none.
    /// </summary>
    private static ClassSymbol? BaseClassOf(DeclaredTypeSymbol type) => (type as ClassSymbol)?.BaseType as ClassSymbol;

    /// <summary>
    /// Gets the .NET type that gives a value of <paramref name="type"/> what it has from another assembly, such as its indexers
    /// and operators: the type itself, or the .NET class that a class of the program extends, directly or not.
    /// </summary>
    private static MetadataTypeSymbol? DotNetPartOf(TypeSymbol type) => type switch
    {
        MetadataTypeSymbol dotNet => dotNet,
        ClassSymbol { DotNetBaseClass: { } extended } => extended,
        _ => null,
    };

    /// <summary>
    /// Finds which of <paramref name="type"/>, the classes that it extends and the interfaces that it has the member
    /// <paramref name="name"/> is one of: the innermost that has one that the code at
    /// <paramref name="site"/> can use, or one that failed.
    /// </summary>
    /// <returns>The type, or <paramref name="type"/> if none has it, whose only member of the name can then be one of <c>Any</c>.</returns>
    private NamedType FindOwner(NamedType type, string name, UseSite site)
    {
        if (_types.HierarchyOf(type).FirstOrDefault(declaring => DeclaresMember(declaring, name, site)) is { } own)
            return own;

        // A static member and one that is not can come from two interfaces.
        var withStatic = FindInterfaceWithStatic(type, name, site);
        var owner = site.IsThroughType && withStatic is not null
            ? withStatic
            : InheritingTypeOf(type) is { } inheriting ? FindInterfaceWith(inheriting, name, type.IsSuper, site) ?? withStatic : null;
        return owner is null ? type : NamedTypeOf(owner);
    }

    /// <inheritdoc/>
    public bool DeclaresMember(NamedType type, string name, UseSite site)
        => type.Type is DeclaredTypeSymbol declared
            ? HasFailedMember(declared, name)
                || declared.FindProperty(name) is { } property && IsVisible(property.Visibility, declared, site)
                || declared.FindMethods(name).Any(method => !declared.IsMethodOfAny(method) && IsVisible(method, site))
                || declared is not InterfaceSymbol && _types.FindOwnNestedType(type, name, site.Scope) is not null
            : FindMember(type, name, site) is { IsUsable: true };

    /// <summary>
    /// Finds the member of <paramref name="type"/> that the name <paramref name="name"/> alone means in
    /// its code, its own or an inherited one. One that failed is a variable of the error type.
    /// </summary>
    private ValueSymbol? LookUpMember(DeclaredTypeSymbol type, string name, Scope scope)
    {
        var site = new UseSite(scope, type);
        var own = _types.MembersOf(type).LookupLocalValueCandidates(name);
        return own.FirstOrDefault(member => member is not FunctionSymbol method || !type.IsMethodOfAny(method))
            ?? _types.HierarchyOf(NamedTypeOf(type)).Skip(1).Select(FindValue).FirstOrDefault(static member => member is not null)
            ?? FindValueOfInterfaces()
            ?? own.FirstOrDefault();

        // A property comes before a method, and then one that is not static before one that is.
        ValueSymbol? FindValueOfInterfaces()
        {
            var ofObject = FindInterfaceWith(type, name, isSuper: false, site) is { } inherited ? FindValue(NamedTypeOf(inherited)) : null;
            if (ofObject is not (null or FunctionSymbol))
                return ofObject;

            var ofType = FindInterfaceWithStatic(NamedTypeOf(type), name, site) is { } withStatic ? FindValue(NamedTypeOf(withStatic)) : null;
            return ofType is null or FunctionSymbol ? ofObject ?? ofType : ofType;
        }

        ValueSymbol? FindValue(NamedType declaring)
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                return _types.MembersOf(declared).LookupLocalValueCandidates(name).FirstOrDefault(member => member switch
                {
                    FunctionSymbol method => !declared.IsMethodOfAny(method) && IsVisible(method, site),
                    PropertySymbol property => IsVisible(property.Visibility, declared, site),
                    _ => true,
                });
            }

            return FindMember(declaring, name, site) switch
            {
                // They are used on 'self', which is an object of the class, as 'super' is.
                { Member: null } => MethodsOf(declaring with { IsSuper = true }, name, isStatic: false, scope).SelectMany(static level => level).FirstOrDefault(),
                { IsUsable: true, Declaring: var dotNet, Member.Kind: MetadataMemberKind.PropertyOrField } => FindUsableMember(dotNet, name),
                _ => null,
            };
        }
    }

    /// <summary>
    /// Finds what <paramref name="member"/>, a .NET member that the type around <paramref name="context"/>
    /// inherits from a class or an interface, belongs to where <paramref name="syntax"/> uses it by its name alone:
    /// <c>self</c>, or nothing if it is static. Reports why it cannot be used there.
    /// </summary>
    private ValueMemberMeaning? ResolveInheritedMember(MetadataValueMember member, IdentifierExpression syntax, BindingContext context)
    {
        var span = syntax.Identifier.Span;
        if (member.Obstacle is { } obstacle)
        {
            ReportObstacle(span, member.DeclaringType, member.Name, obstacle);
            return null;
        }

        var use = new MemberUse(NamedTypeOf(context.EnclosingType!), member.Name, span, member.IsStatic, context);
        if (member.IsStatic)
            return CheckNotAmbiguous(UnlessAmbiguousStatic(context.EnclosingType!, member, context.Scope), use) ? new ValueMemberMeaning(member, null) : null;

        return BindSelfExpression(syntax, context, usedByName: member) is BoundSelfExpression { Type: DeclaredTypeSymbol type } self
            && CheckNotAmbiguous(UnlessAmbiguous(type, member, new UseSite(context.Scope, type)), use)
            && CheckDefaultOnStruct(member, self, span, context)
                ? new ValueMemberMeaning(member, self)
                : null;
    }

    /// <summary>
    /// Gets whether <paramref name="use"/> starts with a simple name for which nothing is found, or only something outside the types
    /// around it, while one of these may inherit a member of the name that is not known. That one would hide what is found.
    /// </summary>
    private bool StartsWithUnknownName(Expression use, BindingContext context) => use switch
    {
        MemberAccessExpression member => StartsWithUnknownName(member.Target, context),
        // Most names are those of locals, which nothing hides.
        IdentifierExpression name => LookUpLocal(name.Name, context.Scope) is null
            && MayCallUnknownMethod(name.Name, context)
            && LookUpValue(name, context) is null or PropertySymbol { ContainingType: null } or FunctionSymbol { ContainingType: null },
        _ => false,
    };

    /// <summary>
    /// Gets whether the member <paramref name="name"/>, used on <paramref name="type"/> or on a value of it and not called, may be one
    /// that is not known. That is so if a supertype that is not known may have it, unless a type that has that supertype declares the
    /// member itself. On <c>super</c>, what the code's own type lists beside the base class counts only if that has no such member.
    /// </summary>
    private bool MayUseUnknownMember(NamedType type, string name, bool isStatic, Scope scope)
    {
        var site = UseSite.Of(type, isStatic, scope);
        return type.PlainSuperOf is { } user && !HasVisibleMember(type with { PlainSuperOf = null }, name, site) ? MayInheritUnknownMember(user, name, isStatic)
            : type.Type is DeclaredTypeSymbol declared && MayInheritUnknownMember(declared, name, isStatic, hiding => Declares(hiding, name, isUsedOn: hiding == declared, site));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> itself declares a member <paramref name="name"/> that is meant instead of one that it
    /// inherits. If the member <paramref name="isUsedOn"/> the type itself, any one is. A type that inherits it may have the name from
    /// elsewhere too if the code at <paramref name="site"/> cannot use the member, or if it is an <c>override</c> in an interface.
    /// </summary>
    private bool Declares(DeclaredTypeSymbol type, string name, bool isUsedOn, UseSite site)
        => !HasFailedMember(type, name)
            && (_types.BodyOf(type).LookupLocalType(name) is DeclaredTypeSymbol nested && (isUsedOn || IsVisible(nested, site.Scope))
                || _types.MembersOf(type).LookupLocalValueCandidates(name).Any(member => isUsedOn
                    || IsVisible(member, site) && !(type is InterfaceSymbol && member is PropertySymbol { IsOverride: true } or MethodSymbol { IsOverride: true })));

    /// <summary>
    /// Gets whether <paramref name="use"/> may mean something else than what was found for it, if anything was, because a member that is
    /// not known may hide that (see <see cref="StartsWithUnknownName"/>). A member of a value, the <paramref name="receiver"/>, cannot be
    /// hidden: its type is known.
    /// </summary>
    private bool MayBeHidden(Expression use, BoundExpression? receiver, BindingContext context) => receiver is null && StartsWithUnknownName(use, context);

    /// <summary>
    /// Runs <paramref name="bind"/>, which binds <paramref name="use"/>. If what was found <see cref="MayBeHidden"/> and does not fit the
    /// use, its errors are not reported.
    /// </summary>
    private T UseName<T>(Expression use, BoundExpression? receiver, BindingContext context, Func<T> bind)
        => MayBeHidden(use, receiver, context) && _body.Try(bind) is { Diagnostics.HasErrors: true } unfit ? unfit.Value : bind();
}
