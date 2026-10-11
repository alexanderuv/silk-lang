using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Binding;

/// <summary>
/// Diagnostic descriptors for binding errors.
/// </summary>
public static class BindingDiagnostics
{
    public static readonly DiagnosticDescriptor UndefinedIdentifier = new(
        id: "SILK0001",
        title: "Undefined identifier",
        messageFormat: "The name '{0}' does not exist in the current context",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UndefinedFunction = new(
        id: "SILK0002",
        title: "Undefined function",
        messageFormat: "The function '{0}' does not exist",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor DuplicateSymbol = new(
        id: "SILK0003",
        title: "Duplicate symbol",
        messageFormat: "A symbol named '{0}' is already defined in this scope",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor MissingMainFunction = new(
        id: "SILK0004",
        title: "Missing Main function",
        messageFormat: "Program does not contain a 'Main' function suitable for an entry point",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UnsupportedExpression = new(
        id: "SILK0005",
        title: "Unsupported expression",
        messageFormat: "Expressions of kind '{0}' are not yet supported by the compiler",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor WrongArgumentCount = new(
        id: "SILK0006",
        title: "Wrong number of arguments",
        messageFormat: "Function '{0}' expects {1} argument(s) but was given {2}",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor ArgumentTypeMismatch = new(
        id: "SILK0007",
        title: "Argument type mismatch",
        messageFormat: "Argument {0} of '{1}': cannot convert type '{2}' to '{3}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor TypeMismatch = new(
        id: "SILK0009",
        title: "Type mismatch",
        messageFormat: "Cannot convert type '{0}' to '{1}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor MissingReturnValue = new(
        id: "SILK0010",
        title: "Missing return value",
        messageFormat: "Function '{0}' must return a value of type '{1}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor IntegerLiteralOutOfRange = new(
        id: "SILK0012",
        title: "Integer literal out of range",
        messageFormat: "Integer literal '{0}' is out of range for type '{1}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UndefinedType = new(
        id: "SILK0014",
        title: "Undefined type",
        messageFormat: "The type '{0}' could not be found",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UnsupportedConstruct = new(
        id: "SILK0015",
        title: "Unsupported construct",
        messageFormat: "{0} is not yet supported by the compiler",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor ExpressionHasNoValue = new(
        id: "SILK0016",
        title: "Expression has no value",
        messageFormat: "An expression of type '{0}' does not produce a value",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor MissingVariableType = new(
        id: "SILK0017",
        title: "Missing variable type",
        messageFormat: "Variable '{0}' must have a type annotation or an initializer",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor MainHasParameters = new(
        id: "SILK0018",
        title: "Main has parameters",
        messageFormat: "The entry point 'Main' must not declare parameters",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor MainInvalidReturnType = new(
        id: "SILK0019",
        title: "Main has an invalid return type",
        messageFormat: "The entry point 'Main' must return 'Unit' or 'Int', not '{0}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UndefinedBinaryOperator = new(
        id: "SILK0020",
        title: "Undefined binary operator",
        messageFormat: "Operator '{0}' cannot be applied to operands of type '{1}' and '{2}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UndefinedUnaryOperator = new(
        id: "SILK0021",
        title: "Undefined unary operator",
        messageFormat: "Operator '{0}' cannot be applied to an operand of type '{1}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor CannotAssignToLet = new(
        id: "SILK0022",
        title: "Cannot assign to a 'let' local",
        messageFormat: "Cannot assign to '{0}' because it is declared with 'let'; declare it with 'var' to allow changes",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor CannotAssignToParameter = new(
        id: "SILK0023",
        title: "Cannot assign to a parameter",
        messageFormat: "Cannot assign to parameter '{0}'; parameters are read-only",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor InvalidAssignmentTarget = new(
        id: "SILK0024",
        title: "Invalid assignment target",
        messageFormat: "Only a 'var' local variable can be assigned, incremented or decremented",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor ExplicitConversionRequired = new(
        id: "SILK0026",
        title: "Explicit conversion required",
        messageFormat: "Cannot implicitly convert type '{0}' to '{1}' because {2}; an explicit conversion is required",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor OperandsRequireExplicitConversion = new(
        id: "SILK0027",
        title: "Operands require an explicit conversion",
        messageFormat: "Operator '{0}' cannot be applied to operands of type '{1}' and '{2}' because {3}; convert one operand explicitly",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor ReturnTypeCannotBeInferred = new(
        id: "SILK0028",
        title: "Return type cannot be inferred",
        messageFormat: "The return type of '{0}' cannot be inferred because its body depends on it; add a return type annotation",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor ConditionMustBeBool = new(
        id: "SILK0029",
        title: "Condition must be Bool",
        messageFormat: "A condition must be of type 'Bool', not '{0}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UnassignedVariable = new(
        id: "SILK0030",
        title: "Use of unassigned variable",
        messageFormat: "Variable '{0}' must be assigned before it is used",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor LetAlreadyAssigned = new(
        id: "SILK0031",
        title: "'let' may already be assigned",
        messageFormat: "Cannot assign to '{0}' because it is declared with 'let' and may already have been assigned",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UnreachableCode = new(
        id: "SILK0032",
        title: "Unreachable code",
        messageFormat: "Unreachable code",
        severity: DiagnosticSeverity.Warning);

    public static readonly DiagnosticDescriptor IfExpressionMissingElse = new(
        id: "SILK0033",
        title: "'if' expression without 'else'",
        messageFormat: "'if' must have an 'else' branch when its value is used",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor IncompatibleBranchTypes = new(
        id: "SILK0034",
        title: "Incompatible branch types",
        messageFormat: "The branches of '{0}' have incompatible types '{1}' and '{2}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor LoopVariableIsImmutable = new(
        id: "SILK0035",
        title: "Loop variable declared with 'var'",
        messageFormat: "Loop variables are immutable; declare '{0}' with 'let' or no keyword instead of 'var'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor CannotAssignToLoopVariable = new(
        id: "SILK0036",
        title: "Cannot assign to a loop variable",
        messageFormat: "Cannot assign to loop variable '{0}'; loop variables are immutable",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor RangeBoundsMustBeIntegers = new(
        id: "SILK0037",
        title: "Range bounds must be integers",
        messageFormat: "The bounds of a range must be integers, not '{0}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor IncompatibleRangeBounds = new(
        id: "SILK0038",
        title: "Incompatible range bounds",
        messageFormat: "The bounds of a range have incompatible types '{0}' and '{1}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor JumpOutsideLoop = new(
        id: "SILK0039",
        title: "Jump outside a loop",
        messageFormat: "'{0}' can only be used inside a loop",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor UnknownLoopLabel = new(
        id: "SILK0040",
        title: "Unknown loop label",
        messageFormat: "There is no enclosing loop labeled '{0}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor DuplicateLoopLabel = new(
        id: "SILK0041",
        title: "Duplicate loop label",
        messageFormat: "The label '{0}' is already used by an enclosing loop",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor WhenExpressionMissingElse = new(
        id: "SILK0042",
        title: "'when' expression without 'else'",
        messageFormat: "'when' must have an 'else' branch when its value is used, unless its entries cover every value",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor WhenElseNotLast = new(
        id: "SILK0043",
        title: "'else' is not the last 'when' entry",
        messageFormat: "'else' must be the last entry of 'when'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor WhenConditionNeedsSubject = new(
        id: "SILK0044",
        title: "'when' condition needs a subject",
        messageFormat: "An '{0}' condition needs a 'when' subject to test",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor SubjectNotInRangeType = new(
        id: "SILK0045",
        title: "Subject cannot be tested against the range",
        messageFormat: "A subject of type '{0}' cannot be tested against a range of '{1}'",
        severity: DiagnosticSeverity.Error);

    public static readonly DiagnosticDescriptor DuplicateWhenValue = new(
        id: "SILK0046",
        title: "Duplicate 'when' value",
        messageFormat: "'{0}' is already covered by an earlier 'when' entry",
        severity: DiagnosticSeverity.Warning);
}
