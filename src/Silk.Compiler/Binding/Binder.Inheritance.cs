using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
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
    // The names in headers and imports that are being looked up, each because the one before may mean something that depends on it.
    private readonly Stack<PendingName> _pendingNames = [];
    // The types whose supertypes lead back to them, each with the first type in its header that shows it.
    private readonly Dictionary<DeclaredTypeSymbol, TypeSyntax> _cycles = [];
    // What each header lists, in source order, by the type that it belongs to.
    private readonly Dictionary<DeclaredTypeSymbol, ImmutableArray<ListedType>> _headers = [];
    // The types that each header lists but cannot, which are errors.
    private readonly Dictionary<DeclaredTypeSymbol, List<TypeSymbol>> _rejectedSupertypes = [];
    // The errors at the subclasses and the 'open' members of each class because it cannot be extended.
    private readonly Dictionary<ClassSymbol, List<Diagnostic>> _errorsOfFinalClasses = [];
    // The classes that have been reported because they leave out members.
    private readonly HashSet<ClassSymbol> _classesThatLeaveOutMembers = [];

    /// <summary>
    /// Finds the base class and the interfaces of every type of the program, once every type name is
    /// declared and before any member is, and reports what is wrong with them.
    /// </summary>
    private void BindBaseTypes()
    {
        ImmutableArray<ClassSymbol> classes = [.. _types.InOrder.OfType<ClassSymbol>()];
        foreach (var type in classes)
            BaseTypeOf(type);

        // A class also depends on the one around it, whose base class can have the types that it names.
        var components = StronglyConnectedComponents<ClassSymbol>.Find(
            classes, type => new[] { ListedBaseClassOf(type), type.DeclaringType }.OfType<ClassSymbol>());
        foreach (var type in classes)
        {
            if (ListedBaseClassOf(type) is not { } listed || !IsOnCycle(type, listed))
                continue;

            _cycles.TryAdd(type, WhereListed(type, listed));
            type.DefineBaseTypes(TypeSymbol.Error, type.BaseSpecifier, type.Interfaces, listsUnknownTypes: true);
        }

        ResolveInterfaceHeaders();
        foreach (var type in _types.InOrder.OfType<StructSymbol>())
        {
            var header = ResolveHeader(type);
            type.DefineInterfaces(InterfacesIn(header), ListsUnknownTypes(header));
        }

        // Every header is known now, so what is wrong with a name can be said.
        foreach (var type in _types.InOrder)
            CheckHeader(type);
        foreach (var (type, listed) in _cycles)
            _diagnostics.Report(DiagnosticDescriptors.Binder.BaseTypeCycle, listed.Span, type.Name);

        foreach (var type in classes)
        {
            // To make a final class of a cycle 'open' would not help.
            if (ListedBaseClassOf(type) is { MayBeExtended: false } listed && !IsOnCycle(type, listed))
                ReportFinalClassExtended(type, listed);
        }

        foreach (var type in _types.InOrder)
            CheckSupertypesAreVisible(type);
        foreach (var type in _types.InOrder)
            CheckRequiredDotNetMembers(type);

        bool IsOnCycle(ClassSymbol type, ClassSymbol listed) => components[type] == components[listed];
    }

    private void ReportFinalClassExtended(ClassSymbol type, ClassSymbol listed)
        => AddErrorOfFinalClass(listed, _diagnostics.Report(
            DiagnosticDescriptors.Binder.FinalClassExtended, WhereListed(type, listed).Span, NamedTypeOf(listed).Name, ModifierAdvice.InsteadOnClass(listed, ModifierKind.Open)));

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
                if (ListedBaseClassOf(subclass) == type && found.Add(subclass))
                    pending.Enqueue(subclass);
            }
        }

        _programDiagnostics.Remove(forgotten);
    }

    /// <summary>
    /// Gets the <see cref="ClassSymbol.BaseType"/> of <paramref name="type"/>, and binds its header first if
    /// that is not known yet. A header can name a type that another class inherits, so any may be needed first.
    /// </summary>
    private TypeSymbol BaseTypeOf(ClassSymbol type)
    {
        if (type.BaseType is { } known)
            return known;

        if (!_areImportsBound)
        {
            NoteNeededHeader();
            return TypeSymbol.Error;
        }

        if (IsHeaderPending(type))
            return TypeSymbol.Error;

        BindHeader(type);
        return type.BaseType ?? throw new UnreachableException($"The header of '{type.Name}' is bound.");
    }

    /// <summary>
    /// Gets whether a name in the header of <paramref name="type"/> is being looked up, so that its supertypes are not known yet.
    /// </summary>
    private bool IsHeaderPending(DeclaredTypeSymbol type) => _pendingNames.Any(name => name.Type == type);

    /// <summary>
    /// Notes that the name which is being looked up may mean a type from a header that cannot be resolved now, so that an import waits.
    /// </summary>
    private void NoteNeededHeader()
    {
        if (_pendingNames.TryPeek(out var name))
            name.NeedsPendingHeader = true;
    }

    /// <summary>
    /// Calls <see cref="NoteNeededHeader"/> if the header of one of <paramref name="types"/>, from which a name may be inherited, is
    /// pending, unless another one is broken, because the name may then come from there.
    /// </summary>
    private void NoteNeededHeadersOf(IReadOnlyCollection<DeclaredTypeSymbol> types)
    {
        if (types.Any(IsHeaderPending) && !types.Any(IsHeaderBroken))
            NoteNeededHeader();
    }

    /// <summary>
    /// Gets whether the header of <paramref name="type"/> is known to list an unknown type. What a pending one lists beside the name that
    /// is being looked up does not count: the name could come from there only through the header itself, which makes a cycle anyway.
    /// </summary>
    private bool IsHeaderBroken(DeclaredTypeSymbol type) => type.ListsUnknownTypes && !IsHeaderPending(type);

    /// <summary>
    /// Finds the base class and the interfaces among the types that the header of <paramref name="type"/> lists, in any order.
    /// </summary>
    private void BindHeader(ClassSymbol type)
    {
        var header = ResolveHeader(type);
        ImmutableArray<ListedType.Supertype> classes = [.. ClassesIn(header)];
        foreach (var other in classes.Skip(1))
            AddRejectedSupertype(type, other.Type);

        var listsUnknownTypes = classes.Length > 1 || ListsUnknownTypes(header);
        TypeSymbol baseType = classes is [var first, ..] ? first.Type : listsUnknownTypes ? TypeSymbol.Error : TypeSymbol.Any;

        // One that leads back to the class, or that is final, is reported once every base class is known (see BindBaseTypes).
        if (baseType is ClassSymbol listedClass && (!listedClass.MayBeExtended || listedClass.IsOrExtends(type)))
        {
            AddRejectedSupertype(type, listedClass);
            (baseType, listsUnknownTypes) = (TypeSymbol.Error, true);
        }

        type.DefineBaseTypes(baseType, classes.FirstOrDefault()?.Specifier, InterfacesIn(header), listsUnknownTypes);
    }

    /// <summary>
    /// Finds what the types that the header of <paramref name="type"/> lists are. Reports nothing (see <see cref="CheckHeader"/>).
    /// </summary>
    private ImmutableArray<ListedType> ResolveHeader(DeclaredTypeSymbol type)
    {
        ImmutableArray<ListedType> header = [.. type.Declaration.DelegationSpecifiers.Select(specifier => ResolveListedType(specifier, type))];
        _headers.Add(type, header);
        return header;
    }

    /// <summary>
    /// Gets the class of the program that <paramref name="type"/> lists as its base class, also where this makes a cycle, or
    /// <see langword="null"/> if there is none.
    /// </summary>
    private ClassSymbol? ListedBaseClassOf(ClassSymbol type) => ClassesIn(_headers.GetValueOrDefault(type, [])).FirstOrDefault()?.Type as ClassSymbol;

    /// <summary>
    /// Gets the classes that <paramref name="header"/> lists, of which only the first can be the base class.
    /// </summary>
    private static IEnumerable<ListedType.Supertype> ClassesIn(ImmutableArray<ListedType> header)
        => header.OfType<ListedType.Supertype>().Where(static listed => !listed.Type.IsInterface);

    /// <summary>
    /// Gets the interfaces that <paramref name="header"/> lists, each once.
    /// </summary>
    private static ImmutableArray<NamedTypeSymbol> InterfacesIn(ImmutableArray<ListedType> header)
        => [.. header.OfType<ListedType.Supertype>().Select(static listed => listed.Type).Where(static type => type.IsInterface).Distinct()];

    /// <summary>
    /// Gets where the header of <paramref name="type"/> first lists <paramref name="supertype"/>, which it does.
    /// </summary>
    private TypeSyntax WhereListed(DeclaredTypeSymbol type, NamedTypeSymbol supertype)
        => _headers[type].OfType<ListedType.Supertype>().First(listed => listed.Type == supertype).Specifier.Type;

    /// <summary>
    /// Gets whether <paramref name="header"/> lists a type that is not one of the supertypes, which is an error.
    /// </summary>
    private static bool ListsUnknownTypes(ImmutableArray<ListedType> header) => header.Any(static listed => listed is not ListedType.Supertype);

    /// <summary>
    /// Finds what the type of <paramref name="specifier"/>, in the header of <paramref name="type"/>, is. A <c>by</c> is not supported yet,
    /// and a struct has no base class whose constructor it could call. <see cref="FindListedType"/> finds what the type alone is.
    /// </summary>
    private ListedType ResolveListedType(DelegationSpecifier specifier, DeclaredTypeSymbol type)
    {
        var isDelegated = specifier is InterfaceDelegation { ByKeyword: not null };
        if (isDelegated && type is ClassSymbol)
            return new ListedType.Delegated(specifier);

        // What a struct cannot list may still be a class, which is noted.
        var listed = FindListedType(specifier, type);
        return type is not StructSymbol ? listed
            : isDelegated ? new ListedType.Delegated(specifier)
            : specifier is ConstructorDelegation ? new ListedType.Constructed(specifier, IsInterface: listed is ListedType.Supertype)
            : listed;
    }

    /// <summary>
    /// Finds what the type of <paramref name="specifier"/>, in the header of <paramref name="type"/>, is, whatever stands after it.
    /// </summary>
    private ListedType FindListedType(DelegationSpecifier specifier, DeclaredTypeSymbol type)
    {
        // A name with '?' is a type, but not one that another can list.
        NullableTypeSyntax? nullable = null;
        var syntax = WithoutParentheses(specifier.Type);
        while (syntax is NullableTypeSyntax inner)
            (nullable, syntax) = (inner, WithoutParentheses(inner.ElementType));
        if (NamesOf(syntax) is not { } names)
            return new ListedType.NoName(specifier);

        // No type inherits from a struct, so none needs its header.
        _pendingNames.Push(new PendingName(type is StructSymbol ? null : type));
        var lookup = LookUpTypeName(syntax, names, _types.MembersOf(type));
        _pendingNames.Pop();
        if (lookup is not TypeNameLookup.Found { Types: [.., var named] types })
        {
            // Then it can be one only if the type inherits it from that type itself.
            if (lookup is TypeNameLookup.Pending)
                _cycles.TryAdd(type, specifier.Type);
            return new ListedType.NotFound(specifier, syntax, lookup);
        }

        if (nullable is not null)
        {
            if (named.Type != TypeSymbol.Unit && named.Type != TypeSymbol.Nothing && named.Definition?.Obstacle is null)
                AddRejectedSupertype(type, named.Type);
            return new ListedType.Nullable(specifier, nullable, types);
        }

        if (type is not ClassSymbol && !named.Type.IsInterface)
        {
            AddRejectedSupertype(type, named.Type);
            return new ListedType.NoInterface(specifier, named);
        }

        if (FindReasonNotToExtend(named) is { } reason)
        {
            AddRejectedSupertype(type, named.Type);
            return new ListedType.NotExtendable(specifier, named, reason);
        }

        // What the class would inherit from one with a missing type is not known.
        if (named.Definition is { } definition && (definition.Obstacle is not null || definition.LookupLevels.Missing is not null))
            return new ListedType.NotUsable(specifier, definition);

        if (specifier.Type is ParenthesizedTypeSyntax)
        {
            AddRejectedSupertype(type, named.Type);
            return new ListedType.InParentheses(specifier, types);
        }

        return new ListedType.Supertype(specifier, types);
    }

    /// <summary>
    /// Reports what is wrong with the types that the header of <paramref name="type"/> lists, each on its own and beside the others.
    /// </summary>
    private void CheckHeader(DeclaredTypeSymbol type)
    {
        HashSet<NamedTypeSymbol> interfaces = [];
        NamedTypeSymbol? baseClass = null;
        foreach (var listed in _headers.GetValueOrDefault(type, []))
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
        var syntax = WithoutParentheses(listed.Specifier.Type);
        switch (listed)
        {
            case ListedType.Supertype { Types: var types }:
                ReportNoticesOfOuter(types);
                break;
            case ListedType.InParentheses { Types: [.., var named] types }:
                ReportNoticesOfOuter(types);
                ReportNotExtendable(listed.Specifier.Type, $"({named.Name})", "the type is in parentheses");
                break;
            case ListedType.NotFound { Lookup: TypeNameLookup.Pending }:
                // The type is on a cycle, which is reported once for it.
                break;
            case ListedType.NotFound { Name: var name, Lookup: var lookup }:
                ReportTypeName(lookup, name, NamesOf(name)!, scope);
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
                ReportNotExtendable(syntax, named.Name, reason);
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
        void ReportNoticesOfOuter(ImmutableArray<NamedType> types) => ReportUsageNotices(types, NamesOf(syntax)!, types.Length - 1);

        void ReportNotExtendable(TypeSyntax at, string written, string reason)
            => _diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, at.Span, written, reason);
    }

    /// <summary>
    /// Gets whether <paramref name="syntax"/> is the only type that the header of <paramref name="type"/> lists. A type that it
    /// names in <paramref name="type"/> is then declared there or does not exist, because it could be inherited only from itself.
    /// </summary>
    private static bool IsOnlyTypeInHeaderOf(DeclaredTypeSymbol type, TypeSyntax syntax)
        => type.Declaration.DelegationSpecifiers is [{ Type: var only }] && only == syntax;

    private void AddRejectedSupertype(DeclaredTypeSymbol type, TypeSymbol rejected)
    {
        if (!_rejectedSupertypes.TryGetValue(type, out var supertypes))
            _rejectedSupertypes.Add(type, supertypes = []);
        supertypes.Add(rejected);
    }

    /// <summary>
    /// Gets why no class of the program can extend <paramref name="type"/>, or
    /// <see langword="null"/> if one can or if it is an interface.
    /// </summary>
    private static string? FindReasonNotToExtend(NamedType type)
    {
        const string NotAllowed = ".NET does not allow subclasses of it";
        if (type.Type == TypeSymbol.Any)
            return "every class already extends it";
        if (type.Type == TypeSymbol.Nothing)
            return NotAllowed;
        if (type.Type == TypeSymbol.Unit || type.Type is StructSymbol)
            return "it is a struct";
        if (type.Definition is not { } definition)
            return null;

        switch (definition.Kind)
        {
            case MetadataTypeKind.Interface:
                // Whether a type has the members that it requires is known later (see 'CheckRequiredDotNetMembers').
                return null;
            case MetadataTypeKind.Struct:
                return "it is a struct";
            case MetadataTypeKind.Enum:
            case MetadataTypeKind.AbstractClass or MetadataTypeKind.Class
                when definition.Obstacle == MemberObstacle.Delegates
                || definition is { Namespace: "System", MetadataName: "ValueType" or "Enum" or "Array" or "Delegate" or "MulticastDelegate", DeclaringType: null }:
                return NotAllowed;
            case MetadataTypeKind.StaticClass:
                return "it is a static .NET class";
        }

        return definition is { IsSealed: true, Assembly.IsSilk: true } ? NotOpen
            : definition.IsSealed ? "it is a sealed .NET class"
            : definition.Obstacle is not null ? null
            : definition.ConstructorsForSubclasses.IsEmpty ? "it has no accessible constructor"
            : definition.IsAbstractRecord ? "it is an abstract C# record, which requires a member that only another C# record can have"
            : definition.AbstractMembers.FirstOrDefault(static member => !member.IsAccessible) is { Name: var member } ? ReasonForInaccessible(member)
            : null;
    }

    private static string ReasonForInaccessible(string member) => $"its abstract member '{member}' is not accessible";

    /// <summary>
    /// Checks that <paramref name="type"/> is not more visible than its base class, or than the interfaces that it extends.
    /// </summary>
    private void CheckSupertypesAreVisible(DeclaredTypeSymbol type)
    {
        // What an interface of the class extends does not matter.
        if (type is ClassSymbol { BaseSpecifier.Type.Span: var span, BaseType: NamedTypeSymbol baseClass } && !ExtendsUnknownTypes(type))
            CheckExtendedTypeIsVisible(type, baseClass, span);
        if (type is InterfaceSymbol)
        {
            foreach (var extended in type.Interfaces)
                CheckExtendedTypeIsVisible(type, extended, WhereListed(type, extended).Span);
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
    /// Gets <paramref name="type"/> and the classes that it extends, innermost first. A .NET class
    /// is the last one and stands for those that it extends itself. <c>Any</c> is not among them.
    /// </summary>
    private IEnumerable<NamedType> HierarchyOf(NamedType type)
    {
        yield return type;
        var current = type.Type as ClassSymbol;
        while (current is not null && BaseTypeOf(current) is NamedTypeSymbol baseType)
        {
            yield return NamedTypeOf(baseType) with { InheritedBy = (ClassSymbol)type.Type };
            current = baseType as ClassSymbol;
        }

        if (current is not null && IsHeaderPending(current))
            NoteNeededHeadersOf([.. KnownClassesFrom((ClassSymbol)type.Type)]);
    }

    /// <summary>
    /// Gets <paramref name="type"/> and the classes of the program that it extends, as far as they are known already.
    /// </summary>
    private static IEnumerable<ClassSymbol> KnownClassesFrom(ClassSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType as ClassSymbol)
            yield return current;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, or a class that it extends, lists an unknown type.
    /// </summary>
    private bool ExtendsUnknownTypes(DeclaredTypeSymbol type)
        => HierarchyOf(NamedTypeOf(type)).Any(static extended => extended.Type is ClassSymbol { ListsUnknownTypes: true });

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
        if (HierarchyOf(type).FirstOrDefault(declaring => DeclaresMember(declaring, name, site)) is { } own)
            return own;

        // A static member and one that is not can come from two interfaces.
        var withStatic = FindInterfaceWithStatic(type, name, site);
        var owner = site.IsThroughType && withStatic is not null
            ? withStatic
            : InheritingTypeOf(type) is { } inheriting ? FindInterfaceWith(inheriting, name, type.IsSuper, site) ?? withStatic : null;
        return owner is null ? type : NamedTypeOf(owner);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> itself declares a member <paramref name="name"/> that the code
    /// at <paramref name="site"/> can use, or one that failed. A .NET type also has those that it inherits.
    /// </summary>
    private bool DeclaresMember(NamedType type, string name, UseSite site)
        => type.Type is DeclaredTypeSymbol declared
            ? HasFailedMember(declared, name)
                || declared.FindProperty(name) is { } property && IsVisible(property.Visibility, declared, site)
                || declared.FindMethods(name).Any(method => !declared.IsMethodOfAny(method) && IsVisible(method, site))
                || declared is not InterfaceSymbol && FindOwnNestedType(type, name, site.Scope) is not null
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
            ?? HierarchyOf(NamedTypeOf(type)).Skip(1).Select(FindValue).FirstOrDefault(static member => member is not null)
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

        if (member.IsStatic)
            return ReportAmbiguousStaticMember(context.EnclosingType!, member, span, context) ? null : new ValueMemberMeaning(member, null);

        return BindSelfExpression(syntax, context, usedByName: member) is BoundSelfExpression { Type: DeclaredTypeSymbol type } self
            && !ReportAmbiguousProperty(type, member, span, new UseSite(context.Scope, type))
            && CheckDefaultOnStruct(member, self, span, context)
                ? new ValueMemberMeaning(member, self)
                : null;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member <paramref name="name"/> that is not known,
    /// from a type that is an error, or one that is an error itself. A struct does not
    /// inherit static ones unless it <see cref="ListsClass"/>, but an interface may have those of a .NET one.
    /// </summary>
    private bool MayInheritUnknownMember(DeclaredTypeSymbol type, string name, bool isStatic)
        => HasUnknownSupertypes(type) && (!isStatic || type is not StructSymbol || ListsClass(type))
            || MayMeanTypeInInterface(type, name)
            || _failedMembers.Count > 0 && SelfAndSupertypesOf(type).Any(inherited => inherited != type && HasFailedMember(inherited, name));

    /// <summary>
    /// Gets whether <paramref name="type"/> is a struct whose header lists a type that is no interface, which is an
    /// error. It may be meant to be a class, which has the static members and nested types of the one that it extends.
    /// </summary>
    private bool ListsClass(TypeSymbol type) => type is StructSymbol @struct && _rejectedSupertypes.GetValueOrDefault(@struct)?.Exists(static rejected => !rejected.IsInterface) is true;

    /// <summary>
    /// Gets whether <paramref name="type"/> is or has an interface with a type <paramref name="name"/> in its body, where none can
    /// be. It is an error, so its uses report nothing more, also those in a class, which would not inherit it.
    /// </summary>
    private bool MayMeanTypeInInterface(DeclaredTypeSymbol type, string name)
        => SelfAndSupertypesOf(type).Any(declaring => declaring is InterfaceSymbol && _types.BodyOf(declaring).LookupLocalType(name) is not null);

    /// <summary>
    /// Gets whether a call of <paramref name="name"/> on <paramref name="type"/>, or on a value of it, may mean a method that
    /// <paramref name="type"/> inherits and that is not known, whatever else has the name.
    /// </summary>
    private bool MayCallUnknownMethod(DeclaredTypeSymbol type, string name, bool isStatic)
        => MayInheritUnknownMember(type, name, isStatic, hiding => HidesInheritedMethods(hiding, name));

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
    /// Gets whether a call of <paramref name="name"/> on <paramref name="type"/>, that of a value or before a dot, may mean a method that is
    /// inherited and not known.
    /// </summary>
    private bool MayCallUnknownMethod(NamedType type, string name, bool isStatic)
        => InheritingTypeOf(type) is DeclaredTypeSymbol inheriting && MayCallUnknownMethod(inheriting, name, isStatic);

    /// <summary>
    /// Gets whether <paramref name="type"/> may inherit a member from it or a supertype of the program that
    /// <paramref name="mayGive"/> accepts, because no type that also has it from there <paramref name="hides"/> it.
    /// </summary>
    private bool MayInheritFrom(DeclaredTypeSymbol type, Func<DeclaredTypeSymbol, bool> hides, Func<DeclaredTypeSymbol, bool> mayGive)
    {
        DeclaredTypeSymbol[] types = [.. SelfAndSupertypesOf(type)];
        return types.Any(source => mayGive(source) && !types.Any(hiding => hides(hiding) && SelfAndSupertypesOf(hiding).Contains(source)));
    }

    /// <summary>
    /// Gets whether the simple name <paramref name="name"/>, called at <paramref name="context"/>, may mean a method that the
    /// type around it inherits and that is not known, or the constructor of a type that a class or interface around it inherits so.
    /// </summary>
    private bool MayCallUnknownMethod(string name, BindingContext context)
    {
        if (context.EnclosingType is { } type && MayCallUnknownMethod(type, name, isStatic: context.RunsBeforeObject))
            return true;

        // The names of nested types take long to look up, and nearly every program knows all its base classes.
        if (!TypesWithNestedAround(context.Scope).Any(around => HierarchyOf(NamedTypeOf(around)).Any(static declaring => ExtendsUnknownClass(declaring.Type))))
            return false;

        foreach (var around in TypesWithNestedAround(context.Scope))
        {
            // A nested type that is known hides those of the name further out.
            if (HierarchyOf(NamedTypeOf(around)).Any(declaring => FindOwnNestedType(declaring, name, context.Scope) is not null))
                return false;
            if (MayInheritFrom(around, hiding => HidesInheritedMethods(hiding, name), ExtendsUnknownClass))
                return true;
        }

        return false;

        static bool ExtendsUnknownClass(TypeSymbol type) => type is ClassSymbol { HasUnknownBaseClass: true };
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
        return type.PlainSuperOf is { } user && !HasVisibleMember(type, name, site) ? MayInheritUnknownMember(user, name, isStatic)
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
                && !SelfAndSupertypesOf(type).Any(static inherited => inherited is ClassSymbol { HasUnknownBaseClass: true });
    }

    /// <summary>
    /// Gets whether the simple name <paramref name="name"/> at <paramref name="context"/> may mean a
    /// member that the type around it inherits and that is not known, or a type (see
    /// <see cref="MayInheritUnknownType"/>). Where there is no <c>self</c> yet, the name can mean only a static one.
    /// </summary>
    private bool MayInheritUnknownMember(string name, BindingContext context)
        => context.EnclosingType is { } type && MayInheritUnknownMember(type, name, isStatic: context.RunsBeforeObject)
            || MayInheritUnknownType(name, context.Scope);

    /// <summary>
    /// Gets whether the simple type name <paramref name="name"/> in <paramref name="scope"/> may mean a type that one around it
    /// inherits and that is not known, because one of its supertypes, or the type of that name, is an error. A class inherits
    /// none from its interfaces, but an unknown type that it lists beside its base class may be a class. Unless
    /// <paramref name="countPending"/>, what the headers list that are still pending does not count.
    /// </summary>
    private bool MayInheritUnknownType(string name, Scope scope, bool countPending = true) => scope.TypesAround.Any(type
        => MayMeanTypeInInterface(type, name) || type switch
        {
            ClassSymbol => HierarchyOf(NamedTypeOf(type)).Any(extended => extended.Type is ClassSymbol @class && (IsHeaderBroken(@class) || countPending && @class.HasUnknownBaseClass)),
            StructSymbol => ListsClass(type),
            _ => HasUnknownSupertypes(type, countPending),
        });

    /// <summary>
    /// Gets whether <paramref name="scope"/> is that of code in a class whose header, or that of a class it extends, lists an unknown
    /// type. A header that is still pending does not count.
    /// </summary>
    private bool IsBelowBrokenHeader(Scope scope)
    {
        for (var current = scope; current is not null; current = current.Parent)
        {
            if (current is TypeScope { Type: ClassSymbol around }
                && !IsHeaderPending(around)
                && ExtendsUnknownTypes(around))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets <see cref="DeclaredTypeSymbol.HasUnknownSupertypes"/> of <paramref name="type"/>. Unless <paramref name="countPending"/>, what
    /// the headers list that are still pending does not count.
    /// </summary>
    private bool HasUnknownSupertypes(DeclaredTypeSymbol type, bool countPending = true)
        => countPending ? type.HasUnknownSupertypes : SelfAndSupertypesOf(type).Any(IsHeaderBroken);

    /// <summary>
    /// A name in a header or an import that is being looked up.
    /// </summary>
    /// <param name="type">The type whose header has the name, or <see langword="null"/> if no other name can need what has it.</param>
    private sealed class PendingName(DeclaredTypeSymbol? type)
    {
        /// <summary>Gets the type whose header has the name, or <see langword="null"/> if no other name can need what has it.</summary>
        public DeclaredTypeSymbol? Type { get; } = type;

        /// <summary>
        /// Gets or sets whether what the name means may depend on a header that cannot be resolved now: before the imports are
        /// bound, that is any one, and then one with a name that is pending itself.
        /// </summary>
        public bool NeedsPendingHeader { get; set; }
    }

    /// <summary>
    /// What a type in the header of another turned out to be. Each case but <see cref="Supertype"/> is an error.
    /// </summary>
    /// <param name="Specifier">Where the header lists it.</param>
    private abstract record ListedType(DelegationSpecifier Specifier)
    {
        /// <summary>
        /// An interface or, for a class, also a class of the program or a .NET class that can be extended. It can still be listed
        /// beside one that it does not go with.
        /// </summary>
        /// <param name="Specifier">Where the header lists it.</param>
        /// <param name="Types">The type itself, after those around it that are named before it.</param>
        public sealed record Supertype(DelegationSpecifier Specifier, ImmutableArray<NamedType> Types) : ListedType(Specifier)
        {
            /// <summary>Gets the type itself.</summary>
            public NamedTypeSymbol Type => (NamedTypeSymbol)Types[^1].Type;
        }

        /// <summary>One that would be a <see cref="Supertype"/> without the parentheses around it.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        /// <param name="Types">The type itself, after those around it that are named before it.</param>
        public sealed record InParentheses(DelegationSpecifier Specifier, ImmutableArray<NamedType> Types) : ListedType(Specifier);

        /// <summary>A name that leads to no type.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        /// <param name="Name">The name, without parentheses or <c>?</c> around it.</param>
        /// <param name="Lookup">What was found instead.</param>
        public sealed record NotFound(DelegationSpecifier Specifier, TypeSyntax Name, TypeNameLookup Lookup) : ListedType(Specifier);

        /// <summary>A type that is written as something else than a name.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        public sealed record NoName(DelegationSpecifier Specifier) : ListedType(Specifier);

        /// <summary>A type with <c>?</c>.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        /// <param name="Syntax">The type with the innermost <c>?</c>.</param>
        /// <param name="Types">The type before the <c>?</c>, after those around it that are named before it.</param>
        public sealed record Nullable(DelegationSpecifier Specifier, NullableTypeSyntax Syntax, ImmutableArray<NamedType> Types) : ListedType(Specifier);

        /// <summary>A type that is no interface, in the header of a struct or interface.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        /// <param name="Type">The type.</param>
        public sealed record NoInterface(DelegationSpecifier Specifier, NamedType Type) : ListedType(Specifier);

        /// <summary>A type that no class can extend.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        /// <param name="Type">The type.</param>
        /// <param name="Reason">Why.</param>
        public sealed record NotExtendable(DelegationSpecifier Specifier, NamedType Type, string Reason) : ListedType(Specifier);

        /// <summary>A .NET type that Silk does not support, or that needs one which is not referenced.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        /// <param name="Definition">The type.</param>
        public sealed record NotUsable(DelegationSpecifier Specifier, MetadataTypeSymbol Definition) : ListedType(Specifier);

        /// <summary>A type with a <c>by</c>.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        public sealed record Delegated(DelegationSpecifier Specifier) : ListedType(Specifier);

        /// <summary>A type with the call of its constructor, in the header of a struct.</summary>
        /// <param name="Specifier">Where the header lists it.</param>
        /// <param name="IsInterface">Whether the struct could list it without the call.</param>
        public sealed record Constructed(DelegationSpecifier Specifier, bool IsInterface) : ListedType(Specifier);
    }
}
