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

namespace Silk.Compiler.Binding;

/// <summary>
/// The classes, structs and interfaces that the program declares (sections 4.2 to 4.4). Their names are declared
/// first and their members next, before any function body is bound, so a type can be used before its
/// declaration.
/// </summary>
internal sealed partial class Binder
{
    // The types that the program declares at the top level, by name. The name of one whose declaration
    // failed, or that is declared twice, is here as an erroneous type, so that its uses report nothing more.
    private readonly Dictionary<string, TypeSymbol> _declaredTypes = new(StringComparer.Ordinal);
    // Those of them that may be no types of the top level: they are in a body without its '}', so that they may
    // also be nested types, or where another type is due (see DeclareTypesAtTypes).
    private readonly HashSet<string> _uncertainTypes = new(StringComparer.Ordinal);
    // The classes, structs and interfaces in source order, each before those nested in it, also those whose name is declared twice.
    private readonly List<DeclaredTypeSymbol> _typesInOrder = [];
    // The names that the members of each type have in its declaration.
    private readonly Dictionary<DeclaredTypeSymbol, TypeScope> _memberScopes = [];
    // The scope of the body of each type, with the types nested in it. One that failed is
    // there as an erroneous type, as in _declaredTypes.
    private readonly Dictionary<DeclaredTypeSymbol, TypeBodyScope> _bodyScopes = [];
    // The abandoned types where another type is due (see ErrorNode.IsAtType), with the scopes that they are in.
    private readonly List<(Scope Scope, string Name)> _typesAtTypes = [];

    /// <summary>
    /// Declares in <paramref name="types"/> the names of the types among <paramref name="declarations"/>,
    /// and those nested in each class. Types with the same name and a different number of
    /// type parameters are different types (rule 8.0.2). Any other type, which is not supported, and one
    /// that the parser abandoned are declared by their names alone.
    /// </summary>
    /// <param name="declarations">The declarations of the file or of the body of a class.</param>
    /// <param name="types">The types by name.</param>
    /// <param name="declaringType">The class, or <see langword="null"/> at the top level.</param>
    private void DeclareTypeNames(IEnumerable<SyntaxNode> declarations, Dictionary<string, TypeSymbol> types, ClassSymbol? declaringType)
    {
        Scope enclosing = declaringType is null ? _topLevelScope : _bodyScopes[declaringType];
        var memberPositions = declaringType is null ? [] : PositionsOfMembers(declaringType);
        HashSet<(string Name, int Arity)> seen = [];
        foreach (var syntax in declarations)
        {
            if (syntax is not TypeDeclaration declaration)
            {
                if (NameOfType(syntax)?.Value is string failed && !IsTypeAtType(syntax, enclosing, failed))
                    types[failed] = TypeSymbol.Error;
                continue;
            }

            var name = declaration.Name.Value as string ?? "";
            DeclaredTypeSymbol declared = declaration switch
            {
                ClassDeclaration @class => new ClassSymbol(_namespace, declaringType, name, @class, _core.MethodsOfAny),
                StructDeclaration @struct => new StructSymbol(_namespace, declaringType, name, @struct, _core.MethodsInheritedByStructs),
                InterfaceDeclaration @interface => new InterfaceSymbol(_namespace, declaringType, name, @interface, _core.MethodsOfAny),
                _ => throw new UnreachableException($"Unexpected {declaration.Description}."),
            };
            var members = new TypeScope(declared, enclosing, _topLevelScope);
            var body = new TypeBodyScope(declared, members);
            _typesInOrder.Add(declared);
            _memberScopes.Add(declared, members);
            _bodyScopes.Add(declared, body);
            declaringType?.AddNestedType(declared);

            // The members of a generic type are still checked, as far as they do not depend on its
            // type parameters.
            TypeSymbol type = declared;
            if (declaration.TypeParameters is { } typeParameters)
            {
                ReportUnsupported(typeParameters.Span, $"A generic {declared.KindName}");
                foreach (var typeParameter in typeParameters.Parameters)
                    members.TryDeclareType(typeParameter.Name.Value as string ?? "", TypeSymbol.Error);
                type = TypeSymbol.Error;
            }

            var isDuplicate = !seen.Add((name, declaration.TypeParameters?.Parameters.Count ?? 0))
                || memberPositions.TryGetValue(name, out var member) && member < declaration.Name.Span.Start;
            CheckTypeName(declared, isDuplicate);
            if (declared is ClassSymbol outer)
            {
                DeclareNestedTypes(outer);
            }
            else
            {
                // No name leads to a type in a struct or an interface, so the header does not report its uses either.
                DeclareFailedTypes(members, declaration.Members);
                DeclareFailedTypes(body, declaration.Members);
            }

            // Which of several declarations a use of their name means is not known: they are
            // duplicates, or one of them is generic, which is not supported.
            if (!types.TryAdd(name, type))
                types[name] = TypeSymbol.Error;
        }
    }

    /// <summary>
    /// Declares the types in the body of <paramref name="type"/>, which it reports when their names are
    /// taken (rule 4.4.7). What such a name means is not known, whatever has it.
    /// </summary>
    private void DeclareNestedTypes(ClassSymbol type)
    {
        Dictionary<string, TypeSymbol> types = new(StringComparer.Ordinal);
        DeclareTypeNames(type.Declaration.Members, types, type);

        var memberNames = NamesOfMembers(type.Declaration, types.ContainsKey).ToHashSet(StringComparer.Ordinal);
        foreach (var name in type.NestedTypes.Select(static nested => nested.Name).Distinct())
        {
            var isMember = memberNames.Contains(name);
            if (isMember)
                DeclareFailedMember(type, name);
            if (isMember || name == type.Name || IsNameOfMethodOfAny(name))
                types[name] = TypeSymbol.Error;
        }

        foreach (var (name, nested) in types)
            _bodyScopes[type].TryDeclareType(name, nested);
    }

