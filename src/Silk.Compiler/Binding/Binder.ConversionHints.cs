using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// The advice of errors about values of a wrong type: how to convert one. Done literally, it gives a program that compiles. Where that is
/// not sure, there is none.
/// </summary>
internal sealed partial class Binder
{
    // An example with a longer expression would be hard to read.
    private const int MaxLengthInExample = 40;

    // The numbers that the 'var' locals of numeric types are initialized with, before these are converted.
    private readonly Dictionary<VariableSymbol, BoundExpression> _initialNumbers = [];

    /// <summary>
    /// Gets the advice for <paramref name="number"/>, which does not convert implicitly to <paramref name="target"/>, as the end of the error,
    /// or nothing for a literal that does not fit it.
    /// </summary>
    private string AdviceOnConversion(BoundExpression number, TypeSymbol target)
    {
        // The result of 'x op= e' has no place of its own that could be converted.
        if (number.Syntax is AssignmentStatement assignment)
        {
            return ExampleWithoutCompound(assignment, "", "", target) is { } example ? $"; write '{example}'" : "; convert the result explicitly";
        }

        return LiteralFits(number, target)
            ? $"; use '{AppliedTo(number.Syntax!, $"{(number.Type is NullableTypeSymbol ? "?." : "")}{NumericConversion.NameFor(target)}()")}' to convert it"
            : "";
    }

    /// <summary>
    /// Gets the advice for <paramref name="left"/> and <paramref name="right"/>, the operands of a binary operator, numbers whose types have no
    /// common one without their <c>?</c>. <paramref name="syntax"/> is the operator with them.
    /// </summary>
    private string AdviceOnOperands(SyntaxNode syntax, BoundExpression left, BoundExpression right)
    {
        if (syntax is not AssignmentStatement assignment)
            return "convert one operand explicitly";

        // The target can only be converted where it is read, which takes an '='. An integer would lose the fraction of the other operand if
        // that were converted, and the result of an operator on narrow integers is an 'Int' at least.
        var (type, other) = (left.Type, right.Type.NonNullable);
        var isLeftConverted = type.IsInteger && !other.IsInteger
            || type is { IsNarrowInteger: true, NumericKind: NumericKind.UnsignedInteger }
            || !LiteralFits(right, type);
        if (!isLeftConverted && !type.IsNarrowInteger)
            return "convert the right operand explicitly";

        // An 'Int' has room only for a narrow integer beside another 'Int'.
        var common = !other.IsInteger ? other
            : type.IsNarrowInteger && (other.IsNarrowInteger || other == TypeSymbol.Int) ? TypeSymbol.Int
            : TypeSymbol.Long;
        var conversion = $".{NumericConversion.NameFor(common)}()";
        var present = right.Type is NullableTypeSymbol ? "!!" : "";
        var example = isLeftConverted ? ExampleWithoutCompound(assignment, conversion, present, type) : ExampleWithoutCompound(assignment, "", present + conversion, type);
        return example is not null ? $"write '{example}'" : "use '=' and convert an operand and the result explicitly";
    }

    /// <summary>
    /// Gets an assignment with <c>=</c> that does what <paramref name="syntax"/>, a compound one, does, and converts the result to
    /// <paramref name="target"/>, such as <c>i = (i * 1.5).ToInt()</c>, or <see langword="null"/> if the target cannot be written twice.
    /// </summary>
    /// <param name="syntax">The assignment.</param>
    /// <param name="afterLeft">What converts the left operand, written after it, or nothing.</param>
    /// <param name="afterRight">What converts the right operand, written after it, or nothing.</param>
    /// <param name="target">The type of the target.</param>
    private string? ExampleWithoutCompound(AssignmentStatement syntax, string afterLeft, string afterRight, TypeSymbol target)
    {
        if (!CanRepeat(syntax.Target) || IsOnSeveralLines(syntax.Value)
            || syntax.Target is MemberAccessExpression { IsSafeNavigation: true } or IndexExpression { IsSafeNavigation: true })
        {
            return null;
        }

        var (assigned, value) = (TextOf(syntax.Target), TextOf(syntax.Value));
        if (!BindsAsTightAsCall(syntax.Value))
            value = $"({value})";
        var @operator = BinaryOperatorTable.ByKind[AssignmentOperatorTable.ByKind[syntax.Kind].Compound!.Value].Spelling;
        return $"{assigned} = ({assigned}{afterLeft} {@operator} {value}{afterRight}).{NumericConversion.NameFor(target)}()";
    }

