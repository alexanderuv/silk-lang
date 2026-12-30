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
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberChecks;
using static Silk.Compiler.Binding.UnusableMembers;
using static Silk.Compiler.Binding.VisibilityChecks;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members of the classes, structs and interfaces that the program declares, and the checks of the names of these types. The
/// members are declared before any function body is bound, so a type can be used before its declaration.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Declares the members that have the name of a type nested beside them as failed, because what such a name means is not known.
    /// </summary>
    private void DeclareMembersNamedLikeTypes()
    {
        foreach (var type in _types.InOrder.OfType<ClassSymbol>())
        {
            foreach (var name in type.Declaration.NamesOfMembers.Intersect(type.NestedTypes.Select(static nested => nested.Name)))
                _unknownMembers.Add(type, name);
        }
    }

    /// <summary>
    /// Gets whether the body of <paramref name="type"/> declares a type with the name
    /// <paramref name="member"/>, that of a property or method, before it.
    /// </summary>
    private static bool IsNameOfEarlierType(Token member, DeclaredTypeSymbol? type)
        => type is ClassSymbol @class
            && @class.FindNestedType(member.Value as string ?? "") is { Declaration.Name.Span: var nested }
            && nested.Start < member.Span.Start;

    /// <summary>
    /// Declares the members of <paramref name="type"/>: its primary constructor, if it has one, whose
    /// <c>let</c> and <c>var</c> parameters are properties, and the properties, methods and additional
    /// constructors of its body. Reports what is not yet supported in the declaration.
    /// </summary>
    private void BindTypeMembers(DeclaredTypeSymbol type)
    {
        var declaration = type.Declaration;
        CheckModifiers(declaration.Modifiers, KindOf(type), type.DeclaringType);

        List<ParameterSymbol> parameters = [];
        var properties = ImmutableArray.CreateBuilder<PropertySymbol?>();
        HashSet<string> seen = [];
        var scope = _types.MembersOf(type);
        if (type is InterfaceSymbol && declaration.PrimaryConstructor is { } primaryConstructor)
        {
            ReportNotInInterface(primaryConstructor.Span, "a primary constructor");
            foreach (var parameter in primaryConstructor.Parameters.Where(static parameter => parameter.IsProperty))
                _unknownMembers.Add(type, parameter.Name.Value as string ?? "");
        }

        foreach (var syntax in type is InterfaceSymbol ? [] : declaration.PrimaryConstructor?.Parameters ?? [])
        {
            var reported = _diagnostics.Count;
            if (syntax.ExplicitInterface is null)
                CheckModifiers(syntax.Modifiers, syntax.IsProperty ? DeclarationKind.PropertyParameter : DeclarationKind.PlainParameter, type, syntax.Name);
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
                _unknownMembers.Add(type, syntax.Name.Value as string ?? "");
        }

        // Without any constructor, a type has one without parameters.
        if (type is not InterfaceSymbol && (declaration.PrimaryConstructor is not null || !declaration.Members.Any(static member => member is ConstructorDeclaration)))
        {
            type.DefinePrimaryConstructor(parameters, properties.DrainToImmutable());
            CheckShownTypes(_diagnostics, _unknownMembers, type.Constructors[0], modifiers: [], (declaration.PrimaryConstructor?.Parameters ?? []).Select(static parameter => parameter.Type), returnType: null);
        }

        (type as StructSymbol)?.DefineCopy();
        foreach (var method in type.CommonMethods.Where(static method => method.HasFailedParameters))
            _unknownMembers.Add(type, method.Name);

        // Those of a generic type belong to what has been reported.
        foreach (var constraint in declaration.TypeParameters is null ? declaration.Constraints : [])
            ReportUnsupported(constraint.Span, $"A constraint on {DescribeKind(type)}");

        // Members that failed are declared first, so that their names mean them before any other.
        foreach (var member in declaration.Members.Where(member => !IsSupported(member)))
        {
            var nested = TypeDeclarations.NameOf(member);
            if (nested is not null || member is ExtensionDeclaration)
            {
                // It has members of its own, which are bound like those of any other type.
                if (type is ClassSymbol && member is TypeDeclaration inner && TypeDeclarations.IsSupported(inner))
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

            if (DescribeUnsupportedMember(member, type) is var (kind, span, description))
            {
                CheckModifiers(member.Children.OfType<Modifier>(), kind, type, (member as FunctionDeclaration)?.Name);
                ReportUnsupported(span, description);
            }

            // One that implements a member of an interface explicitly fails by its name too.
            Token? name = member switch
            {
                FunctionDeclaration function => function.Name,
                PropertyDeclaration property => property.Name,
                _ => null,
            };
            if (name?.Value is string failed)
                _unknownMembers.Add(type, failed);
        }

        foreach (var property in declaration.Members.Where(IsSupported).OfType<PropertyDeclaration>())
            DeclareMember(type, property.Name, () => BindPropertyDeclaration(property, type));

        foreach (var method in declaration.Members.Where(IsSupported).OfType<FunctionDeclaration>())
            DeclareMember(type, method.Name, () => BindFunctionDeclaration(method, type));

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
                CheckModifiers(block.Modifiers, DeclarationKind.InitializerBlock, type);
        }

        // Those of a class or struct come after its own, which it does not have yet (see BindOverrides).
        if (type is InterfaceSymbol)
            _types.DeclareMethodsOfAny(type);

        bool IsSupported(SyntaxNode member)
            => member is FunctionDeclaration or PropertyDeclaration or ConstructorDeclaration or InitializerBlock
                && DescribeUnsupportedMember(member, type) is null;
    }

    /// <summary>
    /// Declares a method of <paramref name="type"/>, or a function at the top level, or reports why its name is taken. Its body is
    /// bound later, once every declaration is known.
    /// </summary>
    private void BindFunctionDeclaration(FunctionDeclaration declaration, DeclaredTypeSymbol? type)
    {
        ExplicitTarget? explicitTarget = null;
        if (declaration.ExplicitInterface is { } explicitInterface && type is not null)
        {
            explicitTarget = BindExplicitInterface(explicitInterface, declaration.Name, declaration.Modifiers, "An extension function", type);
            if (explicitTarget is null)
                return;
        }

        var modifiers = CheckModifiers(declaration.Modifiers, DeclarationKind.Method, type, declaration.Name, explicitTarget?.Name);
        // A generic method has been reported with the members that are not supported.
        if (declaration.TypeParameters is { } typeParameters)
        {
            ReportUnsupported(typeParameters.Span, "A generic function");
            return;
        }

        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, type is null ? "A constraint on a function" : "A constraint on a method");

        var function = BindSignature(declaration, type, explicitTarget?.Name);
        if (explicitTarget is { } target)
        {
            _declaredFunctions.Add(function);
            _checks.AddExplicitMember(type!, function, target);
            return;
        }

        var span = declaration.Name.Span;
        // An 'abstract' that is wrong itself has been reported.
        if (function.IsAbstract && declaration.Body is not null && modifiers.Find(static modifier => modifier.Kind == ModifierKind.Abstract) is { } @abstract)
            _diagnostics.Report(DiagnosticDescriptors.Binder.AbstractMemberWithPart, @abstract.Span, function.Name, "a body");
        if (function.Name == type?.Name)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, span, type.Name);
            return;
        }

        var isNameFree = false;
        if (IsNameOfEarlierType(declaration.Name, type))
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, function.Name);
        else
            isNameFree = IsNameFree(function, span);

        // One whose name is taken can still be called, so that its uses report nothing more. That it is also like an earlier
        // one is not reported.
        if (!isNameFree && FindDuplicate(function) is not null || !TryDeclareFunction(function, declaration))
            return;

        _declaredFunctions.Add(function);
        if (function is not MethodSymbol method)
            return;
        if (type is InterfaceSymbol)
            BindInterfaceMethod(method, declaration, isNameFree);
        // What it overrides is known only once the base classes and interfaces have their methods.
        else
            _checks.AddMethod(method);
    }

    /// <summary>
    /// Checks that no property beside <paramref name="function"/>, a method or a top-level function that is
    /// named at <paramref name="span"/> and not declared yet, has its name or an accessor with its .NET
    /// name and parameters, or reports it. The properties are declared before the functions, wherever they are in the source.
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
        if (!property.HasSetter)
            return null;
        if (property.IsTypeKnown)
            return property.Setter is { } setter && MemberSignatures.HaveSameParameters(setter, function) ? property : null;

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
            _ = _inference.TypeOf(property);
            if (property.Setter is { } setter && MemberSignatures.HaveSameParameters(setter, function))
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
    /// Binds <c>self</c>, which <paramref name="syntax"/> is, or uses by naming
    /// <paramref name="usedByName"/>, or reports that there is none.
    /// </summary>
    /// <param name="syntax">The <c>self</c>, or the name of the member.</param>
    /// <param name="context">The context of the expression.</param>
    /// <param name="usedByName">The method or property that is used by its name alone, or <see langword="null"/>.</param>
    private BoundExpression BindSelfExpression(Expression syntax, BindingContext context, MemberSymbol? usedByName = null)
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
        => new(syntax, type, isMutable: type is StructSymbol && FindReasonNotToChangeSelf(context) is null)
        {
            CanBeCast = !context.RunsBeforeObject && !context.IsConstruction,
            // Nothing can replace a struct before the property that an initializer is for has its value.
            CanBeReplaced = type is StructSymbol && context is { Function.IsMutating: true } or { IsConstruction: true, InitializerOf: null },
        };

    /// <summary>
    /// Gets what the code at <paramref name="context"/> uses <paramref name="property"/> through:
    /// its backing field in the body of the struct that declares it, on any value of the struct, if
    /// it has no custom accessor, and otherwise the property itself, whose
    /// accessors are called. So are those of a struct in an object, <paramref name="receiver"/>, as before the test.
    /// </summary>
    /// <remarks>
    /// That struct is used through the address that <c>unbox</c> gives, which IL verification accepts for a call, but not for
    /// assigning a field or taking the address of one.
    /// </remarks>
    private static ValueMemberSymbol StorageOf(PropertySymbol property, BoundExpression? receiver, BindingContext context)
        => property is { DeclaringType: StructSymbol type, HasCustomAccessor: false }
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
        if (context.RunsBeforeObject || context.Use is { Kind: UseKind.Reference, Syntax: var passed } && WithoutParentheses(passed) is IdentifierExpression)
            return "parameter of the primary constructor, which has no value here";

        // A property cannot have the name of its type or of a nested one.
        var rename = parameter.Name == type.Name || _types.FindNestedType(NamedTypeOf(type), parameter.Name, context.Scope) is not null ? "give it another name and " : "";
        return $"constructor parameter; {rename}declare it with {(IsChanged(parameter, context.Use) ? "'var'" : "'let' or 'var'")} to use it in members";
    }

    /// <summary>
    /// Gets whether <paramref name="use"/>, an assignment or a call, if it begins with the name of <paramref name="parameter"/>,
    /// needs it to be a <c>var</c>: it assigns the parameter, or changes a struct in it.
    /// </summary>
    private bool IsChanged(ParameterSymbol parameter, EnclosingUse? use)
    {
        if (use is not { Kind: var kind, Part: var used })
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
                StructSymbol @struct when @struct.FindProperty(member) is { } property => property.Type,
                MetadataTypeSymbol dotNet when dotNet.FindValueMember(member) is { } value => value.Type,
                _ => TypeSymbol.Error,
            };
        }

        return false;
    }

    /// <summary>
    /// Reports why <paramref name="name"/>, which means no value or only a top-level function, is
    /// no member that the code in a type can use: it is only a parameter of the primary
    /// constructor, or a member of a class around the type, which needs an object of that
    /// class. A member that has been reported itself is not reported again.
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
        for (var inner = type; inner.DeclaringType is { } outer && !_unknownMembers.MayInherit(inner, name, isStatic: false); inner = outer)
        {
            var site = new UseSite(context.Scope, outer);
            DeclaredTypeSymbol[] declaring = [.. _types.SelfAndSupertypesOf(outer)];
            if (declaring.Any(declared => _unknownMembers.HasFailed(declared, name)))
                return true;

            if (!declaring.Any(declared => declared.FindProperty(name) is not null || declared.Methods.Any(method => method.Name == name)))
            {
                if (outer is ClassSymbol { DotNetBaseClass: { } dotNet } && ReportNameOfDotNetMember(outer, dotNet, name, span, context))
                    return true;
                continue;
            }

            // An object of the class would not help with a private member of a base class, unless the class inherits another one.
            MissingMember? hidden = null;
            if (!declaring.Any(declared => _members.DeclaresMember(NamedTypeOf(declared), name, site)))
            {
                if (_unknownMembers.MayInherit(outer, name, isStatic: false))
                    return true;
                hidden = _members.FindInaccessible(outer, name, site);
            }

            _diagnostics.Add(MissingMemberError(hidden ?? new MissingMember.OfOtherKind(IsStatic: false), new MemberUse(NamedTypeOf(outer), name, span, IsStatic: true, context)));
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
        if (_members.FindMember(NamedTypeOf(dotNet), name, site) is not { Declaring: var declaring, Member: null or { Kind: MetadataMemberKind.Method or MetadataMemberKind.PropertyOrField } } found)
            return false;

        if (!found.IsUsable)
        {
            if (!_unknownMembers.MayInherit(outer, name, isStatic: false))
                _diagnostics.Add(InaccessibleError(span, name, found.AsHidden(), site));
            return true;
        }

        var isStatic = found.Member is not null
            ? declaring.FindValueMember(name) is { IsStatic: true }
            : declaring.Methods.Concat(declaring.ProtectedMethods).Where(method => method.IsNamed(name)).All(static method => method.IsStatic);
        _diagnostics.Add(WrongKindError(name, span, NamedTypeOf(outer), isStatic: !isStatic, context));
        return true;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a subscript. It has been reported.
    /// </summary>
    private static bool DeclaresSubscript(DeclaredTypeSymbol type)
        => type.Declaration.Members.Any(static member => member is SubscriptDeclaration);

    /// <summary>
    /// Gets whether <paramref name="type"/> is a type of the program that declares or inherits an
    /// <c>operator</c> method, or a class or interface that may inherit one that is not known. The method, or the type that it
    /// would come from, has been reported.
    /// </summary>
    private bool MayHaveOperators(TypeSymbol type)
        => type is DeclaredTypeSymbol declared
            && (type is not StructSymbol && declared.HasUnknownSupertypes
                || _types.SelfAndSupertypesOf(declared)
                    .SelectMany(static declaring => declaring.Declaration.Members)
                    .OfType<FunctionDeclaration>()
                    .Any(static method => method.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Operator)));

    /// <summary>
    /// Describes a member in the body of <paramref name="type"/> that is not supported yet, what its
    /// modifiers are on, and where that is reported, or returns <see langword="null"/> for one that is
    /// supported.
    /// </summary>
    private static (DeclarationKind Declaration, TextSpan Span, string Description)? DescribeUnsupportedMember(SyntaxNode member, DeclaredTypeSymbol type) => member switch
    {
        FunctionDeclaration { TypeParameters: { } typeParameters } => (DeclarationKind.Method, typeParameters.Span, "A generic method"),
        FunctionDeclaration or PropertyDeclaration or ConstructorDeclaration or InitializerBlock => null,
        SubscriptDeclaration => (DeclarationKind.Subscript, member.Span, "A subscript"),
        _ => throw new UnreachableException($"The body of a {type.KindName} has no {member.Description}."),
    };

    private static DeclarationKind KindOf(DeclaredTypeSymbol type) => type switch
    {
        ClassSymbol => DeclarationKind.Class,
        StructSymbol => DeclarationKind.Struct,
        InterfaceSymbol => DeclarationKind.Interface,
        _ => throw new UnreachableException($"There are no rules for the modifiers of a {type.KindName}."),
    };

    private static string DescribeKind(DeclaredTypeSymbol type) => type is InterfaceSymbol ? "an interface" : $"a {type.KindName}";

    /// <summary>
    /// Describes <paramref name="declaration"/>, in the body of a class: an enum, an object or an extension
    /// block, which is not supported yet.
    /// </summary>
    private static string DescribeNestedDeclaration(SyntaxNode declaration) => declaration switch
    {
        EnumDeclaration => "A nested enum",
        TypeDeclaration type => $"A nested {type.Keyword.Value}",
        ExtensionDeclaration => "A nested extension block",
        _ => throw new UnreachableException($"The body of a class has no {declaration.Description}."),
    };

    /// <summary>Checks the modifiers of a declaration in <paramref name="container"/>, or at the top level.</summary>
    /// <returns>The modifiers without those that are repeated, or do not fit each other or the class.</returns>
    private List<Modifier> CheckModifiers(
        IEnumerable<Modifier> modifiers, DeclarationKind declaration, DeclaredTypeSymbol? container, Token? member = null, ExplicitName? explicitName = null)
    {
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
        if (declaration == DeclarationKind.Class || container is ClassSymbol && DeclarationKind.Inheritable.HasFlag(declaration))
            distinct = CheckInheritanceModifiers(distinct, declaration, container as ClassSymbol, member?.Value as string);

        var around = container is null ? DeclarationKind.Program : KindOf(container);
        foreach (var modifier in distinct)
        {
            var text = _source.GetText(modifier.Span);
            if (ModifierRules.Find(modifier.Kind, declaration, around) is { } rule)
            {
                if (rule.Unsupported is { } describe)
                    ReportUnsupported(modifier.Span, describe(text));
            }
            else if (modifier.Kind == ModifierKind.Protected && declaration != DeclarationKind.LocalVariable && !ModifierRules.AppliesIn(modifier.Kind, around))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.ProtectedOutsideClass, modifier.Span);
            }
            else if (modifier.Kind == ModifierKind.Mutating && !ModifierRules.AppliesIn(modifier.Kind, around))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOutsideStruct, modifier.Span);
            }
            else
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.ModifierDoesNotApply, modifier.Span, text, ModifierRules.Describe(modifier.Kind, declaration, around));
            }
        }

        return distinct;
    }

    /// <summary>Checks that the modifiers of a class, or of a member of one, can be combined and fit the class.</summary>
    /// <param name="type">The class around the declaration, or <see langword="null"/> at the top level.</param>
    /// <returns>The modifiers that are still certain.</returns>
    private List<Modifier> CheckInheritanceModifiers(List<Modifier> modifiers, DeclarationKind declaration, ClassSymbol? type, string? member)
    {
        List<Modifier> valid = [];
        foreach (var (i, modifier) in modifiers.Index())
        {
            if (modifiers.Take(i).FirstOrDefault(earlier => ModifierAdvice.ExcludeEachOther(earlier.Kind, modifier.Kind, declaration == DeclarationKind.Class)) is { } first)
                _diagnostics.Report(DiagnosticDescriptors.Binder.ModifiersCannotBeCombined, modifier.Span, _source.GetText(first.Span), _source.GetText(modifier.Span));
            else
                valid.Add(modifier);
        }

        // Which one of several the program means is not known, so nothing more is reported about them.
        if (valid.Count < modifiers.Count)
            return valid.FindAll(static modifier => modifier.Kind is not (ModifierKind.Open or ModifierKind.Final or ModifierKind.Abstract or ModifierKind.Override));
        if (type is null || member is null)
            return valid;

        if (valid.Find(static modifier => modifier.Kind == ModifierKind.Open) is { } open && !type.MayBeExtended)
        {
            _finalClasses.AddOpenMember(type, member, open.Span);
            _unknownMembers.Add(type, member);
            valid.Remove(open);
        }

        // A property of the primary constructor is never 'abstract', whatever the class is.
        if (declaration != DeclarationKind.PropertyParameter && valid.Find(static modifier => modifier.Kind == ModifierKind.Abstract) is { } @abstract
            && !type.IsAbstract)
        {
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.AbstractMemberOfConcreteClass, @abstract.Span, member, type.Name, ModifierAdvice.InsteadOnClass(type, ModifierKind.Abstract));
            valid.Remove(@abstract);
        }

        return valid;
    }
}
