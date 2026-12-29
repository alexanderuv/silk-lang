using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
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
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The errors about using a member that a type has only through an interface, or that several interfaces have.
/// </summary>
internal sealed partial class Binder
{
    // The parameters that a call left to the default value of an interface method while a type was being inferred, with where
    // the call ends, the function that it calls, that method, and the type that the call is made on, which has the interface.
    private readonly List<(TextSpan Close, FunctionSymbol Function, ParameterSymbol Omitted, FunctionSymbol Defaults, NamedType Type)> _assumedDefaults = [];

    /// <summary>
    /// Gets the error that the use at <paramref name="span"/> can mean each of <paramref name="first"/> and
    /// <paramref name="second"/>, members of two interfaces that a type extends. The code is in <paramref name="scope"/>.
    /// </summary>
    private Diagnostic AmbiguousMemberError(ValueSymbol first, ValueSymbol second, TextSpan span, Scope scope)
    {
        var (one, other) = (InCode(_types, OwnerOf(first), scope), InCode(_types, OwnerOf(second), scope));
        return new(
            DiagnosticDescriptors.Binder.AmbiguousInterfaceMember,
            span,
            [.. NotesAt(DeclaredAtOf(first), one, first.Name), .. NotesAt(DeclaredAtOf(second), other, second.Name)],
            first.MemberName,
            one,
            other);
    }

    /// <summary>
    /// Gets whether the use of <paramref name="member"/> at <paramref name="span"/> in <paramref name="context"/>, on a value of
    /// <paramref name="type"/>, may change the value if that is a struct.
    /// </summary>
    private bool ChangesStruct(NamedTypeSymbol type, MemberOfInterface member, TextSpan span, BindingContext context) => member switch
    {
        { DefaultIn: { } declaring } => FindChangeFrom(type, declaring) is not null,
        { Implementation: ValueMemberSymbol { SetMethod.IsMutating: true } implementation } => ChangesProperty(implementation, span, context.Use),
        _ => member.Implementation is FunctionSymbol { IsMutating: true },
    };

    /// <summary>
    /// Gets whether <paramref name="use"/>, which names <paramref name="member"/> at <paramref name="span"/>, a property or indexer, assigns it or something
    /// in a struct that it holds, or calls a <c>mutating</c> method on that. A method of .NET runs on a copy anyway.
    /// </summary>
    private bool ChangesProperty(ValueSymbol member, TextSpan span, EnclosingUse? use)
    {
        if (use?.Part is not { } used)
            return false;

        var isCall = use is { Kind: UseKind.Call };
        var (name, target) = PlaceOf(used);
        if (name == span)
            return !isCall;
        return target is not null && TypeOfPart(target) is { IsValueType: true } changed
            && (!isCall || used is MemberAccessExpression call && changed.IsFromSilk
                && MembersOf(changed).Any(own => own.Name == call.Name && own is FunctionSymbol method && Places.ChangesOwner(method, changed)));

        // Of the property, or of something in the structs that it holds. One that is not known yet counts as the struct that it is in.
        NamedTypeSymbol? TypeOfPart(Expression written)
        {
            var part = ValueBefore(written);
            var (name, target) = PlaceOf(part);
            if (name == span)
                return _inference.TypeOf(member) as NamedTypeSymbol;
            if (target is null || TypeOfPart(target) is not { IsValueType: true } holder)
                return null;
            var inner = part is MemberAccessExpression access ? MembersOf(holder).FirstOrDefault(own => own.Name == access.Name && own is ValueMemberSymbol) : null;
            return inner is not null && IsTypeKnown(inner) ? _inference.TypeOf(inner) as NamedTypeSymbol : holder;
        }

        static (TextSpan Name, Expression? Target) PlaceOf(Expression part) => part switch
        {
            MemberAccessExpression access => (access.MemberName.Span, access.Target),
            IndexExpression index => (index.OpenBracket.Span, index.Target),
            _ => (part.Span, null),
        };
    }

