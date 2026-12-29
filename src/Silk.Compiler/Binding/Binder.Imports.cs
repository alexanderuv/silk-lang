using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The namespace of the file, its imports, and the types that a simple name refers to because
/// of them.
/// </summary>
internal sealed partial class Binder
{
    // The types imported by name or alias, by that name. The name of an import that failed is
    // here too, as an erroneous type, so that its uses report nothing more.
    private readonly Dictionary<string, ImportedType> _importedTypes = new(StringComparer.Ordinal);
    // The imported namespaces, in source order.
    private readonly List<string> _importedNamespaces = [];
    // The imports whose types a class or interface may inherit, by the names that they declare. What it extends is
    // known only after the imports, so each is bound when a header needs it, or else after the others.
    private readonly Dictionary<string, List<ImportDirective>> _postponedImports = new(StringComparer.Ordinal);
    // Which names of the program are resolved, as far as no other name is needed for them.
    private ResolvedNames _resolved;
    // The imports that failed, which are reported once every header is known.
    private readonly List<FailedImport> _failedImports = [];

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
        string[] names = NamesOf(import);
        var name = NameTokenOf(import).Value as string ?? "";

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

    private static string[] NamesOf(ImportDirective import) => [.. import.Name.Parts.Select(static part => part.Value as string ?? "")];