    /// <summary>
    /// Reports that <paramref name="type"/> has a name that no type can have where it is declared
    /// (rules 4.3.6, 4.4.7 and 4.9.4).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="isDuplicate">
    /// Whether an earlier type has the same name and number of type parameters, or an earlier property
    /// or method the same name.
    /// </param>
    private void CheckTypeName(DeclaredTypeSymbol type, bool isDuplicate)
    {
        var (name, span) = (type.Name, type.Declaration.Name.Span);
        if (isDuplicate)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, name);
        }
        else if (type.DeclaringType is not { } outer)
        {
            if (name == BoundProgram.ClassName)
                _diagnostics.Report(DiagnosticDescriptors.Binder.TypeNamedProgram, span);
        }
        else if (name == outer.Name)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, span, name);
        }
        else if (IsNameOfMethodOfAny(name))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, name, "method", TypeSymbol.Any.Name);
        }
    }

    /// <summary>
    /// Gets where <paramref name="type"/> first declares each name of a property or method that is
    /// supported. The others have been reported, and it does not matter which names they take. One that implements a member
    /// of an interface explicitly takes none.
    /// </summary>
    private static Dictionary<string, int> PositionsOfMembers(ClassSymbol type)
    {
        Dictionary<string, int> positions = new(StringComparer.Ordinal);
        foreach (var parameter in type.Declaration.PrimaryConstructor?.Parameters ?? [])
        {
            if (parameter.IsProperty)
                Add(parameter.Name);
        }

        foreach (var member in type.Declaration.Members)
        {
            if (member is PropertyDeclaration { ExplicitInterface: null } property)
                Add(property.Name);
            else if (member is FunctionDeclaration { ExplicitInterface: null } method && DescribeUnsupportedMember(method, type) is null)
                Add(method.Name);
        }

        return positions;

        void Add(Token name) => positions.TryAdd(name.Value as string ?? "", name.Span.Start);
    }

    /// <summary>
    /// Gets the names that <paramref name="declaration"/> gives its properties and methods, also those
    /// that have been reported. <paramref name="isType"/> tells which name of an
    /// abandoned member is its type.
    /// </summary>
    private static IEnumerable<string> NamesOfMembers(TypeDeclaration declaration, Func<string, bool> isType)
        => (declaration.PrimaryConstructor?.Parameters ?? [])
            .Where(static parameter => parameter.IsProperty)
            .Select(static parameter => parameter.Name.Value as string)
            .OfType<string>()
            .Concat(declaration.Members.SelectMany(member => NamesOf(member, isType)));

    /// <summary>
    /// Gets whether the body of <paramref name="type"/> declares a type with the name
    /// <paramref name="member"/>, that of a property or method, before it.
    /// </summary>
    private static bool IsNameOfEarlierType(Token member, DeclaredTypeSymbol? type)
        => type is ClassSymbol @class
            && @class.FindNestedType(member.Value as string ?? "") is { Declaration.Name.Span: var nested }
            && nested.Start < member.Span.Start;

    /// <summary>
    /// Declares in <paramref name="scope"/>, that of a struct, an interface or a block, the types among
    /// <paramref name="declarations"/>. No type can be declared there yet, and each is reported once,
    /// so they are declared by their names alone and their uses report nothing more.
    /// </summary>
    private void DeclareFailedTypes(Scope scope, IEnumerable<SyntaxNode> declarations)
    {
        foreach (var declaration in declarations)
        {
            if (NameOfType(declaration)?.Value is string name && !IsTypeAtType(declaration, scope, name))
                scope.TryDeclareType(name, TypeSymbol.Error);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="syntax"/>, an abandoned type with the name <paramref name="name"/>, is where
    /// another type is due, as in <c>let A: class Int</c>. It is then declared later (<see cref="DeclareTypesAtTypes"/>).
    /// </summary>
    private bool IsTypeAtType(SyntaxNode syntax, Scope scope, string name)
    {
        if (syntax is not ErrorNode { IsAtType: true })
            return false;

        _typesAtTypes.Add((scope, name));
        return true;
    }

    /// <summary>
    /// Declares the abandoned types where another type is due, once every other type is declared: each is one only
    /// when no type around it, in the namespace, built in or in <c>System</c> has its name. Otherwise only its keyword
    /// is wrong, as in <c>let A: class Int</c>. Imports and base classes are not known yet, because they may depend
    /// on these types.
    /// </summary>
    private void DeclareTypesAtTypes()
    {
        foreach (var (scope, name) in _typesAtTypes.Where(type => !IsType(type.Name, type.Scope)).ToList())
        {
            if (scope is not TopLevelScope)
                scope.TryDeclareType(name, TypeSymbol.Error);
            else if (_declaredTypes.TryAdd(name, TypeSymbol.Error))
                _uncertainTypes.Add(name);
        }

        bool IsType(string name, Scope scope)
        {
            for (var current = scope; current is not null; current = current.Parent)
            {
                if (current.LookupLocalType(name) is not null)
                    return true;
            }

            return (LookUpType(name, isGeneric: false) ?? LookUpType(name, isGeneric: true)) is not null;
        }
    }

    /// <summary>
    /// Gets the name of the type that <paramref name="syntax"/> declares, also if the parser
    /// abandoned it, or <see langword="null"/> if it declares none.
    /// </summary>
    private static Token? NameOfType(SyntaxNode syntax) => syntax switch
    {
        TypeDeclaration type => type.Name,
        ObjectDeclaration type => type.Name,
        EnumDeclaration type => type.Name,
        ErrorNode { Declaration: { IsType: true } type } => type.Name,
        ErrorExpression { Declaration: { IsType: true } type } => type.Name,
        _ => null,
    };

    /// <summary>
    /// Declares the members of <paramref name="type"/>: its primary constructor, if it has one, whose
    /// <c>let</c> and <c>var</c> parameters are properties, and the properties, methods and additional
    /// constructors of its body. Reports what is not yet supported in the declaration.
    /// </summary>
    private void BindTypeMembers(DeclaredTypeSymbol type)
    {
        var declaration = type.Declaration;
        CheckModifiers(declaration.Modifiers, ModifierTarget.Type, type);

        List<ParameterSymbol> parameters = [];
        var properties = ImmutableArray.CreateBuilder<PropertySymbol?>();
        HashSet<string> seen = [];
        var scope = _memberScopes[type];
        if (type is InterfaceSymbol && declaration.PrimaryConstructor is { } primaryConstructor)
        {
            ReportNotInInterface(primaryConstructor.Span, "a primary constructor");
            foreach (var parameter in primaryConstructor.Parameters.Where(static parameter => parameter.IsProperty))
                DeclareFailedMember(type, parameter.Name.Value as string ?? "");
        }

        foreach (var syntax in type is InterfaceSymbol ? [] : declaration.PrimaryConstructor?.Parameters ?? [])
        {
            var reported = _diagnostics.Count;
            if (syntax.ExplicitInterface is null)
                CheckModifiers(syntax.Modifiers, syntax.IsProperty ? ModifierTarget.PropertyParameter : ModifierTarget.PlainParameter, type, syntax.Name);
            else
                ReportExplicitPropertyInConstructor(syntax, syntax.ExplicitInterface, type);
            var parameter = BindParameter(syntax.Name, syntax.Type, syntax.VarargModifier, refModifier: null, syntax.DefaultValue is not null, parameters.Count, seen, scope);
            parameters.Add(parameter);
            var property = syntax.IsProperty && syntax.ExplicitInterface is null ? new PropertySymbol(type, syntax, parameter.Type) : null;
            properties.Add(property);
            if (property is not null)
            {
                CheckPropertyName(property, type);
                // A second one of the name has been reported with the parameters.
                scope.TryDeclareValue(property);
            }

            // One with a modifier is meant to be a property too.
            if ((syntax.IsProperty || syntax.Modifiers.Any()) && (parameter.Type == TypeSymbol.Error || _diagnostics.HasErrorsAfter(reported)))
                DeclareFailedMember(type, syntax.Name.Value as string ?? "");
        }

        // Without any constructor, a type has one without parameters (rule 4.4.10).
        if (type is not InterfaceSymbol && (declaration.PrimaryConstructor is not null || !declaration.Members.Any(static member => member is ConstructorDeclaration)))
        {
            type.DefinePrimaryConstructor(parameters, properties.DrainToImmutable());
            CheckShownTypes(type.Constructors[0], modifiers: [], (declaration.PrimaryConstructor?.Parameters ?? []).Select(static parameter => parameter.Type), returnType: null);
        }

        (type as StructSymbol)?.DefineCopy();
        foreach (var method in type.CommonMethods.Where(HasFailedParameters))
            DeclareFailedMember(type, method.Name);

        // Those of a generic type belong to what has been reported.
        foreach (var constraint in declaration.TypeParameters is null ? declaration.Constraints : [])
            ReportUnsupported(constraint.Span, $"A constraint on {DescribeKind(type)}");

        // Members that failed are declared first, so that their names mean them before any other.
        foreach (var member in declaration.Members.Where(member => !IsSupported(member)))
        {
            // The parser has reported a type that it abandoned. Other members may follow the type in the same node.
            var nested = NameOfType(member);
            if (member is not ErrorNode && (nested is not null || member is ExtensionDeclaration))
            {
                // It has members of its own, which are bound like those of any other type.
                if (type is ClassSymbol && member is TypeDeclaration)
                    continue;

                if (type is ClassSymbol)
                    ReportUnsupported(member.Span, DescribeNestedDeclaration(member));
                else if (nested is { Span: var nestedSpan } && type is InterfaceSymbol)
                    ReportNotInInterface(nestedSpan, "a nested type");
                else if (nested is { } nestedName)
                    _diagnostics.Report(DiagnosticDescriptors.Binder.TypeInStruct, nestedName.Span, nestedName.Value as string ?? "");

                BindModifiers(member.Children.OfType<Modifier>());
                continue;
            }

            if (DescribeUnsupportedMember(member, type) is var (target, span, description))
            {
                CheckModifiers(member.Children.OfType<Modifier>(), target, type, (member as FunctionDeclaration)?.Name);
                ReportUnsupported(span, description);
            }

            foreach (var name in NamesOf(member, name => LookUpType(name, _bodyScopes[type]) is not null).Concat(ExplicitNamesOf(member)))
                DeclareFailedMember(type, name);
        }

        foreach (var property in declaration.Members.Where(IsSupported).OfType<PropertyDeclaration>())
        {
            DeclareMember(type, property.Name, () => BindPropertyDeclaration(property, type));
            // The parser has reported an accessor or a modifier.
            if (property.HasUnknownAccessors || property.HasUnknownModifier)
                DeclareFailedMember(type, property.Name.Value as string ?? "");
        }

        foreach (var method in declaration.Members.Where(IsSupported).OfType<FunctionDeclaration>())
        {
            DeclareMember(type, method.Name, () => BindMethodDeclaration(method, type));
            if (method.HasUnknownModifier)
                DeclareFailedMember(type, method.Name.Value as string ?? "");
        }

        foreach (var constructor in declaration.Members.Where(IsSupported).OfType<ConstructorDeclaration>())
        {
            if (type is InterfaceSymbol)
                ReportNotInInterface(constructor.InitKeyword.Span, "a constructor");
            else
                BindConstructorDeclaration(constructor, type);
        }

        foreach (var block in declaration.Members.Where(IsSupported).OfType<InitializerBlock>())
        {
            if (type is InterfaceSymbol)
                ReportNotInInterface(block.InitKeyword.Span, "an 'init' block");
            else
                CheckModifiers(block.Modifiers, ModifierTarget.InitializerBlock, type);
        }

        // Those of a class or struct come after its own, which it does not have yet (see BindOverrides).
        if (type is InterfaceSymbol)
            DeclareMethodsOfAny(type);

        bool IsSupported(SyntaxNode member)
            => member is FunctionDeclaration or PropertyDeclaration or ConstructorDeclaration or InitializerBlock
                && DescribeUnsupportedMember(member, type) is null;
    }

    /// <summary>
    /// Declares the methods that every type of the kind has as members of <paramref name="type"/>, after its own.
    /// </summary>
    private void DeclareMethodsOfAny(DeclaredTypeSymbol type)
    {
        // A property named like a common member has been reported, and hides the methods of the name. One
        // named like a static method, `ReferenceEquals`, has been reported too, but hides no function in
        // a call (rule 4.17.5).
        foreach (var method in type.CommonMethods.Concat(type.StaticMethodsOfAny))
        {
            if (!IsNameOfCommonMember(method.Name, type) || type.FindProperty(method.Name) is null)
                _memberScopes[type].AddValueCandidate(method);
        }
    }

    /// <summary>
    /// Declares a method of <paramref name="type"/>, or reports why its name is taken (rule 4.4.7).
    /// Its body is bound later, once every declaration is known.
    /// </summary>
    private void BindMethodDeclaration(FunctionDeclaration declaration, DeclaredTypeSymbol type)
    {
        if (declaration.ExplicitInterface is { } explicitInterface)
        {
            BindExplicitMethod(declaration, explicitInterface, type);
            return;
        }

        var modifiers = CheckModifiers(declaration.Modifiers, ModifierTarget.Method, type, declaration.Name);
        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, "A constraint on a method");
        var method = (MethodSymbol)BindSignature(declaration, type);
        var span = declaration.Name.Span;
        // An 'abstract' that is wrong itself has been reported.
        if (method.IsAbstract && declaration.Body is not null && modifiers.Find(static modifier => modifier.Kind == ModifierKind.Abstract) is { } @abstract)
            _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberWithPart, @abstract.Span, method.Name, "a body");
        if (method.Name == type.Name)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, span, type.Name);
            return;
        }

        var isNameFree = false;
        if (IsNameOfEarlierType(declaration.Name, type))
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, method.Name);
        else
            isNameFree = IsNameFree(method, span);

        // After one of these errors it can still be called, so that its uses report nothing more,
        // and that it is also like an earlier method is not reported.
        if (!isNameFree && FindDuplicate(method) is not null || !TryDeclareFunction(method, declaration))
            return;

        _declaredFunctions.Add(method);
        if (type is InterfaceSymbol)
        {
            BindInterfaceMethod(method, declaration, isNameFree);
            return;
        }

        // What it overrides is known only once the base classes and interfaces have their methods (see BindOverrides).
        if (!_methodsToAdd.TryGetValue(type, out var methods))
            _methodsToAdd.Add(type, methods = []);
        methods.Add(method);
    }

    /// <summary>
    /// Checks that no property beside <paramref name="function"/>, a method or a top-level function that is
    /// named at <paramref name="span"/> and not declared yet, has its name or an accessor with its .NET
    /// name and parameters, or reports it (rules 4.4.7 and 4.22.7). The properties are declared before the
    /// functions, wherever they are in the source.
    /// </summary>
    /// <returns>Whether the function can have the name. If not, it is reported itself; a property after it is reported instead.</returns>
    private bool IsNameFree(FunctionSymbol function, TextSpan span)
    {
        if (FindDeclaredProperty(function.EnclosingType, function.Name) is { } sameName)
        {
            // It is the second of the two that is reported, once for all functions before the property.
            var isFirst = span.Start < sameName.DeclaredAt.Start;
            if (!isFirst)
                _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, function.Name);
            else if (!ScopeOf(function).LookupLocalValueCandidates(function.Name).Any(static value => value is FunctionSymbol))
                _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, sameName.DeclaredAt, function.Name);
            return isFirst;
        }

        if (FindPropertyWithAccessor(function) is not { } property)
            return true;

        ReportAccessorClash(function, property);
        return false;
    }

    /// <summary>
    /// Checks that <paramref name="method"/>, one of a struct, is marked <c>override</c> exactly when it implements an
    /// interface method (rule 4.9) or replaces a method that a struct may declare itself (rule 4.4.6), and that it can and
    /// fits, or reports why not.
    /// </summary>
    /// <param name="method">The method, which has what it implements already.</param>
    /// <param name="declaration">Its declaration.</param>
    /// <param name="replaced">The method with the same signature that every struct has, or <see langword="null"/>.</param>
    /// <returns>Whether nothing is reported. An inferred return type is checked when it is inferred.</returns>
    private bool CheckOverrideInStruct(MethodSymbol method, FunctionDeclaration declaration, FunctionSymbol? replaced)
    {
        var type = method.DeclaringType;
        var span = declaration.Name.Span;

        if (IsGeneratedOperator(method) || replaced is not null and not MethodSymbol { IsOverride: true })
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CommonMemberDeclared, span, SignatureInItsType(method));
        }
        else if (replaced is not null && !HaveSameSignature(replaced, method))
        {
            // 'Equals(Any)', which .NET takes for 'Equals(Any?)', so it is no overload.
            ReportOverrideOfNothing(method, span);
        }
        else if (!method.IsOverride)
        {
            if (HidesMethodOfAny(method))
                _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, method.Name, "method", TypeSymbol.Any.Name);
            else if (method.Implemented is [var implemented, ..])
                ReportMissingOverride(method, implemented, type);
            else if (replaced is null)
                return !ReportHidingMember(type, method, span);
            else
                ReportMissingOverride(method, replaced, type);
        }
        else if (replaced is not null)
        {
            var mutating = declaration.Modifiers.FirstOrDefault(static modifier => modifier.Kind == ModifierKind.Mutating);
            if (mutating is not null)
                _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOverride, mutating.Span, method.Name);

            var isValid = CheckOverrideVisibility(declaration.Modifiers, replaced, replaced.Visibility, type)
                & !ReportDefaultValues(declaration, replaced, type)
                && mutating is null;
            if (!method.IsReturnTypeInferred)
                return CheckOverrideType(method, method.ReturnType, replaced, _diagnostics) && isValid;
            _overrides.Add(method, replaced);
            return isValid;
        }
        else if (InheritedMethodsOf(type, method.Name).FirstOrDefault(inherited => HaveSameDotNetSignature(inherited, method)) is { } inherited)
        {
            // Those that it can override are among the methods that every struct has.
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.CannotOverride,
                span,
                NotesOnMemberLikeOfAny(method, inherited, span),
                TypeSymbol.Any.Name,
                method.Name,
                FindReasonNotToOverride(inherited) ?? throw new UnreachableException($"A struct can override '{method.Name}'."));
        }
        else if (!method.Implemented.IsEmpty)
        {
            return CheckImplementation(method, declaration, type);
        }
        else
        {
            ReportOverrideOfNothing(method, span);
        }

        return false;
    }

    /// <summary>
    /// Gets whether <paramref name="method"/> has the name and parameters of a method that its type
    /// inherits from <c>Any</c> and cannot override (rules 4.4.6, 4.9.4 and 4.9.6): one that is not
    /// virtual, or a protected one, which is accessible in a type that inherits it (rule 4.5.6). The
    /// protected ones have no parameters.
    /// </summary>
    private bool HidesMethodOfAny(MethodSymbol method)
        => _core.MethodsOfAny.Any(inherited => !inherited.IsVirtual && inherited.Name == method.Name && HaveSameDotNetSignature(inherited, method))
            || method.Parameters.Count == 0 && IsProtectedMethodOfAny(method.Name);

    /// <summary>
    /// Gets whether every type inherits a method <paramref name="name"/> from <c>Any</c>, a static or a
    /// protected one included.
    /// </summary>
    private bool IsNameOfMethodOfAny(string name)
        => _core.MethodsOfAny.Any(method => method.Name == name) || IsProtectedMethodOfAny(name);

    private bool IsProtectedMethodOfAny(string name)
        => FindMember(NamedTypeOf(_core.Object), name)?.Member is { Kind: MetadataMemberKind.Method, Visibility: "protected" };

    /// <summary>
    /// Gets whether <paramref name="method"/> has the .NET name and parameters of the generated
    /// <c>==</c> or <c>!=</c> of its struct (rule 4.4.6). Those are not among the
    /// <see cref="DeclaredTypeSymbol.CommonMethods"/>, because no program can call them by these names.
    /// </summary>
    private static bool IsGeneratedOperator(MethodSymbol method)
        => method is { DeclaringType: StructSymbol, Name: "op_Equality" or "op_Inequality" }
            && method.Parameters.Count == 2
            && method.Parameters.All(
                parameter => parameter.Type == method.DeclaringType && parameter is { IsVararg: false, ReferenceKind: ReferenceKind.None });

    /// <summary>
    /// Finds the property beside <paramref name="function"/>, a method or a top-level function, that has an
    /// accessor with its .NET name and parameters. A setter whose type is not inferred yet is compared
    /// later, by <see cref="ReportSetterClashes"/>.
    /// </summary>
    private PropertySymbol? FindPropertyWithAccessor(FunctionSymbol function)
    {
        if (function.Name is not ['g' or 's', 'e', 't', '_', .. var name] || FindDeclaredProperty(function.EnclosingType, name) is not { } property)
            return null;
        if (function.Name[0] == 'g')
            return function.Parameters.Count == 0 ? property : null;
        if (!property.HasSetter || property.IsSetterUnknown)
            return null;
        if (property.IsTypeKnown)
            return property.Setter is { } setter && HaveSameDotNetSignature(setter, function) ? property : null;

        _possibleSetterClashes.Add((function, property));
        return null;
    }

    /// <summary>
    /// Reports the methods and functions that have the .NET name and parameters of the setter of a property
    /// whose type is inferred.
    /// </summary>
    private void ReportSetterClashes()
    {
        foreach (var (function, property) in _possibleSetterClashes)
        {
            _ = property.Type;
            if (property.Setter is { } setter && HaveSameDotNetSignature(setter, function))
                ReportAccessorClash(function, property);
        }
    }

    private void ReportAccessorClash(FunctionSymbol function, PropertySymbol property)
        => _diagnostics.Report(
            DiagnosticDescriptors.Binder.MethodClashesWithAccessor,
            DeclarationOf(function).Name.Span,
            function is MethodSymbol ? "Method" : "Function",
            function.Name,
            property.Name);

    /// <summary>
    /// Gets whether every type of the kind of <paramref name="type"/> has a generated or inherited
    /// member <paramref name="name"/>, or will have one when structs can be destructured (rule 4.4.7).
    /// </summary>
    private static bool IsNameOfCommonMember(string name, DeclaredTypeSymbol type)
        => name is "Equals" or "GetHashCode" or "ToString" or "GetType" || type is StructSymbol && name is "Copy" or "Deconstruct";

    /// <summary>
    /// Binds <c>self</c>, which <paramref name="syntax"/> is, or uses by naming
    /// <paramref name="usedByName"/>, or reports that there is none.
    /// </summary>
    /// <param name="syntax">The <c>self</c>, or the name of the member.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="usedByName">The method or property that is used by its name alone, or <see langword="null"/>.</param>
    private BoundExpression BindSelfExpression(Expression syntax, BindingContext context, ValueSymbol? usedByName = null)
    {
        if (context.EnclosingType is not { } type)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfOutsideMember, syntax.Span);
            return new BoundErrorExpression(syntax);
        }

        if (!CheckTypeLabel((syntax as SelfExpression)?.Label, type))
            return new BoundErrorExpression(syntax);

        if (context.ConstructorDefaultOf is { } parameter)
        {
            ImmutableArray<DiagnosticNote> notes = usedByName switch
            {
                PropertySymbol property => [new DiagnosticNote(property.DeclaredAt, $"'{property.Name}' is a property, so using it by its name alone uses 'self'")],
                MetadataValueMember member => [new DiagnosticNote(syntax.Span, $"'{member.Name}' is a {member.KindName}, so using it by its name alone uses 'self'")],
                FunctionSymbol method =>
                [
                    new DiagnosticNote(method.DeclaredAt ?? syntax.Span, $"'{method.DisplayName}' is a method, so calling it by its name alone uses 'self'"),
                ],
                _ => [],
            };
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInConstructorDefault, syntax.Span, notes, parameter.Name);
        }
        else if (context.IsInDelegation)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInDelegation, syntax.Span, usedByName?.Name ?? "self");
        }
        else if (context.IsInBaseCall)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfInBaseArguments, syntax.Span, usedByName?.Name ?? "self");
        }
        else
        {
            return SelfAt(syntax, type, context);
        }

        return new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Gets the value of <paramref name="type"/> that the code at <paramref name="context"/> runs on,
    /// for <paramref name="syntax"/>, which is <c>self</c> or the name of a member.
    /// </summary>
    private BoundSelfExpression SelfAt(SyntaxNode syntax, DeclaredTypeSymbol type, BindingContext context)
        => new(syntax, type, isMutable: type is StructSymbol && FindReasonNotToChangeSelf(context) is null) { CanBeCast = !context.RunsBeforeObject && !context.IsConstruction };

    /// <summary>
    /// Gets what the code at <paramref name="context"/> uses <paramref name="property"/> through:
    /// its backing field in the body of the struct that declares it, on any value of the struct, if
    /// it has no custom accessor and none that is not known, and otherwise the property itself, whose
    /// accessors are called (rule 4.4.2.2). So are those of a struct in an object, <paramref name="receiver"/>, as before the test.
    /// </summary>
    /// <remarks>
    /// That struct is used through the address that <c>unbox</c> gives, which IL verification accepts for a call, but not for
    /// assigning a field or taking the address of one.
    /// </remarks>
    private static ValueMemberSymbol StorageOf(PropertySymbol property, BoundExpression? receiver, BindingContext context)
        => property is { DeclaringType: StructSymbol type, HasCustomAccessor: false, HasUnknownAccessors: false }
            && context.EnclosingType == type
            && receiver is not BoundCastExpression { Kind: CastKind.InPlace }
                ? property.BackingField : property;

    /// <summary>
    /// Gets what a message says about the use at <paramref name="context"/> of <paramref name="parameter"/>, one of the primary
    /// constructor of <paramref name="type"/> that is no property: how to declare one, unless a property has no value there either.
    /// </summary>
    private string AdviceForParameter(ParameterSymbol parameter, DeclaredTypeSymbol type, BindingContext context)
    {
        // A property is no variable that '&' could pass either.
        if (context.RunsBeforeObject || _use is { Kind: UseKind.Reference, Syntax: var passed } && WithoutParentheses(passed) is IdentifierExpression)
            return "parameter of the primary constructor, which has no value here";

        // A property cannot have the name of its type or of a nested one.
        var rename = parameter.Name == type.Name || FindNestedType(NamedTypeOf(type), parameter.Name, context.Scope) is not null ? "give it another name and " : "";
        return $"constructor parameter; {rename}declare it with {(IsChanged(parameter) ? "'var'" : "'let' or 'var'")} to use it in members";
    }

    /// <summary>
    /// Gets whether the assignment or call that is being bound, if it begins with the name of <paramref name="parameter"/>,
    /// needs it to be a <c>var</c>: it assigns the parameter, or changes a struct in it.
    /// </summary>
    private bool IsChanged(ParameterSymbol parameter)
    {
        if (_use is not { Kind: var kind } || PartUsed(_use) is not { } used)
            return false;

        Stack<string> members = [];
        var element = kind == UseKind.Call ? null : WithoutParentheses(used) as IndexExpression;
        var first = WithoutParentheses(element?.Target ?? used);
        for (; first is MemberAccessExpression { Name: var name, Target: var target }; first = WithoutParentheses(target))
            members.Push(name);
        if (first is not IdentifierExpression identifier || identifier.Name != parameter.Name)
            return false;
        if (members.Count == 0 && element is null)
            return kind != UseKind.Call;

        // An object that a 'let' refers to can change.
        var type = parameter.Type;
        while (type.IsValueType)
        {
            // What is left is the element of a struct.
            if (!members.TryPop(out var member))
                return true;
            if (members.Count == 0 && element is null)
                return kind != UseKind.Call || type is StructSymbol called && called.Methods.Any(method => method.Name == member && method.IsMutating);

            type = type switch
            {
                StructSymbol @struct when @struct.FindProperty(member) is { } property => TypeOf(property),
                MetadataTypeSymbol dotNet when dotNet.FindValueMember(member) is { } value => value.Type,
                _ => TypeSymbol.Error,
            };
        }

        return false;
    }

    /// <summary>
    /// Reports why <paramref name="name"/>, which means no value or only a top-level function, is
    /// no member that the code in a type can use: it is only a parameter of the primary
    /// constructor (rule 4.4.9), or a member of a class around the type, which needs an object of that
    /// class (rule 4.6.6). A member that has been reported itself is not reported again.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportNameOfNoMember(string name, TextSpan span, BindingContext context)
    {
        if (context.EnclosingType is not { } type)
            return false;

        if (type.PrimaryConstructor?.Parameters.FirstOrDefault(parameter => parameter.Name == name) is { } parameter)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConstructorParameterUsedInMember, span, name, AdviceForParameter(parameter, type, context));
            return true;
        }

        // A name that a type may inherit does not mean a member of a class further out.
        for (var inner = type; inner.DeclaringType is { } outer && !MayInheritUnknownMember(inner, name, isStatic: false); inner = outer)
        {
            var site = new UseSite(context.Scope, outer);
            DeclaredTypeSymbol[] declaring = [.. SelfAndSupertypesOf(outer)];
            if (declaring.Any(declared => HasFailedMember(declared, name)))
                return true;

            if (!declaring.Any(declared => declared.FindProperty(name) is not null || declared.Methods.Any(method => method.Name == name)))
            {
                if (outer is ClassSymbol { DotNetBaseClass: { } dotNet } && ReportNameOfDotNetMember(outer, dotNet, name, span, context))
                    return true;
                continue;
            }

            // An object of the class would not help with a private member of a base class, unless the class inherits another one.
            if (!declaring.Any(declared => DeclaresMember(NamedTypeOf(declared), name, site))
                && (MayInheritUnknownMember(outer, name, isStatic: false) || ReportHiddenMember(outer, name, span, site)))
            {
                return true;
            }

            // An unknown modifier may be the 'static' of the outer class, or an 'inner' that gives the nested one an object of it.
            if (!inner.Declaration.HasUnknownModifier)
                ReportWrongKind(name, span, NamedTypeOf(outer), isStatic: true, context);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Reports that <paramref name="name"/> alone, in a type nested in <paramref name="outer"/>, does not mean the
    /// member that <paramref name="outer"/> inherits from <paramref name="dotNet"/>: an instance member needs an
    /// object, and a static one is used through the class.
    /// </summary>
    /// <returns>Whether there is such a member, a method or a value; otherwise nothing is reported.</returns>
    private bool ReportNameOfDotNetMember(DeclaredTypeSymbol outer, MetadataTypeSymbol dotNet, string name, TextSpan span, BindingContext context)
    {
        var site = new UseSite(context.Scope, outer);
        if (FindMember(NamedTypeOf(dotNet), name, site) is not { Declaring: var declaring, Member: null or { Kind: MetadataMemberKind.Method or MetadataMemberKind.PropertyOrField } } found)
            return false;

        if (!found.IsUsable)
        {
            if (!MayInheritUnknownMember(outer, name, isStatic: false))
                ReportInaccessible(span, name, found.AsHidden(), site);
            return true;
        }

        var isStatic = found.Member is not null
            ? declaring.FindValueMember(name) is { IsStatic: true }
            : declaring.Methods.Concat(declaring.ProtectedMethods).Where(method => IsNamed(method, name)).All(static method => method.IsStatic);
        ReportWrongKind(name, span, NamedTypeOf(outer), isStatic: !isStatic, context);
        return true;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a subscript, or may declare one that the parser
    /// abandoned. It has been reported.
    /// </summary>
    private static bool DeclaresSubscript(DeclaredTypeSymbol type)
        => type.Declaration.Members.Any(static member => member is SubscriptDeclaration || member is ErrorNode abandoned && abandoned.MayDeclare(TokenKind.SubscriptKeyword));

    /// <summary>
    /// Gets whether <paramref name="type"/> is a type of the program that declares or inherits an
    /// <c>operator</c> method, or a class or interface that may inherit one that is not known. The method, or the type that it
    /// would come from, has been reported.
    /// </summary>
    private bool MayHaveOperators(TypeSymbol type)
        => type is DeclaredTypeSymbol declared
            && (type is not StructSymbol && declared.HasUnknownSupertypes
                || SelfAndSupertypesOf(declared)
                    .SelectMany(static declaring => declaring.Declaration.Members)
                    .Any(static member => member switch
                    {
                        FunctionDeclaration method => method.HasUnknownModifier || method.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Operator),
                        ErrorNode abandoned => abandoned.SkippedTokens.Any(static token => token.Kind == TokenKind.OperatorKeyword),
                        _ => false,
                    }));

    /// <summary>
    /// Describes a member in the body of <paramref name="type"/> that is not supported yet, what its
    /// modifiers are on, and where that is reported, or returns <see langword="null"/> for one that is
    /// supported or that the parser has reported.
    /// </summary>
    private static (ModifierTarget Target, TextSpan Span, string Description)? DescribeUnsupportedMember(SyntaxNode member, DeclaredTypeSymbol type) => member switch
    {
        ErrorNode => null,
        FunctionDeclaration { TypeParameters: { } typeParameters } => (ModifierTarget.Method, typeParameters.Span, "A generic method"),
        FunctionDeclaration or PropertyDeclaration or ConstructorDeclaration or InitializerBlock => null,
        SubscriptDeclaration => (ModifierTarget.Subscript, member.Span, "A subscript"),
        _ => throw new UnreachableException($"The body of a {type.KindName} has no {member.Description}."),
    };

    private static string DescribeKind(DeclaredTypeSymbol type) => type is InterfaceSymbol ? "an interface" : $"a {type.KindName}";

    /// <summary>
    /// Describes <paramref name="declaration"/>, in the body of a class: an enum, an object or an extension
    /// block, which is not supported yet.
    /// </summary>
    private static string DescribeNestedDeclaration(SyntaxNode declaration) => declaration switch
    {
        EnumDeclaration => "A nested enum",
        ObjectDeclaration => "A nested object",
        ExtensionDeclaration => "A nested extension block",
        _ => throw new UnreachableException($"The body of a class has no {declaration.Description}."),
    };

    /// <summary>
    /// Reports the modifiers of a type, a member, a constructor parameter or a top-level property that it
    /// cannot have (rule 4.5.5) or that do nothing yet.
    /// </summary>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="target">What they are on.</param>
    /// <param name="type">
    /// The type, or the one whose member or constructor parameter it is, or <see langword="null"/> for a
    /// property at the top level and its accessors.
    /// </param>
    /// <param name="member">The name of the method or property, or <see langword="null"/> for anything else.</param>
    /// <param name="explicitName">
    /// The name of the member if it implements one of an interface explicitly, or <see langword="null"/>. It cannot have a
    /// visibility and cannot be overridden (rule 4.10.6).
    /// </param>
    /// <returns>The modifiers without those that do not fit the class or each other (see <see cref="CheckInheritanceModifiers"/>).</returns>
    private List<Modifier> CheckModifiers(IEnumerable<Modifier> modifiers, ModifierTarget target, DeclaredTypeSymbol? type, Token? member = null, ExplicitName? explicitName = null)
    {
        const string InterfaceMember = "an interface member";
        var isInClass = type is ClassSymbol;
        var isInInterface = type is InterfaceSymbol;
        var isInterfaceMember = isInInterface && target != ModifierTarget.Type;
        // The members that 'open', 'final', 'abstract' and 'override' apply to in a class (rule 4.8.1).
        var isInheritable = target is ModifierTarget.Method or ModifierTarget.Property or ModifierTarget.PropertyParameter or ModifierTarget.Subscript;
        if (explicitName is not null)
        {
            var aboutUse = modifiers.ToLookup(static modifier => modifier.Kind.Visibility is not null || modifier.Kind is ModifierKind.Open or ModifierKind.Final or ModifierKind.Abstract);
            foreach (var modifier in aboutUse[true])
            {
                _diagnostics.Report(
                    DiagnosticDescriptors.Binder.ModifierOfExplicitMember, modifier.Span, explicitName.Name, _source.GetText(modifier.Span), explicitName.Interface);
            }

            modifiers = aboutUse[false];
        }

        var distinct = BindModifiers(modifiers);
        if (type is ClassSymbol @class && (isInheritable || target == ModifierTarget.Type))
            distinct = CheckInheritanceModifiers(distinct, target, @class, member?.Value as string);
        foreach (var modifier in distinct)
        {
            var text = _source.GetText(modifier.Span);
            switch (modifier.Kind, target)
            {
                case (ModifierKind.Protected, _) when target == ModifierTarget.Type ? type?.DeclaringType is null : !isInClass:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ProtectedOutsideClass, modifier.Span);
                    break;
                // Every member of an interface is 'public' but one with a body, which may be 'private' (rule 4.10.2).
                case (ModifierKind.Internal, _) when isInterfaceMember:
                case (ModifierKind.Public or ModifierKind.Private, ModifierTarget.Setter) when isInterfaceMember:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ModifierDoesNotApply, modifier.Span, text, InterfaceMember);
                    break;
                // How visible a setter may be also depends on the property (see CheckSetterVisibility).
                case (ModifierKind.Public or ModifierKind.Private or ModifierKind.Internal or ModifierKind.Protected,
                    not (ModifierTarget.PlainParameter or ModifierTarget.Getter or ModifierTarget.InitializerBlock)):
                case (ModifierKind.Mutating, ModifierTarget.Method) when type is StructSymbol:
                case (ModifierKind.Override, ModifierTarget.Method):
                case (ModifierKind.Override, ModifierTarget.Property or ModifierTarget.PropertyParameter or ModifierTarget.Subscript) when type is not null:
                case (ModifierKind.Mutating, ModifierTarget.Setter) when type is StructSymbol:
                // It is the default (rules 4.7 and 4.8).
                case (ModifierKind.Final, _) when isInClass && (isInheritable || target == ModifierTarget.Type):
                    break;
                case (ModifierKind.Mutating, _) when type is not StructSymbol:
                case (ModifierKind.Mutating, ModifierTarget.Type):
                    _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOutsideStruct, modifier.Span);
                    break;
                case (ModifierKind.Open or ModifierKind.Abstract, ModifierTarget.Type or ModifierTarget.Method or ModifierTarget.Property or ModifierTarget.Subscript) when isInClass:
                case (ModifierKind.Open, ModifierTarget.PropertyParameter) when isInClass:
                    break;
                case (ModifierKind.Sealed, ModifierTarget.Type) when isInClass || isInInterface:
                case (ModifierKind.Const, ModifierTarget.Property):
                    ReportUnsupported(modifier.Span, $"The modifier '{text}'");
                    break;
                case (ModifierKind.Local, ModifierTarget.Type) when type is StructSymbol:
                    ReportUnsupported(modifier.Span, "A 'local struct'");
                    break;
                case (ModifierKind.Operator or ModifierKind.Infix, ModifierTarget.Method):
                    ReportUnsupported(modifier.Span, $"An '{text}' method");
                    break;
                default:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ModifierDoesNotApply, modifier.Span, text, target switch
                    {
                        ModifierTarget.Type when type is not null => DescribeKind(type),
                        _ when isInInterface => InterfaceMember,
                        ModifierTarget.Method => "a method",
                        // 'const' and 'abstract' apply to other properties, and 'mutating' to a setter, which only a
                        // property in the body can have.
                        ModifierTarget.PropertyParameter when modifier.Kind is ModifierKind.Const or ModifierKind.Mutating || isInClass && modifier.Kind == ModifierKind.Abstract => "a constructor parameter",
                        ModifierTarget.Property or ModifierTarget.PropertyParameter => "a property",
                        ModifierTarget.Getter => "a getter",
                        ModifierTarget.Setter => "a setter",
                        ModifierTarget.PlainParameter => "a constructor parameter without 'let' or 'var'",
                        ModifierTarget.Constructor => "a constructor",
                        ModifierTarget.InitializerBlock => "an 'init' block",
                        ModifierTarget.Subscript => "a subscript",
                        _ => throw new UnreachableException($"Unexpected declaration '{target}'."),
                    });
                    break;
            }
        }

        return distinct;
    }

    /// <summary>
    /// Checks that <paramref name="modifiers"/>, those of a class or of one of its members, can be combined and fit
    /// the class (rule 4.8.1), or reports those that do not.
    /// </summary>
    /// <param name="modifiers">The modifiers, each once.</param>
    /// <param name="target">What they are on.</param>
    /// <param name="type">The class.</param>
    /// <param name="member">The name of the method or property, or <see langword="null"/> for the class itself or a subscript.</param>
    /// <returns>The modifiers without those that have been reported.</returns>
    private List<Modifier> CheckInheritanceModifiers(List<Modifier> modifiers, ModifierTarget target, ClassSymbol type, string? member)
    {
        List<Modifier> valid = [];
        var canCombine = true;
        foreach (var (i, modifier) in modifiers.Index())
        {
            if (modifiers.Take(i).FirstOrDefault(earlier => ModifierAdvice.ExcludeEachOther(earlier.Kind, modifier.Kind, target == ModifierTarget.Type)) is { } first)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.ModifiersCannotBeCombined, modifier.Span, _source.GetText(first.Span), _source.GetText(modifier.Span));
                canCombine = false;
            }
            else
            {
                valid.Add(modifier);
            }
        }

        // Which one of several the program means is not known, so nothing more is reported about them.
        if (!canCombine)
            return valid.FindAll(static modifier => modifier.Kind is not (ModifierKind.Open or ModifierKind.Final or ModifierKind.Abstract or ModifierKind.Override));
        if (member is null)
            return valid;

        if (valid.Find(static modifier => modifier.Kind == ModifierKind.Open) is { } open && !type.MayBeExtended)
        {
            var advice = type.IsMarkedFinal ? $"'open'{ModifierAdvice.InsteadOnClass(type, ModifierKind.Open)}" : "'open' or 'abstract'";
            AddErrorOfFinalClass(type, _diagnostics.Report(DiagnosticDescriptors.Binder.OpenMemberOfFinalClass, open.Span, member, type.Name, advice));
            valid.Remove(open);
        }

        // A property of the primary constructor is never 'abstract', whatever the class is.
        if (target != ModifierTarget.PropertyParameter && valid.Find(static modifier => modifier.Kind == ModifierKind.Abstract) is { } @abstract
            && type is { IsAbstract: false, Declaration.HasUnknownModifier: false })
        {
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.AbstractMemberOfConcreteClass, @abstract.Span, member, type.Name, ModifierAdvice.InsteadOnClass(type, ModifierKind.Abstract));
            valid.Remove(@abstract);
        }

        return valid;
    }

    /// <summary>
    /// The declarations of a type that can have modifiers.
    /// </summary>
    private enum ModifierTarget
    {
        /// <summary>The type itself.</summary>
        Type,

        /// <summary>A method.</summary>
        Method,

        /// <summary>A property in the body.</summary>
        Property,

        /// <summary>The <c>get</c> of a property.</summary>
        Getter,

        /// <summary>The <c>set</c> of a property.</summary>
        Setter,

        /// <summary>A constructor parameter with <c>let</c> or <c>var</c>, which is a property.</summary>
        PropertyParameter,

        /// <summary>A constructor parameter without <c>let</c> and <c>var</c>.</summary>
        PlainParameter,

        /// <summary>An additional constructor, <c>init(...)</c>.</summary>
        Constructor,

        /// <summary>An initializer block, <c>init { }</c>.</summary>
        InitializerBlock,

        /// <summary>A subscript.</summary>
        Subscript,
    }

    /// <summary>
    /// Finds the property <paramref name="name"/> of <paramref name="type"/>, which is used at
    /// <paramref name="span"/> in <paramref name="context"/> and which <paramref name="owner"/> declares, or reports that there is
    /// none that the code at <paramref name="site"/> can use. It is used through the type itself if <paramref name="isStatic"/>.
    /// On <c>super</c>, its own accessors run. A method may be meant if <paramref name="isCall"/>.
    /// </summary>
    private PropertySymbol? FindProperty(NamedType type, DeclaredTypeSymbol owner, string name, TextSpan span, bool isStatic, UseSite site, bool isCall, BindingContext context)
    {
        if (owner.FindProperty(name) is { } property && IsVisible(property, site))
        {
            if (type.IsSuper ? ReportAmbiguousSuperProperty(type, property, span, site) : !isStatic && ReportAmbiguousProperty((DeclaredTypeSymbol)type.Type, property, span, site))
                return null;

            var usable = type.IsSuper ? property : WithVisibleSetter(property, site);
            _ = TypeOf(usable, span);
            return usable;
        }

        var declared = InheritingTypeOf(type) as DeclaredTypeSymbol ?? throw new UnreachableException($"'{type.Name}' is a type of the program.");
        if (!MayInheritUnknownMember(declared, name, isStatic)
            && (isStatic || !ReportExplicitMember(declared, name, type.IsSuper, isCall, type.Receiver, span, site, context))
            && !ReportHiddenMember(declared, name, span, site)
            && !ReportUnusableInheritedMember(declared, name, span, site.Scope)
            && !ReportInaccessibleMemberOfAny(name, span))
        {
            ReportUnknownMember(type, name, span);
        }

        return null;
    }

    /// <summary>
    /// Gets the declaration of <paramref name="property"/>, or of what it overrides, whose setter the code at
    /// <paramref name="site"/> can use, or the property itself if there is none. The code in a base class can use the
    /// <c>protected</c> setter that it declares, but not the one that overrides it. Properties with a setter have the
    /// same type as what they override (rule 4.9.1).
    /// </summary>
    private static PropertySymbol WithVisibleSetter(PropertySymbol property, UseSite site)
    {
        for (var declared = property; declared is { HasSetter: true }; declared = declared.Overridden as PropertySymbol)
        {
            if (IsVisible(declared.SetterVisibility, declared.DeclaringType, site))
                return declared;
        }

        return property;
    }

    /// <summary>
    /// Gets the names that a member in the body of a type declares: none or one, or several when the
    /// parser abandoned it with other members, or <paramref name="isType"/> does not say which one is its name. A
    /// member that implements one of an interface explicitly has no name of its own (see <see cref="ExplicitNamesOf"/>).
    /// </summary>
    private static IEnumerable<string> NamesOf(SyntaxNode member, Func<string, bool> isType) => member switch
    {
        FunctionDeclaration { ExplicitInterface: not null } or PropertyDeclaration { ExplicitInterface: not null } => [],
        FunctionDeclaration { Name.Value: string name } => [name],
        PropertyDeclaration { Name.Value: string name } => [name],
        ErrorNode abandoned => abandoned.Members
            .Where(static declared => declared is { IsType: false, IsExplicit: false })
            .SelectMany(declared => declared.NamesUnless(isType)),
        _ => [],
    };

    /// <summary>
    /// Gets the names of the interface members that a member in the body of a type implements explicitly, or may be meant to if
    /// the parser abandoned it.
    /// </summary>
    private static IEnumerable<string> ExplicitNamesOf(SyntaxNode member) => member switch
    {
        FunctionDeclaration { ExplicitInterface: not null, Name.Value: string name } => [name],
        PropertyDeclaration { ExplicitInterface: not null, Name.Value: string name } => [name],
        ErrorNode abandoned => abandoned.Members
            .SelectMany(static declared => declared.NamesAfterDot)
            .Select(static name => name.Value)
            .OfType<string>(),
        _ => [],
    };
}
