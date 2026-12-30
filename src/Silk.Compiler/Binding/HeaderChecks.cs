using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.UnusableMembers;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Symbols.NullableTypeSymbol;

namespace Silk.Compiler.Binding;

/// <summary>Checks the names of the types, and the base classes and interfaces that they list.</summary>
internal sealed class HeaderChecks(DiagnosticBag diagnostics, ProgramTypes types, WrittenTypes writtenTypes, CoreTypes core)
{
    /// <summary>
    /// Reports the generic types, which are not supported, and the names that a type cannot have where it is declared.
    /// </summary>
    public void CheckTypeNames()
    {
        // Types with the same name and a different number of type parameters are different types.
        HashSet<(ClassSymbol? DeclaringType, string Name, int Arity)> seen = [];
        Dictionary<ClassSymbol, Dictionary<string, int>> positions = [];
        foreach (var type in types.InOrder)
        {
            var declaration = type.Declaration;
            if (declaration.TypeParameters is { Span: var span })
                diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, span, $"A generic {type.KindName}");

            var isDuplicate = !seen.Add((type.DeclaringType, type.Name, declaration.TypeParameters?.Parameters.Count ?? 0));
            if (type.DeclaringType is { } outer)
            {
                if (!positions.TryGetValue(outer, out var positionsInOuter))
                    positions.Add(outer, positionsInOuter = PositionsOfMembers(outer));
                isDuplicate |= positionsInOuter.TryGetValue(type.Name, out var member) && member < declaration.Name.Span.Start;
            }

            CheckTypeName(type, isDuplicate);
        }
    }

    /// <summary>Reports what is wrong with the listed supertypes, once <see cref="ProgramTypes.Resolve"/> has found them.</summary>
    public void CheckSupertypes()
    {
        foreach (var type in types.InOrder)
            CheckHeader(type);
        foreach (var (type, listed) in types.Cycles)
            diagnostics.Report(DiagnosticDescriptors.Binder.BaseTypeCycle, listed.Span, type.Name);

        foreach (var type in types.InOrder)
            CheckSupertypesAreVisible(type);
    }

    private void CheckTypeName(DeclaredTypeSymbol type, bool isDuplicate)
    {
        var (name, span) = (type.Name, type.Declaration.Name.Span);
        if (isDuplicate)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, span, name);
        }
        else if (type.DeclaringType is not { } outer)
        {
            if (name == BoundProgram.ClassName)
                diagnostics.Report(DiagnosticDescriptors.Binder.TypeNamedProgram, span);
        }
        else if (name == outer.Name)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.MemberNamedLikeItsType, span, name);
        }
        else if (core.IsNameOfMethodOfAny(name))
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, name, "method", TypeSymbol.Any.Name);
        }
    }

    /// <summary>Gets where each name of a property or method is first declared. Generic methods and explicit implementations take no name.</summary>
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
            else if (member is FunctionDeclaration { ExplicitInterface: null, TypeParameters: null } method)
                Add(method.Name);
        }

        return positions;

        void Add(Token name) => positions.TryAdd(name.Value as string ?? "", name.Span.Start);
    }

    private void CheckHeader(DeclaredTypeSymbol type)
    {
        HashSet<NamedTypeSymbol> interfaces = [];
        NamedTypeSymbol? baseClass = null;
        foreach (var listed in types.HeaderOf(type))
        {
            CheckListedType(listed, type);
            if (listed is not ListedType.Supertype { Type: var supertype, Specifier: var specifier })
                continue;

            if (supertype.IsInterface)
                CheckListedInterface(supertype, specifier, isRepeated: !interfaces.Add(supertype));
            else if (baseClass is null)
                baseClass = supertype;
            else
                diagnostics.Report(DiagnosticDescriptors.Binder.SeveralBaseClasses, specifier.Type.Span, type.Name, baseClass.Name);
        }
    }

    /// <summary>Reports why <paramref name="listed"/> is no supertype, or the usage notices of the types around it.</summary>
    private void CheckListedType(ListedType listed, DeclaredTypeSymbol type)
    {
        // What is wrong with a type in parentheses is reported without them.
        var scope = types.MembersOf(type);
        var syntax = listed.Specifier.Type.WithoutParentheses();
        switch (listed)
        {
            case ListedType.Supertype { Types: var path }:
                ReportNoticesOfOuter(path);
                break;
            case ListedType.InParentheses { Types: [.., var named] path }:
                ReportNoticesOfOuter(path);
                ReportNotExtendable(listed.Specifier.Type, $"({named.Name})", "the type is in parentheses");
                break;
            case ListedType.LeadsBack:
                // This is reported once for the type.
                break;
            case ListedType.NotFound { Name: var name, Lookup: var lookup }:
                writtenTypes.ReportNotFound(diagnostics, lookup, name, name.FindNames()!, scope);
                break;
            case ListedType.NoName:
                _ = writtenTypes.Bind(diagnostics, syntax, scope);
                break;
            case ListedType.Nullable { Syntax: var nullable, Types: var path }:
                if (writtenTypes.UseElementType(diagnostics, nullable, path) is var element && element != TypeSymbol.Error)
                    ReportNotExtendable(syntax, MadeNullable(element).Name, "no type can extend or implement a nullable type");
                break;
            case ListedType.NoInterface { Type: var named }:
                var (listing, other) = TypeNames.Of(type, named.Type);
                diagnostics.Report(DiagnosticDescriptors.Binder.ListsOnlyInterfaces, syntax.Span, listing, other);
                break;
            case ListedType.NotExtendable { Type: var named, Reason: var reason }:
                ReportNotExtendable(syntax, named.Name, DescribeReason(reason));
                break;
            case ListedType.WithInaccessibleMember { Type: var named, Member.Name: var member }:
                ReportNotExtendable(syntax, named.Name, DescribeInaccessible(member));
                break;
            case ListedType.NotUsable { Definition.Obstacle: { } obstacle }:
                diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, syntax.Span, DescribeType(obstacle));
                break;
            case ListedType.NotUsable { Definition.LookupLevels.Missing: { } missing }:
                diagnostics.Add(MissingTypeError(syntax.Span, missing));
                break;
            case ListedType.Delegated { Specifier: BaseTypeWithoutArguments { ByKeyword: { } by } }:
                diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, by.Span, "Delegation with 'by'");
                break;
            case ListedType.Constructed { Specifier: BaseTypeWithArguments { OpenParen: var parenthesis }, IsInterface: var isInterface }:
                diagnostics.Report(DiagnosticDescriptors.Binder.StructListsOnlyInterfaces, parenthesis.Span, isInterface ? "; remove the parentheses" : "");
                break;
            default:
                throw new UnreachableException($"Unexpected listed type '{listed}'.");
        }

        // What the type itself tells is reported with the call of its constructor, or as an interface.
        void ReportNoticesOfOuter(ImmutableArray<NamedType> path) => WrittenTypes.ReportUsageNotices(diagnostics, path, syntax.FindNames()!, path.Length - 1);

        void ReportNotExtendable(TypeSyntax at, string written, string reason)
            => diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, at.Span, written, reason);
    }

    private void CheckListedInterface(NamedTypeSymbol type, BaseTypeSpecifier specifier, bool isRepeated)
    {
        var span = specifier.Type.Span;
        if (isRepeated)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceListedTwice, span, type.Name);
        }
        else if (specifier is BaseTypeWithArguments constructor)
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceWithParentheses, constructor.OpenParen.Span, type.Name);
        }
        else if (type is MetadataTypeSymbol dotNet)
        {
            foreach (var notice in dotNet.UsageNotices)
                diagnostics.Add(notice.DiagnosticAt(specifier.Type is QualifiedTypeSyntax { Right: var name } ? name.Span : span, type.Name));
        }
    }

    /// <summary>Says why no class can extend a type, as the end of an error.</summary>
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

    /// <summary>Checks that <paramref name="type"/> is not more visible than its base class, or than the interfaces that it extends.</summary>
    private void CheckSupertypesAreVisible(DeclaredTypeSymbol type)
    {
        // What an interface of the class extends does not matter.
        if (type is ClassSymbol { BaseSpecifier.Type.Span: var span, BaseType: NamedTypeSymbol baseClass } && !types.ExtendsUnknownTypes(type))
            CheckExtendedTypeIsVisible(type, baseClass, span);
        if (type is InterfaceSymbol)
        {
            foreach (var extended in type.Interfaces)
                CheckExtendedTypeIsVisible(type, extended, types.WhereListed(type, extended).Span);
        }
    }

    private void CheckExtendedTypeIsVisible(DeclaredTypeSymbol type, NamedTypeSymbol extended, TextSpan span)
    {
        if (extended is DeclaredTypeSymbol { IsVisibilityKnown: false } || !type.IsVisibilityKnown || FindLessVisible(extended, type.Visibility, type.DeclaringType) is null)
            return;

        var (name, extendedName) = TypeNames.Of(type, extended);
        diagnostics.Report(DiagnosticDescriptors.Binder.CannotExtendType, span, extendedName, $"it is less visible than '{name}'");
    }
}