    /// <summary>
    /// Gets the error of the use at <paramref name="span"/> of a member <paramref name="name"/> on <paramref name="receiver"/>, a value of
    /// <paramref name="type"/>, that means one of <paramref name="found"/>, the members of its interfaces, at least one. The first tells
    /// whether they are methods.
    /// </summary>
    private Diagnostic OnlyInInterfacesError(
        ImmutableArray<MemberOfInterface> found, NamedTypeSymbol type, string name, bool isSuper, BoundExpression? receiver, TextSpan span, BindingContext context)
    {
        var first = found[0];
        if (isSuper && first.IsSettled)
            return new(DiagnosticDescriptors.Binder.UnsupportedConstruct, span, notes: [], "Using a member on 'super' that a .NET type implements explicitly");

        List<MemberOfInterface> meant = [.. found.Where(other => other.Member is FunctionSymbol == first.Member is FunctionSymbol && !(isSuper && other.IsSettled))];
        ImmutableArray<NamedTypeSymbol> usable = [.. meant.Select(FindUsable).OfType<NamedTypeSymbol>().Distinct()];
        meant = [.. meant.DistinctBy(static other => other.Interface)];
        var advice = isSuper && receiver is { Type: DeclaredTypeSymbol self } && !meant.TrueForAll(other => IsRunThrough(self, other))
            ? ", so 'super' cannot reach it"
            : AdviceToUseThrough(usable, receiver, meant.Exists(other => ChangesStruct(type, other, span, context)), context);
        var described = meant.ConvertAll(other => Describe(other, type));
        var (owner, member, @interface, _) = described[0];
        var names = new TypeNames(meant.Select(static other => other.Interface));
        return new(
            DiagnosticDescriptors.Binder.ExplicitMemberUsedOnType, span, [.. described.SelectMany(static other => other.Notes)],
            described.TrueForAll(other => other.Owner == owner) ? owner : type.Name,
            meant.Count == 1 ? member : name,
            meant.Count == 1 ? $"'{@interface}'" : ListOf([.. meant.Select(other => $"'{names.Of(other.Interface)}'")], "and"),
            advice);

        // One without a setter does not help where the code changes the property. The one that adds the setter does.
        NamedTypeSymbol? FindUsable(MemberOfInterface other)
            => !ChangesProperty(other.Member, span, context.Use) || PublicMembersOf(other.Interface).Any(own => own.Name == other.Member.Name && HasSetter(own)) ? other.Interface
                : HasSetter(other.Member) ? other.Member.ContainingType : null;
    }

    /// <summary>
    /// Gets what an error about a value of <paramref name="type"/> says of <paramref name="member"/>: the type that implements it, the member
    /// with the interface, the interface, and the notes at what implements it. An explicit implementation gives them as it writes them.
    /// </summary>
    private static (string Owner, string Member, string Interface, ImmutableArray<DiagnosticNote> Notes) Describe(MemberOfInterface member, NamedTypeSymbol type)
    {
        if (member.Implementation is { ExplicitName: { } name } implementation)
            return (OwnerNameOf(implementation, type), implementation.Name, name.Interface, NotesAt(implementation, type));

        var (used, owner) = (member.Interface, member.ImplementedIn.SilkType);
        var names = new TypeNames(member.IsSettled ? [owner, used] : [type, owner, used]);
        return (names.Of(owner), $"{names.Of(used)}.{member.Member.MemberName}", names.Of(used),
            member.IsSettled ? NotesAt(DeclaredAtOf(member.Member), names.Of(used), member.Member.Name) : []);
    }

    /// <summary>
    /// Gets whether <paramref name="self"/>, whose code uses <paramref name="member"/> on <c>super</c>, runs the same implementation through
    /// the interface, and not one of its own, which would call itself.
    /// </summary>
    private bool IsRunThrough(DeclaredTypeSymbol self, MemberOfInterface member)
        => !(self is InterfaceSymbol && PublicMembersOf(self).Any(own => ImplementedBy(own).Contains(member.Member)))
            && (member.IsInDotNetClass ? _inherited.FindDotNetClassWithExplicit(self, member.Member) is not null : _inherited.FindExplicitImplementation(self, member.Member) == member.Implementation);

    /// <summary>
    /// Gets what an error advises to do about <paramref name="receiver"/>, a value whose member can be used only through one of
    /// <paramref name="interfaces"/>: cast it, or convert it first if the use <paramref name="changesStruct"/>, because a cast would copy
    /// the struct again. The object that a value of a reference type holds is not copied. After a <c>?.</c> the value may be null, and a
    /// cast without <c>?</c> would throw.
    /// </summary>
    /// <returns>The advice with what comes before it, or an empty string if no code at <paramref name="context"/> would work.</returns>
    private string AdviceToUseThrough(ImmutableArray<NamedTypeSymbol> interfaces, BoundExpression? receiver, bool changesStruct, BindingContext context)
    {
        var value = receiver is null ? null : WithoutSmartCast(receiver);
        var optional = receiver is not null && FindCopy(receiver) is not null ? "?" : "";
        List<string> types = [.. interfaces.Select(@interface => FindNameIn(_types, @interface, context.Scope)).OfType<string>().Select(name => TokenSpelling.InCode(name) + optional)];
        if (types is [] || value is BoundSelfExpression { CanBeCast: false })
            return "";

        var listed = ListOf([.. types.Select(static type => $"'{type}'")], "or");
        if (!changesStruct || value is { Type.IsValueType: false })
        {
            return FindShortText(value, isOperand: true) is { } operand
                ? $"; use it on {ListOf([.. types.Select(type => $"'({operand} as {type})'")], "or")}"
                : $"; convert the value to {listed} first";
        }

        if (!context.CanDeclareLocal)
            return "";
        var example = FindShortText(value, isOperand: false) is { } text ? $", as in 'let {UnusedNameFor(interfaces[0], value!.Syntax!.Span, context)}: {types[0]} = {text}'" : "";
        return $"; convert it to {listed} first and use that value{example}";
    }