    /// <summary>
    /// Gets the token with the name that <paramref name="import"/> declares.
    /// </summary>
    private static Token NameTokenOf(ImportDirective import) => import.Alias ?? import.Name.Parts[^1];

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
    /// Reports the imports that failed.
    /// </summary>
    private void CheckImports()
    {
        foreach (var failed in _failedImports)
        {
            var import = failed.Import;
            var token = NameTokenOf(import);
            var name = token.Value as string ?? "";
            switch (failed)
            {
                case FailedImport.Duplicate:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, token.Span, name);
                    break;
                case FailedImport.NameTaken { Earlier: var earlier }:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ImportedNameTaken, token.Span, name, earlier.FullName);
                    break;
                case FailedImport.NamespaceAlias:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.NamespaceAlias, token.Span, import.Name.FullName);
                    break;
                case FailedImport.Ambiguous { Index: var index, Nested: var nested, Other: var other }:
                    ReportAmbiguousNestedType(nested, other, import.Name.Parts[index].Span, _topLevelScope, isImport: true);
                    break;
                case FailedImport.NotFound notFound:
                    ReportImportNotFound(notFound);
                    break;
                default:
                    throw new UnreachableException($"Unexpected failure '{failed}'.");
            }
        }
    }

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
    /// Reports why an import names neither a type nor a namespace, at the first part of the name that is wrong.
    /// </summary>
    private void ReportImportNotFound(FailedImport.NotFound failed)
    {
        var (import, type, known, isMember, hidden, unusable) = failed;
        var parts = import.Name.Parts;
        string[] names = NamesOf(import);
        if (hidden is not null)
        {
            ReportInaccessible(parts[known].Span, names[known], hidden, new UseSite(_topLevelScope, Receiver: null));
            return;
        }

        if (unusable is var (declaring, obstacle))
        {
            ReportObstacle(parts[known].Span, declaring, names[known], obstacle);
            return;
        }

        if (isMember && type is not null)
        {
            if (known == names.Length - 1)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.ImportOfMember, parts[known].Span, import.Name.FullName, type.Name);
                return;
            }

            known++;
        }
        else if (type is { Type: not DeclaredTypeSymbol })
        {
            var member = FindMember(type, names[known]);
            if (member is { IsUsable: false, Member: { Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType } nested })
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, parts[known].Span, nested.Name, nested.Visibility);
                return;
            }

            if (member is not null && known == names.Length - 1)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.ImportOfMember, parts[known].Span, import.Name.FullName, type.Name);
                return;
            }

            // A member exists, but nothing is in it.
            if (member is not null)
                known++;
        }
        else if (type is null && FindInternalType(names) is { } index)
        {
            ReportInternalType(parts[index].Span, names[index]);
            return;
        }

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ImportNotFound, parts[known].Span, import.Name.FullName, string.Join('.', names[..(known + 1)]));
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
    /// Gets the one type that <paramref name="lookup"/> found, or
    /// <see langword="null"/> after reporting at <paramref name="span"/> that it is ambiguous.
    /// The result of an import that failed is <see langword="null"/> too.
    /// </summary>
    /// <param name="lookup">What the name refers to.</param>
    /// <param name="span">Where the name is.</param>
    /// <param name="scope">The scope that it is written in.</param>
    /// <param name="expression">The context of the expression that it is in, or <see langword="null"/> where only a type can be meant.</param>
    private NamedType? GetOnlyType(TypeLookup lookup, TextSpan span, Scope scope, BindingContext? expression = null)
    {
        if (lookup.IsAmbiguous)
        {
            var canWriteFullName = lookup.Types[..2].All(type => LeadsTo(type.FullName.Split('.'), type.Type, scope, expression));
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.AmbiguousTypeName,
                span,
                lookup.Name,
                TokenSpelling.InCode(lookup.Types[0].FullName),
                TokenSpelling.InCode(lookup.Types[1].FullName),
                canWriteFullName ? "; write the full name" : "");
            return null;
        }

        return lookup.IsErroneous ? null : lookup.Types[0];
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
    /// How far the names in imports and headers are resolved, in the order in which that happens.
    /// </summary>
    private enum ResolvedNames
    {
        /// <summary>None yet, so an import that needs a header waits.</summary>
        None,

        /// <summary>The imports, except those that wait. They are bound when a header needs them.</summary>
        Imports,

        /// <summary>The headers of all classes and interfaces too.</summary>
        Headers,
    }

    /// <summary>
    /// The levels in which a type name, and the name of a call, are looked up, innermost first.
    /// </summary>
    private enum LookupLevel
    {
        /// <summary>
        /// The members of the type that the code is in, nested types included, and
        /// the types declared in a function and type parameters, which are all erroneous.
        /// </summary>
        Member,

        /// <summary>
        /// What the type inherits from the classes that it extends and from its interfaces, and the methods of <c>Any</c>
        /// that it inherits or overrides.
        /// </summary>
        Inherited,

        /// <summary>The types nested in the classes around the class or struct that the code is in.</summary>
        EnclosingType,

        /// <summary>What the program declares, and the types of the file's own namespace.</summary>
        Program,

        /// <summary>The types imported by name or alias.</summary>
        Import,

        /// <summary>The built-in types and functions.</summary>
        BuiltIn,

        /// <summary>The types of the imported namespaces.</summary>
        ImportedNamespace,

        /// <summary>The types of the namespace <c>System</c>.</summary>
        System,
    }

    /// <summary>
    /// Where a name is found: the level, and for <see cref="LookupLevel.Inherited"/> how far out the class
    /// is that has it.
    /// </summary>
    private readonly record struct LookupPosition(LookupLevel Level, int Depth = 0) : IComparable<LookupPosition>
    {
        /// <inheritdoc/>
        public int CompareTo(LookupPosition other) => (Level, Depth).CompareTo((other.Level, other.Depth));
    }

    /// <summary>
    /// The types that a simple name refers to: one, or those of several imported namespaces or inherited interfaces, between
    /// which the name is ambiguous.
    /// </summary>
    /// <param name="Name">The simple name.</param>
    /// <param name="Level">The level the types were found at.</param>
    /// <param name="Types">The types, at least one, in the order of the imports or interfaces.</param>
    private readonly record struct TypeLookup(string Name, LookupPosition Level, ImmutableArray<NamedType> Types)
    {
        /// <summary>Gets whether the name can mean more than one type.</summary>
        public bool IsAmbiguous => Types.Length > 1;

        /// <summary>Gets whether the name is that of an import or a declaration that failed, or of an import that waits.</summary>
        public bool IsErroneous => Types[0].Type == TypeSymbol.Error;

        /// <summary>Gets whether the name is that of an import which can be bound only after a header that is pending.</summary>
        public bool IsWaiting { get; init; }
    }

    /// <summary>
    /// What a type that is written as a name, or as several separated by dots, means in a scope. Each case but <see cref="Found"/> and
    /// <see cref="Unknown"/> is an error, which the lookup does not report.
    /// </summary>
    private abstract record TypeNameLookup
    {
        private TypeNameLookup()
        {
        }

        /// <summary>The names lead to a type.</summary>
        /// <param name="Types">The type itself, after those around it that are named before it.</param>
        public sealed record Found(ImmutableArray<NamedType> Types) : TypeNameLookup;

        /// <summary>What the names mean depends on something that is an error itself.</summary>
        public sealed record Unknown : TypeNameLookup;

        /// <summary>
        /// What the names mean depends on a header that is still being resolved. This happens only in a header that needs itself, so
        /// the supertypes of its type lead back to it.
        /// </summary>
        public sealed record Pending : TypeNameLookup;

        /// <summary>The names have type arguments.</summary>
        public sealed record Generic : TypeNameLookup;

        /// <summary>The first name means a type in more than one place.</summary>
        /// <param name="First">What the first name means.</param>
        public sealed record Ambiguous(TypeLookup First) : TypeNameLookup;

        /// <summary>One of the names means nested types of two unrelated interfaces.</summary>
        /// <param name="Index">The index of the name.</param>
        /// <param name="Nested">One of the types.</param>
        /// <param name="Other">The interface that has the other one.</param>
        public sealed record AmbiguousNested(int Index, NamedType Nested, MetadataTypeSymbol Other) : TypeNameLookup;

        /// <summary>One of the names means nothing where it is looked for.</summary>
        /// <param name="Types">The types that the most names lead to, outermost first, if any.</param>
        /// <param name="Next">The index of the name after them, which means nothing.</param>
        /// <param name="IsFirstMissing">Whether the first name alone means neither a type nor a namespace. There are no types then.</param>
        /// <param name="Hidden">What has the name there, if the code cannot use it.</param>
        /// <param name="IsGeneric">Whether a generic type has the name there, which no program can use yet.</param>
        /// <remarks>
        /// The last two are decided when the name is looked up. Once all headers are known, a class can use what its base class has, and a
        /// type on a cycle has fewer supertypes, so they would not say what was wrong.
        /// </remarks>
        public sealed record Missing(ImmutableArray<NamedType> Types, int Next, bool IsFirstMissing, HiddenMember? Hidden, bool IsGeneric) : TypeNameLookup;
    }

    /// <summary>
    /// An import that makes nothing available, and why.
    /// </summary>
    /// <param name="Import">The import.</param>
    private abstract record FailedImport(ImportDirective Import)
    {
        /// <summary>The program declares another type of the name.</summary>
        /// <param name="Import">The import.</param>
        public sealed record Duplicate(ImportDirective Import) : FailedImport(Import);

        /// <summary>Another import has the name.</summary>
        /// <param name="Import">The import.</param>
        /// <param name="Earlier">What that one imports.</param>
        public sealed record NameTaken(ImportDirective Import, NamedType Earlier) : FailedImport(Import);

        /// <summary>It gives another name to a namespace.</summary>
        /// <param name="Import">The import.</param>
        public sealed record NamespaceAlias(ImportDirective Import) : FailedImport(Import);

        /// <summary>One part of the name means nested types of two unrelated interfaces.</summary>
        /// <param name="Import">The import.</param>
        /// <param name="Index">The index of the part.</param>
        /// <param name="Nested">One of the types.</param>
        /// <param name="Other">The interface that has the other one.</param>
        public sealed record Ambiguous(ImportDirective Import, int Index, NamedType Nested, MetadataTypeSymbol Other) : FailedImport(Import);

        /// <summary>It names neither a type nor a namespace.</summary>
        /// <param name="Import">The import.</param>
        /// <param name="Type">The type that the most parts of the name lead to, or <see langword="null"/> if they lead to none.</param>
        /// <param name="Known">How many parts lead to it, or to a namespace.</param>
        /// <param name="IsMember">Whether the part after them names a member of <paramref name="Type"/>, one of the program.</param>
        /// <param name="Hidden">What has that name there, if an import cannot use it.</param>
        /// <param name="Unusable">What has that name there, if no program can use it yet, and why.</param>
        public sealed record NotFound(
            ImportDirective Import, NamedType? Type, int Known, bool IsMember, HiddenMember? Hidden, (NamedTypeSymbol Declaring, MemberObstacle Obstacle)? Unusable)
            : FailedImport(Import);
    }

    /// <summary>
    /// What an import of a type makes available under one name: the types with that full name,
    /// for every number of type parameters it is declared with.
    /// </summary>
    /// <param name="Type">The type without type parameters, if there is one.</param>
    /// <param name="Generic">The generic type with the fewest type parameters, if there is one.</param>
    private sealed record ImportedType(NamedType? Type, NamedType? Generic)
    {
        /// <summary>Gets one of the types: they have the same full name.</summary>
        public NamedType Any => Type ?? Generic ?? throw new UnreachableException("An import has a type.");

        public static ImportedType? From(NamedType? type, NamedType? generic) => type is null && generic is null ? null : new(type, generic);
    }
}
