namespace Silk.Compiler.Diagnostics;

/// <summary>
/// Every diagnostic that the compiler reports. A new one takes the next free ID of its phase, and an ID is never used
/// again.
/// </summary>
internal static class DiagnosticDescriptors
{
    // An argument right after a word, a closing quote or another argument, as in "is a parameter{1}", starts with its
    // own space or punctuation, or is empty.

    /// <summary>Reported while lexing: <c>SILK0001</c> to <c>SILK0999</c>.</summary>
    public static class Lexer
    {
        public static readonly DiagnosticDescriptor InvalidCharacter = new(
            id: "SILK0001",
            title: "Invalid character",
            messageFormat: "Invalid character '{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnterminatedString = new(
            id: "SILK0002",
            title: "Unterminated string",
            messageFormat: "Unterminated string literal",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnterminatedBlockComment = new(
            id: "SILK0003",
            title: "Unterminated comment",
            messageFormat: "Unterminated block comment",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NumericOverflow = new(
            id: "SILK0004",
            title: "Numeric literal out of range",
            messageFormat: "Numeric literal '{0}' is out of range for type '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InvalidEscapeSequence = new(
            id: "SILK0005",
            title: "Invalid escape",
            messageFormat: "Invalid escape sequence '\\{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InvalidCharacterLiteral = new(
            id: "SILK0006",
            title: "Invalid character literal",
            messageFormat: "Invalid character literal",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InvalidNumericLiteral = new(
            id: "SILK0007",
            title: "Invalid numeric literal",
            messageFormat: "Invalid numeric literal '{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InvalidUnicodeEscape = new(
            id: "SILK0008",
            title: "Invalid Unicode escape",
            messageFormat: "Invalid Unicode escape sequence '{0}'; expected exactly four hexadecimal digits",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnterminatedEscapedIdentifier = new(
            id: "SILK0009",
            title: "Unterminated escaped identifier",
            messageFormat: "Escaped identifier is missing its closing '`'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InvalidEscapedIdentifier = new(
            id: "SILK0010",
            title: "Invalid escaped identifier",
            messageFormat: "Escaped identifier must contain a name",
            severity: DiagnosticSeverity.Error);
    }

    /// <summary>Reported while parsing: <c>SILK1001</c> to <c>SILK1999</c>.</summary>
    public static class Parser
    {
        public static readonly DiagnosticDescriptor ExpectedToken = new(
            id: "SILK1001",
            title: "Expected token",
            messageFormat: "Expected {0}, got {1}",
            severity: DiagnosticSeverity.Error);

        // SILK1002 is retired and must not be reused.

        public static readonly DiagnosticDescriptor ExpectedType = new(
            id: "SILK1003",
            title: "Expected type",
            messageFormat: "Expected type, got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedFunctionTypeArrow = new(
            id: "SILK1004",
            title: "Expected '->' for function type",
            messageFormat: "Expected '->' for function type, got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedArrow = new(
            id: "SILK1005",
            title: "Expected '->'",
            messageFormat: "Expected '->', got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MissingSeparator = new(
            id: "SILK1006",
            title: "Missing separator",
            messageFormat: "Expected ';' or a newline, got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedName = new(
            id: "SILK1007",
            title: "Expected name",
            messageFormat: "Expected {0} name, got {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedLabelName = new(
            id: "SILK1008",
            title: "Expected label name",
            messageFormat: "Expected label name after '@', got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedKeyPathMember = new(
            id: "SILK1009",
            title: "Expected key path member",
            messageFormat: "Expected member name after '.' in key path, got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedIdentifier = new(
            id: "SILK1010",
            title: "Expected identifier",
            messageFormat: "Expected identifier, got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedIdentifierAfterDot = new(
            id: "SILK1011",
            title: "Expected identifier after '.'",
            messageFormat: "Expected identifier after '.', got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedTokenAfter = new(
            id: "SILK1012",
            title: "Expected token after construct",
            messageFormat: "Expected {0} after {1}, got {2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedDeclarationAfterModifiers = new(
            id: "SILK1013",
            title: "Expected declaration",
            messageFormat: "Expected declaration after modifiers, got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedMemberDeclaration = new(
            id: "SILK1014",
            title: "Expected member declaration",
            messageFormat: "Expected member declaration, got {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpectedLoopAfterLabel = new(
            id: "SILK1015",
            title: "Expected loop after label",
            messageFormat: "Expected 'for', 'while', or 'do' after label, got {0}",
            severity: DiagnosticSeverity.Error);

        // SILK1016 is retired and must not be reused.

        public static readonly DiagnosticDescriptor ExpectedTernaryBranch = new(
            id: "SILK1017",
            title: "Expected ternary branch",
            messageFormat: "Expected an expression after {0} in a ternary, got {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ImportAfterDeclaration = new(
            id: "SILK1018",
            title: "Misplaced import",
            messageFormat: "An import must come before every other declaration",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NamespaceNotFirst = new(
            id: "SILK1019",
            title: "Misplaced namespace",
            messageFormat: "'namespace' must come before every import and declaration",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SecondNamespace = new(
            id: "SILK1020",
            title: "Second namespace",
            messageFormat: "A file can have only one 'namespace'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NestingTooDeep = new(
            id: "SILK1021",
            title: "Nested too deeply",
            messageFormat: "The {0} is too long or nested too deeply to compile",
            severity: DiagnosticSeverity.Error);

        // SILK1022 is retired and must not be reused.

        public static readonly DiagnosticDescriptor RepeatedAccessor = new(
            id: "SILK1023",
            title: "Repeated accessor",
            messageFormat: "A property can have only one '{0}'",
            severity: DiagnosticSeverity.Error);

        // SILK1024 is retired and must not be reused.

        public static readonly DiagnosticDescriptor CatchAfterFinally = new(
            id: "SILK1025",
            title: "'catch' after 'finally'",
            messageFormat: "'catch' must come before 'finally'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor RepeatedFinally = new(
            id: "SILK1026",
            title: "Repeated 'finally'",
            messageFormat: "A 'try' can have only one 'finally' block",
            severity: DiagnosticSeverity.Error);
    }

    /// <summary>Reported while binding, and by flow analysis: <c>SILK2001</c> to <c>SILK2999</c>.</summary>
    public static class Binder
    {
        public static readonly DiagnosticDescriptor UndefinedIdentifier = new(
            id: "SILK2001",
            title: "Undefined identifier",
            messageFormat: "The name '{0}' does not exist in the current context",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UndefinedFunction = new(
            id: "SILK2002",
            title: "Undefined function",
            messageFormat: "The function '{0}' does not exist",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DuplicateSymbol = new(
            id: "SILK2003",
            title: "Duplicate symbol",
            messageFormat: "A symbol named '{0}' is already defined in this scope",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MissingMainFunction = new(
            id: "SILK2004",
            title: "Missing Main function",
            messageFormat: "Program does not contain a 'Main' function suitable for an entry point",
            severity: DiagnosticSeverity.Error);

        /// <summary>The argument is the kind of expression with its article, capitalized.</summary>
        public static readonly DiagnosticDescriptor UnsupportedExpression = new(
            id: "SILK2005",
            title: "Unsupported expression",
            messageFormat: "{0} is not yet supported by the compiler",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TooManyArguments = new(
            id: "SILK2006",
            title: "Too many arguments",
            messageFormat: "Too many arguments for '{0}': it takes {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ArgumentTypeMismatch = new(
            id: "SILK2007",
            title: "Argument type mismatch",
            messageFormat: "Argument for parameter '{0}' of '{1}': cannot convert type '{2}' to '{3}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeMismatch = new(
            id: "SILK2009",
            title: "Type mismatch",
            messageFormat: "Cannot convert type '{0}' to '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MissingReturnValue = new(
            id: "SILK2010",
            title: "Missing return value",
            messageFormat: "Function '{0}' must return a value of type '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor IntegerLiteralOutOfRange = new(
            id: "SILK2012",
            title: "Integer literal out of range",
            messageFormat: "Integer literal '{0}' is out of range for type '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UndefinedType = new(
            id: "SILK2014",
            title: "Undefined type",
            messageFormat: "The type '{0}' could not be found",
            severity: DiagnosticSeverity.Error);

        /// <summary>The argument starts the sentence, so it is capitalized.</summary>
        public static readonly DiagnosticDescriptor UnsupportedConstruct = new(
            id: "SILK2015",
            title: "Unsupported construct",
            messageFormat: "{0} is not yet supported by the compiler",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExpressionHasNoValue = new(
            id: "SILK2016",
            title: "Expression has no value",
            messageFormat: "An expression of type '{0}' does not produce a value",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MissingVariableType = new(
            id: "SILK2017",
            title: "Missing variable type",
            messageFormat: "Variable '{0}' must have a type annotation or an initializer",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MainHasParameters = new(
            id: "SILK2018",
            title: "Main has parameters",
            messageFormat: "The entry point 'Main' must not declare parameters",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MainInvalidReturnType = new(
            id: "SILK2019",
            title: "Main has an invalid return type",
            messageFormat: "The entry point 'Main' must return '{0}' or '{1}', not '{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UndefinedBinaryOperator = new(
            id: "SILK2020",
            title: "Undefined binary operator",
            messageFormat: "Operator '{0}' cannot be applied to operands of type '{1}' and '{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UndefinedUnaryOperator = new(
            id: "SILK2021",
            title: "Undefined unary operator",
            messageFormat: "Operator '{0}' cannot be applied to an operand of type '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotAssignToLet = new(
            id: "SILK2022",
            title: "Cannot assign to a 'let'",
            messageFormat: "Cannot assign to '{0}' because it is declared with 'let'; declare it with 'var' to allow changes",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotAssignToParameter = new(
            id: "SILK2023",
            title: "Cannot assign to a parameter",
            messageFormat: "Cannot assign to '{0}' because it is a parameter{1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InvalidAssignmentTarget = new(
            id: "SILK2024",
            title: "Invalid assignment target",
            messageFormat: "Only a variable, field, property, subscript or array element can be assigned, incremented or decremented",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExplicitConversionRequired = new(
            id: "SILK2026",
            title: "Explicit conversion required",
            messageFormat: "Cannot implicitly convert type '{0}' to '{1}' because {2}{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OperandsRequireExplicitConversion = new(
            id: "SILK2027",
            title: "Operands require an explicit conversion",
            messageFormat: "Operator '{0}' cannot be applied to operands of type '{1}' and '{2}' because {3}; {4}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ReturnTypeCannotBeInferred = new(
            id: "SILK2028",
            title: "Return type cannot be inferred",
            messageFormat: "The return type of '{0}' cannot be inferred because its body depends on it; add a return type annotation",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ConditionMustBeBool = new(
            id: "SILK2029",
            title: "Condition must be Bool",
            messageFormat: "A condition must be of type '{0}', not '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnassignedVariable = new(
            id: "SILK2030",
            title: "Use of unassigned variable",
            messageFormat: "Variable '{0}' must be assigned before it is used",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor LetAlreadyAssigned = new(
            id: "SILK2031",
            title: "'let' may already be assigned",
            messageFormat: "Cannot assign to '{0}' because it is declared with 'let' and may already have been assigned{1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnreachableCode = new(
            id: "SILK2032",
            title: "Unreachable code",
            messageFormat: "Unreachable code",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor IfExpressionMissingElse = new(
            id: "SILK2033",
            title: "'if' expression without 'else'",
            messageFormat: "'if' must have an 'else' branch when its value is used",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor IncompatibleBranchTypes = new(
            id: "SILK2034",
            title: "Incompatible branch types",
            messageFormat: "The branches of '{0}' have incompatible types '{1}' and '{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor LoopVariableKeyword = new(
            id: "SILK2035",
            title: "Keyword on a loop variable",
            messageFormat: "'{0}' is not allowed on a loop variable; loop variables are always immutable",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotAssignToLoopVariable = new(
            id: "SILK2036",
            title: "Cannot assign to a loop variable",
            messageFormat: "Cannot assign to loop variable '{0}'; loop variables are immutable",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor RangeBoundsMustBeIntegers = new(
            id: "SILK2037",
            title: "Range bounds must be integers",
            messageFormat: "The bounds of a range must be integers, not '{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor IncompatibleRangeBounds = new(
            id: "SILK2038",
            title: "Incompatible range bounds",
            messageFormat: "The bounds of a range have incompatible types '{0}' and '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor JumpOutsideLoop = new(
            id: "SILK2039",
            title: "Jump outside a loop",
            messageFormat: "'{0}' can only be used inside a loop",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnknownLoopLabel = new(
            id: "SILK2040",
            title: "Unknown loop label",
            messageFormat: "There is no enclosing loop labeled '{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DuplicateLoopLabel = new(
            id: "SILK2041",
            title: "Duplicate loop label",
            messageFormat: "The label '{0}' is already used by an enclosing loop",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor WhenExpressionMissingElse = new(
            id: "SILK2042",
            title: "'when' expression without 'else'",
            messageFormat: "'when' must have an 'else' branch when its value is used, unless its entries cover every value",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor WhenElseNotLast = new(
            id: "SILK2043",
            title: "'else' is not the last 'when' entry",
            messageFormat: "'else' must be the last entry of 'when'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor WhenConditionNeedsSubject = new(
            id: "SILK2044",
            title: "'when' condition needs a subject",
            messageFormat: "An '{0}' condition needs a 'when' subject to test",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SubjectNotInRangeType = new(
            id: "SILK2045",
            title: "Subject cannot be tested against the range",
            messageFormat: "A subject of type '{0}' cannot be tested against a range of '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DuplicateWhenValue = new(
            id: "SILK2046",
            title: "Duplicate 'when' value",
            messageFormat: "'{0}' is already covered by an earlier 'when' entry",
            severity: DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor UnknownArgumentName = new(
            id: "SILK2047",
            title: "Unknown argument name",
            messageFormat: "'{0}' has no parameter named '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ParameterAlreadyGiven = new(
            id: "SILK2048",
            title: "Parameter given more than one argument",
            messageFormat: "Parameter '{0}' of '{1}' is given more than one argument",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor PositionalArgumentAfterMisplacedNamed = new(
            id: "SILK2049",
            title: "Positional argument after a misplaced named argument",
            messageFormat: "A positional argument cannot follow a named argument that is not in its own position",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MissingArgument = new(
            id: "SILK2050",
            title: "Missing argument",
            messageFormat: "No argument for parameter '{0}' of '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DefaultValueTypeMismatch = new(
            id: "SILK2051",
            title: "Default value type mismatch",
            messageFormat: "Default value of parameter '{0}' of '{1}': cannot convert type '{2}' to '{3}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ReturnInDefaultValue = new(
            id: "SILK2052",
            title: "Return in a default value",
            messageFormat: "'return' is not allowed in a default value",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ReturnTypeCannotBeInferredFromDefault = new(
            id: "SILK2053",
            title: "Return type cannot be inferred",
            messageFormat: "The return type of '{0}' cannot be inferred because a default value depends on it; add a return type annotation",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DuplicateOverload = new(
            id: "SILK2054",
            title: "Duplicate overload",
            messageFormat: "Function '{0}' is already declared; overloads must differ in parameter types",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NoMatchingOverload = new(
            id: "SILK2055",
            title: "No matching overload",
            messageFormat: "No overload of '{0}' accepts these arguments",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor AmbiguousCall = new(
            id: "SILK2056",
            title: "Ambiguous call",
            messageFormat: "The call to '{0}' is ambiguous between {1} overloads",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DefaultRefersToLaterParameter = new(
            id: "SILK2057",
            title: "Default value refers to its own or a later parameter",
            messageFormat: "The default value of '{0}' can refer only to parameters declared before it, not to '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NotCallable = new(
            id: "SILK2058",
            title: "Not callable",
            messageFormat: "'{0}' is a {1} of type '{2}' and cannot be called",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnitParameter = new(
            id: "SILK2059",
            title: "Parameter of type Unit",
            messageFormat: "Parameter '{0}' cannot have type 'Unit'",
            severity: DiagnosticSeverity.Error);

        /// <summary>Something other than a name is called, such as a literal or an expression in parentheses.</summary>
        public static readonly DiagnosticDescriptor NotCallableValue = new(
            id: "SILK2060",
            title: "Not callable",
            messageFormat: "A value of type '{0}' cannot be called",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MutatingOutsideStruct = new(
            id: "SILK2061",
            title: "'mutating' outside a struct",
            messageFormat: "'mutating' applies only to struct members",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ReferenceAssembliesNotFound = new(
            id: "SILK2062",
            title: "Reference assemblies not found",
            messageFormat: "The reference assemblies for .NET {0} were not found; install the .NET {0} SDK. Searched: {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnreadableReference = new(
            id: "SILK2063",
            title: "Unreadable reference assembly",
            messageFormat: "Cannot read the reference assembly '{0}': {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeUsedAsValue = new(
            id: "SILK2064",
            title: "Type used as a value",
            messageFormat: "'{0}' is a type and cannot be used as a value",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnknownMember = new(
            id: "SILK2065",
            title: "Unknown member",
            messageFormat: "The type '{0}' has no member named '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InaccessibleMember = new(
            id: "SILK2066",
            title: "Inaccessible member",
            messageFormat: "'{0}' is {1} and cannot be used here",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MemberIsNotStatic = new(
            id: "SILK2067",
            title: "Member is not static",
            messageFormat: "'{0}.{1}' is not static{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MemberNeedsUnsupportedFeature = new(
            id: "SILK2068",
            title: "Member needs an unsupported feature",
            messageFormat: "'{0}.{1}' needs {2}, which is not yet supported by the compiler",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnusableMember = new(
            id: "SILK2069",
            title: "Member cannot be used from Silk",
            messageFormat: "'{0}.{1}' cannot be used from Silk because {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>The type is in the signature of a .NET member, or a .NET type derives from it.</summary>
        public static readonly DiagnosticDescriptor TypeNotReferenced = new(
            id: "SILK2070",
            title: "Type in an assembly that is not referenced",
            messageFormat: "The type '{0}' is defined in the assembly '{1}', which is not referenced",
            severity: DiagnosticSeverity.Error);

        /// <summary>The type is in the signature of a .NET member, or a .NET type derives from it.</summary>
        public static readonly DiagnosticDescriptor TypeNotInReferencedVersion = new(
            id: "SILK2071",
            title: "Type not in the referenced version of its assembly",
            messageFormat: "The type '{0}' is not in the referenced version of the assembly '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MemberIsStatic = new(
            id: "SILK2072",
            title: "Member is static",
            messageFormat: "'{0}.{1}' is static{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UndefinedTypeInNamespace = new(
            id: "SILK2073",
            title: "Undefined type in a namespace",
            messageFormat: "The namespace '{0}' has no type named '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NamespaceUsedAsValue = new(
            id: "SILK2074",
            title: "Namespace used as a value",
            messageFormat: "'{0}' is a namespace and cannot be used as a value",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotCreateType = new(
            id: "SILK2075",
            title: "Type cannot be created",
            messageFormat: "Cannot create '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor Obsolete = new(
            id: "SILK2076",
            title: "Obsolete type or member",
            messageFormat: "'{0}' is obsolete{1}",
            severity: DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor ObsoleteAsError = new(
            id: "SILK2077",
            title: "Obsolete type or member that cannot be used",
            messageFormat: "'{0}' is obsolete{1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor Experimental = new(
            id: "SILK2078",
            title: "Experimental type or member",
            messageFormat: "'{0}' is experimental ({1}) and may change or be removed",
            severity: DiagnosticSeverity.Warning);

        /// <summary>
        /// The second argument is the beginning of the name, up to the first part that does not exist.
        /// </summary>
        public static readonly DiagnosticDescriptor ImportNotFound = new(
            id: "SILK2079",
            title: "Unknown import",
            messageFormat: "Cannot import '{0}': '{1}' does not exist",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ImportOfMember = new(
            id: "SILK2080",
            title: "Import of a member",
            messageFormat: "Cannot import '{0}': it is a member of the type '{1}', and only types and namespaces can be imported",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NamespaceAlias = new(
            id: "SILK2081",
            title: "Alias of a namespace",
            messageFormat: "The namespace '{0}' cannot have an alias; 'as' is only for types",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ImportedNameTaken = new(
            id: "SILK2082",
            title: "Conflicting imports",
            messageFormat: "The name '{0}' is already imported for '{1}'; use 'as' to give one of them another name",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor AmbiguousTypeName = new(
            id: "SILK2083",
            title: "Ambiguous type name",
            messageFormat: "The type name '{0}' is ambiguous between '{1}' and '{2}'{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor FunctionUsedAsValue = new(
            id: "SILK2084",
            title: "Function used as a value",
            messageFormat: "'{0}' is a {1} and must be called",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotAssignToMember = new(
            id: "SILK2085",
            title: "Cannot assign to a member",
            messageFormat: "Cannot assign to '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotReadMember = new(
            id: "SILK2086",
            title: "Cannot read a member",
            messageFormat: "Cannot read '{0}.{1}' because {2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotChangeMember = new(
            id: "SILK2087",
            title: "Cannot change a value",
            messageFormat: "Cannot change '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ValueDoesNotFit = new(
            id: "SILK2088",
            title: "Converted literal does not fit",
            messageFormat: "The value {0} does not fit in '{1}'",
            severity: DiagnosticSeverity.Error);

        // SILK2089 is retired and must not be reused.

        public static readonly DiagnosticDescriptor CannotIndex = new(
            id: "SILK2090",
            title: "Type cannot be indexed",
            messageFormat: "A value of type '{0}' cannot be indexed",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ArgumentNeedsReference = new(
            id: "SILK2091",
            title: "Argument needs '&'",
            messageFormat: "Parameter '{0}' of '{1}' is passed by reference; pass a variable with '&'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ArgumentIsNotAReference = new(
            id: "SILK2092",
            title: "Argument must not have '&'",
            messageFormat: "Parameter '{0}' of '{1}' is not passed by reference; remove '&'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ReferenceNeedsVariable = new(
            id: "SILK2093",
            title: "'&' needs a variable",
            messageFormat: "'&' needs a variable, and {0} is not one",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ReferenceTypeMismatch = new(
            id: "SILK2094",
            title: "Variable of another type passed by reference",
            messageFormat: "Parameter '{0}' of '{1}' needs a variable of type '{2}', not '{3}'",
            severity: DiagnosticSeverity.Error);

        // SILK2095 is retired and must not be reused.

        public static readonly DiagnosticDescriptor UnexpectedTypeArguments = new(
            id: "SILK2096",
            title: "Type arguments of a value",
            messageFormat: "'{0}' is a {1} and cannot have type arguments",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ReturnTypeInferenceTooDeep = new(
            id: "SILK2097",
            title: "Return type cannot be inferred",
            messageFormat: "The return type of '{0}' cannot be inferred because the functions that are inferred from one another nest too deeply together; add a return type annotation",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnitVariable = new(
            id: "SILK2098",
            title: "Variable of type Unit",
            messageFormat: "Variable '{0}' cannot have type 'Unit'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeNamedProgram = new(
            id: "SILK2099",
            title: "Type named 'Program'",
            messageFormat: "A type cannot be named 'Program', which is the .NET class that holds top-level functions and properties",
            severity: DiagnosticSeverity.Error);

        /// <summary>The second argument says what the parameter is and how to use it.</summary>
        public static readonly DiagnosticDescriptor ConstructorParameterUsedInMember = new(
            id: "SILK2100",
            title: "Constructor parameter used in a member",
            messageFormat: "'{0}' is only a {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SelfOutsideMember = new(
            id: "SILK2101",
            title: "'self' outside a member",
            messageFormat: "'self' can be used only in a member of a type",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MemberNamedLikeItsType = new(
            id: "SILK2102",
            title: "Member with the name of its type",
            messageFormat: "A member cannot have the name of its type, '{0}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>The first argument is <c>Method</c> or <c>Function</c>.</summary>
        public static readonly DiagnosticDescriptor MethodClashesWithAccessor = new(
            id: "SILK2103",
            title: "Method with the signature of an accessor",
            messageFormat: "{0} '{1}' has the same signature as an accessor of property '{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MissingBody = new(
            id: "SILK2104",
            title: "Missing body",
            messageFormat: "'{0}' must have a body",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotCallMutatingMethod = new(
            id: "SILK2105",
            title: "Cannot call a 'mutating' method",
            messageFormat: "Cannot call 'mutating' method '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SelfNeedsPlainAssignment = new(
            id: "SILK2106",
            title: "Operator applied to 'self'",
            messageFormat: "'self' can only be assigned with '='",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor RepeatedModifier = new(
            id: "SILK2107",
            title: "Repeated modifier",
            messageFormat: "The modifier '{0}' is repeated",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// The second argument lists the structs from this one back to itself, joined with <c>-&gt;</c>.
        /// </summary>
        public static readonly DiagnosticDescriptor StructContainsItself = new(
            id: "SILK2108",
            title: "Struct contains itself",
            messageFormat: "Struct '{0}' contains itself: {1}; use a class for a recursive structure",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ModifierDoesNotApply = new(
            id: "SILK2109",
            title: "Modifier does not apply",
            messageFormat: "'{0}' does not apply to {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeInStruct = new(
            id: "SILK2110",
            title: "Type in a struct",
            messageFormat: "A struct cannot contain the type '{0}'; only classes can have nested types",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor StructListsOnlyInterfaces = new(
            id: "SILK2111",
            title: "Struct with a base type",
            messageFormat: "A struct can list only interfaces after ':'{0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ProtectedOutsideClass = new(
            id: "SILK2112",
            title: "'protected' outside a class",
            messageFormat: "'protected' applies only to members of a class",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SelfInConstructorDefault = new(
            id: "SILK2120",
            title: "'self' in the default value of a constructor parameter",
            messageFormat: "The default value of constructor parameter '{0}' cannot use 'self'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor PropertyNamedLikeCommonMember = new(
            id: "SILK2121",
            title: "Property with the name of a common member",
            messageFormat: "A property cannot be named '{0}', because every {1} has a member with that name",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member overrides another one without saying so, or has its name but a type that no override can have.
        /// </summary>
        public static readonly DiagnosticDescriptor MissingOverride = new(
            id: "SILK2122",
            title: "Missing 'override'",
            messageFormat: "'{0}' {1} '{2}.{0}'{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CommonMemberDeclared = new(
            id: "SILK2123",
            title: "Declaration of a generated member",
            messageFormat: "'{0}' is defined for every struct and cannot be declared",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverridesNoMember = new(
            id: "SILK2124",
            title: "'override' of nothing",
            messageFormat: "'{0}' overrides nothing; no base type of '{1}' has a member named '{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverridesNoSignature = new(
            id: "SILK2125",
            title: "'override' with other parameters",
            messageFormat: "'{0}' overrides nothing; '{1}' declares '{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverrideReturnTypeMismatch = new(
            id: "SILK2126",
            title: "'override' with another return type",
            messageFormat: "'{0}' returns '{1}', but '{2}.{0}' returns '{3}'; an override returns the same type or a reference type that is a subtype of it",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MutatingOverride = new(
            id: "SILK2127",
            title: "'mutating' override",
            messageFormat: "'{0}' cannot be 'mutating', because it is also called on values that may not change",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotAssignToSelf = new(
            id: "SILK2128",
            title: "'self' assigned outside of a struct",
            messageFormat: "Cannot assign to 'self' in {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor HidesInheritedMember = new(
            id: "SILK2129",
            title: "Member hides an inherited one",
            messageFormat: "'{0}' would hide the inherited {1} '{2}.{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MissingPropertyType = new(
            id: "SILK2130",
            title: "Missing property type",
            messageFormat: "Property '{0}' must have a type annotation because it has no initializer",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor PropertyTypeCannotBeInferred = new(
            id: "SILK2131",
            title: "Property type cannot be inferred",
            messageFormat: "The type of '{0}' cannot be inferred because its initializer depends on it; add a type annotation",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor PropertyTypeInferenceTooDeep = new(
            id: "SILK2132",
            title: "Property type cannot be inferred",
            messageFormat: "The type of '{0}' cannot be inferred because the declarations that are inferred from one another nest too deeply together; add a type annotation",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnitProperty = new(
            id: "SILK2133",
            title: "Property of type Unit",
            messageFormat: "Property '{0}' cannot have type 'Unit'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ComputedLet = new(
            id: "SILK2134",
            title: "Computed 'let' property",
            messageFormat: "Property '{0}' is computed and must be declared with 'var'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor LetWithSetter = new(
            id: "SILK2135",
            title: "'let' property with a setter",
            messageFormat: "A 'let' property cannot have a setter; declare '{0}' with 'var'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InitializerWithoutBackingField = new(
            id: "SILK2136",
            title: "Initializer without a backing field",
            messageFormat: "Property '{0}' cannot have an initializer because it has no backing field",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CustomSetterWithoutInitializer = new(
            id: "SILK2137",
            title: "Property must have an initializer",
            messageFormat: "Property '{0}' must have an initializer because it has a backing field and a custom setter",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor PropertyNotInitialized = new(
            id: "SILK2138",
            title: "Property is not assigned",
            messageFormat: "Property '{0}' must be assigned by an initializer or an 'init' block{1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SetterParameterType = new(
            id: "SILK2139",
            title: "Setter parameter of another type",
            messageFormat: "The setter's parameter must have the property's type '{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor FieldDeclared = new(
            id: "SILK2140",
            title: "'field' is a keyword",
            messageFormat: "'field' is a keyword inside a property accessor and cannot be declared",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotAssignToFieldOfLet = new(
            id: "SILK2141",
            title: "Cannot assign to the 'field' of a 'let'",
            messageFormat: "Cannot assign to 'field' because property '{0}' is declared with 'let'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MissingValueOfGetter = new(
            id: "SILK2142",
            title: "Missing value of a getter",
            messageFormat: "The getter of '{0}' must return a value of type '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor PropertyUsedBeforeAssigned = new(
            id: "SILK2143",
            title: "Property used before it is assigned",
            messageFormat: "Property '{0}' must be assigned before it is used",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UsedBeforeObjectAssigned = new(
            id: "SILK2144",
            title: "Object used before it is assigned",
            messageFormat: "'{0}' cannot be used until property '{1}' is assigned",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ReturnNotAllowed = new(
            id: "SILK2145",
            title: "'return' is not allowed",
            messageFormat: "'return' is not allowed in {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ConstructorLeavesPropertyUnassigned = new(
            id: "SILK2146",
            title: "Constructor does not assign a property",
            messageFormat: "This constructor must assign property '{0}' on every path",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ConstructorReturnsValue = new(
            id: "SILK2147",
            title: "Constructor returns a value",
            messageFormat: "A constructor cannot return a value",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ConstructorMustDelegate = new(
            id: "SILK2148",
            title: "Constructor does not call the primary one",
            messageFormat: "A constructor of '{0}' must call another one with ': self(...)' because '{0}' has a primary constructor",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A <see cref="ConstructorMustDelegate"/> without parameters, which may be meant as an initializer block.
        /// </summary>
        public static readonly DiagnosticDescriptor ConstructorWithoutParametersMustDelegate = new(
            id: "SILK2149",
            title: "Constructor does not call the primary one",
            messageFormat: "A constructor of '{0}' must call another one with ': self(...)' because '{0}' has a primary constructor; for code that always runs, write 'init {{ ... }}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>The argument says where the constructor is called, and what to do instead.</summary>
        public static readonly DiagnosticDescriptor ConstructorCalledOutsideHeader = new(
            id: "SILK2150",
            title: "Constructor called outside a header",
            messageFormat: "A constructor is called {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SelfInDelegation = new(
            id: "SILK2151",
            title: "Object used before it exists",
            messageFormat: "'{0}' cannot be used in the arguments of 'self(...)', which run before the object exists",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DelegationCycle = new(
            id: "SILK2152",
            title: "Constructors delegate in a cycle",
            messageFormat: "The constructors of '{0}' delegate to each other in a cycle",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ShowsLessVisibleType = new(
            id: "SILK2160",
            title: "Declaration shows a less visible type",
            messageFormat: "'{0}' is '{1}' but shows the type '{2}', which is '{3}'",
            severity: DiagnosticSeverity.Error);

        /// <summary>The second argument is <c>must be</c> or <c>cannot be</c>.</summary>
        public static readonly DiagnosticDescriptor SetterNotLessVisible = new(
            id: "SILK2161",
            title: "Setter is not less visible than its property",
            messageFormat: "The setter of '{0}' {1} less visible than the property, which is '{2}'{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ModifiersCannotBeCombined = new(
            id: "SILK2162",
            title: "Modifiers cannot be combined",
            messageFormat: "'{0}' and '{1}' cannot be combined",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverrideVisibilityMismatch = new(
            id: "SILK2163",
            title: "Override has another visibility",
            messageFormat: "'{0}' must be '{1}' like '{2}.{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SetterMissingMutating = new(
            id: "SILK2164",
            title: "Setter is not 'mutating'",
            messageFormat: "The setter of '{0}' changes the struct; mark it 'mutating'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor GetterChangesStruct = new(
            id: "SILK2165",
            title: "Getter changes the struct",
            messageFormat: "The getter of '{0}' cannot change the struct",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotAssignToSelfInConstruction = new(
            id: "SILK2166",
            title: "'self' assigned during construction",
            messageFormat: "Cannot assign to 'self' during construction{0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TopLevelPropertyWithoutInitializer = new(
            id: "SILK2175",
            title: "Top-level property has no initializer",
            messageFormat: "Top-level property '{0}' must have an initializer",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TopLevelPropertyUsedBeforeInitialized = new(
            id: "SILK2176",
            title: "Top-level property used before it is initialized",
            messageFormat: "'{0}' cannot be used in this initializer because it is not initialized yet",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TopLevelPropertyReadBeforeInitialized = new(
            id: "SILK2364",
            title: "Top-level property read before it is initialized",
            messageFormat: "'{0}' reads '{1}' before it is initialized{2}",
            severity: DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor MemberOfUnknownType = new(
            id: "SILK2183",
            title: "Type of a member is not known",
            messageFormat: "Nothing here says which type '.{0}' is a member of{1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MemberOfOtherType = new(
            id: "SILK2184",
            title: "Member is not of the expected type",
            messageFormat: "'{0}.{1}' has type '{2}', and only a member of type '{0}' can be used here without its type{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor FinalClassExtended = new(
            id: "SILK2186",
            title: "Final class extended",
            messageFormat: "Class '{0}' is final and cannot be extended; declare it 'open'{1} to allow subclasses",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotExtendType = new(
            id: "SILK2187",
            title: "Type cannot be extended",
            messageFormat: "Cannot extend '{0}' because {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SeveralBaseClasses = new(
            id: "SILK2188",
            title: "Several base classes",
            messageFormat: "Class '{0}' can have only one base class; it already extends '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor BaseTypeCycle = new(
            id: "SILK2189",
            title: "Type inherits from itself",
            messageFormat: "The base types of '{0}' lead back to '{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor BaseConstructorNotCalled = new(
            id: "SILK2190",
            title: "Base constructor is not called",
            messageFormat: "Base class '{0}' must be called with parentheses: '{1}(...)'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SelfInBaseArguments = new(
            id: "SILK2191",
            title: "Object used before it exists",
            messageFormat: "'{0}' cannot be used in the arguments of the base constructor, which run before the object exists",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OpenMemberOfFinalClass = new(
            id: "SILK2192",
            title: "'open' member of a final class",
            messageFormat: "'{0}' is 'open', but class '{1}' cannot be extended; declare the class {2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor AbstractMemberOfConcreteClass = new(
            id: "SILK2193",
            title: "'abstract' member of a class that is not",
            messageFormat: "'{0}' is 'abstract', but class '{1}' is not; declare the class 'abstract'{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor AbstractMemberWithPart = new(
            id: "SILK2194",
            title: "'abstract' member with a body",
            messageFormat: "Abstract member '{0}' cannot have {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MethodMissingBody = new(
            id: "SILK2195",
            title: "Missing body of a method",
            messageFormat: "Method '{0}' must have a body{1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotOverride = new(
            id: "SILK2196",
            title: "Member cannot be overridden",
            messageFormat: "Cannot override '{0}.{1}' because {2}",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// The type inferred for an override is not the one it needs, although that would fit, or its body in braces
        /// gives it none.
        /// </summary>
        public static readonly DiagnosticDescriptor OverrideNeedsType = new(
            id: "SILK2197",
            title: "'override' needs a type",
            messageFormat: "'{0}' {1}, but '{2}.{0}' returns '{3}'; add the {4} ': {5}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MembersNotImplemented = new(
            id: "SILK2198",
            title: "Members are not implemented",
            messageFormat: "'{0}' does not implement {1}{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DefaultValueInOverride = new(
            id: "SILK2199",
            title: "Default value in an override",
            messageFormat: "Parameter '{0}' cannot have a default value in an override; the overridden member declares the defaults",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// The third argument is the code of a plain parameter, and the fourth what makes this one a property.
        /// </summary>
        public static readonly DiagnosticDescriptor ConstructorPropertyHidesInherited = new(
            id: "SILK2200",
            title: "Constructor property hides an inherited one",
            messageFormat: "Property '{0}' would hide '{1}.{0}'; write '{2}' without '{3}' for a plain constructor parameter",
            severity: DiagnosticSeverity.Error);

        /// <summary>The .NET method has a signature that Silk can't show.</summary>
        public static readonly DiagnosticDescriptor OverridesOtherParameters = new(
            id: "SILK2201",
            title: "'override' with other parameters than a .NET method",
            messageFormat: "'{0}' overrides nothing; '{1}' declares '{2}' with other parameters",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverrideParameterRefusesNull = new(
            id: "SILK2376",
            title: "Parameter of an 'override' takes no null",
            messageFormat: "Parameter '{0}' must accept null like that of '{1}.{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverridePropertyTypeMismatch = new(
            id: "SILK2210",
            title: "'override' with another property type",
            messageFormat: "Property '{0}' must have type '{1}' like '{2}.{0}', because it has a setter",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverrideWithoutSetter = new(
            id: "SILK2211",
            title: "'override' without a setter",
            messageFormat: "Property '{0}' must {1} because '{2}.{0}' has {3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor PrivateSetterOfOverridableProperty = new(
            id: "SILK2212",
            title: "'private' setter of a property that can be overridden",
            messageFormat: "'{0}' property '{1}' cannot have a 'private' setter",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverrideSetterVisibilityMismatch = new(
            id: "SILK2213",
            title: "Setter of an 'override' with another visibility",
            messageFormat: "The setter of '{0}' must be '{1}' like that of '{2}.{0}'{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InterfaceListedTwice = new(
            id: "SILK2220",
            title: "Interface listed twice",
            messageFormat: "Interface '{0}' is listed more than once",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ListsOnlyInterfaces = new(
            id: "SILK2221",
            title: "Base type is not an interface",
            messageFormat: "'{0}' can list only interfaces, and '{1}' is not an interface",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InterfaceWithParentheses = new(
            id: "SILK2222",
            title: "Interface has no constructor",
            messageFormat: "Interface '{0}' has no constructor; remove the parentheses",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// A member implements one of an interface without saying so, or has its name but a type that no implementation
        /// can have.
        /// </summary>
        public static readonly DiagnosticDescriptor MissingOverrideOfInterfaceMember = new(
            id: "SILK2223",
            title: "Missing 'override'",
            messageFormat: "'{0}' {1} '{2}.{0}'{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InterfaceCannotHave = new(
            id: "SILK2224",
            title: "Not allowed in an interface",
            messageFormat: "An interface cannot have {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NoCommonReturnType = new(
            id: "SILK2225",
            title: "Inherited members do not fit together",
            messageFormat: "'{0}' cannot inherit both '{1}' and '{2}' because no return type fits both",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotImplement = new(
            id: "SILK2226",
            title: "Interface member cannot be implemented",
            messageFormat: "'{0}' cannot implement '{1}' because {2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor AmbiguousInterfaceMember = new(
            id: "SILK2227",
            title: "Ambiguous interface member",
            messageFormat: "'{0}' is ambiguous between '{1}.{0}' and '{2}.{0}'; convert the value to one of these interfaces first",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SuperWithoutMember = new(
            id: "SILK2230",
            title: "'super' without a member",
            messageFormat: "'super' must be followed by '.' and a member",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SuperOutsideMember = new(
            id: "SILK2231",
            title: "'super' outside a member",
            messageFormat: "'super' can only be used in a member of a class, struct or interface",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SuperInDefaultValue = new(
            id: "SILK2232",
            title: "'super' in a default value",
            messageFormat: "'super' cannot be used in a default value",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SuperTypeNotListed = new(
            id: "SILK2233",
            title: "'super' of a type that is not listed",
            messageFormat: "'{0}' does not list '{1}' as a base type, so 'super<{1}>' is not available",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor AbstractMemberOfSuper = new(
            id: "SILK2234",
            title: "'super' call of an 'abstract' member",
            messageFormat: "Cannot call '{0}.{1}' with 'super' because it is abstract",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnknownTypeLabel = new(
            id: "SILK2235",
            title: "No enclosing type of the name",
            messageFormat: "There is no enclosing type named '{0}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeLabelWithoutObject = new(
            id: "SILK2236",
            title: "Enclosing type without an object",
            messageFormat: "'{0}' has no object here; a nested class does not hold an object of the class around it",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor BaseConstructorCalledInHeader = new(
            id: "SILK2240",
            title: "Base constructor called in the header",
            messageFormat: "'{0}' calls its base constructor with ': super(...)'; list '{1}' without parentheses",
            severity: DiagnosticSeverity.Error);

        /// <summary>The argument says where the constructor is called, and what to do instead.</summary>
        public static readonly DiagnosticDescriptor BaseCallOutsideHeader = new(
            id: "SILK2241",
            title: "Base constructor called outside a header",
            messageFormat: "A base constructor is called {0}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor BaseCallWithPrimaryConstructor = new(
            id: "SILK2242",
            title: "': super(...)' in a class with a primary constructor",
            messageFormat: "A class with a primary constructor calls its base constructor in the class header, not with ': super(...)'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor BaseCallWithoutBaseClass = new(
            id: "SILK2243",
            title: "': super(...)' without a base class",
            messageFormat: "'{0}' has no base class whose constructor 'super(...)' could call",
            severity: DiagnosticSeverity.Error);

        /// <summary>The first argument says what is wrong with the constructor.</summary>
        public static readonly DiagnosticDescriptor BaseCallMissing = new(
            id: "SILK2244",
            title: "Missing ': super(...)'",
            messageFormat: "The constructor {0} because '{1}' has no accessible constructor{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverridableMemberInConstruction = new(
            id: "SILK2245",
            title: "Member that can be overridden is used during construction",
            messageFormat: "Using '{0}' during construction runs a subclass's override before the subclass's own properties are assigned",
            severity: DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor UnknownMemberOfHidingValue = new(
            id: "SILK2250",
            title: "Unknown member of a value that hides a type or namespace",
            messageFormat: "The type '{0}' has no member named '{1}'; '{2}' is a value here, not a {3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor StaticMemberOfHidingValue = new(
            id: "SILK2251",
            title: "Static member of a value that hides a type or namespace",
            messageFormat: "'{0}.{1}' is static, and '{2}' is a value here, not a {3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ProtectedMemberOfOtherReceiver = new(
            id: "SILK2255",
            title: "Protected member of an object that is not of the subclass",
            messageFormat: "'{0}.{1}' is protected; in '{2}' it needs a receiver of type '{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor PrivateInterfaceMemberWithoutBody = new(
            id: "SILK2265",
            title: "'private' interface member without a body",
            messageFormat: "A 'private' interface member must have a body",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DefaultPropertyWithoutBody = new(
            id: "SILK2266",
            title: "Accessor of a default property without a body",
            messageFormat: "Default property '{0}' needs a body for every accessor",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SeveralDefaults = new(
            id: "SILK2267",
            title: "Member inherited from several interfaces",
            messageFormat: "'{0}' inherits '{1}' from both '{2}' and '{3}'{4}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SeveralDefaultValues = new(
            id: "SILK2268",
            title: "Default values from several declarations",
            messageFormat: "'{0}' takes default values from both '{1}' and '{2}'; only one of them may declare defaults",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor AmbiguousSuperMember = new(
            id: "SILK2269",
            title: "Ambiguous member on 'super'",
            messageFormat: "'super.{0}' could mean {1}{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeTestNeverSucceeds = new(
            id: "SILK2275",
            title: "Type test that can never succeed",
            messageFormat: "A value of type '{0}' can never be a '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeTestAlwaysSame = new(
            id: "SILK2276",
            title: "Type test that always has the same result",
            messageFormat: "The result of this test is always '{0}'",
            severity: DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor CastBetweenNumbers = new(
            id: "SILK2277",
            title: "Cast between numeric types",
            messageFormat: "'{0}' does not convert numbers{1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TestedTypeHasNoValues = new(
            id: "SILK2278",
            title: "Type test for a type without values",
            messageFormat: "'{0}' cannot follow '{1}' because it has no values to test for",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// The third argument is what to do before the cast, and is empty if there is a cast already.
        /// </summary>
        public static readonly DiagnosticDescriptor TestedTypeHasNoNestedType = new(
            id: "SILK2279",
            title: "Member after the type of a test or cast",
            messageFormat: "'{0}' has no nested type '{1}'; {2}use '{3}' to read the member",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DefaultChangesCopy = new(
            id: "SILK2285",
            title: "Default member would change a copy of a struct",
            messageFormat: "Calling the default '{0}.{1}' would change a copy of '{2}', because its '{3}' is 'mutating'{4}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SuperOutsideClassReachesOnlyDefaults = new(
            id: "SILK2286",
            title: "Member of 'Any' on 'super' outside a class",
            messageFormat: "In {0}, 'super' reaches only the defaults of interfaces, and '{1}' is a member of 'Any'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor DefaultValueChangesCopy = new(
            id: "SILK2290",
            title: "Default value may change a copy of a struct",
            messageFormat: "The default value of '{0}' may change a copy of '{1}', because '{1}.{2}' is 'mutating'; pass an argument for it",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExplicitMemberMissingOverride = new(
            id: "SILK2310",
            title: "Explicit implementation without 'override'",
            messageFormat: "'{0}' must be marked 'override' because it implements an interface member",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor InterfaceNotListed = new(
            id: "SILK2311",
            title: "Implementation of an interface that is not listed",
            messageFormat: "'{0}' does not list '{1}', so it cannot implement '{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExplicitInterfaceExpected = new(
            id: "SILK2312",
            title: "No interface before the name of a member",
            messageFormat: "Only an interface can stand before the name of a member, and '{0}' is not one",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExplicitMemberImplementsNothing = new(
            id: "SILK2313",
            title: "Explicit implementation of no member",
            messageFormat: "'{0}' has no member that '{1}' could implement{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ModifierOfExplicitMember = new(
            id: "SILK2314",
            title: "Modifier of an explicit implementation",
            messageFormat: "'{0}' cannot be '{1}', because it can be used only through '{2}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExplicitMemberUsedOnType = new(
            id: "SILK2315",
            title: "Use of an explicit implementation without its interface",
            messageFormat: "'{0}' implements '{1}' only for {2}{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExplicitPropertyWithSetter = new(
            id: "SILK2316",
            title: "Setter of an explicit implementation",
            messageFormat: "'{0}' cannot have a setter, because the interface property has none",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExplicitPropertyInConstructor = new(
            id: "SILK2317",
            title: "Explicit implementation in a primary constructor",
            messageFormat: "'{0}' cannot be declared in a primary constructor; declare it in the body of '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ExplicitPropertyWithoutValue = new(
            id: "SILK2318",
            title: "Explicit implementation without a value",
            messageFormat: "'{0}' must have an initializer or an accessor with a body, because no other code can give it a value",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OverridesExplicitImplementation = new(
            id: "SILK2319",
            title: "Override of an explicit implementation",
            messageFormat: "'{0}' overrides nothing; '{1}' implements '{2}' explicitly",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ImplementedExplicitlyTwice = new(
            id: "SILK2320",
            title: "Second explicit implementation of a member",
            messageFormat: "'{0}' already implements '{1}' explicitly",
            severity: DiagnosticSeverity.Error);

        /// <summary>
        /// .NET would take the method for an accessor of an interface property, or the accessor for an interface
        /// method.
        /// </summary>
        public static readonly DiagnosticDescriptor AccessorForMethod = new(
            id: "SILK2330",
            title: "Accessor for an interface method, or method for an accessor",
            messageFormat: "The {0} cannot implement the {1}{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor ImplementationNotPublic = new(
            id: "SILK2340",
            title: "Member that is not public for an interface member",
            messageFormat: "'{0}' cannot implement '{1}' because it is {2}; {3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor AmbiguousStaticMember = new(
            id: "SILK2350",
            title: "Ambiguous static member",
            messageFormat: "'{0}' is ambiguous between '{1}.{0}' and '{2}.{0}'{3}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor MemberOfNullable = new(
            id: "SILK2351",
            title: "Member of a value that may be null",
            messageFormat: "Cannot use '{0}' on a value of type '{1}' because it may be null; use {2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SubscriptOfNullable = new(
            id: "SILK2352",
            title: "Subscript of a value that may be null",
            messageFormat: "Cannot index a value of type '{0}' because it may be null; use {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NullToNonNullable = new(
            id: "SILK2353",
            title: "Null for a type that is not nullable",
            messageFormat: "'null' cannot be converted to '{0}'{1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeInferredFromNull = new(
            id: "SILK2354",
            title: "Type inferred from null",
            messageFormat: "The type of '{0}' cannot be inferred from 'null'; add a type annotation",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NullWithoutType = new(
            id: "SILK2355",
            title: "Null without a type",
            messageFormat: "'null' has no type; write a value here instead",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TypeCannotBeNullable = new(
            id: "SILK2356",
            title: "Type that cannot be made nullable",
            messageFormat: "'{0}' cannot be made nullable",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor SafeCallNeedsValue = new(
            id: "SILK2357",
            title: "Safe call without a value",
            messageFormat: "'{0}' needs a value on its left, but '{1}' is a {2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor EqualsWithoutHashCode = new(
            id: "SILK2358",
            title: "Equals overridden without GetHashCode",
            messageFormat: "'{0}' overrides 'Equals' but not 'GetHashCode'; equal values must have equal hash codes",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor IncrementOfSafeCall = new(
            id: "SILK2359",
            title: "Increment of a safe call",
            messageFormat: "'{0}' cannot be applied to a safe call; {1}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotChangeNullable = new(
            id: "SILK2360",
            title: "Change of a struct in a nullable value",
            messageFormat: "Cannot change '{0}' in place because its type '{1}' is nullable{2}",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor UnneededNullOperator = new(
            id: "SILK2361",
            title: "Operator for null on a value that is never null",
            messageFormat: "'{0}' is not needed because a value of type '{1}' is never null",
            severity: DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor NullComparisonAlwaysSame = new(
            id: "SILK2362",
            title: "Comparison with null always has the same result",
            messageFormat: "This comparison is always '{0}' because a value of type '{1}' is never null",
            severity: DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor OverloadsDifferOnlyInNull = new(
            id: "SILK2363",
            title: "Overloads differ only in what is nullable",
            messageFormat: "Function '{0}' is already declared; overloads cannot differ only in whether a reference type is nullable",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CoalescingAfterRange = new(
            id: "SILK2365",
            title: "'??' applies to a whole range",
            messageFormat: "'??' applies to the whole range; put '??' and its operands in parentheses",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CoalescingBeforeRange = new(
            id: "SILK2366",
            title: "'??' takes a whole range as its right side",
            messageFormat: "'??' takes the whole range as its right side; put '??' and its operands in parentheses",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor OnlyExceptionsCanBeThrown = new(
            id: "SILK2367",
            title: "Only an exception can be thrown",
            messageFormat: "Only an exception can be thrown; type '{0}' does not convert to '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor TryWithoutHandler = new(
            id: "SILK2368",
            title: "'try' without 'catch' or 'finally'",
            messageFormat: "'try' must be followed by a 'catch' or 'finally' block",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CaughtTypeMustBeException = new(
            id: "SILK2369",
            title: "The type of a 'catch' must be an exception",
            messageFormat: "The type of a 'catch' must be '{0}' or a class derived from it, not '{1}'",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CannotAssignToCatchVariable = new(
            id: "SILK2370",
            title: "Cannot assign to a catch variable",
            messageFormat: "Cannot assign to catch variable '{0}'; catch variables are immutable",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor CatchNeverRuns = new(
            id: "SILK2371",
            title: "'catch' can never run",
            messageFormat: "This 'catch' can never run because an earlier 'catch' handles '{0}'",
            severity: DiagnosticSeverity.Warning);

        public static readonly DiagnosticDescriptor JumpOutOfFinally = new(
            id: "SILK2372",
            title: "A jump cannot leave a 'finally' block",
            messageFormat: "'{0}' cannot leave a 'finally' block",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor FunctionMustNeverComplete = new(
            id: "SILK2373",
            title: "Function that returns 'Nothing' can complete",
            messageFormat: "Function '{0}' returns 'Nothing', so it must never complete",
            severity: DiagnosticSeverity.Error);

        public static readonly DiagnosticDescriptor NothingIsOnlyAReturnType = new(
            id: "SILK2374",
            title: "'Nothing' is only a return type",
            messageFormat: "'Nothing' can be used only as the return type of a function",
            severity: DiagnosticSeverity.Error);

        /// <summary>A <c>throw</c> has no operand outside a <c>catch</c>, or one of type <c>Nothing</c>.</summary>
        public static readonly DiagnosticDescriptor ThrowWithoutException = new(
            id: "SILK2375",
            title: "'throw' without an exception",
            messageFormat: "'throw' needs an exception",
            severity: DiagnosticSeverity.Error);
    }

    /// <summary>Failures of the compiler itself: <c>SILK9001</c> to <c>SILK9999</c>.</summary>
    public static class Internal
    {
        public static readonly DiagnosticDescriptor InternalCompilerError = new(
            id: "SILK9001",
            title: "Internal compiler error",
            messageFormat: "Internal compiler error: {0}",
            severity: DiagnosticSeverity.Error);
    }
}
