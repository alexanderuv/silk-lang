namespace Silk.Compiler.Diagnostics;

/// <summary>
/// The registry of every diagnostic the compiler reports. Each nested class holds the
/// descriptors of one compiler phase, and each phase owns a range of IDs:
/// <list type="table">
/// <item><term><c>SILK0001</c>-<c>SILK0999</c></term><description>Lexer</description></item>
/// <item><term><c>SILK1001</c>-<c>SILK1999</c></term><description>Parser</description></item>
/// <item><term><c>SILK2001</c>-<c>SILK2999</c></term><description>Binder</description></item>
/// <item><term><c>SILK3001</c>-<c>SILK3999</c></term><description>Emitter</description></item>
/// <item><term><c>SILK9001</c>-<c>SILK9999</c></term><description>Internal compiler errors</description></item>
/// </list>
/// A new descriptor takes the next free ID in its phase's range; an ID is never reused.
/// </summary>
internal static class DiagnosticDescriptors
{
    /// <summary>
    /// Diagnostics reported while lexing (<c>SILK0001</c>-<c>SILK0999</c>).
    /// </summary>
    public static class Lexer
    {
        /// <summary>Invalid character.</summary>
        public static readonly DiagnosticDescriptor InvalidCharacter = new(
            id: "SILK0001",
            title: "Invalid character",
            messageFormat: "Invalid character '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Unterminated string.</summary>
        public static readonly DiagnosticDescriptor UnterminatedString = new(
            id: "SILK0002",
            title: "Unterminated string",
            messageFormat: "Unterminated string literal",
            severity: DiagnosticSeverity.Error);

        /// <summary>Unterminated comment.</summary>
        public static readonly DiagnosticDescriptor UnterminatedBlockComment = new(
            id: "SILK0003",
            title: "Unterminated comment",
            messageFormat: "Unterminated block comment",
            severity: DiagnosticSeverity.Error);

        /// <summary>Numeric literal out of range.</summary>
        public static readonly DiagnosticDescriptor NumericOverflow = new(
            id: "SILK0004",
            title: "Numeric literal out of range",
            messageFormat: "Numeric literal '{0}' is out of range for type '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Invalid escape.</summary>
        public static readonly DiagnosticDescriptor InvalidEscapeSequence = new(
            id: "SILK0005",
            title: "Invalid escape",
            messageFormat: "Invalid escape sequence '\\{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Invalid character literal.</summary>
        public static readonly DiagnosticDescriptor InvalidCharacterLiteral = new(
            id: "SILK0006",
            title: "Invalid character literal",
            messageFormat: "Invalid character literal",
            severity: DiagnosticSeverity.Error);

        /// <summary>Invalid numeric literal.</summary>
        public static readonly DiagnosticDescriptor InvalidNumericLiteral = new(
            id: "SILK0007",
            title: "Invalid numeric literal",
            messageFormat: "Invalid numeric literal '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Invalid Unicode escape.</summary>
        public static readonly DiagnosticDescriptor InvalidUnicodeEscape = new(
            id: "SILK0008",
            title: "Invalid Unicode escape",
            messageFormat: "Invalid Unicode escape sequence '{0}'; expected exactly four hexadecimal digits",
            severity: DiagnosticSeverity.Error);

        /// <summary>A name in backticks has no closing backtick on its line.</summary>
        public static readonly DiagnosticDescriptor UnterminatedEscapedIdentifier = new(
            id: "SILK0009",
            title: "Unterminated escaped identifier",
            messageFormat: "Escaped identifier is missing its closing '`'",
            severity: DiagnosticSeverity.Error);

        /// <summary>The text between two backticks is empty or not a name.</summary>
        public static readonly DiagnosticDescriptor InvalidEscapedIdentifier = new(
            id: "SILK0010",
            title: "Invalid escaped identifier",
            messageFormat: "Escaped identifier must contain a name",
            severity: DiagnosticSeverity.Error);
    }

    /// <summary>
    /// Diagnostics reported while parsing (<c>SILK1001</c>-<c>SILK1999</c>).
    /// </summary>
    public static class Parser
    {
        /// <summary>A required token is missing. Arguments: spelling of the expected token, description of the token found.</summary>
        public static readonly DiagnosticDescriptor ExpectedToken = new(
            id: "SILK1001",
            title: "Expected token",
            messageFormat: "Expected {0}, got {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A token cannot start a declaration or expression here. Argument: description of the token found.</summary>
        public static readonly DiagnosticDescriptor UnexpectedToken = new(
            id: "SILK1002",
            title: "Unexpected token",
            messageFormat: "Unexpected {0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A type is required. Argument: description of the token found.</summary>
        public static readonly DiagnosticDescriptor ExpectedType = new(
            id: "SILK1003",
            title: "Expected type",
            messageFormat: "Expected type, got {0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A parenthesized list of several types is not followed by <c>-&gt;</c>.</summary>
        public static readonly DiagnosticDescriptor ExpectedFunctionTypeArrow = new(
            id: "SILK1004",
            title: "Expected '->' for function type",
            messageFormat: "Expected '->' for function type",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>when</c> entry or lambda is missing its <c>-&gt;</c>.</summary>
        public static readonly DiagnosticDescriptor ExpectedArrow = new(
            id: "SILK1005",
            title: "Expected '->'",
            messageFormat: "Expected '->'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Two items share a line without a separator. Argument: what the items are.</summary>
        public static readonly DiagnosticDescriptor MissingSeparator = new(
            id: "SILK1006",
            title: "Missing separator",
            messageFormat: "Consecutive {0} on a line must be separated by ';' or a newline",
            severity: DiagnosticSeverity.Error);

        /// <summary>A declaration or reference is missing its name. Argument: what is being named.</summary>
        public static readonly DiagnosticDescriptor ExpectedName = new(
            id: "SILK1007",
            title: "Expected name",
            messageFormat: "Expected {0} name",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>@</c> is not followed by a label name.</summary>
        public static readonly DiagnosticDescriptor ExpectedLabelName = new(
            id: "SILK1008",
            title: "Expected label name",
            messageFormat: "Expected label name after '@'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>.</c> in a key path is not followed by a member name.</summary>
        public static readonly DiagnosticDescriptor ExpectedKeyPathMember = new(
            id: "SILK1009",
            title: "Expected key path member",
            messageFormat: "Expected member name after '.' in key path",
            severity: DiagnosticSeverity.Error);

        /// <summary>A qualified name does not start with an identifier.</summary>
        public static readonly DiagnosticDescriptor ExpectedIdentifier = new(
            id: "SILK1010",
            title: "Expected identifier",
            messageFormat: "Expected identifier",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>.</c> in a qualified name is not followed by an identifier.</summary>
        public static readonly DiagnosticDescriptor ExpectedIdentifierAfterDot = new(
            id: "SILK1011",
            title: "Expected identifier after '.'",
            messageFormat: "Expected identifier after '.'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A construct is not followed by the token that completes it. Arguments: spelling of the expected token, preceding construct.</summary>
        public static readonly DiagnosticDescriptor ExpectedTokenAfter = new(
            id: "SILK1012",
            title: "Expected token after construct",
            messageFormat: "Expected {0} after {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>Top-level modifiers are not followed by a declaration.</summary>
        public static readonly DiagnosticDescriptor ExpectedDeclarationAfterModifiers = new(
            id: "SILK1013",
            title: "Expected declaration",
            messageFormat: "Expected declaration after modifiers",
            severity: DiagnosticSeverity.Error);

        /// <summary>Member modifiers inside a type body are not followed by a member declaration.</summary>
        public static readonly DiagnosticDescriptor ExpectedMemberDeclaration = new(
            id: "SILK1014",
            title: "Expected member declaration",
            messageFormat: "Expected member declaration",
            severity: DiagnosticSeverity.Error);

        /// <summary>A label is not followed by a loop. Argument: description of the token found.</summary>
        public static readonly DiagnosticDescriptor ExpectedLoopAfterLabel = new(
            id: "SILK1015",
            title: "Expected loop after label",
            messageFormat: "Expected 'for', 'while', or 'do' after label, got {0}",
            severity: DiagnosticSeverity.Error);

        // SILK1016 is retired and must not be reused.

        /// <summary>A branch of a ternary is missing. Argument: spelling of the token the branch follows.</summary>
        public static readonly DiagnosticDescriptor ExpectedTernaryBranch = new(
            id: "SILK1017",
            title: "Expected ternary branch",
            messageFormat: "Expected an expression after {0} in a ternary",
            severity: DiagnosticSeverity.Error);

        /// <summary>An import after a declaration (rule 4.3.5).</summary>
        public static readonly DiagnosticDescriptor ImportAfterDeclaration = new(
            id: "SILK1018",
            title: "Misplaced import",
            messageFormat: "An import must come before every other declaration",
            severity: DiagnosticSeverity.Error);

        /// <summary>A namespace directive after an import or declaration (rule 4.1).</summary>
        public static readonly DiagnosticDescriptor NamespaceNotFirst = new(
            id: "SILK1019",
            title: "Misplaced namespace",
            messageFormat: "'namespace' must come before every import and declaration",
            severity: DiagnosticSeverity.Error);

        /// <summary>A namespace directive in a file that already has one.</summary>
        public static readonly DiagnosticDescriptor SecondNamespace = new(
            id: "SILK1020",
            title: "Second namespace",
            messageFormat: "A file can have only one 'namespace'",
            severity: DiagnosticSeverity.Error);

        /// <summary>The program nests too deeply for the compiler. Argument: the kind of construct.</summary>
        public static readonly DiagnosticDescriptor NestingTooDeep = new(
            id: "SILK1021",
            title: "Nested too deeply",
            messageFormat: "The {0} is too long or nested too deeply to compile",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// The accessors of a property in braces (rule 4.22.8). Argument: the advice to remove them, or nothing where that is not enough.
        /// </summary>
        public static readonly DiagnosticDescriptor AccessorsInBraces = new(
            id: "SILK1022",
            title: "Accessors in braces",
            messageFormat: "Property accessors are written without braces{0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A second accessor of a kind (rule 4.22.8). Argument: <c>get</c> or <c>set</c>.</summary>
        public static readonly DiagnosticDescriptor RepeatedAccessor = new(
            id: "SILK1023",
            title: "Repeated accessor",
            messageFormat: "A property can have only one '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A hard keyword is written where a name is due. Argument: the keyword.</summary>
        public static readonly DiagnosticDescriptor KeywordAsName = new(
            id: "SILK1024",
            title: "Keyword as a name",
            messageFormat: "'{0}' is a keyword; write '`{0}`' to use it as a name",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>catch</c> after the <c>finally</c> of its <c>try</c> (rule 6.21.2).</summary>
        public static readonly DiagnosticDescriptor CatchAfterFinally = new(
            id: "SILK1025",
            title: "'catch' after 'finally'",
            messageFormat: "'catch' must come before 'finally'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A second <c>finally</c> of a <c>try</c> (rule 6.21.2).</summary>
        public static readonly DiagnosticDescriptor RepeatedFinally = new(
            id: "SILK1026",
            title: "Repeated 'finally'",
            messageFormat: "A 'try' can have only one 'finally' block",
            severity: DiagnosticSeverity.Error);
    }

    /// <summary>
    /// Diagnostics reported while binding, and by flow analysis of the lowered program
    /// (<c>SILK2001</c>-<c>SILK2999</c>).
    /// </summary>
    public static class Binder
    {
        /// <summary>Undefined identifier.</summary>
        public static readonly DiagnosticDescriptor UndefinedIdentifier = new(
            id: "SILK2001",
            title: "Undefined identifier",
            messageFormat: "The name '{0}' does not exist in the current context",
            severity: DiagnosticSeverity.Error);

        /// <summary>Undefined function.</summary>
        public static readonly DiagnosticDescriptor UndefinedFunction = new(
            id: "SILK2002",
            title: "Undefined function",
            messageFormat: "The function '{0}' does not exist",
            severity: DiagnosticSeverity.Error);

        /// <summary>Duplicate symbol.</summary>
        public static readonly DiagnosticDescriptor DuplicateSymbol = new(
            id: "SILK2003",
            title: "Duplicate symbol",
            messageFormat: "A symbol named '{0}' is already defined in this scope",
            severity: DiagnosticSeverity.Error);

        /// <summary>Missing Main function.</summary>
        public static readonly DiagnosticDescriptor MissingMainFunction = new(
            id: "SILK2004",
            title: "Missing Main function",
            messageFormat: "Program does not contain a 'Main' function suitable for an entry point",
            severity: DiagnosticSeverity.Error);

        /// <summary>Unsupported expression. Argument: the expression's description with its article, capitalized.</summary>
        public static readonly DiagnosticDescriptor UnsupportedExpression = new(
            id: "SILK2005",
            title: "Unsupported expression",
            messageFormat: "{0} is not yet supported by the compiler",
            severity: DiagnosticSeverity.Error);

        /// <summary>Too many arguments.</summary>
        public static readonly DiagnosticDescriptor TooManyArguments = new(
            id: "SILK2006",
            title: "Too many arguments",
            messageFormat: "Too many arguments for '{0}': it takes {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>Argument type mismatch.</summary>
        public static readonly DiagnosticDescriptor ArgumentTypeMismatch = new(
            id: "SILK2007",
            title: "Argument type mismatch",
            messageFormat: "Argument for parameter '{0}' of '{1}': cannot convert type '{2}' to '{3}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Type mismatch.</summary>
        public static readonly DiagnosticDescriptor TypeMismatch = new(
            id: "SILK2009",
            title: "Type mismatch",
            messageFormat: "Cannot convert type '{0}' to '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Missing return value.</summary>
        public static readonly DiagnosticDescriptor MissingReturnValue = new(
            id: "SILK2010",
            title: "Missing return value",
            messageFormat: "Function '{0}' must return a value of type '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Integer literal out of range.</summary>
        public static readonly DiagnosticDescriptor IntegerLiteralOutOfRange = new(
            id: "SILK2012",
            title: "Integer literal out of range",
            messageFormat: "Integer literal '{0}' is out of range for type '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Undefined type.</summary>
        public static readonly DiagnosticDescriptor UndefinedType = new(
            id: "SILK2014",
            title: "Undefined type",
            messageFormat: "The type '{0}' could not be found",
            severity: DiagnosticSeverity.Error);

        /// <summary>Unsupported construct. Argument: what is unsupported, as a capitalized phrase that opens the sentence.</summary>
        public static readonly DiagnosticDescriptor UnsupportedConstruct = new(
            id: "SILK2015",
            title: "Unsupported construct",
            messageFormat: "{0} is not yet supported by the compiler",
            severity: DiagnosticSeverity.Error);

        /// <summary>Expression has no value.</summary>
        public static readonly DiagnosticDescriptor ExpressionHasNoValue = new(
            id: "SILK2016",
            title: "Expression has no value",
            messageFormat: "An expression of type '{0}' does not produce a value",
            severity: DiagnosticSeverity.Error);

        /// <summary>Missing variable type.</summary>
        public static readonly DiagnosticDescriptor MissingVariableType = new(
            id: "SILK2017",
            title: "Missing variable type",
            messageFormat: "Variable '{0}' must have a type annotation or an initializer",
            severity: DiagnosticSeverity.Error);

        /// <summary>Main has parameters.</summary>
        public static readonly DiagnosticDescriptor MainHasParameters = new(
            id: "SILK2018",
            title: "Main has parameters",
            messageFormat: "The entry point 'Main' must not declare parameters",
            severity: DiagnosticSeverity.Error);

        /// <summary>Main has an invalid return type.</summary>
        public static readonly DiagnosticDescriptor MainInvalidReturnType = new(
            id: "SILK2019",
            title: "Main has an invalid return type",
            messageFormat: "The entry point 'Main' must return '{0}' or '{1}', not '{2}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Undefined binary operator.</summary>
        public static readonly DiagnosticDescriptor UndefinedBinaryOperator = new(
            id: "SILK2020",
            title: "Undefined binary operator",
            messageFormat: "Operator '{0}' cannot be applied to operands of type '{1}' and '{2}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Undefined unary operator.</summary>
        public static readonly DiagnosticDescriptor UndefinedUnaryOperator = new(
            id: "SILK2021",
            title: "Undefined unary operator",
            messageFormat: "Operator '{0}' cannot be applied to an operand of type '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Cannot assign to a 'let' local or property. Argument: its name.</summary>
        public static readonly DiagnosticDescriptor CannotAssignToLet = new(
            id: "SILK2022",
            title: "Cannot assign to a 'let'",
            messageFormat: "Cannot assign to '{0}' because it is declared with 'let'; declare it with 'var' to allow changes",
            severity: DiagnosticSeverity.Error);

        /// <summary>Cannot assign to a parameter. Arguments: its name, and what to do instead, if anything.</summary>
        public static readonly DiagnosticDescriptor CannotAssignToParameter = new(
            id: "SILK2023",
            title: "Cannot assign to a parameter",
            messageFormat: "Cannot assign to '{0}' because it is a parameter{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>Invalid assignment target.</summary>
        public static readonly DiagnosticDescriptor InvalidAssignmentTarget = new(
            id: "SILK2024",
            title: "Invalid assignment target",
            messageFormat: "Only a variable, field, property, subscript or array element can be assigned, incremented or decremented",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// Explicit conversion required. Arguments: the types, why there is no implicit conversion, and the advice how to convert the value,
        /// or nothing.
        /// </summary>
        public static readonly DiagnosticDescriptor ExplicitConversionRequired = new(
            id: "SILK2026",
            title: "Explicit conversion required",
            messageFormat: "Cannot implicitly convert type '{0}' to '{1}' because {2}{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// Operands require an explicit conversion. Arguments: the operator, the types of the operands, why they have no common type, and the
        /// advice what to convert.
        /// </summary>
        public static readonly DiagnosticDescriptor OperandsRequireExplicitConversion = new(
            id: "SILK2027",
            title: "Operands require an explicit conversion",
            messageFormat: "Operator '{0}' cannot be applied to operands of type '{1}' and '{2}' because {3}; {4}",
            severity: DiagnosticSeverity.Error);

        /// <summary>Return type cannot be inferred.</summary>
        public static readonly DiagnosticDescriptor ReturnTypeCannotBeInferred = new(
            id: "SILK2028",
            title: "Return type cannot be inferred",
            messageFormat: "The return type of '{0}' cannot be inferred because its body depends on it; add a return type annotation",
            severity: DiagnosticSeverity.Error);

        /// <summary>Condition must be Bool.</summary>
        public static readonly DiagnosticDescriptor ConditionMustBeBool = new(
            id: "SILK2029",
            title: "Condition must be Bool",
            messageFormat: "A condition must be of type '{0}', not '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Use of unassigned variable.</summary>
        public static readonly DiagnosticDescriptor UnassignedVariable = new(
            id: "SILK2030",
            title: "Use of unassigned variable",
            messageFormat: "Variable '{0}' must be assigned before it is used",
            severity: DiagnosticSeverity.Error);

        /// <summary>'let' may already be assigned. Arguments: its name, and what to do instead, if anything.</summary>
        public static readonly DiagnosticDescriptor LetAlreadyAssigned = new(
            id: "SILK2031",
            title: "'let' may already be assigned",
            messageFormat: "Cannot assign to '{0}' because it is declared with 'let' and may already have been assigned{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>Unreachable code.</summary>
        public static readonly DiagnosticDescriptor UnreachableCode = new(
            id: "SILK2032",
            title: "Unreachable code",
            messageFormat: "Unreachable code",
            severity: DiagnosticSeverity.Warning);

        /// <summary>'if' expression without 'else'.</summary>
        public static readonly DiagnosticDescriptor IfExpressionMissingElse = new(
            id: "SILK2033",
            title: "'if' expression without 'else'",
            messageFormat: "'if' must have an 'else' branch when its value is used",
            severity: DiagnosticSeverity.Error);

        /// <summary>Incompatible branch types.</summary>
        public static readonly DiagnosticDescriptor IncompatibleBranchTypes = new(
            id: "SILK2034",
            title: "Incompatible branch types",
            messageFormat: "The branches of '{0}' have incompatible types '{1}' and '{2}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Keyword on a loop variable.</summary>
        public static readonly DiagnosticDescriptor LoopVariableKeyword = new(
            id: "SILK2035",
            title: "Keyword on a loop variable",
            messageFormat: "'{0}' is not allowed on a loop variable; loop variables are always immutable",
            severity: DiagnosticSeverity.Error);

        /// <summary>Cannot assign to a loop variable.</summary>
        public static readonly DiagnosticDescriptor CannotAssignToLoopVariable = new(
            id: "SILK2036",
            title: "Cannot assign to a loop variable",
            messageFormat: "Cannot assign to loop variable '{0}'; loop variables are immutable",
            severity: DiagnosticSeverity.Error);

        /// <summary>Range bounds must be integers.</summary>
        public static readonly DiagnosticDescriptor RangeBoundsMustBeIntegers = new(
            id: "SILK2037",
            title: "Range bounds must be integers",
            messageFormat: "The bounds of a range must be integers, not '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Incompatible range bounds.</summary>
        public static readonly DiagnosticDescriptor IncompatibleRangeBounds = new(
            id: "SILK2038",
            title: "Incompatible range bounds",
            messageFormat: "The bounds of a range have incompatible types '{0}' and '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Jump outside a loop.</summary>
        public static readonly DiagnosticDescriptor JumpOutsideLoop = new(
            id: "SILK2039",
            title: "Jump outside a loop",
            messageFormat: "'{0}' can only be used inside a loop",
            severity: DiagnosticSeverity.Error);

        /// <summary>Unknown loop label.</summary>
        public static readonly DiagnosticDescriptor UnknownLoopLabel = new(
            id: "SILK2040",
            title: "Unknown loop label",
            messageFormat: "There is no enclosing loop labeled '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Duplicate loop label.</summary>
        public static readonly DiagnosticDescriptor DuplicateLoopLabel = new(
            id: "SILK2041",
            title: "Duplicate loop label",
            messageFormat: "The label '{0}' is already used by an enclosing loop",
            severity: DiagnosticSeverity.Error);

        /// <summary>'when' expression without 'else'.</summary>
        public static readonly DiagnosticDescriptor WhenExpressionMissingElse = new(
            id: "SILK2042",
            title: "'when' expression without 'else'",
            messageFormat: "'when' must have an 'else' branch when its value is used, unless its entries cover every value",
            severity: DiagnosticSeverity.Error);

        /// <summary>'else' is not the last 'when' entry.</summary>
        public static readonly DiagnosticDescriptor WhenElseNotLast = new(
            id: "SILK2043",
            title: "'else' is not the last 'when' entry",
            messageFormat: "'else' must be the last entry of 'when'",
            severity: DiagnosticSeverity.Error);

        /// <summary>'when' condition needs a subject.</summary>
        public static readonly DiagnosticDescriptor WhenConditionNeedsSubject = new(
            id: "SILK2044",
            title: "'when' condition needs a subject",
            messageFormat: "An '{0}' condition needs a 'when' subject to test",
            severity: DiagnosticSeverity.Error);

        /// <summary>Subject cannot be tested against the range.</summary>
        public static readonly DiagnosticDescriptor SubjectNotInRangeType = new(
            id: "SILK2045",
            title: "Subject cannot be tested against the range",
            messageFormat: "A subject of type '{0}' cannot be tested against a range of '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Duplicate 'when' value.</summary>
        public static readonly DiagnosticDescriptor DuplicateWhenValue = new(
            id: "SILK2046",
            title: "Duplicate 'when' value",
            messageFormat: "'{0}' is already covered by an earlier 'when' entry",
            severity: DiagnosticSeverity.Warning);

        /// <summary>Unknown argument name.</summary>
        public static readonly DiagnosticDescriptor UnknownArgumentName = new(
            id: "SILK2047",
            title: "Unknown argument name",
            messageFormat: "'{0}' has no parameter named '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Parameter given more than one argument.</summary>
        public static readonly DiagnosticDescriptor ParameterAlreadyGiven = new(
            id: "SILK2048",
            title: "Parameter given more than one argument",
            messageFormat: "Parameter '{0}' of '{1}' is given more than one argument",
            severity: DiagnosticSeverity.Error);

        /// <summary>Positional argument after a misplaced named argument.</summary>
        public static readonly DiagnosticDescriptor PositionalArgumentAfterMisplacedNamed = new(
            id: "SILK2049",
            title: "Positional argument after a misplaced named argument",
            messageFormat: "A positional argument cannot follow a named argument that is not in its own position",
            severity: DiagnosticSeverity.Error);

        /// <summary>Missing argument.</summary>
        public static readonly DiagnosticDescriptor MissingArgument = new(
            id: "SILK2050",
            title: "Missing argument",
            messageFormat: "No argument for parameter '{0}' of '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Default value type mismatch.</summary>
        public static readonly DiagnosticDescriptor DefaultValueTypeMismatch = new(
            id: "SILK2051",
            title: "Default value type mismatch",
            messageFormat: "Default value of parameter '{0}' of '{1}': cannot convert type '{2}' to '{3}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Return in a default value.</summary>
        public static readonly DiagnosticDescriptor ReturnInDefaultValue = new(
            id: "SILK2052",
            title: "Return in a default value",
            messageFormat: "'return' is not allowed in a default value",
            severity: DiagnosticSeverity.Error);

        /// <summary>Return type cannot be inferred because a default value depends on it.</summary>
        public static readonly DiagnosticDescriptor ReturnTypeCannotBeInferredFromDefault = new(
            id: "SILK2053",
            title: "Return type cannot be inferred",
            messageFormat: "The return type of '{0}' cannot be inferred because a default value depends on it; add a return type annotation",
            severity: DiagnosticSeverity.Error);

        /// <summary>Overload with the same parameter types as an earlier declaration. Arguments: the overload, and what to write instead, or nothing.</summary>
        public static readonly DiagnosticDescriptor DuplicateOverload = new(
            id: "SILK2054",
            title: "Duplicate overload",
            messageFormat: "Function '{0}' is already declared; overloads must differ in parameter types{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>No overload accepts the arguments of a call.</summary>
        public static readonly DiagnosticDescriptor NoMatchingOverload = new(
            id: "SILK2055",
            title: "No matching overload",
            messageFormat: "No overload of '{0}' accepts these arguments",
            severity: DiagnosticSeverity.Error);

        /// <summary>Several overloads accept the arguments of a call.</summary>
        public static readonly DiagnosticDescriptor AmbiguousCall = new(
            id: "SILK2056",
            title: "Ambiguous call",
            messageFormat: "The call to '{0}' is ambiguous between {1} overloads",
            severity: DiagnosticSeverity.Error);

        /// <summary>Default value refers to its own parameter or a later one.</summary>
        public static readonly DiagnosticDescriptor DefaultRefersToLaterParameter = new(
            id: "SILK2057",
            title: "Default value refers to its own or a later parameter",
            messageFormat: "The default value of '{0}' can refer only to parameters declared before it, not to '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A call of a variable or parameter whose value cannot be called.</summary>
        public static readonly DiagnosticDescriptor NotCallable = new(
            id: "SILK2058",
            title: "Not callable",
            messageFormat: "'{0}' is a {1} of type '{2}' and cannot be called",
            severity: DiagnosticSeverity.Error);

        /// <summary>A parameter declared with type <c>Unit</c>. Argument: the parameter's name.</summary>
        public static readonly DiagnosticDescriptor UnitParameter = new(
            id: "SILK2059",
            title: "Parameter of type Unit",
            messageFormat: "Parameter '{0}' cannot have type 'Unit'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A call whose callee is not a bare name, such as a literal or a parenthesized
        /// expression, and whose type cannot be called. Argument: the callee's type.
        /// </summary>
        public static readonly DiagnosticDescriptor NotCallableValue = new(
            id: "SILK2060",
            title: "Not callable",
            messageFormat: "A value of type '{0}' cannot be called",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>mutating</c> on a function that is not a struct member.</summary>
        public static readonly DiagnosticDescriptor MutatingOutsideStruct = new(
            id: "SILK2061",
            title: "'mutating' outside a struct",
            messageFormat: "'mutating' applies only to struct members",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// The target's reference pack is not installed. Arguments: the .NET version and the
        /// folders searched for it.
        /// </summary>
        public static readonly DiagnosticDescriptor ReferenceAssembliesNotFound = new(
            id: "SILK2062",
            title: "Reference assemblies not found",
            messageFormat: "The reference assemblies for .NET {0} were not found; install the .NET {0} SDK. Searched: {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A reference assembly that is missing, unreadable or corrupt. Arguments: its path and
        /// what is wrong with it.
        /// </summary>
        public static readonly DiagnosticDescriptor UnreadableReference = new(
            id: "SILK2063",
            title: "Unreadable reference assembly",
            messageFormat: "Cannot read the reference assembly '{0}': {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>The name of a type where a value is needed. Argument: the name.</summary>
        public static readonly DiagnosticDescriptor TypeUsedAsValue = new(
            id: "SILK2064",
            title: "Type used as a value",
            messageFormat: "'{0}' is a type and cannot be used as a value",
            severity: DiagnosticSeverity.Error);

        /// <summary>A member that a type does not have. Arguments: the type and the member.</summary>
        public static readonly DiagnosticDescriptor UnknownMember = new(
            id: "SILK2065",
            title: "Unknown member",
            messageFormat: "The type '{0}' has no member named '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A member, constructor or type that is not visible where it is used. Arguments: its name and its visibility.</summary>
        public static readonly DiagnosticDescriptor InaccessibleMember = new(
            id: "SILK2066",
            title: "Inaccessible member",
            messageFormat: "'{0}' is {1} and cannot be used here",
            severity: DiagnosticSeverity.Error);

        /// <summary>An instance member used through its type. Arguments: the type, the member, and the advice, or nothing if no name leads to the type.</summary>
        public static readonly DiagnosticDescriptor MemberIsNotStatic = new(
            id: "SILK2067",
            title: "Member is not static",
            messageFormat: "'{0}.{1}' is not static{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A .NET member that needs a feature the compiler does not have yet. Arguments: the
        /// type, the member and the feature.
        /// </summary>
        public static readonly DiagnosticDescriptor MemberNeedsUnsupportedFeature = new(
            id: "SILK2068",
            title: "Member needs an unsupported feature",
            messageFormat: "'{0}.{1}' needs {2}, which is not yet supported by the compiler",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A .NET member that Silk has no way to use (rule 10.4.3). Arguments: the type, the
        /// member and the reason.
        /// </summary>
        public static readonly DiagnosticDescriptor UnusableMember = new(
            id: "SILK2069",
            title: "Member cannot be used from Silk",
            messageFormat: "'{0}.{1}' cannot be used from Silk because {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A type in the signature of a .NET member, or that a .NET type derives from, whose
        /// assembly is not referenced. Arguments: the type's full name and its assembly.
        /// </summary>
        public static readonly DiagnosticDescriptor TypeNotReferenced = new(
            id: "SILK2070",
            title: "Type in an assembly that is not referenced",
            messageFormat: "The type '{0}' is defined in the assembly '{1}', which is not referenced",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A type in the signature of a .NET member, or that a .NET type derives from, that the
        /// referenced version of its assembly does not have. Arguments: the type's full name and
        /// its assembly.
        /// </summary>
        public static readonly DiagnosticDescriptor TypeNotInReferencedVersion = new(
            id: "SILK2071",
            title: "Type not in the referenced version of its assembly",
            messageFormat: "The type '{0}' is not in the referenced version of the assembly '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A static member used through a value. Arguments: the type, the member, and the advice, or nothing if no name leads to the type.</summary>
        public static readonly DiagnosticDescriptor MemberIsStatic = new(
            id: "SILK2072",
            title: "Member is static",
            messageFormat: "'{0}.{1}' is static{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A type that a namespace does not have. Arguments: the namespace and the type.</summary>
        public static readonly DiagnosticDescriptor UndefinedTypeInNamespace = new(
            id: "SILK2073",
            title: "Undefined type in a namespace",
            messageFormat: "The namespace '{0}' has no type named '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>The name of a namespace where a value is needed. Argument: the name.</summary>
        public static readonly DiagnosticDescriptor NamespaceUsedAsValue = new(
            id: "SILK2074",
            title: "Namespace used as a value",
            messageFormat: "'{0}' is a namespace and cannot be used as a value",
            severity: DiagnosticSeverity.Error);

        /// <summary>A constructor call of a type that has no usable constructor. Arguments: the type and the reason.</summary>
        public static readonly DiagnosticDescriptor CannotCreateType = new(
            id: "SILK2075",
            title: "Type cannot be created",
            messageFormat: "Cannot create '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use of a type or member marked <c>[Obsolete]</c> (rule 10.4.5). Arguments: its name,
        /// and the attribute's message after a colon, or an empty string.
        /// </summary>
        public static readonly DiagnosticDescriptor Obsolete = new(
            id: "SILK2076",
            title: "Obsolete type or member",
            messageFormat: "'{0}' is obsolete{1}",
            severity: DiagnosticSeverity.Warning);

        /// <summary>
        /// A use of a type or member whose <c>[Obsolete]</c> asks for an error. The arguments are
        /// those of <see cref="Obsolete"/>.
        /// </summary>
        public static readonly DiagnosticDescriptor ObsoleteAsError = new(
            id: "SILK2077",
            title: "Obsolete type or member that cannot be used",
            messageFormat: "'{0}' is obsolete{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use of a type or member marked <c>[Experimental]</c> (rule 10.4.5). Arguments: its
        /// name and the attribute's id.
        /// </summary>
        public static readonly DiagnosticDescriptor Experimental = new(
            id: "SILK2078",
            title: "Experimental type or member",
            messageFormat: "'{0}' is experimental ({1}) and may change or be removed",
            severity: DiagnosticSeverity.Warning);

        /// <summary>An import of a name that is neither a type nor a namespace. The second argument is its beginning, up to the first part that does not exist.</summary>
        public static readonly DiagnosticDescriptor ImportNotFound = new(
            id: "SILK2079",
            title: "Unknown import",
            messageFormat: "Cannot import '{0}': '{1}' does not exist",
            severity: DiagnosticSeverity.Error);

        /// <summary>An import of a member of a type.</summary>
        public static readonly DiagnosticDescriptor ImportOfMember = new(
            id: "SILK2080",
            title: "Import of a member",
            messageFormat: "Cannot import '{0}': it is a member of the type '{1}', and only types and namespaces can be imported",
            severity: DiagnosticSeverity.Error);

        /// <summary>An import that gives a namespace another name (rule 4.3.1).</summary>
        public static readonly DiagnosticDescriptor NamespaceAlias = new(
            id: "SILK2081",
            title: "Alias of a namespace",
            messageFormat: "The namespace '{0}' cannot have an alias; 'as' is only for types",
            severity: DiagnosticSeverity.Error);

        /// <summary>An import that gives a type the name an earlier import gave another type (rule 4.3.3).</summary>
        public static readonly DiagnosticDescriptor ImportedNameTaken = new(
            id: "SILK2082",
            title: "Conflicting imports",
            messageFormat: "The name '{0}' is already imported for '{1}'; use 'as' to give one of them another name",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use of a type name that several imported namespaces have (rule 4.3.3). Arguments: the name, the full names of two of the
        /// types, and the advice, or nothing if those mean something else there.
        /// </summary>
        public static readonly DiagnosticDescriptor AmbiguousTypeName = new(
            id: "SILK2083",
            title: "Ambiguous type name",
            messageFormat: "The type name '{0}' is ambiguous between '{1}' and '{2}'{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A function or a method used as a value. Arguments: its name, for a method after its type, and "function" or "method".</summary>
        public static readonly DiagnosticDescriptor FunctionUsedAsValue = new(
            id: "SILK2084",
            title: "Function used as a value",
            messageFormat: "'{0}' is a {1} and must be called",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An assignment of a property, field or constant that no program can assign (rule 6.9.2).
        /// Arguments: its name, after that of its type if it is a member of one, and the reason.
        /// </summary>
        public static readonly DiagnosticDescriptor CannotAssignToMember = new(
            id: "SILK2085",
            title: "Cannot assign to a member",
            messageFormat: "Cannot assign to '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A read of a property without a getter that can be used. Arguments: its type, its name and the reason.</summary>
        public static readonly DiagnosticDescriptor CannotReadMember = new(
            id: "SILK2086",
            title: "Cannot read a member",
            messageFormat: "Cannot read '{0}.{1}' because {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An assignment of <c>self</c>, or of a member of a struct, that may not change where it is
        /// (rule 4.4), or of a member of <c>self</c> in a default value (rule 4.16.4). Arguments: the
        /// member, or <c>self</c>, and the reason.
        /// </summary>
        public static readonly DiagnosticDescriptor CannotChangeMember = new(
            id: "SILK2087",
            title: "Cannot change a value",
            messageFormat: "Cannot change '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A literal converted explicitly to an integer type that cannot hold it (rule 3.8.3).</summary>
        public static readonly DiagnosticDescriptor ValueDoesNotFit = new(
            id: "SILK2088",
            title: "Converted literal does not fit",
            messageFormat: "The value {0} does not fit in '{1}'",
            severity: DiagnosticSeverity.Error);

        // SILK2089 is retired and must not be reused.

        /// <summary>Indexed access to a value that is not an array and whose type has no indexer. Argument: its type.</summary>
        public static readonly DiagnosticDescriptor CannotIndex = new(
            id: "SILK2090",
            title: "Type cannot be indexed",
            messageFormat: "A value of type '{0}' cannot be indexed",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A value for a <c>ref</c> or <c>out</c> parameter (rule 4.19.1). Arguments: the parameter,
        /// the function, and what to do, if anything.
        /// </summary>
        public static readonly DiagnosticDescriptor ArgumentNeedsReference = new(
            id: "SILK2091",
            title: "Argument needs '&'",
            messageFormat: "Parameter '{0}' of '{1}' is passed by reference{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A variable marked with <c>&amp;</c> for a parameter that takes a value (rule 4.19.1).
        /// Arguments: the parameter and the function.
        /// </summary>
        public static readonly DiagnosticDescriptor ArgumentIsNotAReference = new(
            id: "SILK2092",
            title: "Argument must not have '&'",
            messageFormat: "Parameter '{0}' of '{1}' is not passed by reference; remove '&'",
            severity: DiagnosticSeverity.Error);

        /// <summary>An expression after <c>&amp;</c> that is no variable (rule 4.19.1). Argument: what it is.</summary>
        public static readonly DiagnosticDescriptor ReferenceNeedsVariable = new(
            id: "SILK2093",
            title: "'&' needs a variable",
            messageFormat: "'&' needs a variable, and {0} is not one",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A variable after <c>&amp;</c> that is not exactly of the parameter's type (rule 4.19.1).
        /// Arguments: the parameter, the function, the parameter's type and the variable's.
        /// </summary>
        public static readonly DiagnosticDescriptor ReferenceTypeMismatch = new(
            id: "SILK2094",
            title: "Variable of another type passed by reference",
            messageFormat: "Parameter '{0}' of '{1}' needs a variable of type '{2}', not '{3}'",
            severity: DiagnosticSeverity.Error);

        // SILK2095 is retired and must not be reused.

        /// <summary>
        /// Type arguments after the name of a value. Arguments: the name, and what kind of value it
        /// is, such as <c>variable</c> or <c>property</c>.
        /// </summary>
        public static readonly DiagnosticDescriptor UnexpectedTypeArguments = new(
            id: "SILK2096",
            title: "Type arguments of a value",
            messageFormat: "'{0}' is a {1} and cannot have type arguments",
            severity: DiagnosticSeverity.Error);

        /// <summary>The bodies of functions whose return types are inferred from one another nest too deeply in the binder. Argument: function name.</summary>
        public static readonly DiagnosticDescriptor ReturnTypeInferenceTooDeep = new(
            id: "SILK2097",
            title: "Return type cannot be inferred",
            messageFormat: "The return type of '{0}' cannot be inferred because the functions that are inferred from one another nest too deeply together; add a return type annotation",
            severity: DiagnosticSeverity.Error);

        /// <summary>A local variable declared with type <c>Unit</c>. Argument: the variable's name.</summary>
        public static readonly DiagnosticDescriptor UnitVariable = new(
            id: "SILK2098",
            title: "Variable of type Unit",
            messageFormat: "Variable '{0}' cannot have type 'Unit'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A top-level type with the name of the .NET class that holds top-level functions and properties (rule 4.3.6).</summary>
        public static readonly DiagnosticDescriptor TypeNamedProgram = new(
            id: "SILK2099",
            title: "Type named 'Program'",
            messageFormat: "A type cannot be named 'Program', which is the .NET class that holds top-level functions and properties",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use, in a member, of a parameter of the primary constructor that is no property (rule
        /// 4.4.9). Arguments: the parameter's name, and what it is and how to use it.
        /// </summary>
        public static readonly DiagnosticDescriptor ConstructorParameterUsedInMember = new(
            id: "SILK2100",
            title: "Constructor parameter used in a member",
            messageFormat: "'{0}' is only a {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>self</c> in a top-level function.</summary>
        public static readonly DiagnosticDescriptor SelfOutsideMember = new(
            id: "SILK2101",
            title: "'self' outside a member",
            messageFormat: "'self' can be used only in a member of a type",
            severity: DiagnosticSeverity.Error);

        /// <summary>A member with the name of its type (rule 4.4.7). Argument: the type's name.</summary>
        public static readonly DiagnosticDescriptor MemberNamedLikeItsType = new(
            id: "SILK2102",
            title: "Member with the name of its type",
            messageFormat: "A member cannot have the name of its type, '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A method or function with the .NET name and parameters of an accessor beside it (rule 4.4.7).
        /// Arguments: "Method" or "Function", its name and the property's name.
        /// </summary>
        public static readonly DiagnosticDescriptor MethodClashesWithAccessor = new(
            id: "SILK2103",
            title: "Method with the signature of an accessor",
            messageFormat: "{0} '{1}' has the same signature as an accessor of property '{2}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A function or method without a body (rule 4.15.2). Argument: its name.</summary>
        public static readonly DiagnosticDescriptor MissingBody = new(
            id: "SILK2104",
            title: "Missing body",
            messageFormat: "'{0}' must have a body",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A call of a <c>mutating</c> method on a struct that may not change where it is (rule 4.4).
        /// Arguments: the method and the reason.
        /// </summary>
        public static readonly DiagnosticDescriptor CannotCallMutatingMethod = new(
            id: "SILK2105",
            title: "Cannot call a 'mutating' method",
            messageFormat: "Cannot call 'mutating' method '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A compound assignment, <c>++</c> or <c>--</c> of <c>self</c> (rule 4.4.4).</summary>
        public static readonly DiagnosticDescriptor SelfNeedsPlainAssignment = new(
            id: "SILK2106",
            title: "Operator applied to 'self'",
            messageFormat: "'self' can only be assigned with '='",
            severity: DiagnosticSeverity.Error);

        /// <summary>A modifier that its declaration already has (rule 4.5.5). Argument: the modifier.</summary>
        public static readonly DiagnosticDescriptor RepeatedModifier = new(
            id: "SILK2107",
            title: "Repeated modifier",
            messageFormat: "The modifier '{0}' is repeated",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A property that makes the struct that declares it contain itself (rule 4.4.11).
        /// Arguments: the struct, and the structs from it back to itself, joined with <c>-&gt;</c>.
        /// </summary>
        public static readonly DiagnosticDescriptor StructContainsItself = new(
            id: "SILK2108",
            title: "Struct contains itself",
            messageFormat: "Struct '{0}' contains itself: {1}; use a class for a recursive structure",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A modifier without a meaning on its declaration (rule 4.5.5). Arguments: the modifier, and
        /// what it is on, such as <c>a struct</c>.
        /// </summary>
        public static readonly DiagnosticDescriptor ModifierDoesNotApply = new(
            id: "SILK2109",
            title: "Modifier does not apply",
            messageFormat: "'{0}' does not apply to {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A type declared in the body of a struct. Argument: its name.</summary>
        public static readonly DiagnosticDescriptor TypeInStruct = new(
            id: "SILK2110",
            title: "Type in a struct",
            messageFormat: "A struct cannot contain the type '{0}'; only classes can have nested types",
            severity: DiagnosticSeverity.Error);

        /// <summary>Constructor arguments after a type that a struct lists. Argument: advice, or nothing.</summary>
        public static readonly DiagnosticDescriptor StructListsOnlyInterfaces = new(
            id: "SILK2111",
            title: "Struct with a base type",
            messageFormat: "A struct can list only interfaces after ':'{0}",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>protected</c> on anything but a member of a class (rule 4.5.4).</summary>
        public static readonly DiagnosticDescriptor ProtectedOutsideClass = new(
            id: "SILK2112",
            title: "'protected' outside a class",
            messageFormat: "'protected' applies only to members of a class",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// <c>self</c>, or a member called by its name alone, in the default value of a constructor
        /// parameter, where the object does not exist yet (rule 4.16.4). Argument: the parameter's name.
        /// </summary>
        public static readonly DiagnosticDescriptor SelfInConstructorDefault = new(
            id: "SILK2120",
            title: "'self' in the default value of a constructor parameter",
            messageFormat: "The default value of constructor parameter '{0}' cannot use 'self'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A property with the name of a member that every type of its kind has (rule 4.4.7).
        /// Arguments: the name, and the kind of type, such as <c>struct</c>.
        /// </summary>
        public static readonly DiagnosticDescriptor PropertyNamedLikeCommonMember = new(
            id: "SILK2121",
            title: "Property with the name of a common member",
            messageFormat: "A property cannot be named '{0}', because every {1} has a member with that name",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member that overrides another without saying so (rules 4.4.6 and 4.9.6), or that has its name but a type that none
        /// of its overrides can have. Arguments: the member's name, what is wrong, the type that declares the other, and advice
        /// or nothing.
        /// </summary>
        public static readonly DiagnosticDescriptor MissingOverride = new(
            id: "SILK2122",
            title: "Missing 'override'",
            messageFormat: "'{0}' {1} '{2}.{0}'{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A method with the signature of a member that every struct has and that cannot be replaced
        /// (rule 4.4.6). Argument: the signature.
        /// </summary>
        public static readonly DiagnosticDescriptor CommonMemberDeclared = new(
            id: "SILK2123",
            title: "Declaration of a generated member",
            messageFormat: "'{0}' is defined for every struct and cannot be declared",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An <c>override</c> of a name that no base type has. Arguments: the member's name and the
        /// type that declares it.
        /// </summary>
        public static readonly DiagnosticDescriptor OverridesNoMember = new(
            id: "SILK2124",
            title: "'override' of nothing",
            messageFormat: "'{0}' overrides nothing; no base type of '{1}' has a member named '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An <c>override</c> with other parameters than the member of its name. Arguments: its
        /// signature, the type that declares the member, and the signature there.
        /// </summary>
        public static readonly DiagnosticDescriptor OverridesNoSignature = new(
            id: "SILK2125",
            title: "'override' with other parameters",
            messageFormat: "'{0}' overrides nothing; '{1}' declares '{2}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An <c>override</c> with another return type than the member it overrides. Arguments: the
        /// name, its return type, the type that declares the member, and the return type there.
        /// </summary>
        public static readonly DiagnosticDescriptor OverrideReturnTypeMismatch = new(
            id: "SILK2126",
            title: "'override' with another return type",
            messageFormat: "'{0}' returns '{1}', but '{2}.{0}' returns '{3}'; an override returns the same type or a reference type that is a subtype of it",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>mutating</c> method that overrides one of <c>Any</c> (rule 4.4.6). Argument: its name.</summary>
        public static readonly DiagnosticDescriptor MutatingOverride = new(
            id: "SILK2127",
            title: "'mutating' override",
            messageFormat: "'{0}' cannot be 'mutating', because it is also called on values that may not change",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An assignment of <c>self</c> outside of a struct (rule 4.4.4). Argument: the kind of type, with its article.
        /// </summary>
        public static readonly DiagnosticDescriptor CannotAssignToSelf = new(
            id: "SILK2128",
            title: "'self' assigned outside of a struct",
            messageFormat: "Cannot assign to 'self' in {0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member that would hide an inherited one, which cannot be overridden (rule 4.9.4).
        /// Arguments: the member's name, and the kind of the inherited member and the type that declares it.
        /// </summary>
        public static readonly DiagnosticDescriptor HidesInheritedMember = new(
            id: "SILK2129",
            title: "Member hides an inherited one",
            messageFormat: "'{0}' would hide the inherited {1} '{2}.{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A property with neither a type nor an initializer (rule 4.22.9). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor MissingPropertyType = new(
            id: "SILK2130",
            title: "Missing property type",
            messageFormat: "Property '{0}' must have a type annotation because it has no initializer",
            severity: DiagnosticSeverity.Error);

        /// <summary>A property whose inferred type depends on itself (rule 4.22.9). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor PropertyTypeCannotBeInferred = new(
            id: "SILK2131",
            title: "Property type cannot be inferred",
            messageFormat: "The type of '{0}' cannot be inferred because its initializer depends on it; add a type annotation",
            severity: DiagnosticSeverity.Error);

        /// <summary>A property at the end of a chain of inferred types that nests too deeply for the compiler. Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor PropertyTypeInferenceTooDeep = new(
            id: "SILK2132",
            title: "Property type cannot be inferred",
            messageFormat: "The type of '{0}' cannot be inferred because the declarations that are inferred from one another nest too deeply together; add a type annotation",
            severity: DiagnosticSeverity.Error);

        /// <summary>A property whose type, written or inferred, is <c>Unit</c> (rule 4.22.9). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor UnitProperty = new(
            id: "SILK2133",
            title: "Property of type Unit",
            messageFormat: "Property '{0}' cannot have type 'Unit'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>let</c> property without a backing field (rule 4.22.1). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor ComputedLet = new(
            id: "SILK2134",
            title: "Computed 'let' property",
            messageFormat: "Property '{0}' is computed and must be declared with 'var'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>let</c> property with a <c>set</c> (rule 4.22.3). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor LetWithSetter = new(
            id: "SILK2135",
            title: "'let' property with a setter",
            messageFormat: "A 'let' property cannot have a setter; declare '{0}' with 'var'",
            severity: DiagnosticSeverity.Error);

        /// <summary>An initializer on a property that has nowhere to store it (rule 4.22.3). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor InitializerWithoutBackingField = new(
            id: "SILK2136",
            title: "Initializer without a backing field",
            messageFormat: "Property '{0}' cannot have an initializer because it has no backing field",
            severity: DiagnosticSeverity.Error);

        /// <summary>A property that only its setter could assign (rule 4.22.4). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor CustomSetterWithoutInitializer = new(
            id: "SILK2137",
            title: "Property must have an initializer",
            messageFormat: "Property '{0}' must have an initializer because it has a backing field and a custom setter",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A property that construction leaves unassigned (rule 4.6.3). Arguments: the property's name, and the advice to mark it
        /// <c>abstract</c>, or nothing.
        /// </summary>
        public static readonly DiagnosticDescriptor PropertyNotInitialized = new(
            id: "SILK2138",
            title: "Property is not assigned",
            messageFormat: "Property '{0}' must be assigned by an initializer or an 'init' block{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A setter whose parameter is written with another type than the property's (rule 4.22.5). Argument: the property's type.</summary>
        public static readonly DiagnosticDescriptor SetterParameterType = new(
            id: "SILK2139",
            title: "Setter parameter of another type",
            messageFormat: "The setter's parameter must have the property's type '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A local or parameter named <c>field</c> in an accessor (rule 4.22).</summary>
        public static readonly DiagnosticDescriptor FieldDeclared = new(
            id: "SILK2140",
            title: "'field' is a keyword",
            messageFormat: "'field' is a keyword inside a property accessor and cannot be declared",
            severity: DiagnosticSeverity.Error);

        /// <summary>An assignment of <c>field</c> in the getter of a <c>let</c> property (rule 4.22). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor CannotAssignToFieldOfLet = new(
            id: "SILK2141",
            title: "Cannot assign to the 'field' of a 'let'",
            messageFormat: "Cannot assign to 'field' because property '{0}' is declared with 'let'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A getter with a path that returns nothing (rule 4.22.5). Arguments: the property's name and type.</summary>
        public static readonly DiagnosticDescriptor MissingValueOfGetter = new(
            id: "SILK2142",
            title: "Missing value of a getter",
            messageFormat: "The getter of '{0}' must return a value of type '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A property read, while its object is created, where it may not be assigned yet (rule 4.6.3). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor PropertyUsedBeforeAssigned = new(
            id: "SILK2143",
            title: "Property used before it is assigned",
            messageFormat: "Property '{0}' must be assigned before it is used",
            severity: DiagnosticSeverity.Error);

        /// <summary>A use of an object of which a property is not assigned yet (rule 4.6.3). Arguments: the member that is used, or <c>self</c>, and the property's name.</summary>
        public static readonly DiagnosticDescriptor UsedBeforeObjectAssigned = new(
            id: "SILK2144",
            title: "Object used before it is assigned",
            messageFormat: "'{0}' cannot be used until property '{1}' is assigned",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>return</c> in code that runs as part of construction (rule 4.6.4). Argument: where it is.</summary>
        public static readonly DiagnosticDescriptor ReturnNotAllowed = new(
            id: "SILK2145",
            title: "'return' is not allowed",
            messageFormat: "'return' is not allowed in {0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An additional constructor that may end, at its last statement or a <c>return</c>, without
        /// having assigned a property (rules 4.6.3 and 4.6.4). Argument: the property's name.
        /// </summary>
        public static readonly DiagnosticDescriptor ConstructorLeavesPropertyUnassigned = new(
            id: "SILK2146",
            title: "Constructor does not assign a property",
            messageFormat: "This constructor must assign property '{0}' on every path",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>return</c> with a value in a constructor (rule 4.6.4).</summary>
        public static readonly DiagnosticDescriptor ConstructorReturnsValue = new(
            id: "SILK2147",
            title: "Constructor returns a value",
            messageFormat: "A constructor cannot return a value",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An additional constructor that does not delegate, in a type with a primary constructor
        /// (rule 4.6). Argument: the type's name.
        /// </summary>
        public static readonly DiagnosticDescriptor ConstructorMustDelegate = new(
            id: "SILK2148",
            title: "Constructor does not call the primary one",
            messageFormat: "A constructor of '{0}' must call another one with ': self(...)' because '{0}' has a primary constructor",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <see cref="ConstructorMustDelegate"/> without parameters, which may be meant as an
        /// initializer block (rule 4.6.1). Argument: the type's name.
        /// </summary>
        public static readonly DiagnosticDescriptor ConstructorWithoutParametersMustDelegate = new(
            id: "SILK2149",
            title: "Constructor does not call the primary one",
            messageFormat: "A constructor of '{0}' must call another one with ': self(...)' because '{0}' has a primary constructor; for code that always runs, write 'init {{ ... }}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A call of a constructor on <c>self</c> or another value, or <c>self(...)</c> in the body of a constructor: only the header of one can call another (rule 4.6). Argument: where it is called, and advice.</summary>
        public static readonly DiagnosticDescriptor ConstructorCalledOutsideHeader = new(
            id: "SILK2150",
            title: "Constructor called outside a header",
            messageFormat: "A constructor is called {0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A use of the object in the arguments of <c>self(...)</c> (rule 4.6). Argument: the member that is used, or <c>self</c>.</summary>
        public static readonly DiagnosticDescriptor SelfInDelegation = new(
            id: "SILK2151",
            title: "Object used before it exists",
            messageFormat: "'{0}' cannot be used in the arguments of 'self(...)', which run before the object exists",
            severity: DiagnosticSeverity.Error);

        /// <summary>A constructor that delegates to itself, directly or through others (rule 4.6). Argument: the type's name.</summary>
        public static readonly DiagnosticDescriptor DelegationCycle = new(
            id: "SILK2152",
            title: "Constructors delegate in a cycle",
            messageFormat: "The constructors of '{0}' delegate to each other in a cycle",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A declaration that can be used where a type that it shows is not visible (rule 4.5.3).
        /// Arguments: the declaration and its visibility, and the type and its visibility.
        /// </summary>
        public static readonly DiagnosticDescriptor ShowsLessVisibleType = new(
            id: "SILK2160",
            title: "Declaration shows a less visible type",
            messageFormat: "'{0}' is '{1}' but shows the type '{2}', which is '{3}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A visibility modifier on a setter that restricts nothing (rule 4.22.6). Arguments: the property, whether the setter must or cannot be less visible, the visibility of the property, and advice or nothing.</summary>
        public static readonly DiagnosticDescriptor SetterNotLessVisible = new(
            id: "SILK2161",
            title: "Setter is not less visible than its property",
            messageFormat: "The setter of '{0}' {1} less visible than the property, which is '{2}'{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>Two modifiers of which a declaration has at most one (rule 4.5.5). Arguments: the modifiers.</summary>
        public static readonly DiagnosticDescriptor ModifiersCannotBeCombined = new(
            id: "SILK2162",
            title: "Modifiers cannot be combined",
            messageFormat: "'{0}' and '{1}' cannot be combined",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An override with another visibility than the member it overrides (rule 4.9.2). Arguments: the
        /// member, its visibility, and the type that declares it.
        /// </summary>
        public static readonly DiagnosticDescriptor OverrideVisibilityMismatch = new(
            id: "SILK2163",
            title: "Override has another visibility",
            messageFormat: "'{0}' must be '{1}' like '{2}.{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A setter without <c>mutating</c> that changes its struct (rule 4.22.2). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor SetterMissingMutating = new(
            id: "SILK2164",
            title: "Setter is not 'mutating'",
            messageFormat: "The setter of '{0}' changes the struct; mark it 'mutating'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A change to the struct in a getter (rule 4.22.2). Argument: the property's name.</summary>
        public static readonly DiagnosticDescriptor GetterChangesStruct = new(
            id: "SILK2165",
            title: "Getter changes the struct",
            messageFormat: "The getter of '{0}' cannot change the struct",
            severity: DiagnosticSeverity.Error);

        /// <summary>An assignment of <c>self</c> in an initializer block, a constructor or a property initializer of a struct (rule 4.4.4). Argument: advice, or nothing.</summary>
        public static readonly DiagnosticDescriptor CannotAssignToSelfInConstruction = new(
            id: "SILK2166",
            title: "'self' assigned during construction",
            messageFormat: "Cannot assign to 'self' during construction{0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A top-level property with a backing field and no initializer (rule 4.22.7). Argument: its name.</summary>
        public static readonly DiagnosticDescriptor TopLevelPropertyWithoutInitializer = new(
            id: "SILK2175",
            title: "Top-level property has no initializer",
            messageFormat: "Top-level property '{0}' must have an initializer",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A top-level property that the initializer of itself or of an earlier one names, which runs
        /// before it has its value (rule 4.22.7). Argument: its name.
        /// </summary>
        public static readonly DiagnosticDescriptor TopLevelPropertyUsedBeforeInitialized = new(
            id: "SILK2176",
            title: "Top-level property used before it is initialized",
            messageFormat: "'{0}' cannot be used in this initializer because it is not initialized yet",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use in the initializer of a top-level property of a function that reads that property or a later
        /// one, which does not have its value yet (rule 4.22.7). Arguments: the function, the property that it reads, and
        /// the advice, which is empty where moving that property would not help.
        /// </summary>
        public static readonly DiagnosticDescriptor TopLevelPropertyReadBeforeInitialized = new(
            id: "SILK2364",
            title: "Top-level property read before it is initialized",
            messageFormat: "'{0}' reads '{1}' before it is initialized{2}",
            severity: DiagnosticSeverity.Warning);

        /// <summary>A member with a leading dot where no type is expected (rule 5.5.13). Arguments: its name, and what to do, if anything.</summary>
        public static readonly DiagnosticDescriptor MemberOfUnknownType = new(
            id: "SILK2183",
            title: "Type of a member is not known",
            messageFormat: "Nothing here says which type '.{0}' is a member of{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member with a leading dot that is not of the expected type (rule 5.5.13). Arguments: the
        /// expected type, the member, the type of the member, and the advice, or nothing if no name leads to the expected type.
        /// </summary>
        public static readonly DiagnosticDescriptor MemberOfOtherType = new(
            id: "SILK2184",
            title: "Member is not of the expected type",
            messageFormat: "'{0}.{1}' has type '{2}', and only a member of type '{0}' can be used here without its type{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A class that extends one of the program that is neither <c>open</c> nor <c>abstract</c> (rule 4.7). Arguments: that class, and the modifier that <c>open</c> replaces or nothing.</summary>
        public static readonly DiagnosticDescriptor FinalClassExtended = new(
            id: "SILK2186",
            title: "Final class extended",
            messageFormat: "Class '{0}' is final and cannot be extended; declare it 'open'{1} to allow subclasses",
            severity: DiagnosticSeverity.Error);

        /// <summary>A type that no class can extend, or not the one that lists it (rule 4.7.1). Arguments: the type and the reason.</summary>
        public static readonly DiagnosticDescriptor CannotExtendType = new(
            id: "SILK2187",
            title: "Type cannot be extended",
            messageFormat: "Cannot extend '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A second base class in the header of a class (rule 4.7.1). Arguments: the class and its first base class.</summary>
        public static readonly DiagnosticDescriptor SeveralBaseClasses = new(
            id: "SILK2188",
            title: "Several base classes",
            messageFormat: "Class '{0}' can have only one base class; it already extends '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A type that inherits from itself, directly or through other types (rule 4.7.1). Argument: the type.</summary>
        public static readonly DiagnosticDescriptor BaseTypeCycle = new(
            id: "SILK2189",
            title: "Type inherits from itself",
            messageFormat: "The base types of '{0}' lead back to '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A base class without the call of its constructor that the header must have (rule 4.7.2). Arguments: the base class, by its name and in code.</summary>
        public static readonly DiagnosticDescriptor BaseConstructorNotCalled = new(
            id: "SILK2190",
            title: "Base constructor is not called",
            messageFormat: "Base class '{0}' must be called with parentheses: '{1}(...)'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use of the object in the arguments of the base constructor (rule 4.7.2). Argument: the member
        /// that is used, or <c>self</c> or <c>super</c>.
        /// </summary>
        public static readonly DiagnosticDescriptor SelfInBaseArguments = new(
            id: "SILK2191",
            title: "Object used before it exists",
            messageFormat: "'{0}' cannot be used in the arguments of the base constructor, which run before the object exists",
            severity: DiagnosticSeverity.Error);

        /// <summary>An <c>open</c> member of a class that no other can extend (rule 4.8.1). Arguments: the member, the class, and how to declare that.</summary>
        public static readonly DiagnosticDescriptor OpenMemberOfFinalClass = new(
            id: "SILK2192",
            title: "'open' member of a final class",
            messageFormat: "'{0}' is 'open', but class '{1}' cannot be extended; declare the class {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>An <c>abstract</c> member of a class that is not <c>abstract</c> (rule 4.8.1). Arguments: the member, the class, and the modifier that <c>abstract</c> replaces or nothing.</summary>
        public static readonly DiagnosticDescriptor AbstractMemberOfConcreteClass = new(
            id: "SILK2193",
            title: "'abstract' member of a class that is not",
            messageFormat: "'{0}' is 'abstract', but class '{1}' is not; declare the class 'abstract'{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>An <c>abstract</c> member with something that only its overrides can have. Arguments: the member and the part.</summary>
        public static readonly DiagnosticDescriptor AbstractMemberWithPart = new(
            id: "SILK2194",
            title: "'abstract' member with a body",
            messageFormat: "Abstract member '{0}' cannot have {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A method of a class without a body that is not <c>abstract</c>. Arguments: its name, and the advice to mark it or nothing.</summary>
        public static readonly DiagnosticDescriptor MethodMissingBody = new(
            id: "SILK2195",
            title: "Missing body of a method",
            messageFormat: "Method '{0}' must have a body{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An <c>override</c> of a member that cannot be overridden (rules 4.8 and 4.9.6). Arguments: the type that
        /// declares the member, its name and the reason.
        /// </summary>
        public static readonly DiagnosticDescriptor CannotOverride = new(
            id: "SILK2196",
            title: "Member cannot be overridden",
            messageFormat: "Cannot override '{0}.{1}' because {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An override without a type that needs that of the member it overrides (rule 4.9.1): the one inferred from its body or
        /// initializer is another, although that would fit, or it has a body in braces. Arguments: the name, that it has no type or
        /// which one is inferred, the type that declares the member, the type there, what the override lacks, and the type in code.
        /// </summary>
        public static readonly DiagnosticDescriptor OverrideNeedsType = new(
            id: "SILK2197",
            title: "'override' needs a type",
            messageFormat: "'{0}' {1}, but '{2}.{0}' returns '{3}'; add the {4} ': {5}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A class that can be created but leaves out members that it must override (rule 4.24). Arguments: the class, the list
        /// of members, and the advice to list an interface, or nothing.
        /// </summary>
        public static readonly DiagnosticDescriptor MembersNotImplemented = new(
            id: "SILK2198",
            title: "Members are not implemented",
            messageFormat: "'{0}' does not implement {1}{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A default value in an override, which has those of the member that it overrides (rule 4.9.3). Argument: the parameter.</summary>
        public static readonly DiagnosticDescriptor DefaultValueInOverride = new(
            id: "SILK2199",
            title: "Default value in an override",
            messageFormat: "Parameter '{0}' cannot have a default value in an override; the overridden member declares the defaults",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>let</c> or <c>var</c> in a primary constructor that would hide an inherited property (rule 4.9.4). Arguments:
        /// the name, the type that declares the inherited property, the code of the parameter, and what is before that, which makes it a property.
        /// </summary>
        public static readonly DiagnosticDescriptor ConstructorPropertyHidesInherited = new(
            id: "SILK2200",
            title: "Constructor property hides an inherited one",
            messageFormat: "Property '{0}' would hide '{1}.{0}'; write '{2}' without '{3}' for a plain constructor parameter",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An <c>override</c> with other parameters than a .NET method of its name, of which Silk cannot show the
        /// signature. Arguments: its own signature, the type that declares the .NET method, and the name.
        /// </summary>
        public static readonly DiagnosticDescriptor OverridesOtherParameters = new(
            id: "SILK2201",
            title: "'override' with other parameters than a .NET method",
            messageFormat: "'{0}' overrides nothing; '{1}' declares '{2}' with other parameters",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A property with another type than the one it overrides, where either has a setter (rule 4.9.1). Arguments: the
        /// name, the type of the overridden property, and the type that declares it.
        /// </summary>
        public static readonly DiagnosticDescriptor OverridePropertyTypeMismatch = new(
            id: "SILK2210",
            title: "'override' with another property type",
            messageFormat: "Property '{0}' must have type '{1}' like '{2}.{0}', because it has a setter",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A property without a setter that overrides one with a setter (rule 4.9.5). Arguments: the name, what it needs, the type
        /// that declares the overridden property, and what that one has.
        /// </summary>
        public static readonly DiagnosticDescriptor OverrideWithoutSetter = new(
            id: "SILK2211",
            title: "'override' without a setter",
            messageFormat: "Property '{0}' must {1} because '{2}.{0}' has {3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>private</c> setter that no subclass could override (rule 4.9.5). Arguments: the modifier of the property and its name.</summary>
        public static readonly DiagnosticDescriptor PrivateSetterOfOverridableProperty = new(
            id: "SILK2212",
            title: "'private' setter of a property that can be overridden",
            messageFormat: "'{0}' property '{1}' cannot have a 'private' setter",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A setter with another visibility than the one it overrides (rule 4.9.5). Arguments: the property, the
        /// visibility of the overridden setter, the type that declares it, and advice or nothing.
        /// </summary>
        public static readonly DiagnosticDescriptor OverrideSetterVisibilityMismatch = new(
            id: "SILK2213",
            title: "Setter of an 'override' with another visibility",
            messageFormat: "The setter of '{0}' must be '{1}' like that of '{2}.{0}'{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>An interface that a header lists again (rule 4.7.1). Argument: the interface.</summary>
        public static readonly DiagnosticDescriptor InterfaceListedTwice = new(
            id: "SILK2220",
            title: "Interface listed twice",
            messageFormat: "Interface '{0}' is listed more than once",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A type other than an interface in the header of a struct or an interface (rule 4.7.1). Arguments: the struct or
        /// interface, and the type that it lists.
        /// </summary>
        public static readonly DiagnosticDescriptor ListsOnlyInterfaces = new(
            id: "SILK2221",
            title: "Base type is not an interface",
            messageFormat: "'{0}' can list only interfaces, and '{1}' is not an interface",
            severity: DiagnosticSeverity.Error);

        /// <summary>Constructor arguments after an interface in a header (rule 4.7.1). Argument: the interface.</summary>
        public static readonly DiagnosticDescriptor InterfaceWithParentheses = new(
            id: "SILK2222",
            title: "Interface has no constructor",
            messageFormat: "Interface '{0}' has no constructor; remove the parentheses",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member that implements one of an interface without saying so (rule 4.9), or that has the name of one with a body but
        /// a type that none of its implementations can have. Arguments: the member's name, what is wrong, the interface, and advice
        /// or nothing.
        /// </summary>
        public static readonly DiagnosticDescriptor MissingOverrideOfInterfaceMember = new(
            id: "SILK2223",
            title: "Missing 'override'",
            messageFormat: "'{0}' {1} '{2}.{0}'{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>Something in an interface that only other types have (rule 4.10.2). Argument: what it is.</summary>
        public static readonly DiagnosticDescriptor InterfaceCannotHave = new(
            id: "SILK2224",
            title: "Not allowed in an interface",
            messageFormat: "An interface cannot have {0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// Two inherited members with the same name and parameters that no one member can implement (rule 4.9.1). Arguments:
        /// the type that inherits them, and the members with their types.
        /// </summary>
        public static readonly DiagnosticDescriptor NoCommonReturnType = new(
            id: "SILK2225",
            title: "Inherited members do not fit together",
            messageFormat: "'{0}' cannot inherit both '{1}' and '{2}' because no return type fits both",
            severity: DiagnosticSeverity.Error);

        /// <summary>An interface member that the type cannot implement, or no program yet. Arguments: the type, the member with its interface, and the reason.</summary>
        public static readonly DiagnosticDescriptor CannotImplement = new(
            id: "SILK2226",
            title: "Interface member cannot be implemented",
            messageFormat: "'{0}' cannot implement '{1}' because {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use of a member that a type inherits from several interfaces, where none fits better (rule 4.9.1). Arguments:
        /// the member's name and the first two interfaces.
        /// </summary>
        public static readonly DiagnosticDescriptor AmbiguousInterfaceMember = new(
            id: "SILK2227",
            title: "Ambiguous interface member",
            messageFormat: "'{0}' is ambiguous between '{1}.{0}' and '{2}.{0}'; convert the value to one of these interfaces first",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>super</c> that is used as a value (rule 5.5.9).</summary>
        public static readonly DiagnosticDescriptor SuperWithoutMember = new(
            id: "SILK2230",
            title: "'super' without a member",
            messageFormat: "'super' must be followed by '.' and a member",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>super</c> in code that no type is around (rule 5.5.9).</summary>
        public static readonly DiagnosticDescriptor SuperOutsideMember = new(
            id: "SILK2231",
            title: "'super' outside a member",
            messageFormat: "'super' can only be used in a member of a class, struct or interface",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>super</c> in the default value of a parameter (rule 4.16.4).</summary>
        public static readonly DiagnosticDescriptor SuperInDefaultValue = new(
            id: "SILK2232",
            title: "'super' in a default value",
            messageFormat: "'super' cannot be used in a default value",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>super&lt;T&gt;</c> with a type that the type around it does not list (rule 5.5.9). Arguments: the type
        /// around it and the type between the angle brackets.
        /// </summary>
        public static readonly DiagnosticDescriptor SuperTypeNotListed = new(
            id: "SILK2233",
            title: "'super' of a type that is not listed",
            messageFormat: "'{0}' does not list '{1}' as a base type, so 'super<{1}>' is not available",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use of an <c>abstract</c> member on <c>super</c>, which has no implementation to run (rule 5.5.9). Arguments:
        /// the type that declares the member, and its name.
        /// </summary>
        public static readonly DiagnosticDescriptor AbstractMemberOfSuper = new(
            id: "SILK2234",
            title: "'super' call of an 'abstract' member",
            messageFormat: "Cannot call '{0}.{1}' with 'super' because it is abstract",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>self@T</c> or <c>super@T</c> with a name that no type around it has (rule 5.5.10). Argument: the name.</summary>
        public static readonly DiagnosticDescriptor UnknownTypeLabel = new(
            id: "SILK2235",
            title: "No enclosing type of the name",
            messageFormat: "There is no enclosing type named '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>self@T</c> or <c>super@T</c> with a type further out, whose object a nested one does not hold (rule 5.5.10). Argument: that type.</summary>
        public static readonly DiagnosticDescriptor TypeLabelWithoutObject = new(
            id: "SILK2236",
            title: "Enclosing type without an object",
            messageFormat: "'{0}' has no object here; a nested class does not hold an object of the class around it",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// The arguments of a base constructor in the header of a class that has only <c>init(...)</c> constructors
        /// (rule 4.7.2). Arguments: the class, and its base class in code.
        /// </summary>
        public static readonly DiagnosticDescriptor BaseConstructorCalledInHeader = new(
            id: "SILK2240",
            title: "Base constructor called in the header",
            messageFormat: "'{0}' calls its base constructor with ': super(...)'; list '{1}' without parentheses",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>super.init(...)</c>, or a <c>super(...)</c> outside a header: only a header can call a base constructor (rule 4.7.2). Argument: where it is called, and advice.</summary>
        public static readonly DiagnosticDescriptor BaseCallOutsideHeader = new(
            id: "SILK2241",
            title: "Base constructor called outside a header",
            messageFormat: "A base constructor is called {0}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>: super(...)</c> in a class whose own header calls the base constructor (rule 4.7.2).</summary>
        public static readonly DiagnosticDescriptor BaseCallWithPrimaryConstructor = new(
            id: "SILK2242",
            title: "': super(...)' in a class with a primary constructor",
            messageFormat: "A class with a primary constructor calls its base constructor in the class header, not with ': super(...)'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>: super(...)</c> in a type that lists no base class (rule 4.7.2). Argument: the type.</summary>
        public static readonly DiagnosticDescriptor BaseCallWithoutBaseClass = new(
            id: "SILK2243",
            title: "': super(...)' without a base class",
            messageFormat: "'{0}' has no base class whose constructor 'super(...)' could call",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A constructor without <c>: super(...)</c>, where the base class has none that could be called for it
        /// (rule 4.7.2). Arguments: what is wrong, the base class, and which constructor that does not have.
        /// </summary>
        public static readonly DiagnosticDescriptor BaseCallMissing = new(
            id: "SILK2244",
            title: "Missing ': super(...)'",
            messageFormat: "The constructor {0} because '{1}' has no accessible constructor{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use on <c>self</c> of a member that a subclass can override, in the code that creates the object (rule 4.7.4).
        /// Argument: the member.
        /// </summary>
        public static readonly DiagnosticDescriptor OverridableMemberInConstruction = new(
            id: "SILK2245",
            title: "Member that can be overridden is used during construction",
            messageFormat: "Using '{0}' during construction runs a subclass's override before the subclass's own properties are assigned",
            severity: DiagnosticSeverity.Warning);

        /// <summary>
        /// A member that a value does not have, where the value hides a type or namespace of its name that has the member
        /// (rule 6.26.3). Arguments: the type of the value, the member, the name of the value, and what the value hides, a
        /// type or a namespace.
        /// </summary>
        public static readonly DiagnosticDescriptor UnknownMemberOfHidingValue = new(
            id: "SILK2250",
            title: "Unknown member of a value that hides a type or namespace",
            messageFormat: "The type '{0}' has no member named '{1}'; '{2}' is a value here, not a {3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A static member used through a value, where the value hides a type or namespace of its name that has a member of
        /// that name too (rule 6.26.3). Arguments: as for <see cref="UnknownMemberOfHidingValue"/>.
        /// </summary>
        public static readonly DiagnosticDescriptor StaticMemberOfHidingValue = new(
            id: "SILK2251",
            title: "Static member of a value that hides a type or namespace",
            messageFormat: "'{0}.{1}' is static, and '{2}' is a value here, not a {3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>protected</c> member that a subclass uses on an object that may be of another class (rule 4.5.6). Arguments:
        /// the type that declares the member, the member, and the subclass.
        /// </summary>
        public static readonly DiagnosticDescriptor ProtectedMemberOfOtherReceiver = new(
            id: "SILK2255",
            title: "Protected member of an object that is not of the subclass",
            messageFormat: "'{0}.{1}' is protected; in '{2}' it needs a receiver of type '{2}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>private</c> member of an interface that nothing could implement (rule 4.10.2).</summary>
        public static readonly DiagnosticDescriptor PrivateInterfaceMemberWithoutBody = new(
            id: "SILK2265",
            title: "'private' interface member without a body",
            messageFormat: "A 'private' interface member must have a body",
            severity: DiagnosticSeverity.Error);

        /// <summary>A default property of an interface with a body for only one of its accessors (rule 4.10.1). Argument: its name.</summary>
        public static readonly DiagnosticDescriptor DefaultPropertyWithoutBody = new(
            id: "SILK2266",
            title: "Accessor of a default property without a body",
            messageFormat: "Default property '{0}' needs a body for every accessor",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// Members with the same name and parameters that a type inherits from several interfaces, one of them with a body
        /// (rule 4.11). Arguments: the type, the member's name, two of the interfaces, and what to do.
        /// </summary>
        public static readonly DiagnosticDescriptor SeveralDefaults = new(
            id: "SILK2267",
            title: "Member inherited from several interfaces",
            messageFormat: "'{0}' inherits '{1}' from both '{2}' and '{3}'{4}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member that stands for two others which both declare default values (rule 4.9.3). Arguments: its name, and the
        /// two with the types that declare them.
        /// </summary>
        public static readonly DiagnosticDescriptor SeveralDefaultValues = new(
            id: "SILK2268",
            title: "Default values from several declarations",
            messageFormat: "'{0}' takes default values from both '{1}' and '{2}'; only one of them may declare defaults",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member used on <c>super</c> that several interfaces have a body for (rule 5.5.9). Arguments: its name, the
        /// list of members, and how to name one of them, if there is a way.
        /// </summary>
        public static readonly DiagnosticDescriptor AmbiguousSuperMember = new(
            id: "SILK2269",
            title: "Ambiguous member on 'super'",
            messageFormat: "'super.{0}' could mean {1}{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A type test or cast that no value can pass (rule 3.15.2). Arguments: the type of the value and the type after
        /// <c>is</c>, <c>!is</c> or <c>as</c>.
        /// </summary>
        public static readonly DiagnosticDescriptor TypeTestNeverSucceeds = new(
            id: "SILK2275",
            title: "Type test that can never succeed",
            messageFormat: "A value of type '{0}' can never be a '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>A type test of a value whose type already answers it (rule 3.15.2). Argument: the result.</summary>
        public static readonly DiagnosticDescriptor TypeTestAlwaysSame = new(
            id: "SILK2276",
            title: "Type test that always has the same result",
            messageFormat: "The result of this test is always '{0}'",
            severity: DiagnosticSeverity.Warning);

        /// <summary>
        /// An <c>as</c> or <c>as?</c> between two numeric types (rule 3.15). Arguments: the operator, and the advice how to convert the
        /// number, or nothing.
        /// </summary>
        public static readonly DiagnosticDescriptor CastBetweenNumbers = new(
            id: "SILK2277",
            title: "Cast between numeric types",
            messageFormat: "'{0}' does not convert numbers{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A type test or cast to a type without values (rule 3.15.2). Arguments: the type and the operator.</summary>
        public static readonly DiagnosticDescriptor TestedTypeHasNoValues = new(
            id: "SILK2278",
            title: "Type test for a type without values",
            messageFormat: "'{0}' cannot follow '{1}' because it has no values to test for",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// The name of a member after the type of a test or cast, where only a nested type can be (rule 3.15.3). Arguments: the
        /// type, as the program qualifies it, the name, what to do before the cast, which is empty when there is one already,
        /// and the code that reads the member.
        /// </summary>
        public static readonly DiagnosticDescriptor TestedTypeHasNoNestedType = new(
            id: "SILK2279",
            title: "Member after the type of a test or cast",
            messageFormat: "'{0}' has no nested type '{1}'; {2}use '{3}' to read the member",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A default interface member used on a struct whose own implementations it may call and thereby change a copy (rule
        /// 4.4.1.2). Arguments: the interface, the default member, the struct, its <c>mutating</c> member, and what to do
        /// instead, which is empty when <c>super</c> reaches a default that a call through the interface would not run.
        /// </summary>
        public static readonly DiagnosticDescriptor DefaultChangesCopy = new(
            id: "SILK2285",
            title: "Default member would change a copy of a struct",
            messageFormat: "Calling the default '{0}.{1}' would change a copy of '{2}', because its '{3}' is 'mutating'{4}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member of <c>Any</c> used on <c>super</c> in a struct or an interface (rule 5.5.9). Arguments: the kind of type
        /// and the member.
        /// </summary>
        public static readonly DiagnosticDescriptor SuperOutsideClassReachesOnlyDefaults = new(
            id: "SILK2286",
            title: "Member of 'Any' on 'super' outside a class",
            messageFormat: "In {0}, 'super' reaches only the defaults of interfaces, and '{1}' is a member of 'Any'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A default value of an interface method that a call on a struct uses, and that may change the copy of the struct that
        /// it is computed on, which loses the change (rule 4.4.1.2). Arguments: the parameter, the struct, and its <c>mutating</c>
        /// member.
        /// </summary>
        public static readonly DiagnosticDescriptor DefaultValueChangesCopy = new(
            id: "SILK2290",
            title: "Default value may change a copy of a struct",
            messageFormat: "The default value of '{0}' may change a copy of '{1}', because '{1}.{2}' is 'mutating'; pass an argument for it",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member with a listed interface before its name that is not marked <c>override</c> (rule 4.10.6). Argument:
        /// the member with the interface.
        /// </summary>
        public static readonly DiagnosticDescriptor ExplicitMemberMissingOverride = new(
            id: "SILK2310",
            title: "Explicit implementation without 'override'",
            messageFormat: "'{0}' must be marked 'override' because it implements an interface member",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An implementation of a member of an interface that the type neither lists nor has through one that it lists: an
        /// explicit one (rule 4.10.6), or one for an interface that only a base class which is not from Silk has (rule 4.10.3). Arguments: the
        /// type, the interface, and the member with the interface.
        /// </summary>
        public static readonly DiagnosticDescriptor InterfaceNotListed = new(
            id: "SILK2311",
            title: "Implementation of an interface that is not listed",
            messageFormat: "'{0}' does not list '{1}', so it cannot implement '{2}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An <c>override</c> with another type than an interface before its name (rule 4.10.6). Argument: the type.
        /// </summary>
        public static readonly DiagnosticDescriptor ExplicitInterfaceExpected = new(
            id: "SILK2312",
            title: "No interface before the name of a member",
            messageFormat: "Only an interface can stand before the name of a member, and '{0}' is not one",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An explicit implementation of a member that the interface does not declare itself (rule 4.10.6). Arguments:
        /// the interface, the member with the interface, and the member of the name that it has, or nothing if there are several.
        /// </summary>
        public static readonly DiagnosticDescriptor ExplicitMemberImplementsNothing = new(
            id: "SILK2313",
            title: "Explicit implementation of no member",
            messageFormat: "'{0}' has no member that '{1}' could implement{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A modifier that says where an explicit implementation can be used or overridden (rule 4.10.6). Arguments: the
        /// member with the interface, the modifier and the interface.
        /// </summary>
        public static readonly DiagnosticDescriptor ModifierOfExplicitMember = new(
            id: "SILK2314",
            title: "Modifier of an explicit implementation",
            messageFormat: "'{0}' cannot be '{1}', because it can be used only through '{2}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A use of an interface member on a type that implements it explicitly (rule 4.10.6). Arguments: the type that
        /// implements it, the member with the interface, or without it if several have one, the list of interfaces, and what to do instead,
        /// if something works there.
        /// </summary>
        public static readonly DiagnosticDescriptor ExplicitMemberUsedOnType = new(
            id: "SILK2315",
            title: "Use of an explicit implementation without its interface",
            messageFormat: "'{0}' implements '{1}' only for {2}{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An explicit implementation with a setter that no code could call (rule 4.10.6). Argument: the property with
        /// the interface.
        /// </summary>
        public static readonly DiagnosticDescriptor ExplicitPropertyWithSetter = new(
            id: "SILK2316",
            title: "Setter of an explicit implementation",
            messageFormat: "'{0}' cannot have a setter, because the interface property has none",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A property with an interface before its name in a primary constructor (rule 4.10.6). Arguments: the property
        /// with the interface, and the type.
        /// </summary>
        public static readonly DiagnosticDescriptor ExplicitPropertyInConstructor = new(
            id: "SILK2317",
            title: "Explicit implementation in a primary constructor",
            messageFormat: "'{0}' cannot be declared in a primary constructor; declare it in the body of '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A stored explicit implementation without an initializer (rule 4.10.6). Argument: the property with the
        /// interface.
        /// </summary>
        public static readonly DiagnosticDescriptor ExplicitPropertyWithoutValue = new(
            id: "SILK2318",
            title: "Explicit implementation without a value",
            messageFormat: "'{0}' must have an initializer or an accessor with a body, because no other code can give it a value",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// An <c>override</c> of an interface member that the type implements or inherits explicitly (rule 4.10.6).
        /// Arguments: the member, the type that implements it, and the explicit implementation.
        /// </summary>
        public static readonly DiagnosticDescriptor OverridesExplicitImplementation = new(
            id: "SILK2319",
            title: "Override of an explicit implementation",
            messageFormat: "'{0}' overrides nothing; '{1}' implements '{2}' explicitly",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A second explicit implementation of one interface member in a type (rule 4.10.6). Arguments: the type, and the
        /// first implementation.
        /// </summary>
        public static readonly DiagnosticDescriptor ImplementedExplicitlyTwice = new(
            id: "SILK2320",
            title: "Second explicit implementation of a member",
            messageFormat: "'{0}' already implements '{1}' explicitly",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A method that .NET would take for an accessor of an interface property, or an accessor that it would take for an
        /// interface method (rule 4.10.7). Arguments: the member, the one of the interface, and advice or nothing.
        /// </summary>
        public static readonly DiagnosticDescriptor AccessorForMethod = new(
            id: "SILK2330",
            title: "Accessor for an interface method, or method for an accessor",
            messageFormat: "The {0} cannot implement the {1}{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A class or struct whose member wins over an interface member (rule 4.11) but is not <c>public</c>, so that it cannot
        /// implement it (rule 4.9.2). Arguments: the member and the one of the interface, each after its type and, where the name
        /// is not enough, with its parameter types, the visibility, and what to do.
        /// </summary>
        public static readonly DiagnosticDescriptor ImplementationNotPublic = new(
            id: "SILK2340",
            title: "Member that is not public for an interface member",
            messageFormat: "'{0}' cannot implement '{1}' because it is {2}; {3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A static property, field, constant or nested type that an interface has from two unrelated ones (rule 5.5.11).
        /// Arguments: its name, the two interfaces, and the advice, or nothing if no name leads to one of them.
        /// </summary>
        public static readonly DiagnosticDescriptor AmbiguousStaticMember = new(
            id: "SILK2350",
            title: "Ambiguous static member",
            messageFormat: "'{0}' is ambiguous between '{1}.{0}' and '{2}.{0}'{3}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member of a value that may be null, which has none of its own (rule 7.3.1). Arguments: the member, the type, and what to use.
        /// </summary>
        public static readonly DiagnosticDescriptor MemberOfNullable = new(
            id: "SILK2351",
            title: "Member of a value that may be null",
            messageFormat: "Cannot use '{0}' on a value of type '{1}' because it may be null; use {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>A subscript of a value that may be null (rule 7.3.1). Arguments: the type, and what to use.</summary>
        public static readonly DiagnosticDescriptor SubscriptOfNullable = new(
            id: "SILK2352",
            title: "Subscript of a value that may be null",
            messageFormat: "Cannot index a value of type '{0}' because it may be null; use {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// <c>null</c> where a type that is not nullable is expected (rule 5.5). Arguments: the type, and what to use instead, if it can be nullable.
        /// </summary>
        public static readonly DiagnosticDescriptor NullToNonNullable = new(
            id: "SILK2353",
            title: "Null for a type that is not nullable",
            messageFormat: "'null' cannot be converted to '{0}'{1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A variable, property or function without a type annotation whose value is <c>null</c> (rule 5.5). Argument: its name.
        /// </summary>
        public static readonly DiagnosticDescriptor TypeInferredFromNull = new(
            id: "SILK2354",
            title: "Type inferred from null",
            messageFormat: "The type of '{0}' cannot be inferred from 'null'; add a type annotation",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>null</c> where nothing gives it a type (rule 5.5).</summary>
        public static readonly DiagnosticDescriptor NullWithoutType = new(
            id: "SILK2355",
            title: "Null without a type",
            messageFormat: "'null' has no type; write a value here instead",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>Unit?</c> or <c>Nothing?</c> (rule 3.7.1). Argument: the type without its <c>?</c>.</summary>
        public static readonly DiagnosticDescriptor TypeCannotBeNullable = new(
            id: "SILK2356",
            title: "Type that cannot be made nullable",
            messageFormat: "'{0}' cannot be made nullable",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>?.</c> after the name of a type or namespace (rule 5.5.8). Arguments: the operator, the name, and what it is the name of.
        /// </summary>
        public static readonly DiagnosticDescriptor SafeCallNeedsValue = new(
            id: "SILK2357",
            title: "Safe call without a value",
            messageFormat: "'{0}' needs a value on its left, but '{1}' is a {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A class or struct that overrides <c>Equals</c> but not <c>GetHashCode</c> (rules 4.4.6 and 4.9.6). Argument: its name.
        /// </summary>
        public static readonly DiagnosticDescriptor EqualsWithoutHashCode = new(
            id: "SILK2358",
            title: "Equals overridden without GetHashCode",
            messageFormat: "'{0}' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>++</c> or <c>--</c> on a safe call (rule 6.9.3.1). Arguments: the operator, and what to do instead.
        /// </summary>
        public static readonly DiagnosticDescriptor IncrementOfSafeCall = new(
            id: "SILK2359",
            title: "Increment of a safe call",
            messageFormat: "'{0}' cannot be applied to a safe call; {1}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A change of a struct in a nullable value (rule 4.4). Arguments: the value, its type, and what to do instead, if anything.
        /// </summary>
        public static readonly DiagnosticDescriptor CannotChangeNullable = new(
            id: "SILK2360",
            title: "Change of a struct in a nullable value",
            messageFormat: "Cannot change '{0}' in place because its type '{1}' is nullable{2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>?.</c>, <c>?[</c>, <c>??</c> or <c>!!</c> on a value that is never null (rule 7.11.1). Arguments: the operator, what it does, and the type of the value.
        /// </summary>
        public static readonly DiagnosticDescriptor UnneededNullOperator = new(
            id: "SILK2361",
            title: "Operator for null on a value that is never null",
            messageFormat: "'{0}' {1} because a value of type '{2}' is never null",
            severity: DiagnosticSeverity.Warning);

        /// <summary>
        /// A comparison of <c>null</c> with a value that is never null (rule 7.11.1). Arguments: its result, and the type of the value.
        /// </summary>
        public static readonly DiagnosticDescriptor NullComparisonAlwaysSame = new(
            id: "SILK2362",
            title: "Comparison with null always has the same result",
            messageFormat: "This comparison is always '{0}' because a value of type '{1}' is never null",
            severity: DiagnosticSeverity.Warning);

        /// <summary>
        /// A function whose parameter types differ from those of another one of the type or a supertype only in the <c>?</c> of
        /// reference types, so that both have the same .NET signature (rule 4.17.1). Argument: the name of the other one.
        /// </summary>
        public static readonly DiagnosticDescriptor OverloadsDifferOnlyInNull = new(
            id: "SILK2363",
            title: "Overloads differ only in what is nullable",
            messageFormat: "Function '{0}' is already declared; overloads cannot differ only in whether a reference type is nullable",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>??</c> after a range where only a range can stand, which is meant for its upper bound (rule 5.5.7.1). Arguments: the
        /// range, and how to write what is meant.
        /// </summary>
        public static readonly DiagnosticDescriptor CoalescingAfterRange = new(
            id: "SILK2365",
            title: "'??' applies to a whole range",
            messageFormat: "'??' applies to the whole range '{0}'; write '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>??</c> before a range where only a range can stand, which is meant for its lower bound (rule 5.5.7.1). Arguments: the
        /// range, and how to write what is meant.
        /// </summary>
        public static readonly DiagnosticDescriptor CoalescingBeforeRange = new(
            id: "SILK2366",
            title: "'??' takes a whole range as its right side",
            messageFormat: "'??' takes the whole range '{0}' as its right side; write '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>throw</c> of something that is no exception (rule 6.23). Arguments: the type of the operand, and the name of <c>Exception</c>.
        /// </summary>
        public static readonly DiagnosticDescriptor OnlyExceptionsCanBeThrown = new(
            id: "SILK2367",
            title: "Only an exception can be thrown",
            messageFormat: "Only an exception can be thrown; type '{0}' does not convert to '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>try</c> without <c>catch</c> or <c>finally</c> (rule 6.21.2).</summary>
        public static readonly DiagnosticDescriptor TryWithoutHandler = new(
            id: "SILK2368",
            title: "'try' without 'catch' or 'finally'",
            messageFormat: "'try' must be followed by a 'catch' or 'finally' block",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <c>catch</c> of something that is no exception (rule 6.21.4). Arguments: the name of <c>Exception</c>, and the type.
        /// </summary>
        public static readonly DiagnosticDescriptor CaughtTypeMustBeException = new(
            id: "SILK2369",
            title: "The type of a 'catch' must be an exception",
            messageFormat: "The type of a 'catch' must be '{0}' or a class derived from it, not '{1}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Cannot assign to the variable of a <c>catch</c> (rule 6.21.5). Argument: its name.</summary>
        public static readonly DiagnosticDescriptor CannotAssignToCatchVariable = new(
            id: "SILK2370",
            title: "Cannot assign to a catch variable",
            messageFormat: "Cannot assign to catch variable '{0}'; catch variables are immutable",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>catch</c> after one that handles all its exceptions (rule 6.21.6). Argument: the type of the earlier one.</summary>
        public static readonly DiagnosticDescriptor CatchNeverRuns = new(
            id: "SILK2371",
            title: "'catch' can never run",
            messageFormat: "This 'catch' can never run because an earlier 'catch' handles '{0}'",
            severity: DiagnosticSeverity.Warning);

        /// <summary>A jump out of a <c>finally</c> block (rule 6.22.3). Argument: the keyword of the jump.</summary>
        public static readonly DiagnosticDescriptor JumpOutOfFinally = new(
            id: "SILK2372",
            title: "A jump cannot leave a 'finally' block",
            messageFormat: "'{0}' cannot leave a 'finally' block",
            severity: DiagnosticSeverity.Error);

        /// <summary>A function that returns <c>Nothing</c> and can complete (rule 3.4.2). Argument: its name.</summary>
        public static readonly DiagnosticDescriptor FunctionMustNeverComplete = new(
            id: "SILK2373",
            title: "Function that returns 'Nothing' can complete",
            messageFormat: "Function '{0}' returns 'Nothing', so it must never complete",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>Nothing</c> as a type of something else than what a function returns (rule 3.4.1).</summary>
        public static readonly DiagnosticDescriptor NothingIsOnlyAReturnType = new(
            id: "SILK2374",
            title: "'Nothing' is only a return type",
            messageFormat: "'Nothing' can be used only as the return type of a function",
            severity: DiagnosticSeverity.Error);

        /// <summary><c>throw</c> without an operand outside a <c>catch</c> (rule 6.23.1), or with one of type <c>Nothing</c> (rule 6.23).</summary>
        public static readonly DiagnosticDescriptor ThrowWithoutException = new(
            id: "SILK2375",
            title: "'throw' without an exception",
            messageFormat: "'throw' needs an exception",
            severity: DiagnosticSeverity.Error);
    }

    /// <summary>
    /// Diagnostics for failures inside the compiler itself (<c>SILK9001</c>-<c>SILK9999</c>).
    /// </summary>
    public static class Internal
    {
        /// <summary>An unexpected exception was thrown while compiling.</summary>
        public static readonly DiagnosticDescriptor InternalCompilerError = new(
            id: "SILK9001",
            title: "Internal compiler error",
            messageFormat: "Internal compiler error: {0}",
            severity: DiagnosticSeverity.Error);
    }
}
