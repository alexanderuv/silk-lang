using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>for</c> loops over integer ranges.
/// </summary>
public sealed class BinderForTests
{
    private static BoundForRangeStatement BindFor(string loop, string declarations = "")
        => Assert.IsType<BoundForRangeStatement>(BindMainBody($"{declarations}\n{loop}")[^1]);

    [Fact]
    public void InclusiveRange_BindsBoundsAndAnImmutableLoopVariable()
    {
        var loop = BindFor("for i in 1...5 { Print(i) }");

        Assert.True(loop.IsInclusive);
        Assert.Equal("i", loop.Variable.Name);
        Assert.Equal(TypeSymbol.Int, loop.Variable.Type);
        Assert.False(loop.Variable.IsMutable);
        Assert.True(loop.Variable.IsLoopVariable);
        Assert.Equal(TypeSymbol.Int, loop.Lower.Type);
        Assert.Equal(TypeSymbol.Int, loop.Upper.Type);
    }

    [Fact]
    public void ExclusiveRange_IsNotInclusive()
    {
        Assert.False(BindFor("for i in 0..<3 { }").IsInclusive);
    }

    [Fact]
    public void ParenthesizedRange_IsAccepted()
    {
        Assert.True(BindFor("for i in (1...3) { }").IsInclusive);
    }

    [Fact]
    public void ElementType_WidensAcrossTheBounds()
    {
        var loop = BindFor("for i in a...b { }", "let a = 1\nlet b = 10L");
        Assert.Equal(TypeSymbol.Long, loop.Variable.Type);
        Assert.IsType<BoundConversionExpression>(loop.Lower);
    }

    [Fact]
    public void LiteralBound_AdaptsToTheOtherBound()
    {
        var loop = BindFor("for i in 0...n { }", "let n: UInt8 = 9");
        Assert.Equal(TypeSymbol.UInt8, loop.Variable.Type);
    }

    [Theory]
    [InlineData("70000...s")]
    [InlineData("s...70000")]
    [InlineData("70000..<s")]
    public void LiteralBoundTheOtherCannotHold_WidensTheOtherBound(string range)
    {
        // 70000 does not fit Int16, so the bounds unify as Int, whichever side it is on.
        var loop = BindFor($"for i in {range} {{ }}", "let s: Int16 = 1");
        Assert.Equal(TypeSymbol.Int, loop.Variable.Type);
        Assert.Equal(TypeSymbol.Int, loop.Lower.Type);
        Assert.Equal(TypeSymbol.Int, loop.Upper.Type);
    }

    [Theory]
    [InlineData("(if c { 0 } else { 1 })...s")]
    [InlineData("s...(if c { 0 } else { 1 })")]
    [InlineData("(c ? 0 : 1)...s")]
    public void ConditionalOfLiterals_AdaptsToTheOtherBound(string range)
    {
        var loop = BindFor($"for i in {range} {{ }}", "let c = true\nlet s: Int16 = 1");
        Assert.Equal(TypeSymbol.Int16, loop.Variable.Type);
    }

    [Fact]
    public void WhenBound_AdaptsToTheOtherBound()
    {
        var loop = BindFor("for i in s...(when { c -> 2; else -> 3 }) { }", "let c = true\nlet s: Int16 = 1");
        Assert.Equal(TypeSymbol.Int16, loop.Variable.Type);
    }

    [Fact]
    public void Annotation_IsTheExpectedTypeOfAConditionalBound()
    {
        var loop = BindFor("for i: Long in (if c { a } else { b })...5 { }", "let c = true\nlet a: Int16 = 1\nlet b: Int32 = 2");
        Assert.Equal(TypeSymbol.Long, Assert.IsType<BoundIfExpression>(loop.Lower).Type);
    }

    [Fact]
    public void NonIntegerAnnotation_OfAConditionalBound_IsTheOnlyError()
    {
        // The bounds are not bound against a non-integer annotation, so they report nothing.
        var d = AssertSingleError("""
            func Main() {
                let c = true
                for i: String in (if c { 0 } else { 1 })...3 { }
            }
            """, DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, 3, 12);
        Assert.Equal("The bounds of a range must be integers, not 'String'", d.Message);
    }

