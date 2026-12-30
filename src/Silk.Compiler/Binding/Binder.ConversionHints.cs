using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using static Silk.Compiler.Binding.WrittenNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// The advice of errors about values of a wrong type: how to convert one. Where no conversion helps, there is none.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets the advice for <paramref name="number"/>, which does not convert implicitly to <paramref name="target"/>, as the end of the error,
    /// or nothing for a literal that does not fit it. The result of <c>x op= e</c> has no place of its own that could be converted.
    /// </summary>
    private static string AdviceOnConversion(BoundExpression number, TypeSymbol target)
        => number.Syntax is AssignmentStatement ? "; use '=' and convert the result explicitly"
            : !LiteralFits(number, target) ? ""
            : $"; {HowToConvert(number, target)} to convert it";

    /// <summary>
    /// Gets how to convert <paramref name="number"/> to <paramref name="target"/>. If it may be null, <paramref name="access"/> says what
    /// null gives. In <c>i * d.ToInt()</c> and <c>-d.ToInt()</c>, only <c>d</c> would be converted.
    /// </summary>
    private static string HowToConvert(BoundExpression number, TypeSymbol target, string access = "?.")
    {
        var call = $"'{(number.Type is NullableTypeSymbol ? access : "")}{NumericConversion.NameFor(target)}()'";
        return number.Syntax is BinaryExpression
            or UnaryExpression { Kind: not (UnaryOperatorKind.NotNull or UnaryOperatorKind.PostfixIncrement or UnaryOperatorKind.PostfixDecrement) }
                ? $"put it in parentheses and use {call}" : $"use {call}";
    }

    /// <summary>
    /// Gets the advice for the operands of a binary operator that have no common type. Those of <c>x op= e</c> can be converted only after <c>=</c>.
    /// </summary>
    private static string AdviceOnOperands(SyntaxNode @operator)
        => @operator is AssignmentStatement ? "use '=' and convert one operand explicitly" : "convert one operand explicitly";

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
            return $"'{from}' may be null; use '!!.{conversion}', or '?.{conversion}' with '??'";
        }

        if (wanted == TypeSymbol.String && (type.IsNumeric || type == TypeSymbol.Char || type == TypeSymbol.Bool))
            return "use a template to convert it";

        if (wanted == TypeSymbol.Char && syntax is LiteralExpression { Value: string { Length: 1 } } literal)
            return AsCharacter(literal) is { } character ? $"write {character} with single quotes" : null;

        if (type.IsNumeric && wanted is MetadataTypeSymbol { Namespace: "System", MetadataName: "Decimal" })
            return $"use '{InCode(_types, wanted, _types.TypeScopeAt(syntax.Span))}(...)' to convert it";

        return type.NonNullable == TypeSymbol.Any && _core.IsSubtype(wanted, TypeSymbol.Any)
            ? $"use 'as {InCode(_types, target, _types.TypeScopeAt(syntax.Span))}' to convert it"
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
            || _types.FindType("System", "Convert") is not { } convert
            || FindNameBeforeDot(convert, context) is not { } name)
        {
            return [];
        }

        return [.. ((BoundExpression[])[left, right])
            .Where(static operand => operand.Type == TypeSymbol.Char)
            .Select(operand => new DiagnosticNote(operand.Syntax!.Span, $"a 'Char' is no number; use '{TokenSpelling.InCode(name)}.ToInt32'"))];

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
        return [.. NotesOnNull(PrecedenceIn(syntax, kind), left, right).Select(static note => note with { IsAboutNull = false }), new(operatorSpan, $"{why}; {AdviceOnOperands(syntax)}")];
    }

    /// <summary>
    /// Gets the note for a test of <paramref name="value"/> for <paramref name="tested"/>, which it can never be, if both are numbers.
    /// </summary>
    private ImmutableArray<DiagnosticNote> NotesOnNumberTest(BoundExpression value, TypeSymbol tested)
        => value.Type.NonNullable.IsNumeric && tested.NonNullable.IsNumeric && value.Syntax is Expression syntax && LiteralFits(value, tested.NonNullable)
            ? [new(syntax.Span, $"{HowToConvert(value, tested.NonNullable)} to convert it instead of testing it")]
            : [];
}
