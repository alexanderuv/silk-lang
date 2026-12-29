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
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

internal sealed partial class Binder
{
    /// <summary>
    /// Finds the .NET member <paramref name="name"/> that <paramref name="type"/> inherits and that is neither a value nor a method: an
    /// event or a generic type, which no program can use yet. Only an interface has the types of its interfaces.
    /// </summary>
    private (NamedTypeSymbol Declaring, MemberObstacle Obstacle)? FindUnusableInheritedMember(DeclaredTypeSymbol type, string name, Scope scope)
    {
        var site = new UseSite(scope, type);
        var baseClass = (type as ClassSymbol)?.DotNetBaseClass;
        foreach (var dotNet in type.AllInterfaces.Prepend(baseClass).OfType<MetadataTypeSymbol>())
        {
            if (FindMember(NamedTypeOf(dotNet), name, site) is not { IsUsable: true, Declaring: var declaring, Member.Kind: var kind })
                continue;

            if (kind == MetadataMemberKind.Event)
                return (declaring, MemberObstacle.Events);
            if (kind == MetadataMemberKind.GenericNestedType && (dotNet == baseClass || type is InterfaceSymbol))
                return (declaring, MemberObstacle.GenericTypes);
        }

        return null;
    }

    /// <summary>
    /// Reads the imports of <paramref name="unit"/>, which decide, with its namespace and the types
    /// it declares, what the type names in it refer to. Reports nothing (see <see cref="CheckImports"/>).
    /// </summary>
    private void BindImports(CompilationUnit unit)
    {
        foreach (var import in unit.Imports)
            BindImport(import);

        _resolved = ResolvedNames.Imports;
        foreach (var name in _postponedImports.Keys.ToList())
            BindPostponedImports(name);
    }

    /// <summary>
    /// Binds the imports that declare <paramref name="name"/> and were postponed, each once.
    /// </summary>
    /// <returns>Whether all are bound. One that needs a header which is being bound is not, and waits for the end of it.</returns>
    private bool BindPostponedImports(string name)
    {
        if (_resolved < ResolvedNames.Imports || !_postponedImports.TryGetValue(name, out var imports))
            return true;

        // A header that one of them needs may need the others.
        foreach (var import in imports.ToList())
        {
            if (imports.Contains(import) && BindImport(import))
                imports.Remove(import);
        }

        return imports.Count == 0;
    }

    /// <summary>
    /// Makes what <paramref name="import"/> names available: a type or else a namespace, by its
    /// full name.
    /// </summary>
    /// <returns>
    /// Whether that is done, also if it failed. It is not if what the name means depends on a header that is still to be
    /// bound or is being bound.
    /// </returns>
    private bool BindImport(ImportDirective import)
    {
        string[] names = [.. import.Name.Names];
        var name = import.DeclaredName.Value as string ?? "";

        var pending = new PendingName(type: null);
        _pendingNames.Push(pending);
        var imported = FindTypeToImport(names);
        var failure = imported is null && !pending.NeedsPendingHeader && !HasNamespace(import.Name.FullName) ? FindFailure(import, names) : null;
        _pendingNames.Pop();

        // A header that it needs may have needed it too, and bound it.
        if (_resolved >= ResolvedNames.Imports && !_postponedImports[name].Contains(import))
            return true;

        if (pending.NeedsPendingHeader && _resolved < ResolvedNames.Imports)
        {
            if (!_postponedImports.TryGetValue(name, out var postponed))
                _postponedImports.Add(name, postponed = []);
            postponed.Add(import);
            return false;
        }

        if (imported is { } type)
        {
            if (_types.Find(name) is { } declared && type.Any.Type != declared)
            {
                _failedImports.Add(new FailedImport.Duplicate(import));
                return true;
            }

            // An import that failed leaves its name to one that does not.
            if (!_importedTypes.TryGetValue(name, out var earlier) || earlier.Type?.Type == TypeSymbol.Error)
                _importedTypes[name] = type;
            else if (earlier != type)
                _failedImports.Add(new FailedImport.NameTaken(import, earlier.Any));
            return true;
        }

        if (HasNamespace(import.Name.FullName))
        {
            if (import.Alias is null)
            {
                if (!_importedNamespaces.Contains(import.Name.FullName))
                    _importedNamespaces.Add(import.Name.FullName);
                return true;
            }

            _failedImports.Add(new FailedImport.NamespaceAlias(import));
        }
        else if (pending.NeedsPendingHeader)
        {
            return false;
        }
        else if (failure is not null)
        {
            _failedImports.Add(failure);
        }

        _importedTypes.TryAdd(name, new ImportedType(new NamedType(TypeSymbol.Error, null), null));
        return true;
    }