    /// <summary>
    /// Gets a name for a local of <paramref name="type"/> in an example at <paramref name="span"/>: its first letter, with a number if
    /// that is taken in <paramref name="context"/>, also by an inherited member, or by a local that a block around it declares later.
    /// </summary>
    private string UnusedNameFor(NamedTypeSymbol type, TextSpan span, BindingContext context)
    {
        HashSet<string> declared = [];
        for (SyntaxNode? node = _unit; node is not null; node = node.Children.FirstOrDefault(child => child.Span.Start <= span.Start && child.Span.End >= span.End))
            declared.UnionWith(node.Children.OfType<LocalDeclarationStatement>().Select(static local => local.Name.Value).OfType<string>());

        var letter = char.IsLetter(type.Name[0]) ? char.ToLowerInvariant(type.Name[0]) : 'x';
        var name = $"{letter}";
        for (var number = 2; IsTaken(); number++)
            name = string.Create(CultureInfo.InvariantCulture, $"{letter}{number}");
        return name;

        bool IsTaken() => declared.Contains(name)
            || !context.Scope.LookupValueCandidates(name).IsEmpty
            || context.EnclosingType is { } enclosing && _members.HasVisibleMember(NamedTypeOf(enclosing), name, new UseSite(context.Scope, enclosing));
    }

    /// <summary>
    /// Gets how the program writes <paramref name="value"/> if that is short enough to repeat in an example, and <c>self</c> for a member
    /// used by its name alone or on <c>super</c>, or <see langword="null"/>. Names separated by dots always are. The text has the
    /// parentheses that it needs before an <c>as</c> if it <paramref name="isOperand"/> of one.
    /// </summary>
    private string? FindShortText(BoundExpression? value, bool isOperand)
    {
        const int LongestText = 30;
        if (value is BoundSelfExpression self)
            return self.Syntax is SelfExpression written ? TextOf(written) : "self";
        if (value?.Syntax is not Expression expression)
            return null;

        expression = WithoutParentheses(expression);
        var text = TextOf(expression);
        if (IsNamed(expression))
            return text;
        if (text.Length > LongestText || IsOnSeveralLines(expression))
            return null;
        return !isOperand || expression is MemberAccessExpression or CallExpression or IndexExpression or LiteralExpression or UnaryExpression { Kind: UnaryOperatorKind.NotNull }
            ? text
            : $"({text})";
    }

    /// <summary>
    /// Gets <paramref name="parts"/> as a list in a message, with <paramref name="conjunction"/> before the last one.
    /// </summary>
    private static string ListOf(ImmutableArray<string> parts, string conjunction)
        => parts is [var only] ? only : $"{string.Join(", ", parts[..^1])} {conjunction} {parts[^1]}";

    private static bool IsNamed(Expression syntax) => syntax switch
    {
        IdentifierExpression or SelfExpression => true,
        MemberAccessExpression { IsSafeNavigation: false, Target: var target } => IsNamed(target),
        _ => false,
    };

    /// <summary>
    /// Reports the subscript at <paramref name="span"/> on <paramref name="receiver"/>, a value of <paramref name="type"/>, if the type is
    /// an interface of another assembly that has an indexer only through an interface that it extends. The error is that of a member that
    /// <see cref="InheritedMembers.LookUpExplicitMember"/> finds only there.
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportSettledIndexer(MetadataTypeSymbol type, BoundExpression? receiver, TextSpan span, BindingContext context)
    {
        if (!type.IsInterface)
            return false;

        ImmutableArray<MemberOfInterface> found =
        [
            .. type.AllInterfaces.SelectMany(IndexersIn)
                .Select(indexer => _inherited.FindBodyBesideAnother(type, indexer) is { } settling ? OfSettled(settling, indexer) : null)
                .OfType<MemberOfInterface>(),
        ];
        if (found.IsEmpty)
            return false;

        _diagnostics.Add(OnlyInInterfacesError(found, type, MetadataIndexer.SilkName, isSuper: false, receiver, span, context));
        return true;
    }

    /// <summary>
    /// Reports each argument that a call left out for the default value of an interface method which the called one turns out
    /// not to implement, because its type does not fit. The types were not known when the call was bound, and neither
    /// were the errors because of which nothing is reported about a call (see <see cref="BindArguments"/>).
    /// </summary>
    /// <remarks>
    /// A known limit: another overload that fits without the argument is not tried again. The call is then reported here or as
    /// ambiguous. As part of an argument, it can also make the call around it mean another overload than it does when the types
    /// are written. This is rare, and writing the return types avoids it.
    /// </remarks>
    private void CheckAssumedDefaults()
    {
        foreach (var (close, function, omitted, defaults, type) in _assumedDefaults)
        {
            if (!HasErrorInDeclaration(function)
                && !_unknownMembers.MayMeanFailed(type, function.Name)
                && !_inherited.HasUnfittingMember(type, function.Name)
                && !_inherited.DefaultsInInterfacesOf(type, function.Name).Contains(defaults))
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.MissingArgument, close, omitted.Name, function.DisplayName);
            }
        }
    }
}
