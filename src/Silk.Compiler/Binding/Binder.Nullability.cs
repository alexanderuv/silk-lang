using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Nullable types and <c>null</c> (chapter 7), and what cannot be done with a value that may be null.
/// </summary>
internal sealed partial class Binder
{
    // What 'CheckOverridesUnlikeInterfaces' reports at each class that it has looked at.
    private readonly Dictionary<ClassSymbol, List<(ValueSymbol Member, TextSpan Reported, string Note)>> _overridesUnlikeInterfaces = [];

    /// <summary>
    /// Binds <c>T?</c>, which is <c>T</c> if that is nullable already (rule 3.7.2).
    /// </summary>
    private TypeSymbol BindNullableType(NullableTypeSyntax syntax, Scope scope)
    {
        var type = BindElementType(syntax, scope);
        return type == TypeSymbol.Error || type is NullableTypeSymbol ? type : new NullableTypeSymbol(type);
    }

    /// <summary>
    /// Binds the <c>T</c> of <c>T?</c>, or reports that it cannot be made nullable, as <c>Unit</c> and <c>Nothing</c> (rule 3.7.1).
    /// </summary>
    private TypeSymbol BindElementType(NullableTypeSyntax syntax, Scope scope)
    {
        var element = WithoutParentheses(syntax.ElementType);
        if (NamesOf(element) is not { } names)
            return BindType(element, scope);

        var types = FindNamedTypes(element, names, scope);
        if (types is not [.., { Type: var named }] || named != TypeSymbol.Unit && named != TypeSymbol.Nothing)
            return UseNamedType(element, names, types);

        _diagnostics.Report(DiagnosticDescriptors.Binder.TypeCannotBeNullable, syntax.Span, named.Name);
        return TypeSymbol.Error;
    }

    /// <summary>
    /// Gets the type in the parentheses around <paramref name="syntax"/>, which mean nothing themselves.
    /// </summary>
    private static TypeSyntax WithoutParentheses(TypeSyntax syntax)
    {
        while (syntax is ParenthesizedTypeSyntax parenthesized)
            syntax = parenthesized.InnerType;
        return syntax;
    }

    /// <summary>
    /// Gets the notes of an error about <paramref name="value"/>, whose type the error calls <paramref name="type"/>, where
    /// <paramref name="target"/> is needed: that the value may be null, if it would convert otherwise. Where the elements of an
    /// array may be null too, no operator helps, so only a .NET member that says nothing about that is named.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNull(BoundExpression value, string type, TypeSymbol target)
        => AsEachType(value).Any(typed => typed.Type is NullableTypeSymbol { UnderlyingType: var underlying } && IsImplicitConversion(underlying, target)) ? NotesOnNull((value, type))
            : IsImplicitConversion(WithoutNulls(value.Type), target) ? NotesOnUnannotated(value)
            : [];

    /// <summary>
    /// Gets a note at each of <paramref name="values"/> that may be null, for an error that only null causes. Each comes with
    /// the name that the error has for its type.
    /// </summary>
    private static ImmutableArray<DiagnosticNote> NotesOnNull(params ReadOnlySpan<(BoundExpression Value, string Type)> values)
    {
        List<DiagnosticNote> notes = [];
        foreach (var (value, type) in values)
        {
            if (value.Type is NullableTypeSymbol)
                notes.AddRange([NoteOnNull(value.Syntax!, type), .. NotesOnUnannotated(value)]);
        }

        // Both can come from one 'let'.
        return [.. notes.Distinct()];
    }

    private static DiagnosticNote NoteOnNull(SyntaxNode value, string type)
        => new(value.Span, $"'{type}' may be null; use '??', '!!' or check for null first");

    /// <summary>
    /// Gets a note that names the .NET member that <paramref name="value"/> comes from, directly or through a <c>let</c>, if it may
    /// be null only because the member says nothing about that (rule 7.16). A test for a nullable type leaves that as it is.
    /// </summary>
    private static ImmutableArray<DiagnosticNote> NotesOnUnannotated(BoundExpression value)
    {
        if (value.Type is NullableTypeSymbol)
            value = WithoutSmartCast(value);

        var member = value switch
        {
            BoundFieldExpression { Field: MetadataField { IsUnannotated: true } field } => $"{field.DeclaringType.SilkName}.{field.Name}",
            // The getter of an override can be that of the property it overrides.
            BoundCallExpression { Function: MetadataMethod { IsUnannotated: true } method, Property: var property }
                => property is not null ? $"{method.DeclaringType.SilkName}.{property.MemberName}" : method.DisplayName,
            _ => null,
        };
        return member is not null ? [NoteOnUnannotated(value.Syntax!, member)]
            : value is BoundVariableExpression { Variable.NoteOnNull: { } note } ? [note]
            : [];
    }

    /// <summary>
    /// Gets the type that <paramref name="type"/>, one of a .NET member without annotations, would be if the member said that nothing
    /// is null: a reference type without <c>?</c>, also for the elements of an array.
    /// </summary>
    private static TypeSymbol WithoutNulls(TypeSymbol type) => type.DotNetType is ArrayTypeSymbol array ? array.WithoutNullability : type.DotNetType;

    private static DiagnosticNote NoteOnUnannotated(SyntaxNode syntax, string member) => new(syntax.Span, $"the .NET member '{member}' says nothing about null");

