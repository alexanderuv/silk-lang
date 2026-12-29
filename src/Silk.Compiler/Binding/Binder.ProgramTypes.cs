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

    /// <summary>
    /// Gets the result for the name after <paramref name="types"/>, the one of <paramref name="parts"/> at <paramref name="next"/>, which
    /// means nothing in <paramref name="scope"/>: something may have it that no program, or not this code, can use.
    /// </summary>
    private TypeNameLookup.Missing DescribeMissingName(string[] parts, ImmutableArray<NamedType> types, int next, bool isFirstMissing, Scope scope)
    {
        var name = parts[next];
        var hidden = types is [.., { Type: var last }]
            ? last is DeclaredTypeSymbol declaring ? FindHiddenMember(declaring, name, new UseSite(scope, Receiver: null)) : null
            : isFirstMissing ? FindHiddenInheritedType(name, scope) : null;
        ImmutableArray<NamedType> outers =
        [
            .. (types is [.., var outermost] ? [outermost] : isFirstMissing ? scope.TypesWithNestedAround.Select(NamedTypeOf) : [])
                .SelectMany(outer => outer.Type is InterfaceSymbol extending ? extending.AllInterfaces.Select(NamedTypeOf) : [HierarchyOf(outer).Last()]),
        ];
        var member = outers
            .Select(outer => FindMember(outer, name, UseSite.Of(outer, isStatic: true, scope)))
            .FirstOrDefault(static member => member is { Member.Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType });
        return new(
            types,
            next,
            isFirstMissing,
            hidden ?? (member is { IsUsable: false } ? member.AsHidden() : null),
            member is { Member.Kind: MetadataMemberKind.GenericNestedType } || outers.Any(outer => FindGenericNestedType(outer, name, scope) is not null));
    }

    /// <summary>
    /// Finds the type that the simple name <paramref name="name"/>, which means no type in <paramref name="scope"/>, would mean if the code
    /// could use it: one that a class or interface around it inherits.
    /// </summary>
    private HiddenMember? FindHiddenInheritedType(string name, Scope scope)
    {
        var inheriting = scope.TypesWithNestedAround
            .FirstOrDefault(type => (type is InterfaceSymbol ? type.AllInterfaces.Select(NamedTypeOf) : HierarchyOf(NamedTypeOf(type)).Skip(1)).Any(IsHiddenHere));
        return inheriting is null ? null : FindHiddenMember(inheriting, name, new UseSite(scope, Receiver: null));

        bool IsHiddenHere(NamedType declaring) => declaring.Type is DeclaredTypeSymbol declared
            ? _types.BodyOf(declared).LookupLocalType(name) is DeclaredTypeSymbol
            : FindMember(declaring, name, new UseSite(scope, Receiver: null)) is { IsUsable: false, Member.Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType };
    }

    /// <summary>
    /// Finds what the simple type name <paramref name="name"/> refers to, or, if
    /// there are only generic types of the name, which cannot be used yet, the first of them.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="scope">The scope that the name is used in.</param>
    private TypeLookup? LookUpType(string name, Scope scope)
        => LookUpNestedType(name, scope) ?? LookUpType(name, isGeneric: false) ?? LookUpType(name, isGeneric: true);

    /// <summary>
    /// Finds the innermost type <paramref name="name"/> that is not a top-level one: a type nested in a
    /// class around <paramref name="scope"/> or that an interface around it inherits, or an erroneous one that a
    /// function, or a type as a type parameter, declares.
    /// </summary>
    private TypeLookup? LookUpNestedType(string name, Scope scope)
    {
        var level = new LookupPosition(LookupLevel.Member);
        for (var current = scope; current is not (null or TopLevelScope); current = current.Parent)
        {
            if (current.LookupLocalType(name) is { } type)
                return new TypeLookup(name, level, [NamedTypeOf(type)]);
            if (current is TypeBodyScope { Type: ClassSymbol { BaseType: var baseType } around } && baseType != TypeSymbol.Any && FindInheritedType(around) is var (depth, inherited))
            {
                return new TypeLookup(name, level.Level == LookupLevel.Member ? new(LookupLevel.Inherited, depth) : level, [inherited]);
            }

            if (current is TypeBodyScope { Type: InterfaceSymbol extending }
                && NestedTypesOfInterface(NamedTypeOf(extending), name, scope).ToImmutableArray() is { IsEmpty: false } ofInterfaces)
            {
                // The methods of the interfaces come before the constructors, as only they can be called in C#.
                return new TypeLookup(name, new(LookupLevel.Inherited, LookupLevels.ExtendedInterfaces + 1), ofInterfaces);
            }

            if (current is TypeScope)
                level = new(LookupLevel.EnclosingType);
        }

        return null;

        // The depth is that of the level where MethodsOf has the methods of the same type.
        (int Depth, NamedType Type)? FindInheritedType(ClassSymbol type)
        {
            foreach (var (depth, declaring) in HierarchyOf(NamedTypeOf(type)).Index().Skip(1))
            {
                if (FindOwnNestedType(declaring, name, scope) is not { } nested)
                    continue;

                // A .NET class stands for the levels of all the classes that it extends.
                var level = nested.Definition is { DeclaringType: { } outer } ? declaring.Levels.TakeWhile(types => !types.Contains(outer)).Count() : 0;
                return (depth + level, nested);
            }

            return null;
        }
    }

    private TypeLookup? LookUpType(string name, bool isGeneric)
    {
        if (FindType(_types.Namespace, name, isGeneric) is { } own)
            return new TypeLookup(name, new(LookupLevel.Program), [own]);

        var areImportsBound = BindPostponedImports(name);
        if (_importedTypes.TryGetValue(name, out var import) && (isGeneric ? import.Generic : import.Type) is { } imported)
            return new TypeLookup(name, new(LookupLevel.Import), [imported]);

        // Only a header that needs itself uses the name of an import that waits for it, so that is an error (see 'FindListedType'),
        // unless another import has a generic type of the name.
        if (!areImportsBound && import is null)
            return new TypeLookup(name, new(LookupLevel.Import), [new NamedType(TypeSymbol.Error, null)]) { IsWaiting = true };

        // The type `Nothing` is not in scope, because it can be written only as a return type, so it is found by its name.
        if (!isGeneric && (name == TypeSymbol.Nothing.Name ? TypeSymbol.Nothing : _topLevelScope.LookupType(name)) is { } builtIn)
            return new TypeLookup(name, new(LookupLevel.BuiltIn), [NamedTypeOf(builtIn)]);

        ImmutableArray<NamedType> found = [.. _importedNamespaces.Select(@namespace => FindType(@namespace, name, isGeneric)).OfType<NamedType>()];
        if (!found.IsEmpty)
            return new TypeLookup(name, new(LookupLevel.ImportedNamespace), isGeneric ? found[..1] : found);

        return FindType("System", name, isGeneric) is { } type ? new TypeLookup(name, new(LookupLevel.System), [type]) : null;
    }

    /// <summary>
    /// Gets whether a program can name <paramref name="namespace"/>: the references declare a
    /// public type in it or in a namespace inside it, or it is that of the file or around it.
    /// </summary>
    private bool HasNamespace(string @namespace)
        => _core.References.HasNamespace(@namespace)
            || _types.Namespace == @namespace
            || (_types.Namespace.StartsWith(@namespace, StringComparison.Ordinal) && _types.Namespace[@namespace.Length] == '.');

    /// <summary>
    /// Finds the type <paramref name="name"/> of <paramref name="namespace"/>, whatever number of
    /// type parameters it has: one that the program declares, or else a public one of the
    /// references. It is erroneous if its declaration in the program failed.
    /// </summary>
    private NamedType? FindType(string @namespace, string name)
        => FindType(@namespace, name, isGeneric: false) ?? FindType(@namespace, name, isGeneric: true);

    private NamedType? FindType(string @namespace, string name, bool isGeneric)
        => !isGeneric && @namespace == _types.Namespace && _types.Find(name) is { } declared ? NamedTypeOf(declared)
            : (isGeneric ? _core.References.FindGenericType(@namespace, name) : _core.References.FindType(@namespace, name)) is { } type
            ? NamedTypeOf(type)
            : null;

    /// <summary>
    /// Finds what <paramref name="syntax"/>, a type that consists of <paramref name="names"/>, outermost first, means in
    /// <paramref name="scope"/>.
    /// </summary>
    /// <remarks>
    /// It reports nothing. It can resolve an import or a header that was put off, and what is wrong with that one is reported by
    /// <see cref="CheckImports"/> or <see cref="CheckHeader"/>.
    /// </remarks>
    private TypeNameLookup LookUpTypeName(TypeSyntax syntax, IReadOnlyList<SimpleTypeSyntax> names, Scope scope)
    {
        string[] parts = [.. names.Select(static name => name.Text)];
        var first = LookUpType(parts[0], scope);
        var (types, next) = FindTypeByName(parts, first, scope);
        if (types is [.., { Type: var closest }] && closest == TypeSymbol.Error)
            return first is { IsWaiting: true } ? new TypeNameLookup.Pending() : new TypeNameLookup.Unknown();
        if (names.Any(static name => name.TypeArguments is not null))
            return new TypeNameLookup.Generic();

        for (var i = 1; i < types.Length; i++)
        {
            if (FindAmbiguousNestedType(types[i - 1], types[i], scope, isTypeName: true) is { } other)
                return new TypeNameLookup.AmbiguousNested(next - types.Length + i, types[i], other);
        }

        if (next == parts.Length)
            return new TypeNameLookup.Found(types);

        // The first name may still mean several types.
        if (first is { IsAmbiguous: true } ambiguous)
            return new TypeNameLookup.Ambiguous(ambiguous);

        var isFirstMissing = first is null && !HasNamespace(parts[0]);
        return IsUnknown(countPending: false) ? new TypeNameLookup.Unknown()
            : IsUnknown(countPending: true) ? new TypeNameLookup.Pending()
            : DescribeMissingName(parts, types, next, isFirstMissing, scope);

        // The type, or its import, may be an error itself, or be one that is inherited from a type that lists an unknown one. That type
        // may also extend any class, so code below it may use the protected types of that one, or have another one of the name.
        bool IsUnknown(bool countPending)
            => first is { IsErroneous: true, IsWaiting: var isWaiting } && (countPending || !isWaiting)
                || (types is [.., { Type: DeclaredTypeSymbol outer }]
                    ? MayMeanTypeInInterface(outer, parts[next])
                        || !IsOnlyTypeInHeaderOf(outer, syntax) && (outer is not StructSymbol || ListsClass(outer)) && HasUnknownSupertypes(outer, countPending)
                    : isFirstMissing && MayInheritUnknownType(parts[0], scope, countPending))
                || !types.IsEmpty && IsBelowBrokenHeader(scope);
    }

    /// <summary>
    /// Finds the type that <paramref name="names"/> lead to, separated by dots: a type found by
    /// its simple name or by its full one, and then types nested in it.
    /// </summary>
    /// <param name="names">The names, outermost first.</param>
    /// <param name="simple">What the first name refers to as a simple name, where an ambiguous one leads to no type.</param>
    /// <param name="scope">The scope that the names are written in.</param>
    /// <returns>
    /// The types that the names lead to, outermost first, and the index of the name after that of
    /// the last one, which is the one looked for if there is no other name. Otherwise they are
    /// those that the most names lead to, if any.
    /// </returns>
    private (ImmutableArray<NamedType> Types, int Next) FindTypeByName(string[] names, TypeLookup? simple, Scope scope)
    {
        (ImmutableArray<NamedType> Types, int Next) closest = ([], 0);
        for (var first = 0; first < names.Length; first++)
        {
            // There is nothing inside a namespace that does not exist.
            var @namespace = string.Join('.', names[..first]);
            if (first > 0 && !HasNamespace(@namespace))
                break;

            var outermost = first > 0 ? FindType(@namespace, names[first])
                : simple is { IsAmbiguous: false } only ? only.Types[0]
                : null;
            var types = outermost is null ? [] : ImmutableArray.Create(outermost);
            while (!types.IsEmpty && first + types.Length < names.Length && FindNestedType(types[^1], names[first + types.Length], scope) is { } nested)
                types = types.Add(nested);

            var next = first + types.Length;
            if (next == names.Length)
                return (types, next);
            if (!types.IsEmpty && next > closest.Next)
                closest = (types, next);
        }

        return closest;
    }

    /// <summary>
    /// Finds the type <paramref name="name"/> nested in <paramref name="outer"/> or in a
    /// type it derives from that is visible in <paramref name="scope"/>, unless
    /// <paramref name="outer"/> has another member of that name, which comes first. It is
    /// erroneous if its declaration in the program failed.
    /// </summary>
    private NamedType? FindNestedType(NamedType outer, string name, Scope scope)
    {
        foreach (var declaring in HierarchyOf(outer))
        {
            if (FindOwnNestedType(declaring, name, scope) is { } nested)
                return nested;
            if (DeclaresMember(declaring, name, UseSite.Of(declaring, isStatic: true, scope)))
                return null;
        }

        return null;
    }

    /// <summary>
    /// Finds the type <paramref name="name"/> that <paramref name="outer"/> itself declares, as
    /// <see cref="FindNestedType"/> does. A .NET type and an interface also have those that they inherit, where the first
    /// one stands for several of unrelated interfaces (see <see cref="FindAmbiguousNestedType"/>).
    /// </summary>
    private NamedType? FindOwnNestedType(NamedType outer, string name, Scope scope)
        => outer.Type.IsInterface ? NestedTypesOfInterface(outer, name, scope).FirstOrDefault()
            : outer.Type is DeclaredTypeSymbol declared
            ? _types.BodyOf(declared).LookupLocalType(name) is { } own && (own is not DeclaredTypeSymbol nested || IsVisible(nested, scope)) ? NamedTypeOf(own) : null
            : FindMember(outer, name, UseSite.Of(outer, isStatic: true, scope)) is { IsUsable: true, Declaring: var declaring, Member.Kind: MetadataMemberKind.NestedType }
            && declaring.FindNestedType(name) is { } type
                ? NamedTypeOf(type)
                : null;

    /// <summary>
    /// Gets the .NET ones of <paramref name="interfaces"/> that declare a public member <paramref name="name"/> which no member
    /// of an interface that extends theirs hides. As in C#, a member of any kind hides one of another kind, but not a method that
    /// only overrides others.
    /// </summary>
    private static IEnumerable<MetadataTypeSymbol> InterfacesWith(IEnumerable<NamedTypeSymbol> interfaces, string name, Scope scope)
    {
        List<NamedTypeSymbol> declaring = [.. interfaces.Where(Declares)];
        return declaring.Where(type => !declaring.Exists(other => other.AllInterfaces.Contains(type))).OfType<MetadataTypeSymbol>();

        bool Declares(NamedTypeSymbol type)
            => type is MetadataTypeSymbol dotNet
                ? (dotNet.FindOtherMember(name) is { IsPublic: true } || dotNet.Methods.Any(method => method.IsNamed(name) && method.Implemented.IsEmpty)) && IsVisible(dotNet, scope)
                : ((DeclaredTypeSymbol)type).FindProperty(name) is { } property && IsVisible(property, new UseSite(scope, Receiver: null));
    }

    /// <summary>
    /// Gets the types <paramref name="name"/> that <paramref name="type"/>, an interface, has as nested types, without generic
    /// ones: its own, if it is one of .NET, and those of the .NET interfaces that it extends.
    /// </summary>
    private IEnumerable<NamedType> NestedTypesOfInterface(NamedType type, string name, Scope scope)
        => InterfacesWith(DotNetInterfacesOf(type, name), name, scope)
            .Where(declaring => declaring.FindOtherMember(name) is { Kind: MetadataMemberKind.NestedType })
            .Select(declaring => NamedTypeOf(declaring.FindNestedType(name)!));

    /// <summary>
    /// Finds the public generic type <paramref name="name"/> that <paramref name="outer"/>, a .NET type, declares or inherits
    /// and that no other member hides.
    /// </summary>
    private MetadataTypeSymbol? FindGenericNestedType(NamedType outer, string name, Scope scope)
        => outer.Definition is not { } definition ? null
            : definition.IsInterface
            ? InterfacesWith(DotNetInterfacesOf(outer, name, withGeneric: true), name, scope)
                .Select(declaring => declaring.FindGenericNestedType(name))
                .FirstOrDefault(static generic => generic is not null)
            : FindMember(outer, name) is
                { IsUsable: true, Declaring: var declaring, Member.Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType }
                ? declaring.FindGenericNestedType(name)
                : null;

    /// <summary>
    /// Gets the .NET interfaces that <paramref name="type"/>, an interface, is or extends, without those that only override a
    /// property <paramref name="name"/> or, unless <paramref name="withGeneric"/>, have only a generic type of the name, neither
    /// of which hides a nested type.
    /// </summary>
    private IEnumerable<MetadataTypeSymbol> DotNetInterfacesOf(NamedType type, string name, bool withGeneric = false)
        => (type.Type is InterfaceSymbol extending ? InterfacesExtendedBy(extending) : type.Definition!.ExtendedInterfaces.Prepend(type.Definition))
            .OfType<MetadataTypeSymbol>()
            .Where(declaring => (withGeneric || declaring.FindOtherMember(name) is not { Kind: MetadataMemberKind.GenericNestedType })
                && declaring.FindValueMember(name) is not { Implemented.IsEmpty: false });

    /// <summary>
    /// Finds the interface from which <paramref name="outer"/>, if it is an interface too, has another type with the name of
    /// <paramref name="nested"/>, a type nested in it, or, unless <paramref name="isTypeName"/> says that only a type can be
    /// meant, a static member other than a method. The two come from unrelated interfaces.
    /// </summary>
    private MetadataTypeSymbol? FindAmbiguousNestedType(NamedType outer, NamedType? nested, Scope scope, bool isTypeName)
        => outer.Type.IsInterface && nested?.Definition is { DeclaringType: { } declaring, Name: var name }
            ? InterfacesWith(DotNetInterfacesOf(outer, name), name, scope).FirstOrDefault(
                type => type != declaring && type.FindOtherMember(name) is { IsPublic: true, IsStatic: true, Kind: var kind } && (!isTypeName || kind == MetadataMemberKind.NestedType))
            : null;

    /// <summary>
    /// Gets the interfaces that <paramref name="type"/> extends, directly or not, and binds the headers that say so first if
    /// that is still to be done. A header can name a type that another interface inherits, so any may be needed first.
    /// </summary>
    private IEnumerable<NamedTypeSymbol> InterfacesExtendedBy(InterfaceSymbol type)
    {
        if (_resolved == ResolvedNames.Headers)
            return type.AllInterfaces;

        if (_resolved < ResolvedNames.Imports)
        {
            NoteNeededHeader();
            return [];
        }

        HashSet<InterfaceSymbol> seen = [type];
        Queue<InterfaceSymbol> pending = new(seen);
        while (pending.TryDequeue(out var next))
        {
            BindHeaderOnce(next);
            foreach (var extended in next.Interfaces.OfType<InterfaceSymbol>().Where(seen.Add))
                pending.Enqueue(extended);
        }

        NoteNeededHeadersOf(seen);
        return type.AllInterfaces;
    }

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
    /// Gets <paramref name="type"/>, the classes of the program that it extends, innermost first, and then every interface
    /// of the program that it has.
    /// </summary>
    private IEnumerable<DeclaredTypeSymbol> SelfAndSupertypesOf(DeclaredTypeSymbol type)
        => HierarchyOf(NamedTypeOf(type)).Select(static declaring => declaring.Type).OfType<DeclaredTypeSymbol>().Concat(type.AllInterfaces.OfType<InterfaceSymbol>());

    /// <summary>
    /// Gets <see cref="DeclaredTypeSymbol.HasUnknownSupertypes"/> of <paramref name="type"/>. Unless <paramref name="countPending"/>, what
    /// the headers list that are still pending does not count.
    /// </summary>
    private bool HasUnknownSupertypes(DeclaredTypeSymbol type, bool countPending = true)
        => countPending ? type.HasUnknownSupertypes : SelfAndSupertypesOf(type).Any(IsHeaderBroken);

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
}
