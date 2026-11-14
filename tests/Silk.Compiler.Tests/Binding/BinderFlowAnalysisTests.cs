using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Flow analysis: the <c>Nothing</c> type, reachability (missing returns and
/// unreachable code), definite assignment, and single assignment of <c>let</c>.
/// </summary>
public sealed class BinderFlowAnalysisTests
{
    // ---- Nothing ----

    [Fact]
    public void Nothing_ConvertsImplicitlyToEveryType()
    {
        Assert.Equal("Nothing", TypeSymbol.Nothing.Name);
        foreach (var type in TypeSymbol.BuiltInTypes)
            Assert.True(Conversions.IsImplicit(TypeSymbol.Nothing, type), type.Name);
        Assert.False(Conversions.IsImplicit(TypeSymbol.Int, TypeSymbol.Nothing));
    }

    [Fact]
    public void Return_HasTypeNothing()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(BindMainBody("return")));
        var ret = Assert.IsType<BoundReturnExpression>(statement.Expression);
        Assert.Equal(TypeSymbol.Nothing, ret.Type);
        Assert.Null(ret.Value);
    }

    [Fact]
    public void NothingUsedAsAValue_IsNamedInTheDiagnostic()
    {
        var d = AssertSingleError("""
            func Main() {
                Print(return)
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 11);
        Assert.Equal("An expression of type 'Nothing' does not produce a value", d.Message);
    }

    [Fact]
    public void NothingTypeAnnotation_IsNotYetSupported()
    {
        AssertSingleError("""
            func Fail(): Nothing {
                while true { }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 1, 14);
    }

    [Fact]
    public void ReturnInsideInferredExpressionBody_CannotBeInferred()
    {
        AssertSingleError("""
            func F() = return 1
            func Main() { }
            """, DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred, 1, 12);
    }

    // ---- Missing return ----

    [Fact]
    public void BothBranchesReturn_SatisfiesTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(c: Bool): Int {
                if c { return 1 } else { return 2 }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void ElseIfChainWhereEveryBranchReturns_SatisfiesTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(x: Int): Int {
                if x < 0 { return -1 } else if x == 0 { return 0 } else { return 1 }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void OnlyOneBranchReturns_ReportsMissingReturn()
    {
        var d = AssertSingleError("""
            func F(c: Bool): Int {
                if c { return 1 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
        Assert.Equal("Function 'F' must return a value of type 'Int'", d.Message);
    }

    [Fact]
    public void OnlyElseBranchReturns_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(c: Bool): Int {
                if c { Print(1) } else { return 2 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void WhileTrueWithoutTrailingReturn_IsValid()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                var i = 0
                while true {
                    if i > 3 { return i }
                    i++
                }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void DoWhileTrueWithoutTrailingReturn_IsValid()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                var i = 0
                do {
                    i++
                    if i > 3 { return i }
                } while true
            }
            func Main() { }
            """);
    }

    [Fact]
    public void WhileWithConditionWithoutTrailingReturn_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(c: Bool): Int {
                while c {
                    return 1
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void ParenthesizedTrue_StillCountsAsAnInfiniteLoop()
    {
        AssertNoDiagnostics("""
            func F(): Int {
                while (true) { }
            }
            func Main() { }
            """);
    }

    // ---- Unreachable code ----

    [Fact]
    public void StatementAfterReturn_IsReportedAsUnreachableWarning()
    {
        var (program, text) = Bind("""
            func Main() {
                return
                Print(1)
                Print(2)
            }
            """);
        var d = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
        Assert.Equal("Unreachable code", d.Message);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void StatementAfterIfWhereBothBranchesReturn_IsUnreachable()
    {
        var (program, text) = Bind("""
            func F(c: Bool): Int {
                if c { return 1 } else { return 2 }
                return 3
            }
            func Main() { }
            """);
        var d = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    [Fact]
    public void StatementAfterWhileTrue_IsUnreachable()
    {
        var (program, text) = Bind("""
            func Main() {
                while true { }
                Print(1)
            }
            """);
        var d = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnreachableCode, d.Descriptor);
        Assert.Equal((3, 5), text.GetLineAndColumn(d.Span.Start));
    }

    // ---- Definite assignment ----

    [Fact]
    public void UseBeforeAssignment_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                var x: Int
                Print(x)
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 11);
        Assert.Equal("Variable 'x' must be assigned before it is used", d.Message);
    }

    [Fact]
    public void UseOfUnassignedLet_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                Print(x + 1)
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 11);
    }

    [Fact]
    public void AssignmentOnOnlyOneBranch_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentInThenBranchOnly_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { Print("no") }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentOnlyInsideWhileBody_IsNotDefinite()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                while c { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    [Fact]
    public void AssignmentInsideDoWhileBody_IsDefinite()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                do { x = 1 } while c
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void AssignmentOnBothBranches_IsDefinite()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { x = 2 }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void BranchThatReturns_DoesNotNeedToAssign()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                var x: Int
                if c { x = 1 } else { return }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void ReadInsideLoopBeforeAssignmentInIt_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                var x: Int
                while c {
                    Print(x)
                    x = 1
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 15);
    }

    [Fact]
    public void IncrementOfUnassignedVar_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                x++
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);
    }

    [Fact]
    public void CompoundAssignmentOfUnassignedVar_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                var x: Int
                x += 1
            }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 3, 5);
    }

    [Fact]
    public void UnassignedVariable_IsReportedOncePerPath()
    {
        var (program, _) = Bind("""
            func Main() {
                var x: Int
                Print(x)
                Print(x)
            }
            """);
        Assert.Single(program.Diagnostics);
    }

    [Fact]
    public void ShortCircuitRightOperand_DoesNotMakeAssignmentsDefinite()
    {
        // The right operand of && only runs sometimes.
        AssertSingleError("""
            func F(c: Bool, d: Bool) {
                var x: Int
                if c && d { x = 1 }
                Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 4, 11);
    }

    // ---- let assigned once ----

    [Fact]
    public void DeferredLet_AssignedOnEachBranch_IsValid()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                let x: Int
                if c { x = 1 } else { x = 2 }
                Print(x)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void DeferredLet_AssignedTwice_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let x: Int
                x = 1
                x = 2
            }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 4, 5);
        Assert.Equal("Cannot assign to 'x' because it is declared with 'let' and may already have been assigned", d.Message);
    }

    [Fact]
    public void DeferredLet_AssignedOnOnePathThenAgain_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                let x: Int
                if c { x = 1 }
                x = 2
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 4, 5);
    }

    [Fact]
    public void DeferredLet_AssignedInLoop_IsAnError()
    {
        AssertSingleError("""
            func F(c: Bool) {
                let x: Int
                while c { x = 1 }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.LetAlreadyAssigned, 3, 15);
    }

    [Fact]
    public void DeferredLet_DeclaredInsideLoop_MayBeAssignedEachIteration()
    {
        AssertNoDiagnostics("""
            func F(c: Bool) {
                while c {
                    let x: Int
                    x = 1
                    Print(x)
                }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void LetWithInitializer_StillCannotBeAssigned()
    {
        AssertSingleError("""
            func Main() {
                let x = 1
                x = 2
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 5);
    }

    [Fact]
    public void DeferredLet_CompoundAssignment_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                x += 1
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 5);
    }
}