    /// <summary>
    /// Gets whether binary operator <paramref name="kind"/> would be defined for its operands if neither could be null.
    /// </summary>
    private static bool IsDefinedWithoutNull(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right)
        => OperatorTable.ApplyBinary(syntax, kind, OperatorTable.WithoutNull(left), OperatorTable.WithoutNull(right)).Expression is not null;

    /// <summary>
    /// Gives <paramref name="null"/>, which has the type <c>Nothing?</c>, the type <paramref name="targetType"/>, or reports
    /// that only a nullable type can hold it (rule 5.5).
    /// </summary>
    private BoundExpression BindNullConversion(BoundExpression @null, TypeSymbol targetType)
    {
        if (targetType is NullableTypeSymbol)
            return @null is BoundTypedConstantExpression literal
                ? new BoundTypedConstantExpression(literal.Syntax, value: null, targetType)
                : new BoundConversionExpression(@null, targetType);

        _diagnostics.Report(DiagnosticDescriptors.Binder.NullToNonNullable, @null.Syntax!.Span, targetType.Name);
        return new BoundErrorExpression(@null.Syntax);
    }

    /// <summary>
    /// Binds <c>a!!</c>, which has the type of <c>a</c> without its <c>?</c> (rule 7.8), or reports that <c>a</c> has no value or type.
    /// </summary>
    private BoundExpression BindNotNull(UnaryExpression syntax, BindingContext context)
    {
        var operand = BindExpression(syntax.Operand, context);
        if (operand.Type == TypeSymbol.Error || !CheckHasOwnType(operand))
            return new BoundErrorExpression(syntax);

        CheckNullOperator(operand.Type, "!!", SpanOf(syntax.OperatorTokens));
        RecordAssertion(syntax, syntax.Operand, operand, operand.Type.NonNullable, context);
        return operand is BoundCastExpression { Kind: CastKind.Known, Type: not NullableTypeSymbol, Operand: var read, OtherTypes: var others }
                ? new BoundCastExpression(syntax, read, operand.Type) { OtherTypes = others }
            : IsCertainlyNotNull(operand) ? operand
            : new BoundNotNullExpression(syntax, AsNullable(operand));
    }

