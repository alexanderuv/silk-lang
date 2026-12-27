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
    /// Binds <c>T?</c>.
    /// </summary>
    private TypeSymbol BindNullableType(NullableTypeSyntax syntax, Scope scope)
    {
        var type = BindElementType(syntax, scope);
        return type == TypeSymbol.Error ? type : new NullableTypeSymbol(type);
    }

    /// <summary>
    /// Binds the <c>T</c> of <c>T?</c>, or reports that it cannot be made nullable, as <c>Unit</c> and <c>Nothing</c> (rule 3.7.1).
    /// </summary>
    private TypeSymbol BindElementType(NullableTypeSyntax syntax, Scope scope)
    {
        var element = syntax.ElementType;
        if (NamesOf(element) is not { } names)
            return BindType(element, scope);

        var types = FindNamedTypes(element, names, scope);
        if (types is not [.., { Type: var named }] || named != TypeSymbol.Unit && named != TypeSymbol.Nothing)
            return UseNamedType(element, names, types);

        _diagnostics.Report(DiagnosticDescriptors.Binder.TypeCannotBeNullable, syntax.Span, named.Name);
        return TypeSymbol.Error;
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
    {
        return OperatorTable.ApplyBinary(syntax, kind, WithoutNull(left), WithoutNull(right)).Expression is not null;

        BoundExpression WithoutNull(BoundExpression operand)
            => operand.Type is NullableTypeSymbol { UnderlyingType: var underlying } ? new BoundCastExpression(syntax, operand, underlying) : operand;
    }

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
    /// Checks that <paramref name="value"/> has a text form (section 3.8), which <c>Print</c>, templates and <c>+</c> use. That
    /// of a value that may be null is not yet supported.
    /// </summary>
    private bool CheckHasText(BoundExpression value)
    {
        if (value.Type is not NullableTypeSymbol)
            return CheckHasValue(value);

        ReportUnsupported(value.Syntax!.Span, "The text of a value that may be null");
        return false;
    }

    /// <summary>
    /// Reports <paramref name="value"/> as not yet supported if it may be null and something of type
    /// <paramref name="target"/> that .NET declares may take it: what the .NET annotations say about null is not read yet.
    /// </summary>
    private bool ReportNullForDotNet(BoundExpression value, TypeSymbol target)
    {
        if (!MayTakeAsNullable(target, value.Type))
            return false;

        ReportNullForDotNet(value.Syntax!);
        return true;
    }

    /// <summary>
    /// Does the same for the first of <paramref name="arguments"/> that a .NET method among <paramref name="candidates"/> may take.
    /// </summary>
    private bool ReportNullForDotNet(List<BoundExpression> arguments, Candidates candidates)
    {
        var parameters = candidates.Levels.SelectMany(static level => level).OfType<MetadataFunction>().SelectMany(static function => function.Parameters);
        if (arguments.Find(argument => parameters.Any(parameter => MayTakeAsNullable(parameter.Type, argument.Type))) is not { } value)
            return false;

        ReportNullForDotNet(value.Syntax!);
        return true;
    }

    /// <summary>
    /// Does the same for <paramref name="value"/>, a <c>null</c> that <paramref name="argument"/> at <paramref name="index"/> passes to
    /// <paramref name="chosen"/>, if another .NET method among <paramref name="candidates"/> may take it, so that the call may be ambiguous.
    /// </summary>
    private bool ReportNullForOtherOverload(BoundExpression value, Argument argument, int index, FunctionSymbol chosen, Candidates candidates)
    {
        if (value.Type != TypeSymbol.Null
            || !candidates.Levels.Any(level => level.OfType<MetadataFunction>().Any(other => other != chosen && ParameterOf(other) is { } parameter && MayTakeAsNullable(parameter.Type, value.Type))))
        {
            return false;
        }

        ReportNullForDotNet(value.Syntax!);
        return true;

        ParameterSymbol? ParameterOf(MetadataFunction function)
            => argument.Name is null ? function.Parameters.ElementAtOrDefault(index) : function.Parameters.FirstOrDefault(parameter => parameter.Name == argument.Name?.Value as string);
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
    private bool CheckNullableOperands(BinaryOperatorKind kind, TextSpan operatorSpan, string spelling, BoundExpression left, BoundExpression right)
    {
        if (left.Type is not NullableTypeSymbol && right.Type is not NullableTypeSymbol)
            return true;

        if (IsEquality(kind) || kind == BinaryOperatorKind.NullCoalescing)
        {
            ReportUnsupported(operatorSpan, $"'{spelling}' on a value that may be null");
            return false;
        }

        return kind == BinaryOperatorKind.Add && left.Type == TypeSymbol.String ? CheckHasText(right) : CheckHasOwnType(left) && CheckHasOwnType(right);
    }

    /// <summary>
    /// Gets whether rule 4.9.1 allows a member of type <paramref name="actual"/> to override one of the nullable type
    /// <paramref name="expected"/>, although their types differ. That is not yet supported.
    /// </summary>
    private bool IsSubtypeOfNullable(TypeSymbol actual, TypeSymbol expected)
        => expected is NullableTypeSymbol && actual != expected && actual is { HasValue: true, IsValueType: false } && IsImplicitConversion(actual, expected);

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
    private (FunctionSymbol Method, MethodSymbol Default)? FindMethodLikeDefault(DeclaredTypeSymbol type)
    {
        var implemented = type.Methods.Concat(type.ExplicitMethods).SelectMany(static method => method.Implemented).ToHashSet();
        foreach (var body in type.ReimplementedInterfaces.OfType<InterfaceSymbol>().SelectMany(static declaring => declaring.Methods))
        {
            if (body.IsAbstract || implemented.Contains(body))
                continue;

            // The closest one counts, and an override of nothing has been reported.
            var closest = type.Methods.Where(method => method.Name == body.Name && !(method is { IsOverride: true, Overridden: null, Implemented: [] }))
                .Concat(InheritedMethodsOf(type, body.Name))
                .FirstOrDefault(method => method is { IsVirtual: true, Visibility: Visibility.Public }
                    && HaveSameDotNetParameters(method, body, (type as ClassSymbol)?.DotNetBaseClass)
                    && !(IsTypeKnown(method) && IsTypeKnown(body) && TypeOf(method).DotNetType != TypeOf(body).DotNetType));
            if (closest is not null && !HaveSameParameters(closest, body, (type as ClassSymbol)?.DotNetBaseClass))
                return (closest, body);
        }

        return null;
    }
}