    /// <summary>
    /// Gets the notes of an error about <paramref name="value"/>, which does not convert to <paramref name="target"/>: that it may be null, if
    /// it would convert otherwise, or how to convert it. <paramref name="from"/> is the name that the error has for the
    /// type of the value.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnMismatch(BoundExpression value, string from, TypeSymbol target)
    {
        var notes = NotesOnNull(value, from, target);
        return notes.IsEmpty && value.Syntax is Expression syntax && HintOnMismatch(value.Type, syntax, from, target) is { } hint ? [new(syntax.Span, hint)] : notes;
    }

    private string? HintOnMismatch(TypeSymbol type, Expression syntax, string from, TypeSymbol target)
    {
        var wanted = target.NonNullable;
        if (type is NullableTypeSymbol { UnderlyingType.IsNumeric: true } && target.IsNumeric)
        {
            var conversion = $"{NumericConversion.NameFor(target)}()";
            return $"'{from}' may be null; use '{AppliedTo(syntax, $"!!.{conversion}")}', or '{AppliedTo(syntax, $"?.{conversion}")}' with '??'";
        }

        if (wanted == TypeSymbol.String && (type.IsNumeric || type == TypeSymbol.Char || type == TypeSymbol.Bool))
            return $"use a template to convert it, as in '\"${{{ShortTextOf(syntax)}}}\"'";

        if (wanted == TypeSymbol.Char && syntax is LiteralExpression { Value: string { Length: 1 } } literal)
            return AsCharacter(literal) is { } character ? $"write {character} with single quotes" : null;

        if (type.IsNumeric && wanted is MetadataTypeSymbol { Namespace: "System", MetadataName: "Decimal" })
            return $"use '{InCode(wanted, TypeScopeAt(syntax.Span))}({ShortTextOf(syntax)})' to convert it";

        return type.NonNullable == TypeSymbol.Any && _core.IsSubtype(wanted, TypeSymbol.Any)
            ? $"use '{(BindsAsTightAsCall(syntax) ? "" : $"({ShortTextOf(syntax)}) ")}as {InCode(target, TypeScopeAt(syntax.Span))}' to convert it"
            : null;
    }

    /// <summary>
    /// Gets the character literal for <paramref name="text"/>, a string literal of one character, or <see langword="null"/> for a line break
    /// in a raw one.
    /// </summary>
    private string? AsCharacter(LiteralExpression text)
    {
        var quotes = text.Kind == LiteralKind.RawString ? 3 : 1;
        return _source.GetText(text.Span)[quotes..^quotes] switch
        {
            "\n" => null,
            // A string literal has no need to escape a "'", and a raw one no escapes.
            "'" => @"'\''",
            @"\" => @"'\\'",
            var character => $"'{character}'",
        };
    }

    /// <summary>
    /// Gets a note for each operand of an arithmetic operator that is a <c>Char</c>, how to convert it, if that makes the operator one for the
    /// types. Two that are added may be meant as a text.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnCharOperands(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right, BindingContext context)
    {
        var (isLeftChar, isRightChar) = (left.Type == TypeSymbol.Char, right.Type == TypeSymbol.Char);
        if (kind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or BinaryOperatorKind.Divide or BinaryOperatorKind.Modulo)
            || !isLeftChar && !isRightChar
            || isLeftChar && isRightChar && kind != BinaryOperatorKind.Subtract
            || OperatorTable.ApplyBinary(syntax, kind, AsNumber(left), AsNumber(right)).Expression is not { } result
            || syntax is AssignmentStatement && !IsImplicitConversion(result.Type, left.Type)
            || FindType("System", "Convert") is not { } convert
            || FindNameBeforeDot(convert, context) is not { } name)
        {
            return [];
        }

        return [.. ((BoundExpression[])[left, right])
            .Where(static operand => operand.Type == TypeSymbol.Char)
            .Select(operand => new DiagnosticNote(
                operand.Syntax!.Span,
                $"a 'Char' is no number; use '{TokenSpelling.InCode(name)}.ToInt32({ShortTextOf((Expression)operand.Syntax)})'"))];