    /// <summary>
    /// Warns at <paramref name="span"/> that <paramref name="operator"/>, one of those for null, is not needed for a value of
    /// <paramref name="type"/> if that is never null (rule 7.11.1).
    /// </summary>
    private void CheckNullOperator(TypeSymbol type, string @operator, TextSpan span)
    {
        if (type is not NullableTypeSymbol)
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnneededNullOperator, span, @operator, type.Name);
    }

    /// <summary>
    /// Gets whether <paramref name="value"/> needs no check for null: it is <c>self</c> or of a value type, or a test has ruled null
    /// out. Any other value whose type is not nullable can still be null in a few cases (section 7.1).
    /// </summary>
    private static bool IsCertainlyNotNull(BoundExpression value)
        => value.Type is not NullableTypeSymbol && (value.Type.IsValueType || value is BoundSelfExpression or BoundCastExpression { Kind: CastKind.Known });

    /// <summary>
    /// Converts <paramref name="value"/> to a nullable type if it has none, so that the operators for null take it and keep
    /// their meaning (rule 7.11.1).
    /// </summary>
    private static BoundExpression AsNullable(BoundExpression value)
        => value.Type is NullableTypeSymbol ? value : new BoundConversionExpression(value, MadeNullable(value.Type));

    /// <summary>
    /// Returns <paramref name="value"/>, which the operator <paramref name="kind"/> compares with <c>null</c>, as one of a nullable type,
    /// and warns that the result is always the same if it has none (rule 7.11.1). A value that the operator cannot compare, or
    /// that has an error, is left as it is.
    /// </summary>
    private BoundExpression ComparedWithNull(BinaryOperatorKind kind, TextSpan comparison, BoundExpression value)
    {
        if (!value.Type.HasValue || value.Type is NullableTypeSymbol
            || OperatorTable.IsReferenceEquality(kind) && !OperatorTable.HasReferenceEquality(value.Type))
        {
            return value;
        }

        var result = kind is BinaryOperatorKind.Equals or BinaryOperatorKind.ReferenceEquals ? "false" : "true";
        _diagnostics.Report(DiagnosticDescriptors.Binder.NullComparisonAlwaysSame, comparison, result, value.Type.Name);
        return AsNullable(value);
    }

    /// <summary>
    /// Checks that <paramref name="value"/> has a value and a type of its own, or reports that it has none. Nothing gives
    /// <c>null</c> a type where this is asked (rule 5.5).
    /// </summary>
    private bool CheckHasOwnType(BoundExpression value)
    {
        if (value.Type != TypeSymbol.Null)
            return CheckHasValue(value);

        _diagnostics.Report(DiagnosticDescriptors.Binder.NullWithoutType, value.Syntax!.Span);
        return false;
    }

    /// <summary>
    /// Checks that a type can be inferred from <paramref name="value"/>, which gives <paramref name="name"/> its type, or
    /// reports to <paramref name="diagnostics"/> that <c>null</c> says nothing about it (rule 5.5).
    /// </summary>
    private static bool CheckCanInferFrom(BoundExpression value, string name, DiagnosticBag diagnostics)
    {
        if (value.Type != TypeSymbol.Null)
            return true;

        diagnostics.Report(DiagnosticDescriptors.Binder.TypeInferredFromNull, value.Syntax!.Span, name);
        return false;
    }

    /// <summary>
    /// Checks that a member <paramref name="member"/>, named at <paramref name="name"/>, of <paramref name="receiver"/> can be
    /// used, or reports that the receiver has no value or may be null (rule 7.3.1).
    /// </summary>
    private bool CheckCanUseMember(BoundExpression receiver, string member, TextSpan name)
    {
        if (!CheckHasOwnType(receiver))
            return false;
        if (receiver.Type is not NullableTypeSymbol)
            return true;

        _diagnostics.Report(DiagnosticDescriptors.Binder.MemberOfNullable, name, NotesOnUnannotated(receiver), member, receiver.Type.Name);
        return false;
    }

    /// <summary>
    /// Checks that a binary operator may be applied to its operands as far as null is concerned, or reports that it is not
    /// supported yet for a value that may be null, or that nothing gives <c>null</c> a type. Most operators take no nullable
    /// operand (rule 5.5.3.2), which is left to the operator table.
    /// </summary>
    private bool CheckNullableOperands(BinaryOperatorKind kind, TextSpan operatorSpan, BoundExpression left, BoundExpression right)
    {
        if (left.Type is not NullableTypeSymbol && right.Type is not NullableTypeSymbol)
            return true;

        if (IsEquality(kind))
            return left.Type != TypeSymbol.Null || right.Type != TypeSymbol.Null || CheckHasOwnType(left);

        return kind == BinaryOperatorKind.Add && left.Type == TypeSymbol.String ? CheckHasValue(right) : CheckHasOwnType(left) && CheckHasOwnType(right);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> is a subtype of <paramref name="supertype"/>, where <c>T</c> is one of <c>T?</c> if
    /// it is a reference type (rule 4.9.1).
    /// </summary>
    private bool IsSubtypeWithNull(TypeSymbol type, TypeSymbol supertype)
        => (type is not NullableTypeSymbol || supertype is NullableTypeSymbol)
            && (type.DotNetType == supertype.DotNetType || _core.IsSubtype(type.DotNetType, supertype.DotNetType));

    /// <summary>
    /// Gets the types of <paramref name="member"/> and of <paramref name="implemented"/>, one of an interface that it may
    /// implement, to compare them by. What a .NET member says about null is left out: <see cref="CanImplement(ValueSymbol, ValueSymbol)"/>
    /// checks whether it may give null where none is allowed. So is what a member of Silk and a .NET interface member say, unless
    /// only the first may be null. With a setter, one that says less could be assigned null.
    /// </summary>
    private static (TypeSymbol Actual, TypeSymbol Expected) TypesToFit(ValueSymbol member, ValueSymbol implemented)
    {
        var (actual, expected) = (TypeOf(member), TypeOf(implemented));
        var leavesOutNull = IsDotNet(member) ? IsDotNet(implemented) || !HasSetter(implemented)
            : IsDotNet(implemented) && !HasSetter(implemented) && (actual is not NullableTypeSymbol || expected is NullableTypeSymbol);
        return leavesOutNull ? (actual.DotNetType, expected.DotNetType) : (actual, expected);
    }

    /// <summary>
    /// Finds the method that .NET runs for a call with the signature of <paramref name="inherited"/> on an object of
    /// <paramref name="type"/>, which has that from its .NET base class. What this one says about null decides whether
    /// <paramref name="inherited"/> can implement a member of an interface: the closest method of Silk with the .NET parameters, or
    /// the closest one that overrides <paramref name="inherited"/> or hides it with the same signature.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="inherited">The method or accessor.</param>
    /// <param name="member">The method or accessor of an interface, which has the .NET parameters of <paramref name="inherited"/>.</param>
    private FunctionSymbol FindRunningFor(NamedTypeSymbol type, MetadataMethod inherited, FunctionSymbol member)
    {
        if (DotNetClassOf(type) is not { } baseClass)
            return inherited;

        for (var current = type as DeclaredTypeSymbol; current is not null; current = BaseClassOf(current))
        {
            if (FunctionsNamed(current, member.Name).FirstOrDefault(IsLike) is { } own)
                return own;
        }

        return baseClass.LookupLevels.Types.SelectMany(static level => level)
            .SelectMany(static declaring => declaring.Methods)
            .FirstOrDefault(own => own == inherited
                || own is { IsStatic: false, IsLeftOut: false } && own.Name == member.Name && IsLike(own)
                    && (own.DeclaringType.Assembly.IsSilk || own.ReturnType.DotNetType == inherited.ReturnType.DotNetType || baseClass.RunTheSame(inherited, own)))
            ?? inherited;

        bool IsLike(FunctionSymbol own)
            => own.Visibility == Visibility.Public && IsAccessor(own) == IsAccessor(member) && HaveSameDotNetParameters(own, member, baseClass);
    }

    /// <summary>
    /// Finds the method that <see cref="FindRunningFor"/> does for <paramref name="inherited"/>, if it takes null in other parameters
    /// than <paramref name="member"/>, a method or accessor of an interface, so that neither implements that (rule 4.9.1). Where both
    /// are from another language, <paramref name="inherited"/> implements it all the same (rule 4.10.3). But if a member of Silk
    /// overrides one of the two, null must not reach a method that takes none.
    /// </summary>
    /// <returns>The method, or <see langword="null"/> if it fits.</returns>
    private FunctionSymbol? FindUnlikeFor(DeclaredTypeSymbol type, MetadataMethod inherited, FunctionSymbol member)
    {
        var running = FindRunningFor(type, inherited, member);
        var fits = !IsOfOtherLanguage(member) || member is not MetadataMethod slot ? TakesSameNulls(running, member)
            : !RefusesNull(running, slot) || IsOfOtherLanguage(running) && !IsOverriddenInSilk(type, slot);
        return !fits ? running : IsOfOtherLanguage(inherited) ? FindReplacedInSilk(type, inherited, member) : null;
    }

    /// <summary>
    /// Finds the method that runs for <paramref name="own"/>, one of a class that <paramref name="type"/> is or extends, and does not
    /// implement <paramref name="member"/>, a method or accessor of an interface, although another language would allow it, because an
    /// interface of Silk that the type has overrides the member (rule 4.10.3): it may return null where the member never does. An
    /// accessor that takes no null counts too, and so does the other accessor of the property.
    /// </summary>
    /// <returns>The method, or <see langword="null"/> if there is none.</returns>
    private FunctionSymbol? FindReplacedInSilk(NamedTypeSymbol type, FunctionSymbol own, FunctionSymbol member)
        => member.CalledThrough.DefaultIfEmpty(member)
            .OfType<MetadataMethod>()
            .Where(slot => IsReplaceableInSilk(type, slot))
            .SelectMany(slot => PairsToFit(type, own, slot))
            .Select(pair => (Running: pair.Own is MetadataMethod inherited ? FindRunningFor(type, inherited, pair.Slot) : pair.Own, pair.Slot))
            .FirstOrDefault(pair => DiffersInNull(type, pair.Running, pair.Slot))
            .Running;

    /// <summary>
    /// Gets whether <paramref name="member"/>, one of an interface, is not implemented by <paramref name="own"/>, one that
    /// <paramref name="type"/> inherits from a class of another language, because of what <see cref="FindReplacedInSilk"/> finds, or
    /// because of what the class runs for <paramref name="member"/> instead (see <see cref="DotNetFitOf"/>).
    /// </summary>
    private bool IsLeftToSilk(NamedTypeSymbol type, ValueSymbol own, ValueSymbol member)
        => IsOfOtherLanguage(own)
            && (MethodsToMatch(member, own).Any(pair => FindReplacedInSilk(type, pair.Implementation, pair.Member) is not null)
                || HasFit(type, member, DotNetFit.IsLeftToSilk));

    /// <summary>
    /// Gets whether <paramref name="type"/>, a class of a Silk library, leaves <paramref name="member"/>, one of an interface, to Silk
    /// although it extends a class of another language that has a member for it.
    /// </summary>
    private bool LeavesToSilk(MetadataTypeSymbol type, ValueSymbol member)
        => IsInterfaceOfOtherLanguage(type, member) ? IsReplacedInSilk(type, member) : MembersLike(type, member).Any(own => IsLeftToSilk(type, own, member));

    /// <summary>
    /// Gets whether <paramref name="type"/> runs a default for <paramref name="member"/>, one of an interface, although it inherits
    /// a public member like it from a class of another language (see <see cref="FindReplacedInSilk"/>).
    /// </summary>
    private bool HasDefaultBesideDotNet(NamedTypeSymbol type, ValueSymbol member)
        => ClosestOutsideSilk(type) is not null
            && FindRunningDefault(type, member) is not null
            && (IsInterfaceOfOtherLanguage(type, member) ? IsReplacedInSilk(type, member) : FindMemberLike(type, member) is null);

    /// <summary>
    /// Gets whether the closest class of <paramref name="type"/> that is not from Silk has the interface that declares
    /// <paramref name="member"/>, or a member that this overrides.
    /// </summary>
    private static bool IsInterfaceOfOtherLanguage(NamedTypeSymbol type, ValueSymbol member)
        => ClosestOutsideSilk(type) is { } dotNet && SlotsOf(member).Any(slot => dotNet.Supertypes.Types.Contains(slot.ContainingType));

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method of a class that <paramref name="type"/> is or extends, may return null where
    /// <paramref name="slot"/>, one of an interface, never does, or is an accessor that takes no null where that does. A type
    /// that cannot be asked for yet counts as the same (see <see cref="CanAskForType"/>).
    /// </summary>
    private bool DiffersInNull(NamedTypeSymbol type, FunctionSymbol own, MetadataMethod slot)
        => own is MetadataMethod dotNet ? IsAccessor(slot) && RefusesNull(own, slot) || DotNetClassOf(type)!.MayReturnNullUnlike(dotNet, slot)
            : CanAskForType(MemberWith(own)) && (IsAccessor(slot) && RefusesNull(own, slot) || MayReturnNullUnlike(own, slot));

    /// <summary>
    /// Gets whether the type of <paramref name="member"/> can be asked for here. An inferred one is not known before everything is
    /// declared, and a body from which a type is inferred may depend on it only through the members that it uses, so not through the
    /// question which members a class has.
    /// </summary>
    private bool CanAskForType(ValueSymbol member) => !IsTypeInferred(member) || _areAllDeclared && _beingInferred.Count == 0;

    /// <summary>
    /// Gets <paramref name="own"/>, a method or accessor of a class that <paramref name="type"/> is or extends, with
    /// <paramref name="slot"/>, one of an interface that it is like, or all accessors of the two properties. There is none if <paramref name="own"/> does not implement the member for another reason than null: it is
    /// not <c>public</c>, or static, or has another type, or its property lacks an accessor.
    /// </summary>
    private ImmutableArray<(FunctionSymbol Own, MetadataMethod Slot)> PairsToFit(NamedTypeSymbol type, FunctionSymbol own, MetadataMethod slot)
    {
        var slots = AccessorsWith(slot);
        ImmutableArray<(FunctionSymbol Own, MetadataMethod Slot)> pairs = MemberWith(slot) is ValueMemberSymbol property && MemberWith(own) is ValueMemberSymbol implementing
            ? [.. MethodsToMatch(property, implementing).Select(static pair => (pair.Implementation, (MetadataMethod)pair.Member))]
            : [(own, slot)];
        return pairs.Length == slots.Length
            && pairs.All(static pair => IsPublicInstanceMember(pair.Own))
            && (IsDotNet(own) ? HasTypeOf(MemberWith(own), MemberWith(slot), DotNetClassOf(type)!) : TypeOf(MemberWith(own)).DotNetType == TypeOf(MemberWith(slot)).DotNetType) ? pairs : [];
    }

    /// <summary>
    /// Gets <paramref name="slot"/>, or if it is an accessor, all those of its property.
    /// </summary>
    private static ImmutableArray<MetadataMethod> AccessorsWith(MetadataMethod slot)
        => MemberWith(slot) is ValueMemberSymbol property ? [.. MethodsOf(property).Cast<MetadataMethod>()] : [slot];

    /// <summary>
    /// Gets whether <paramref name="own"/> takes no null where <paramref name="implemented"/>, a method or accessor of an interface
    /// with as many parameters, does.
    /// </summary>
    private static bool RefusesNull(FunctionSymbol own, MetadataMethod implemented)
    {
        // No property of Silk can say that only its setter takes null, as [AllowNull] does.
        var isSetter = IsAccessor(implemented) && implemented.Parameters.Count > 0;
        return (!isSetter || implemented.DeclaringType.FindPropertyWith(implemented) is { Type: NullableTypeSymbol }) && TakesMoreNulls(implemented, own);
    }

    /// <summary>
    /// Gets whether <paramref name="own"/> may return null where <paramref name="implemented"/>, a method or accessor of an interface,
    /// never does.
    /// </summary>
    private static bool MayReturnNullUnlike(FunctionSymbol own, MetadataMethod implemented)
        => own.ReturnType is NullableTypeSymbol { IsValueType: false } && implemented.IsNeverNull;

    /// <summary>
    /// Gets what a message says about <paramref name="own"/>, which says something else about null than <paramref name="implemented"/>.
    /// </summary>
    private static string DescribeUnlike(FunctionSymbol own, MetadataMethod implemented, TypeNames names)
    {
        var name = IsAccessor(own) ? $"{names.Of(own.ContainingType!)}.{own.Name[4..]}" : SignatureWithNames(own, names);
        string[] refused = [.. own.Parameters.Zip(implemented.Parameters)
            .Where(static pair => pair.First.Type is not NullableTypeSymbol && pair.Second.Type is NullableTypeSymbol)
            .Select(static pair => $"'{pair.First.Name}'")];
        return refused is [] ? $"'{name}' may {(IsAccessor(own) ? "be" : "return")} null"
            : $"'{name}' takes no null{(IsAccessor(own) ? "" : $" for {string.Join(" and ", refused)}")}";
    }

    /// <summary>
    /// Reports each member of <paramref name="type"/> that is the first of Silk to override one with which a class of another
    /// language implements a member of its own interface, and that takes no null where that member does, or may return null where it
    /// never does: null would come through the interface (rule 4.10.3). An explicit implementation prevents that. So does an override
    /// of the member in an interface of Silk that the type has, which is either its default or missing.
    /// </summary>
    private void CheckOverridesUnlikeInterfaces(DeclaredTypeSymbol type)
    {
        foreach (var (member, reported, note) in type is ClassSymbol @class ? OverridesUnlikeInterfacesOf(@class) : [])
            ReportNotImplemented(type, [member], reported, [new DiagnosticNote(reported, note)], toList: null, implementing: []);
    }

    /// <summary>
    /// Gets whether <see cref="CheckOverridesUnlikeInterfaces"/> reports <paramref name="member"/>, one of an interface, at a base class
    /// of <paramref name="type"/>, so that the type is not reported for it again.
    /// </summary>
    private bool IsReportedForNullInBaseClass(DeclaredTypeSymbol type, ValueSymbol member)
        => BaseClassOf(type) is { } baseClass
            && (OverridesUnlikeInterfacesOf(baseClass).Exists(found => found.Member == member) || IsReportedForNullInBaseClass(baseClass, member));

    private List<(ValueSymbol Member, TextSpan Reported, string Note)> OverridesUnlikeInterfacesOf(ClassSymbol type)
    {
        if (!_overridesUnlikeInterfaces.TryGetValue(type, out var found))
            _overridesUnlikeInterfaces.Add(type, found = [.. FindOverridesUnlikeInterfaces(type)]);
        return found;
    }

    private IEnumerable<(ValueSymbol Member, TextSpan Reported, string Note)> FindOverridesUnlikeInterfaces(ClassSymbol type)
    {
        if (type is not { DotNetBaseClass: { ClosestOutsideSilk: { } settling } baseClass })
            yield break;

        HashSet<ValueSymbol> reported = [];
        foreach (var own in type.Methods.Concat<ValueSymbol>(type.Properties).Where(static own => own is MethodSymbol { IsVirtual: true } or PropertySymbol { Overridden: not null }).SelectMany(WithTypeInferred))
        {
            // No program could override the method if it cannot name the interface, and the other language broke its own promise.
            foreach (var slot in settling.Supertypes.Types.Where(supertype => supertype.IsInterface && type.CanUse(supertype)).SelectMany(SlotsOf))
            {
                var implements = own.Overridden is MetadataMethod overridden && IsOfOtherLanguage(overridden) && settling.Runs(overridden, slot);
                if (slot.Parameters.Count == own.Parameters.Count
                    && (RefusesNull(own, slot) || MayReturnNullUnlike(own, slot))
                    && (implements || IsMatchedAgain(own, slot))
                    // The default of an interface of Silk comes before a public method of the C# class, but not before an explicit one.
                    && !IsReplacedInSilk(type, settling, slot)
                    && FindNamedMember(slot.DeclaringType, slot) is { } member
                    && !MayMeanFailedMember(type, member.Name)
                    && !IsImplementedExplicitly(slot)
                    && !IsReportedForNullInBaseClass(type, member)
                    && AdviceToImplementExplicitly(type, member, "the member", ParametersOrTypeOf(member)) is { } advice
                    && reported.Add(member))
                {
                    var names = new TypeNames([type, settling, slot.DeclaringType, .. TypesIn(own), .. TypesIn(slot)]);
                    var implementing = implements ? $"'{names.Of(settling)}' implements '{names.Of(slot.DeclaringType)}' with '{member.Name}', but " : "";
                    var span = DeclaredAtOf(own is AccessorSymbol { Property: var property } ? property : own)!.Value;
                    yield return (member, span, $"{implementing}{DescribeUnlike(own, slot, names)}; {advice}");
                }
            }
        }

        // .NET takes the method of a class that lists the interface again, also if a base class implements the member explicitly.
        bool IsMatchedAgain(FunctionSymbol own, MetadataMethod slot)
            => settling.Implements(slot)
                && type.ReimplementedInterfaces.Contains(slot.DeclaringType)
                && own.Name == slot.Name
                && HasRuntimeSignatureOf(own, slot);

        static IEnumerable<FunctionSymbol> WithTypeInferred(ValueSymbol own)
        {
            _ = TypeOf(own);
            return MethodsOf(own);
        }

        bool IsImplementedExplicitly(MetadataMethod slot)
        {
            for (var current = type; current is not null; current = BaseClassOf(current))
            {
                if (current.ExplicitMembers.SelectMany(MethodsOf).Any(own => own.ExplicitlyImplemented.Contains(slot)))
                    return true;
            }

            return baseClass.LookupLevels.Types.SelectMany(static level => level).Any(declaring => declaring.Assembly.IsSilk && declaring.FindBodyOf(slot) is not null);
        }
    }

    /// <summary>
    /// Gets the parameters of <paramref name="member"/>, a method, or the type of a property, as its declaration has them.
    /// </summary>
    private static string ParametersOrTypeOf(ValueSymbol member)
        => member is FunctionSymbol method ? ParametersWithNames(method, new TypeNames(TypesIn(method))) : $": {new TypeNames([TypeOf(member)]).Of(TypeOf(member))}";

    /// <summary>
    /// Whether what a class of another language runs for a member of its interface, one that an interface of Silk overrides, fits in
    /// what it says about null (rule 4.10.3).
    /// </summary>
    private enum DotNetFit
    {
        /// <summary>It fits, or does not for another reason.</summary>
        Fits,

        /// <summary>It is a public member that does not, so a default of Silk replaces it.</summary>
        IsLeftToSilk,

        /// <summary>It is explicit, so it comes before a default, but does not fit. A class of Silk must implement the member.</summary>
        MustBeReplaced,
    }

    /// <summary>
    /// Gets how what <paramref name="dotNet"/>, a class that <paramref name="type"/> extends, runs for <paramref name="slot"/> fits. The
    /// accessors of a property go together: one that is explicit is enough for the property to come before a default.
    /// </summary>
    private DotNetFit DotNetFitOf(NamedTypeSymbol type, MetadataTypeSymbol dotNet, MetadataMethod slot)
    {
        if (!dotNet.Supertypes.Types.Contains(slot.DeclaringType) || !IsReplaceableInSilk(type, slot))
            return DotNetFit.Fits;

        var overriding = FindOverridingInSilk(type, slot)!;
        var (isExplicit, fits) = (false, true);
        foreach (var other in AccessorsWith(slot))
        {
            var run = dotNet.FindPublicRunFor(other);
            if (run is null && !dotNet.Implements(other))
                return DotNetFit.Fits;

            // What another method of C# hides runs all the same for an interface of the class.
            var closest = run is null || FindRunningFor(type, run, other) is var running && IsOfOtherLanguage(running) ? run : running;
            isExplicit |= run is null;
            fits &= !(run is not null && IsAccessor(other) && RefusesNull(run, other) && RefusesNull(closest!, other))
                // An explicit implementation that says it is never null counts as such, whatever it calls.
                && !(dotNet.FindDifferingInNull(other, overriding, isNeverNull: true) is { } differing && DiffersInNull(type, closest ?? differing, other));
        }

        return fits ? DotNetFit.Fits : isExplicit ? DotNetFit.MustBeReplaced : DotNetFit.IsLeftToSilk;
    }

    /// <summary>
    /// Gets whether what the closest class of <paramref name="type"/> that is not from Silk runs for <paramref name="member"/>, one of an
    /// interface, has the fit <paramref name="fit"/> (see <see cref="DotNetFitOf"/>).
    /// </summary>
    private bool HasFit(NamedTypeSymbol type, ValueSymbol member, DotNetFit fit)
        => ClosestOutsideSilk(type) is { IsInterface: false } dotNet && SlotsOf(member).OfType<MetadataMethod>().Any(slot => DotNetFitOf(type, dotNet, slot) == fit);

    /// <summary>
    /// Gets whether <paramref name="dotNet"/>, a class that <paramref name="type"/> extends, runs a public method for
    /// <paramref name="slot"/> that does not fit in what it says about null, in its parameters too, and that an interface of Silk
    /// overrides. The member of Silk is then left to its default or to the type (rule 4.10.3).
    /// </summary>
    private bool IsReplacedInSilk(NamedTypeSymbol type, MetadataTypeSymbol dotNet, MetadataMethod slot)
        => !IsAccessor(slot) && IsOverriddenInSilk(type, slot) && dotNet.FindPublicRunFor(slot) is { } run && RefusesNull(run, slot)
            || DotNetFitOf(type, dotNet, slot) is DotNetFit.IsLeftToSilk;

    /// <summary>
    /// Gets whether <see cref="IsReplacedInSilk(NamedTypeSymbol, MetadataTypeSymbol, MetadataMethod)"/> says so for
    /// <paramref name="member"/>, one of an interface, and the closest class that is not from Silk.
    /// </summary>
    private bool IsReplacedInSilk(NamedTypeSymbol type, ValueSymbol member)
        => ClosestOutsideSilk(type) is { IsInterface: false } dotNet && SlotsOf(member).OfType<MetadataMethod>().Any(slot => IsReplacedInSilk(type, dotNet, slot));

    /// <summary>
    /// Gets whether <paramref name="type"/> must implement <paramref name="member"/>, one of an interface, because the closest class that
    /// is not from Silk does so explicitly with one that does not fit, and no class of Silk between them replaces that.
    /// </summary>
    private bool MustReplaceDotNet(NamedTypeSymbol type, ValueSymbol member)
        => !(type is DeclaredTypeSymbol declared && MayMeanFailedMember(declared, member.Name))
            && HasFit(type, member, DotNetFit.MustBeReplaced)
            && !SlotsOf(member).OfType<MetadataMethod>().All(slot => IsImplementedInSilkAbove(type, slot));

    /// <summary>
    /// Gets whether a class of Silk that <paramref name="type"/> extends has implemented <paramref name="slot"/>, a method or accessor of
    /// an interface.
    /// </summary>
    private bool IsImplementedInSilkAbove(NamedTypeSymbol type, MetadataMethod slot)
    {
        for (var current = type is DeclaredTypeSymbol declared ? BaseClassOf(declared) : null; current is not null; current = BaseClassOf(current))
        {
            if (current.ExplicitMembers.SelectMany(MethodsOf).Any(own => own.ExplicitlyImplemented.Contains(slot))
                || current.ReimplementedInterfaces.Contains(slot.DeclaringType) && FunctionsLike(current, slot).FirstOrDefault() is { } own && !IsOfOtherLanguage(own))
            {
                return true;
            }
        }

        return DotNetClassOf(type)?.FindRunFor(slot) is [{ DeclaringType.Assembly.IsSilk: true }, ..];
    }

    /// <summary>
    /// Gets whether an interface of Silk that <paramref name="type"/> has overrides <paramref name="slot"/>, a method or accessor of a
    /// .NET one. What implements that is a member of Silk then.
    /// </summary>
    private static bool IsOverriddenInSilk(NamedTypeSymbol type, MetadataMethod slot) => FindOverridingInSilk(type, slot) is not null;

    /// <summary>
    /// Finds the first interface for which <see cref="IsOverriddenInSilk"/> says that, or returns <see langword="null"/> if there is none.
    /// </summary>
    private static NamedTypeSymbol? FindOverridingInSilk(NamedTypeSymbol type, MetadataMethod slot)
        => type.AllInterfaces.FirstOrDefault(@interface => @interface is InterfaceSymbol declared
            ? declared.Methods.Concat<ValueSymbol>(declared.Properties).Concat(declared.ExplicitMembers).SelectMany(MethodsOf).Any(own => own.CalledThrough.Contains(slot) || own.ExplicitlyImplemented.Contains(slot))
            : @interface is MetadataTypeSymbol { Assembly.IsSilk: true } dotNet && dotNet.ExplicitImplementations.Any(own => own.Overridden == slot));

    /// <summary>
    /// Gets whether an interface of Silk that <paramref name="type"/> has overrides <paramref name="slot"/>, a method or accessor of
    /// another language, and no member does so that is more specific than the slot, or than another member that it overrides too. For
    /// one like that, a single member of the type implements all of them, so the type has to do so again (rule 4.10.3).
    /// </summary>
    private bool IsReplaceableInSilk(NamedTypeSymbol type, MetadataMethod slot)
        => IsOfOtherLanguage(slot)
            && IsOverriddenInSilk(type, slot)
            && type.AllInterfaces.SelectMany(PublicMembersOf)
                .Where(CanAskForType)
                .Where(member => MethodsOf(member).Any(own => own.CalledThrough.Contains(slot)))
                .SelectMany(MethodsOf)
                .All(own => own.ReturnType == TypeSymbol.Error || !own.CalledThrough.Any(other => IsNarrower(own, other)))
            // There is no accessor to compare before the type of the property is known.
            && !(type is ClassSymbol declared
                && MemberWith(slot) is ValueMemberSymbol { Name: var name }
                && SelfAndSupertypesOf(declared).OfType<ClassSymbol>().Select(own => own.FindProperty(name)).FirstOrDefault(static own => own is not null) is { } property
                && !CanAskForType(property));

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method or accessor of an interface, has a more specific type than
    /// <paramref name="overridden"/>, one that it overrides, also because only that may be null.
    /// </summary>
    private bool IsNarrower(FunctionSymbol own, FunctionSymbol overridden)
        => CanAskForType(MemberWith(overridden))
            && (own.ReturnType.DotNetType != overridden.ReturnType.DotNetType || IsNeverNull(own) && !IsNeverNull(overridden));

    /// <summary>
    /// Finds the defaults that <paramref name="type"/> has beside a method of a class that .NET would take for an implementation of
    /// them, although a reference type is nullable in only one of the two (rule 4.9.1). A bridge keeps the default.
    /// </summary>
    private IEnumerable<(FunctionSymbol Member, FunctionSymbol Implementation)> BridgesPastMethodsLikeDefaults(
        DeclaredTypeSymbol type, Dictionary<FunctionSymbol, MethodSymbol> forwarders)
        => DefaultsLikeMethods(type).Where(static found => found.Body is not null).Select(found => (found.Slot, CalledIn((ClassSymbol)type, found.Body!, forwarders)));

    /// <summary>
    /// Reports the defaults that <see cref="BridgesPastMethodsLikeDefaults"/> would keep in <paramref name="type"/>, if no bridge
    /// can call their bodies.
    /// </summary>
    private void CheckMethodsLikeDefaults(DeclaredTypeSymbol type)
    {
        // A property has a default for each accessor.
        foreach (var (slot, method) in DefaultsLikeMethods(type)
            .Where(static found => found.Body is null)
            .Select(static found => (Slot: MemberWith(found.Slot), Method: MemberWith(found.Method)))
            .DistinctBy(static found => found.Slot))
        {
            var names = new TypeNames([type, slot.ContainingType!, method.ContainingType!]);
            var name = $"{names.Of(slot.ContainingType!)}.{slot.Name}";
            var advice = AdviceToImplementExplicitly(type, slot, "it") is { } way ? $"; {way}" : "";
            ReportUndeclarableMember(
                type,
                slot.ContainingType!,
                slot.Name,
                $".NET would then run '{names.Of(method.ContainingType!)}.{method.Name}' for '{name}', which differs in what is nullable{advice}",
                SpanOfListed(type, slot.ContainingType!));
        }
    }

    /// <summary>
    /// Finds the methods of interfaces that <paramref name="type"/> inherits with a default and that .NET would match with a method
    /// of a class, the closest one, only because it does not see that a reference type is nullable in one of the two. A base class
    /// that has the interface has been looked at itself. A struct inherits no such method, and an own one is an error.
    /// </summary>
    /// <returns>Each with the method of the class, and what a bridge calls, or <see langword="null"/> if none can.</returns>
    private IEnumerable<(FunctionSymbol Slot, FunctionSymbol Method, FunctionSymbol? Body)> DefaultsLikeMethods(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol @class)
            yield break;

        HashSet<NamedTypeSymbol> matched = [.. type.ReimplementedInterfaces];
        foreach (var (slot, @default) in DefaultsWhere(@class, slot => matched.Contains(slot.ContainingType!)))
        {
            if (FindMethodLike(slot) is { } method)
                yield return (slot, method, @default.Body);
        }

        FunctionSymbol? FindMethodLike(FunctionSymbol slot)
        {
            // What the class of C# runs for its own interface can also be hidden, or an explicit implementation that calls it.
            if (slot is MetadataMethod ofDotNet && @class.DotNetBaseClass is { } dotNet && IsReplacedInSilk(type, dotNet, ofDotNet))
                return dotNet.FindPublicRunFor(ofDotNet);

            return FunctionsLike(type, slot).FirstOrDefault(static own => own.IsVirtual) is { } own && IsAccessor(own) == IsAccessor(slot)
                && (FindReplacedInSilk(type, own, slot) is not null
                    || !IsAccessor(slot) && (DifferOnlyInNull(own, slot, type) || own is MetadataMethod inherited && FindUnlikeFor(type, inherited, slot) is not null)) ? own : null;
        }
    }
}
