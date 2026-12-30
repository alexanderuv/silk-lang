using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.UnusableMembers;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Symbols.NullableTypeSymbol;

namespace Silk.Compiler.Binding;

/// <summary>
/// The base class of each class and what a class inherits from it. The call of its
/// constructor is in <c>Binder.BaseConstructor.cs</c>.
/// </summary>
internal sealed partial class Binder
{
    // The names of the 'open' members of each class that cannot be extended, with where their 'open' is.
    private readonly Dictionary<ClassSymbol, List<(string Name, TextSpan Open)>> _openMembersOfFinalClasses = [];

    /// <summary>
    /// Reports what is wrong with the base classes and the interfaces of the types of the program, before any member is declared.
    /// </summary>
    private void CheckSupertypes()
    {
        foreach (var type in _types.InOrder)
            CheckHeader(type);
        foreach (var (type, listed) in _types.Cycles)
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseTypeCycle, listed.Span, type.Name);

        foreach (var type in _types.InOrder)
            CheckSupertypesAreVisible(type);
        foreach (var type in _types.InOrder)
            _checks.CheckRequiredDotNetMembers(type);
    }

    /// <summary>
    /// Reports the subclasses and the <c>open</c> members of classes that cannot be extended. Those of a class that
    /// <see cref="MayBeMeantToBeAbstract"/> are not reported, which is known only once the members of all types are checked.
    /// </summary>
    private void CheckFinalClasses()
    {
        foreach (var type in _types.InOrder.OfType<ClassSymbol>())
        {
            // To make a final class of a cycle 'open' would not help.
            if (_types.ListedBaseClassOf(type) is { MayBeExtended: false } listed && !_types.IsOnCycleOfClasses(type) && !MayBeMeantToBeAbstract(listed))
            {
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.FinalClassExtended, _types.WhereListed(type, listed).Span, NamedTypeOf(listed).Name, ModifierAdvice.InsteadOnClass(listed, ModifierKind.Open));
            }
        }

        foreach (var (type, members) in _openMembersOfFinalClasses.Where(entry => !MayBeMeantToBeAbstract(entry.Key)))
        {
            var advice = type.IsMarkedFinal ? $"'open'{ModifierAdvice.InsteadOnClass(type, ModifierKind.Open)}" : "'open' or 'abstract'";
            foreach (var (name, open) in members)
                _diagnostics.Report(DiagnosticDescriptors.Binder.OpenMemberOfFinalClass, open, name, type.Name, advice);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> may be meant to be <c>abstract</c>: it leaves out a member, or a class above it does and
    /// may be meant to be, so that <paramref name="type"/> has not been checked for what it leaves out. A class that is marked
    /// <c>final</c> is not meant to be <c>abstract</c>.
    /// </summary>
    private bool MayBeMeantToBeAbstract(ClassSymbol type)
    {
        // The classes above it can be a cycle.
        HashSet<ClassSymbol> seen = [];
        for (var current = type; current is { IsMarkedFinal: false } && seen.Add(current); current = _types.ListedBaseClassOf(current))
        {
            if (_checks.ClassesThatLeaveOutMembers.Contains(current))
                return true;
        }

        return false;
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
                _writtenTypes.ReportNotFound(_diagnostics, lookup, name, name.FindNames()!, scope);
                break;
            case ListedType.NoName:
                _ = BindType(syntax, scope);
                break;
            case ListedType.Nullable { Syntax: var nullable, Types: var types }:
                if (_writtenTypes.UseElementType(_diagnostics, nullable, types) is var element && element != TypeSymbol.Error)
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
        void ReportNoticesOfOuter(ImmutableArray<NamedType> types) => WrittenTypes.ReportUsageNotices(_diagnostics, types, syntax.FindNames()!, types.Length - 1);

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
            return CheckNotAmbiguous(_members.UnlessAmbiguousStatic(context.EnclosingType!, member, context.Scope), use) ? new ValueMemberMeaning(member, null) : null;

        return BindSelfExpression(syntax, context, usedByName: member) is BoundSelfExpression { Type: DeclaredTypeSymbol type } self
            && CheckNotAmbiguous(_inherited.UnlessAmbiguous(type, member, new UseSite(context.Scope, type)), use)
            && CheckDefaultOnStruct(member, self, span, context)
                ? new ValueMemberMeaning(member, self)
                : null;
    }

    /// <summary>
    /// Gets whether <paramref name="use"/> starts with a simple name that a member which is not known may hide (see
    /// <see cref="MemberLookup.MayBeHidden"/>).
    /// </summary>
    private bool StartsWithUnknownName(Expression use, BindingContext context) => use switch
    {
        MemberAccessExpression member => StartsWithUnknownName(member.Target, context),
        IdentifierExpression name => LookUpValue(name, context).MayBeHidden,
        _ => false,
    };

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

    /// <summary>
    /// Reports what is wrong with how <paramref name="specifier"/> lists <paramref name="type"/>, an interface, which the header may list
    /// before it, or what the interface tells a program that uses it.
    /// </summary>
    private void CheckListedInterface(NamedTypeSymbol type, DelegationSpecifier specifier, bool isRepeated)
    {
        var span = specifier.Type.Span;
        if (isRepeated)
            _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceListedTwice, span, type.Name);
        else if (specifier is ConstructorDelegation constructor)
            _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceWithParentheses, constructor.OpenParen.Span, type.Name);
        else if (type is MetadataTypeSymbol dotNet)
            ReportUsageNotices(dotNet.UsageNotices, specifier.Type is QualifiedTypeSyntax { Right: var name } ? name.Span : span, type.Name);
    }
}
