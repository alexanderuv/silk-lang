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
    /// <paramref name="target"/> is needed: that the value may be null, if it would convert otherwise.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNull(BoundExpression value, string type, TypeSymbol target)
        => value.Type is NullableTypeSymbol { UnderlyingType: var underlying } && IsImplicitConversion(underlying, target) ? NotesOnNull((value, type)) : [];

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
                notes.Add(NoteOnNull(value.Syntax!, type));
        }

        return [.. notes];
    }

    private static DiagnosticNote NoteOnNull(SyntaxNode value, string type)
        => new(value.Span, $"'{type}' may be null; use '??', '!!' or check for null first");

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
        if (operand.Type == TypeSymbol.Error || !CheckHasOwnType(operand) || !CheckNullOperator(operand.Type, IsPlatformValue(operand), "!!", SpanOf(syntax.OperatorTokens)))
            return new BoundErrorExpression(syntax);

        return operand is BoundCastExpression { Kind: CastKind.Known, Type: not NullableTypeSymbol, Operand: var read } ? new BoundCastExpression(syntax, read, operand.Type)
            : IsCertainlyNotNull(operand) ? operand
            : new BoundNotNullExpression(syntax, AsNullable(operand));
    }

    /// <summary>
    /// Warns at <paramref name="span"/> that <paramref name="operator"/>, one of those for null, is not needed for a value of
    /// <paramref name="type"/> if that is never null (rule 7.11.1), or reports that it is not supported yet for a platform value.
    /// </summary>
    /// <returns>Whether the operator can be applied.</returns>
    private bool CheckNullOperator(TypeSymbol type, bool isPlatformValue, string @operator, TextSpan span)
    {
        if (type is NullableTypeSymbol)
            return true;

        if (isPlatformValue && !type.IsValueType)
        {
            ReportUnsupported(span, $"'{@operator}' on a value from .NET without nullability annotations");
            return false;
        }

        _diagnostics.Report(DiagnosticDescriptors.Binder.UnneededNullOperator, span, @operator, type.Name);
        return true;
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
    /// Returns <paramref name="value"/>, which <paramref name="syntax"/> compares with <c>null</c>, as one of a nullable type,
    /// and warns that the result is always the same if it has none (rule 7.11.1). A value that the operator cannot compare, or
    /// that has an error, is left as it is.
    /// </summary>
    private BoundExpression ComparedWithNull(BinaryExpression syntax, BoundExpression value)
    {
        var kind = syntax.Operator.Kind;
        if (!value.Type.HasValue || value.Type is NullableTypeSymbol || !value.Type.IsValueType && IsPlatformValue(value)
            || OperatorTable.IsReferenceEquality(kind) && !OperatorTable.HasReferenceEquality(value.Type))
        {
            return value;
        }

        var result = kind is BinaryOperatorKind.Equals or BinaryOperatorKind.ReferenceEquals ? "false" : "true";
        _diagnostics.Report(DiagnosticDescriptors.Binder.NullComparisonAlwaysSame, syntax.Span, result, value.Type.Name);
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

        _diagnostics.Report(DiagnosticDescriptors.Binder.MemberOfNullable, name, member, receiver.Type.Name);
        return false;
    }

    /// <summary>
    /// Reports <paramref name="value"/> as not yet supported if it may be null and something of type
    /// <paramref name="target"/> that a .NET member without annotations declares may take it: there are no platform types yet.
    /// </summary>
    private bool ReportNullForDotNet(BoundExpression value, TypeSymbol target)
    {
        if (!MayTakeAsNullable(target, value.Type))
            return false;

        ReportNullForDotNet(value.Syntax!);
        return true;
    }

    /// <summary>
    /// Does the same for the first of <paramref name="arguments"/> that a parameter without annotations of one of
    /// <paramref name="candidates"/> may take.
    /// </summary>
    private bool ReportNullForDotNet(List<BoundExpression> arguments, Candidates candidates)
    {
        var parameters = candidates.Levels.SelectMany(static level => level).SelectMany(static function => function.Parameters).Where(static parameter => parameter.Nullability == ValueNullability.Unannotated);
        if (arguments.Find(argument => parameters.Any(parameter => MayTakeAsNullable(parameter.Type, argument.Type))) is not { } value)
            return false;

        ReportNullForDotNet(value.Syntax!);
        return true;
    }

    /// <summary>
    /// Gets whether a value of type <paramref name="type"/>, which may be null, would convert to <paramref name="target"/>, a type without
    /// <c>?</c>, if that had one.
    /// </summary>
    private bool MayTakeAsNullable(TypeSymbol target, TypeSymbol type)
        => type is NullableTypeSymbol { UnderlyingType: var underlying }
            && target is { IsValueType: false } and not NullableTypeSymbol
            && IsImplicitConversion(underlying, target);

    private void ReportNullForDotNet(SyntaxNode value) => ReportUnsupported(value.Span, "Giving a .NET member a value that may be null");

    /// <summary>
    /// Checks that a binary operator may be applied to its operands as far as null is concerned, or reports that it is not
    /// supported yet for a value that may be null, or that nothing gives <c>null</c> a type. Most operators take no nullable
    /// operand (rule 5.5.3.2), which is left to the operator table.
    /// </summary>
    private bool CheckNullableOperands(SyntaxNode syntax, BinaryOperatorKind kind, TextSpan operatorSpan, BoundExpression left, BoundExpression right)
    {
        if (left.Type is not NullableTypeSymbol && right.Type is not NullableTypeSymbol)
            return true;

        if (syntax is WhenCondition)
        {
            ReportUnsupported(operatorSpan, "A 'when' condition with a value that may be null");
            return false;
        }

        if (IsEquality(kind))
            return CheckComparedWithNull(kind, operatorSpan, left, right);

        return kind == BinaryOperatorKind.Add && left.Type == TypeSymbol.String ? CheckHasValue(right) : CheckHasOwnType(left) && CheckHasOwnType(right);
    }

    /// <summary>
    /// Checks that an equality with the literal <c>null</c> has a value that may be null as its other operand, or reports that
    /// it is not supported yet for a platform value, or that <c>null</c> has no type next to another <c>null</c>. A type
    /// that <c>===</c> is not defined for is left to the operator table.
    /// </summary>
    private bool CheckComparedWithNull(BinaryOperatorKind kind, TextSpan operatorSpan, BoundExpression left, BoundExpression right)
    {
        if (left.Type != TypeSymbol.Null && right.Type != TypeSymbol.Null)
            return true;

        var other = left.Type == TypeSymbol.Null ? right.Type : left.Type;
        if (other == TypeSymbol.Null)
            return CheckHasOwnType(left);

        if (other is NullableTypeSymbol || (OperatorTable.IsReferenceEquality(kind) && !OperatorTable.HasReferenceEquality(other)))
            return true;

        ReportUnsupported(operatorSpan, "Comparing 'null' with a value from .NET without nullability annotations");
        return false;
    }

    /// <summary>
    /// Gets whether rule 4.9.1 allows a member of type <paramref name="actual"/> to override one of the nullable type
    /// <paramref name="expected"/>, although their types differ. That is not yet supported.
    /// </summary>
    private bool IsSubtypeOfNullable(TypeSymbol actual, TypeSymbol expected)
        => expected is NullableTypeSymbol && actual != expected && actual is { HasValue: true, IsValueType: false } && IsImplicitConversion(actual, expected);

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
    /// Gets whether one of two inherited members has a type that only <see cref="IsSubtypeOfNullable">differs from the
    /// nullable one</see> of the other, so that one member could be both.
    /// </summary>
    private bool DifferByNull(ValueSymbol first, ValueSymbol second)
        => !HasSetter(first) && !HasSetter(second)
            && (IsSubtypeOfNullable(TypeOf(first), TypeOf(second)) || IsSubtypeOfNullable(TypeOf(second), TypeOf(first)));

    /// <summary>
    /// Reports a method that <paramref name="type"/> declares or inherits if .NET would take it for the implementation of an
    /// interface method with a body, although a parameter of only one of the two is nullable, so that in Silk the body stays
    /// (rule 4.9.1). Keeping it is not yet supported.
    /// </summary>
    private void CheckMethodsLikeDefaults(DeclaredTypeSymbol type)
    {
        if (FindMethodLikeDefault(type) is not var (method, body))
            return;

        // It has been reported for the base class.
        for (var @base = BaseOf(type); @base is not null; @base = BaseOf(@base))
        {
            if (FindMethodLikeDefault(@base)?.Default == body)
                return;
        }

        var isOwn = type.Methods.Contains(method);
        ReportUnsupported(isOwn ? DeclarationOf((MethodSymbol)method).Name.Span : type.Declaration.Name.Span, "A method that differs from an interface method with a body only in what is nullable");

        static DeclaredTypeSymbol? BaseOf(DeclaredTypeSymbol type) => (type as ClassSymbol)?.BaseType as ClassSymbol;
    }

    /// <summary>
    /// Finds the method that <see cref="CheckMethodsLikeDefaults"/> reports for <paramref name="type"/>, and the interface
    /// method whose body it would replace.
    /// </summary>
    private (FunctionSymbol Method, FunctionSymbol Default)? FindMethodLikeDefault(DeclaredTypeSymbol type)
    {
        var implemented = type.Methods.Concat(type.ExplicitMethods).SelectMany(static method => method.Implemented).ToHashSet();
        foreach (var body in type.ReimplementedInterfaces.SelectMany(MethodsIn))
        {
            if (body.IsAbstract && !(body is MetadataMethod && FindSettlingInterface(type, body) is not null) || implemented.Contains(body))
                continue;

            // The closest one counts, and an override of nothing has been reported.
            var closest = type.Methods.Where(method => method.Name == body.Name && !(method is { IsOverride: true, Overridden: null, Implemented: [] }))
                .Concat(InheritedMethodsOf(type, body.Name))
                .FirstOrDefault(method => method is { IsVirtual: true, Visibility: Visibility.Public }
                    && HaveSameDotNetParameters(method, body, (type as ClassSymbol)?.DotNetBaseClass)
                    && !(IsTypeKnown(method) && IsTypeKnown(body) && TypeOf(method).DotNetType != TypeOf(body).DotNetType));

            // One that takes null can run for a .NET method that says that it does not, or says nothing.
            if (closest is not null
                && (body is MetadataMethod ? closest is not MetadataMethod && TakesMoreNulls(body, closest) : !HaveSameParameters(closest, body, (type as ClassSymbol)?.DotNetBaseClass)))
            {
                return (closest, body);
            }
        }

        return null;

        static IEnumerable<FunctionSymbol> MethodsIn(NamedTypeSymbol type) => type switch
        {
            InterfaceSymbol declared => declared.Methods,
            MetadataTypeSymbol dotNet => dotNet.Methods.Where(static method => method is { IsStatic: false, Obstacle: null }),
            _ => [],
        };
    }
}
