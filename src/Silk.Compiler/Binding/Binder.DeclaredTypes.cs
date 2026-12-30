using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.UnusableMembers;

namespace Silk.Compiler.Binding;

/// <summary>
/// What <c>self</c> means in the code of a type, and why a name there means no member that the code can use.
/// </summary>
internal sealed partial class Binder
{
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
                PropertySymbol property => [new DiagnosticNote(property.NameSpan, $"'{property.Name}' is a property, so using it by its name alone uses 'self'")],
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
}