    [Fact]
    public void Annotation_SetsTheElementType()
    {
        var loop = BindFor("for i: Long in 1...3 { }");
        Assert.Equal(TypeSymbol.Long, loop.Variable.Type);
        Assert.Equal(TypeSymbol.Long, loop.Lower.Type);
    }

    [Theory]
    [InlineData("let")]
    [InlineData("var")]
    public void KeywordOnTheLoopVariable_IsAnError(string keyword)
    {
        var d = AssertSingleError($$"""
            func Main() {
                for {{keyword}} i in 1...3 { }
            }
            """, DiagnosticDescriptors.Binder.LoopVariableKeyword, 2, 9);
        Assert.Equal($"'{keyword}' is not allowed on a loop variable; loop variables are always immutable", d.Message);
    }

    [Fact]
    public void AssigningTheLoopVariable_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                for i in 1...3 {
                    i = 5
                }
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLoopVariable, 3, 9);
        Assert.Equal("Cannot assign to loop variable 'i'; loop variables are immutable", d.Message);
    }

    [Fact]
    public void IncrementingTheLoopVariable_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                for i in 1...3 {
                    i++
                }
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLoopVariable, 3, 9);
    }

    [Fact]
    public void LoopVariable_IsNotVisibleAfterTheLoop()
    {
        AssertSingleError("""
            func Main() {
                for i in 1...3 { }
                Print(i)
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 3, 11);
    }

    [Fact]
    public void LoopVariable_IsNotVisibleInItsBounds()
    {
        AssertSingleError("""
            func Main() {
                for i in 1...i { }
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 18);
    }

    [Fact]
    public void BodyMayShadowTheLoopVariable()
    {
        AssertNoDiagnostics("""
            func Main() {
                for i in 1...3 {
                    let i = "inner"
                    Print(i)
                }
            }
            """);
    }

    [Theory]
    [InlineData("for x in 1.0...2.0 { }", "Double", 2, 14)]
    [InlineData("for x in 'a'...'z' { }", "Char", 2, 14)]
    [InlineData("for x in 1...\"s\" { }", "String", 2, 18)]
    public void NonIntegerBounds_AreAnError(string loop, string type, int line, int column)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{loop}}
            }
            """, DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, line, column);
        Assert.Equal($"The bounds of a range must be integers, not '{type}'", d.Message);
    }

    [Fact]
    public void NonIntegerAnnotation_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                for x: Double in 1...2 { }
            }
            """, DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, 2, 12);
    }

    [Fact]
    public void SignedAndUnsignedBounds_AreIncompatible()
    {
        var d = AssertSingleError("""
            func Main() {
                let a = 1
                let b: UInt32 = 5
                for x in a...b { }
            }
            """, DiagnosticDescriptors.Binder.IncompatibleRangeBounds, 4, 14);
        Assert.Equal("The bounds of a range have incompatible types 'Int' and 'UInt32'", d.Message);
    }

    [Fact]
    public void RangeInValuePosition_IsNotYetSupported()
    {
        var d = AssertSingleError("""
            func Main() {
                let r = 1...5
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 13);
        Assert.Equal("A range used as a value is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void DestructuringFor_IsNotYetSupported()
    {
        var d = AssertSingleError("""
            func Main() {
                for (a, b) in 1...5 { }
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 9);
        Assert.Equal("Destructuring in a 'for' loop is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void NonRangeIterable_IsNotYetSupported()
    {
        var d = AssertSingleError("""
            func Main() {
                let s = "abc"
                for c in s { }
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 3, 14);
        Assert.Equal("A 'for' loop over anything but a range is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void AssignmentOnlyInsideForBody_IsNotDefinite()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                for i in 1...3 { x = i }
                Print(x)
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void DeferredLetAssignedInForBody_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                for i in 1...3 { x = i }
            }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 3, 22);
    }

    [Fact]
    public void ForLoop_CanCompleteSoANonUnitFunctionStillNeedsAReturn()
    {
        AssertSingleError("""
            func F(): Int {
                for i in 1...3 { return i }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }
}
