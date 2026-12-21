using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Indexed access to the elements of arrays and through .NET indexers, and the values that a call
/// passes for optional .NET parameters that it leaves out.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds a subscript used as a value.
    /// </summary>
    private BoundExpression BindIndexExpression(IndexExpression syntax, BindingContext context)
    {
        var bracket = syntax.OpenBracket.Span;
        switch (ResolveSubscript(syntax, context))
        {
            case ElementTarget { Array: var array, Index: var index }:
                return new BoundElementExpression(syntax, array, index);
            case IndexerTarget indexer when CheckCanRead(bracket, indexer.Property):
                ReportUsageNotices(indexer.Property, bracket, isRead: true, isAssigned: false);
                return ReadIndexer(syntax, indexer);
            default:
                return new BoundErrorExpression(syntax);
        }
    }

    /// <summary>
    /// Reads what <paramref name="indexer"/>, which can be read, gives access to, by a call of its getter.
    /// </summary>
    private static BoundCallExpression ReadIndexer(SyntaxNode syntax, IndexerTarget indexer) => indexer.Property is { Getter.Method: { } getter } property
        ? new BoundCallExpression(syntax, getter, indexer.Arguments, receiver: indexer.Receiver) { Property = property }
        : throw new UnreachableException($"The indexer of '{indexer.Property.DeclaringType.Name}' cannot be read.");

    /// <summary>
    /// Finds what <paramref name="syntax"/> refers to: an element of an array, or an indexer of the
    /// type of the value, chosen by the arguments as an overload of a method is (rule 4.17.6).
    /// </summary>
    /// <returns>
    /// The element or indexer, or <see langword="null"/> after reporting that there is none. Whether
    /// the indexer can be read or assigned is not checked.
    /// </returns>
    private AssignmentTarget? ResolveSubscript(IndexExpression syntax, BindingContext context)
    {
        var receiver = BindExpression(syntax.Target, context);
        if (receiver.Type == TypeSymbol.Error)
            return null;

        // The type of a value that `?[` is applied to is not looked into, because it says nothing yet about null.
        if (syntax.IsSafeNavigation)
        {
            BindUnsupportedExpression(syntax);
            return null;
        }

        if (!CheckHasValue(receiver))
            return null;

        var list = ArgumentList.Of(syntax);
        if (receiver.Type is ArrayTypeSymbol array)
        {
            return BindArguments(list, SplitCandidates([[new ArraySubscript(array)]]), context) is { Arguments: [var index] }
                ? new ElementTarget(array.ElementType, receiver, index)
                : null;
        }

        var type = NamedTypeOf(receiver.Type);
        var candidates = SplitCandidates(type.Levels.Select(static level => level.SelectMany(static declaring => declaring.Indexers)));
        if (!candidates.Levels.IsEmpty)
        {
            return BindArguments(list, candidates, context) is { Function: MetadataIndexer indexer, Arguments: var arguments }
                ? new IndexerTarget(indexer, receiver, [.. arguments])
                : null;
        }

        // The indexer may be one of a base type that the references do not have.
        if (!candidates.Unusable.IsEmpty)
            ReportUnusableCandidates(list, candidates.Unusable);
        else if (type.Definition is { LookupLevels.Missing: { } missing } definition)
            ReportObstacle(list.Name, definition, MetadataIndexer.SilkName, missing);
        else
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotIndex, list.Name, receiver.Type.Name);
        return null;
    }

    /// <summary>
    /// Adds what a call of <paramref name="function"/> passes for each parameter that no argument
    /// fills, after <paramref name="arguments"/>. None of it has an effect, so its place does not matter.
    /// </summary>
    private ChosenCall AddOmittedArguments(
        ArgumentList list, MetadataFunction function, List<BoundExpression> arguments, ArgumentMapping mapping, BindingContext context)
    {
        var omitted = function.Parameters.Where(parameter => mapping.ArgumentForParameter[parameter.Ordinal] < 0).ToList();
        return new ChosenCall(
            function,
            [.. arguments, .. omitted.Select(parameter => BindOmittedArgument(list, function, parameter, mapping, context))],
            [.. mapping.ParameterForArgument, .. omitted.Select(static parameter => parameter.Ordinal)]);
    }

    /// <summary>
    /// Creates what a call passes for <paramref name="parameter"/>, which no argument fills:
    /// information about the call if the parameter asks for it, or its default value (rule 10.4.4).
    /// </summary>
    private BoundExpression BindOmittedArgument(
        ArgumentList list, MetadataFunction function, ParameterSymbol parameter, ArgumentMapping mapping, BindingContext context)
    {
        var syntax = list.Syntax;
        var type = parameter.Type;
        var value = function.ReadDefault(parameter);
        BoundExpression? callerInfo = value.CallerInfo switch
        {
            CallerInfo.LineNumber => UnsuffixedIntegerLiteral(syntax, _source.GetLineAndColumn(list.Open.Span.Start).Line),
            CallerInfo.MemberName => new BoundLiteralExpression(syntax, ConstantValue.Create(context.Function.Name)),
            CallerInfo.ArgumentExpression when FindArgument(list, function, value.ArgumentName, mapping) is { } argument
                => new BoundLiteralExpression(syntax, ConstantValue.Create(_source.GetText(WithoutParentheses(argument).Span))),
            _ => null,
        };
        if (callerInfo is not null && CanConvert(callerInfo, type))
            return BindConversion(callerInfo, type);

        if (value.ConstructorArguments is { IsEmpty: false } arguments && type is MetadataTypeSymbol created)
        {
            TypeSymbol[] types = [.. arguments.Select(static argument => TypeSymbol.FromSpecialType(argument.Type))];
            return new BoundCallExpression(
                syntax,
                created.GetRequiredMethod(MetadataMethod.ConstructorName, isStatic: false, types),
                [.. arguments.Select(argument => new BoundLiteralExpression(syntax, argument))]);
        }

        // Only a literal of the type itself or, for `Any`, of any type is one of the parameter.
        return value.Constant is { } constant && type is PrimitiveTypeSymbol { SpecialType: not (SpecialType.NInt or SpecialType.NUInt) }
            ? BindConversion(new BoundLiteralExpression(syntax, constant), type)
            : new BoundTypedConstantExpression(syntax, value.Constant, type);
    }

    /// <summary>
    /// Finds the argument that fills the parameter <paramref name="name"/>.
    /// </summary>
    /// <returns>The argument, or <see langword="null"/> if there is no such parameter or it is left out.</returns>
    private static Expression? FindArgument(ArgumentList list, MetadataFunction function, string? name, ArgumentMapping mapping)
        => function.Parameters.FirstOrDefault(parameter => parameter.Name == name) is { } parameter
            && mapping.ArgumentForParameter[parameter.Ordinal] is >= 0 and var argument
                ? list.Arguments[argument].Expression
                : null;
}