    /// <summary>
    /// Finds why <paramref name="import"/>, whose name consists of <paramref name="names"/>, names neither a type nor a namespace, or
    /// returns <see langword="null"/> if it may name a type that one of the program inherits and that is not known.
    /// </summary>
    private FailedImport? FindFailure(ImportDirective import, string[] names)
    {
        // The longest beginning of the name that names something says what the next part is not.
        var known = names.Length - 1;
        NamedType? type = null;
        while (known > 0 && (type = FindTypeToImport(names.AsSpan(..known))?.Any) is null && !HasNamespace(string.Join('.', names[..known])))
            known--;

        if (type is not null
            && FindNestedType(type, names[known], _topLevelScope) is { } nested
            && FindAmbiguousNestedType(type, nested, _topLevelScope, isTypeName: true) is { } other)
        {
            return new FailedImport.Ambiguous(import, known, nested, other);
        }

        var isMember = type?.Type is DeclaredTypeSymbol && HasMemberToImport(type, names[known]);
        // A class inherits no types from its interfaces. But a type declared in one of them is an error already, so an import that means it
        // reports nothing more.
        var isUnknown = !isMember && type?.Type switch
        {
            ClassSymbol @class => ExtendsUnknownTypes(@class) || MayMeanTypeInInterface(@class, names[known]),
            InterfaceSymbol @interface => MayInheritUnknownMember(@interface, names[known], isStatic: true),
            _ => false,
        };
        if (isUnknown)
            return null;

        // A type on a cycle has fewer supertypes later, so what it has of the name is decided now.
        var declared = isMember ? null : type?.Type as DeclaredTypeSymbol;
        return new FailedImport.NotFound(
            import,
            type,
            known,
            isMember,
            declared is null ? null : FindHiddenMember(declared, names[known], new UseSite(_topLevelScope, Receiver: null)),
            declared is null ? null : FindUnusableInheritedMember(declared, names[known], _topLevelScope));
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, one of the program, has a member <paramref name="name"/>, which is not bound yet. The
    /// generated <c>Copy</c> of a struct is not there either.
    /// </summary>
    private bool HasMemberToImport(NamedType type, string name)
        => _core.IsNameOfMethodOfAny(name)
            || type.Type is StructSymbol && name == "Copy"
            || HierarchyOf(type).Any(declaring => declaring.Type is DeclaredTypeSymbol declared
                ? declared.Declaration.NamesOfMembers.Contains(name)
                : FindMember(declaring, name) is { IsUsable: true });

    /// <summary>
    /// Finds the public types whose full name <paramref name="names"/> are, separated by dots.
    /// </summary>
    private ImportedType? FindTypeToImport(ReadOnlySpan<string> names)
    {
        ImportedType? failed = null;
        for (var first = 0; first < names.Length; first++)
        {
            var @namespace = string.Join('.', names[..first]);
            var found = ImportedType.From(FindType(@namespace, names[first], isGeneric: false), FindType(@namespace, names[first], isGeneric: true));
            foreach (var nested in names[(first + 1)..])
            {
                // What is in a type whose declaration failed is not known.
                if (found?.Any.Type == TypeSymbol.Error)
                    failed ??= found;
                found = found is null ? null : FindNestedTypesToImport(found.Any, nested);
            }

            if (found is not null)
                return found;
        }

        return HasNamespace(string.Join('.', names)) ? null : failed;
    }

    private ImportedType? FindNestedTypesToImport(NamedType outer, string name)
    {
        var nested = FindNestedType(outer, name, _topLevelScope);
        return FindAmbiguousNestedType(outer, nested, _topLevelScope, isTypeName: true) is null
            ? ImportedType.From(nested, FindGenericNestedType(outer, name, _topLevelScope) is { } generic ? NamedTypeOf(generic) : null)
            : null;
    }

    /// <summary>
    /// Gets the <see cref="ClassSymbol.BaseType"/> of <paramref name="type"/>, and binds its header first if
    /// that is not known yet. A header can name a type that another class inherits, so any may be needed first.
    /// </summary>
    private TypeSymbol BaseTypeOf(ClassSymbol type)
    {
        if (type.BaseType is { } known)
            return known;

        if (_resolved < ResolvedNames.Imports)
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
    private void NoteNeededHeader() => _pendingNames.Peek().NeedsPendingHeader = true;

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
    /// Finds the interfaces that every interface of the program extends, without those that lead back to it.
    /// </summary>
    private void ResolveInterfaceHeaders()
    {
        ImmutableArray<InterfaceSymbol> interfaces = [.. _types.InOrder.OfType<InterfaceSymbol>()];
        foreach (var type in interfaces)
            BindHeaderOnce(type);
        _resolved = ResolvedNames.Headers;

        var components = StronglyConnectedComponents<InterfaceSymbol>.Find(interfaces, static type => type.Interfaces.OfType<InterfaceSymbol>());
        var cycles = interfaces
            .Select(type => (Type: type, OnCycle: type.Interfaces.RemoveAll(listed => listed is not InterfaceSymbol other || components[other] != components[type])))
            .Where(static cycle => !cycle.OnCycle.IsEmpty)
            .ToList();
        foreach (var (type, onCycle) in cycles)
        {
            _cycles.TryAdd(type, WhereListed(type, onCycle[0]));
            type.DefineInterfaces(type.Interfaces.RemoveRange(onCycle), listsUnknownTypes: true);
        }
    }

    /// <summary>
    /// Finds the interfaces that <paramref name="type"/> extends, unless that has been done or is being done.
    /// </summary>
    private void BindHeaderOnce(InterfaceSymbol type)
    {
        if (_headers.ContainsKey(type) || IsHeaderPending(type))
            return;

        // What it inherits is not known before the end.
        type.DefineInterfaces([], listsUnknownTypes: true);
        var header = ResolveHeader(type);
        type.DefineInterfaces(InterfacesIn(header), ListsUnknownTypes(header));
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
        var syntax = specifier.Type.WithoutParentheses();
        while (syntax is NullableTypeSyntax inner)
            (nullable, syntax) = (inner, inner.ElementType.WithoutParentheses());
        if (syntax.FindNames() is not { } names)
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

        return definition is { IsSealed: true, Assembly.IsSilk: true } ? ModifierAdvice.NotOpen
            : definition.IsSealed ? "it is a sealed .NET class"
            : definition.Obstacle is not null ? null
            : definition.ConstructorsForSubclasses.IsEmpty ? "it has no accessible constructor"
            : definition.IsAbstractRecord ? "it is an abstract C# record, which requires a member that only another C# record can have"
            : definition.AbstractMembers.FirstOrDefault(static member => !member.IsAccessible) is { Name: var member } ? ReasonForInaccessible(member)
            : null;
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
}
