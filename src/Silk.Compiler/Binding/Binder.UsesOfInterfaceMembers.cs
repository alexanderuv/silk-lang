using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.WrittenNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// The errors about using a member that a type has only through an interface, that several interfaces have, or that changes a copy.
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
    private Diagnostic AmbiguousMemberError(MemberSymbol first, MemberSymbol second, TextSpan span, Scope scope)
    {
        var (one, other) = (InCode(_types, first.Owner, scope), InCode(_types, second.Owner, scope));
        return new(
            DiagnosticDescriptors.Binder.AmbiguousInterfaceMember,
            span,
            [.. NotesAt(first.DeclaredAt, one, first.Name), .. NotesAt(second.DeclaredAt, other, second.Name)],
            first.MemberName,
            one,
            other);
    }

    /// <summary>
    /// Checks that <paramref name="member"/>, used at <paramref name="name"/>, loses no change if it is a default interface member and
    /// <paramref name="receiver"/> is a struct. It would run on a copy, so it must not call a <c>mutating</c> member.
    /// </summary>
    private bool CheckDefaultOnStruct(MemberSymbol member, BoundExpression? receiver, TextSpan name, BindingContext context)
    {
        if (receiver?.Type is not NamedTypeSymbol { IsValueType: true } type || member.ContainingType is not { IsInterface: true } named)
            return true;

        // On 'super' the member itself runs, because a struct sees every interface that it lists. An abstract one is no default,
        // which is reported where its accessors or the method are checked.
        var isOnSuper = receiver is BoundSelfExpression { SuperType: not null };
        if (isOnSuper && member.IsAbstract)
            return true;

        var throughInterface = _running.FindDefaultOn(type, member);
        if ((isOnSuper ? named : throughInterface?.Declaring) is not { } declaring || _running.FindChangeFrom(type, declaring) is not { } mutating)
            return true;

        // For a default that 'super' reaches, a call through the interface may run a member of the struct or of another interface.
        var isSameThroughInterface = throughInterface?.Declaring == declaring;
        var names = new TypeNames([named, type]);
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.DefaultChangesCopy,
            name,
            NotesAt(mutating.DeclaredAt, names.Of(type), mutating.Name),
            names.Of(named),
            member.Name,
            names.Of(type),
            mutating.Name,
            isSameThroughInterface ? AdviceToUseThrough([named], receiver, changesStruct: true, context) : "");
        return false;
    }

    /// <summary>
    /// Gets whether the use of <paramref name="member"/> at <paramref name="span"/> in <paramref name="context"/>, on a value of
    /// <paramref name="type"/>, may change the value if that is a struct.
    /// </summary>
    private bool ChangesStruct(NamedTypeSymbol type, MemberOfInterface member, TextSpan span, BindingContext context) => member switch
    {
        { DefaultIn: { } declaring } => _running.FindChangeFrom(type, declaring) is not null,
        { Implementation: ValueMemberSymbol { SetMethod.IsMutating: true } implementation } => ChangesProperty(implementation, span, context.Use),
        _ => member.Implementation is FunctionSymbol { IsMutating: true },
    };

    /// <summary>
    /// Gets whether <paramref name="use"/>, which names <paramref name="member"/> at <paramref name="span"/>, a property or indexer, assigns it or something
    /// in a struct that it holds, or calls a <c>mutating</c> method on that. A method of .NET runs on a copy anyway.
    /// </summary>
    private bool ChangesProperty(MemberSymbol member, TextSpan span, EnclosingUse? use)
    {
        if (use?.Part is not { } used)
            return false;

        var isCall = use is { Kind: UseKind.Call };
        var (name, target) = PlaceOf(used);
        if (name == span)
            return !isCall;
        return target is not null && TypeOfPart(target) is { IsValueType: true } changed
            && (!isCall || used is MemberAccessExpression call && changed.IsFromSilk
                && changed.DeclaredMembers.Any(own => own.Name == call.Name && own is FunctionSymbol method && Places.ChangesOwner(method, changed)));

        // Of the property, or of something in the structs that it holds. One that is not known yet counts as the struct that it is in.
        NamedTypeSymbol? TypeOfPart(Expression written)
        {
            var part = ValueBefore(written);
            var (name, target) = PlaceOf(part);
            if (name == span)
                return _inference.TypeOf(member) as NamedTypeSymbol;
            if (target is null || TypeOfPart(target) is not { IsValueType: true } holder)
                return null;
            var inner = part is MemberAccessExpression access ? holder.DeclaredMembers.FirstOrDefault(own => own.Name == access.Name && own is ValueMemberSymbol) : null;
            return inner is not null && inner.IsTypeKnown ? _inference.TypeOf(inner) as NamedTypeSymbol : holder;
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
            => !ChangesProperty(other.Member, span, context.Use) || other.Interface.PublicMembers.Any(own => own.Name == other.Member.Name && own.HasSetter) ? other.Interface
                : other.Member.HasSetter ? other.Member.ContainingType : null;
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
            member.IsSettled ? NotesAt(member.Member.DeclaredAt, names.Of(used), member.Member.Name) : []);
    }

    /// <summary>
    /// Gets whether <paramref name="self"/>, whose code uses <paramref name="member"/> on <c>super</c>, runs the same implementation through
    /// the interface, and not one of its own, which would call itself.
    /// </summary>
    private bool IsRunThrough(DeclaredTypeSymbol self, MemberOfInterface member)
        => !(self is InterfaceSymbol && self.PublicMembers.Any(own => own.Implemented.Contains(member.Member)))
            && (member.IsInDotNetClass ? _inherited.FindDotNetClassWithExplicit(self, member.Member) is not null : _inherited.FindExplicitImplementation(self, member.Member) == member.Implementation);

    /// <summary>
    /// Gets what an error advises to do about <paramref name="receiver"/>, a value whose member can be used only through one of
    /// <paramref name="interfaces"/>. If the use <paramref name="changesStruct"/>, each conversion gives another copy, so only a use of the
    /// same one sees the change. After a <c>?.</c> the value may be null, and a cast without <c>?</c> would throw.
    /// </summary>
    /// <returns>The advice as the end of the error, or nothing if no code at <paramref name="context"/> can name an interface or cast the value.</returns>
    private string AdviceToUseThrough(ImmutableArray<NamedTypeSymbol> interfaces, BoundExpression? receiver, bool changesStruct, BindingContext context)
    {
        var value = receiver is null ? null : WithoutSmartCast(receiver);
        var optional = receiver is not null && FindCopy(receiver) is not null ? "?" : "";
        List<string> types = [.. interfaces.Select(@interface => FindNameIn(_types, @interface, context.Scope)).OfType<string>().Select(name => $"'{TokenSpelling.InCode(name)}{optional}'")];
        if (types is [] || value is BoundSelfExpression { CanBeCast: false })
            return "";

        // In 'F()' and 'super.F()', the program does not write the value.
        var written = value is BoundSelfExpression { Syntax: not SelfExpression } ? "'self'" : "it";
        return $"; convert {written} to {ListOf([.. types], "or")} first{(changesStruct && value is not { Type.IsValueType: false } ? " and use that value" : "")}";
    }

    /// <summary>
    /// Gets <paramref name="parts"/> as a list in a message, with <paramref name="conjunction"/> before the last one.
    /// </summary>
    private static string ListOf(ImmutableArray<string> parts, string conjunction)
        => parts is [var only] ? only : $"{string.Join(", ", parts[..^1])} {conjunction} {parts[^1]}";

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
            .. type.AllInterfaces.SelectMany(static inherited => inherited.Indexers)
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