        static BoundExpression AsNumber(BoundExpression operand)
            => operand.Type == TypeSymbol.Char ? new BoundConversionExpression(operand, TypeSymbol.Int) : operand;
    }

    /// <summary>
    /// Gets the notes for the operands of a binary operator that would have no common type if neither could be null: both mistakes. The target
    /// of a compound assignment that may be null has a note of its own, which does not go with this one.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNullAndConversion(
        SyntaxNode syntax, BinaryOperatorKind kind, Text.TextSpan operatorSpan, (BoundExpression Value, string Type) left, (BoundExpression Value, string Type) right)
    {
        if (syntax is AssignmentStatement && left.Value.Type is NullableTypeSymbol
            || OperatorTable.ApplyBinary(syntax, kind, OperatorTable.WithoutNull(left.Value), OperatorTable.WithoutNull(right.Value)).WhyNoCommonType is not { } why)
        {
            return [];
        }

        // It would be an error without null too.
        return [.. NotesOnNull(left, right).Select(static note => note with { IsAboutNull = false }), new(operatorSpan, $"{why}; {AdviceOnOperands(syntax, left.Value, right.Value)}")];
    }

    /// <summary>
    /// Gets the note for a test of <paramref name="value"/> for <paramref name="tested"/>, which it can never be, if both are numbers.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNumberTest(BoundExpression value, TypeSymbol tested)
        => value.Type.NonNullable.IsNumeric && tested.NonNullable.IsNumeric && value.Syntax is Expression syntax && LiteralFits(value, tested.NonNullable)
            ? [new(syntax.Span, $"use '{AppliedTo(syntax, $"{(value.Type is NullableTypeSymbol ? "?." : "")}{NumericConversion.NameFor(tested.NonNullable)}()")}' to convert it instead of testing it")]
            : [];

    /// <summary>
    /// Gets the note for <paramref name="variable"/>, which is passed for <paramref name="parameter"/>, a <c>ref</c> or <c>out</c> one of
    /// another type: to declare it with that. There is one only for a local number whose reads and initial value stay valid then. A division
    /// of integers is not one of floating-point numbers, so they do not mix. Other assignments, and other calls that take the variable, are
    /// not checked.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnReferenceType(BoundExpression variable, TypeSymbol parameter)
        => variable is BoundVariableExpression { Variable: { IsLoopVariable: false, Type.IsNumeric: true } local }
            && parameter.NumericKind == local.Type.NumericKind
            && IsImplicitConversion(parameter, local.Type)
            && (!local.HasInitializer || _initialNumbers.TryGetValue(local, out var initial) && CanConvert(initial, parameter))
                ? [new(variable.Syntax!.Span, $"declare '{local.Name}' as '{InCode(parameter, TypeScopeAt(variable.Syntax.Span))}'")]
                : [];

    /// <summary>
    /// Gets <paramref name="postfix"/>, a member or an operator that is written after <paramref name="value"/>, with the value before it only
    /// if that needs parentheses then.
    /// </summary>
    private string AppliedTo(SyntaxNode value, string postfix)
        => value is not Expression expression || BindsAsTightAsCall(expression) ? postfix : $"({ShortTextOf(expression)}){(postfix[0] is '?' or '!' ? "" : ".")}{postfix}";

    /// <summary>
    /// Gets the text of <paramref name="expression"/> without the parentheses around it, or <c>...</c> if it is too long for an example.
    /// </summary>
    private string ShortTextOf(Expression expression)
    {
        expression = WithoutParentheses(expression);
        return IsOnSeveralLines(expression) || TextOf(expression) is not { Length: <= MaxLengthInExample } text ? "..." : text;
    }

    /// <summary>
    /// Gets whether a member can be written after <paramref name="expression"/> without parentheses. An operation that has them is one that
    /// needs them.
    /// </summary>
    private static bool BindsAsTightAsCall(Expression expression)
        => expression is LiteralExpression or InterpolatedStringExpression or IdentifierExpression or SelfExpression or MemberExpression
            or IndexExpression or CallExpression or ParenthesizedExpression or UnaryExpression { Kind: UnaryOperatorKind.NotNull };

    /// <summary>
    /// Gets whether an example can have <paramref name="target"/>, that of an assignment, twice: it is on one line and has no effect.
    /// </summary>
    private bool CanRepeat(Expression target)
        => !IsOnSeveralLines(target) && !Contains(target, static part => part is CallExpression || part is UnaryExpression unary && IsIncrement(unary));
}
