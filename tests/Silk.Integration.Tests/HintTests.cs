using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Diagnostics.DiagnosticDescriptors;
using static Silk.Compiler.Diagnostics.DiagnosticDescriptors.Binder;

namespace Silk.Integration.Tests;

/// <summary>
/// Follows the hints of the compiler, the parts of its messages and notes that say what to write or to change. The catalog
/// of them, <c>fixtures/hints.diff</c>, has an entry for each hint and each situation in which it leads to another program:
/// <code>
/// === the situation
/// SILK2084 2:25: 'C.M' is a method and must be called
///   class C { func M(): Int = 1 }
/// - func Main() { Print(C().M) }
/// + func Main() { Print(C().M()) }
/// > 1
/// </code>
/// The message, with its notes, is the one for the program with the <c>-</c> lines. The program with the <c>+</c> lines
/// instead does literally what the hint says. It compiles without a message and prints the lines after <c>&gt;</c>, or it
/// gives the message at the end of the entry, about a second mistake.
/// </summary>
public sealed class HintTests
{
    // ToDictionary refuses two entries with the same name, where ToFrozenDictionary alone would keep only the last.
    private static readonly FrozenDictionary<string, Hint> Catalog = ReadCatalog().ToDictionary(static hint => hint.Name).ToFrozenDictionary();

    /// <summary>
    /// The messages that say what is wrong, but not what to change in the program. A part to write, add or
    /// remove, as in "must have a body", is advice too. The advice can also be in a note, which a message may have only in some programs.
    /// </summary>
    private static readonly DiagnosticDescriptor[] WithoutAdvice =
    [
        Lexer.InvalidCharacter, Lexer.UnterminatedString, Lexer.UnterminatedBlockComment, Lexer.NumericOverflow, Lexer.InvalidEscapeSequence,
        Lexer.InvalidCharacterLiteral, Lexer.InvalidNumericLiteral, Parser.UnexpectedToken, Parser.SecondNamespace, Parser.NestingTooDeep,
        Parser.RepeatedAccessor, UndefinedIdentifier, UndefinedFunction, DuplicateSymbol, UnsupportedExpression, TooManyArguments,
        IntegerLiteralOutOfRange, UndefinedType, UnsupportedConstruct, CannotAssignToParameter, InvalidAssignmentTarget, LetAlreadyAssigned,
        UnreachableCode, IncompatibleBranchTypes, LoopVariableKeyword, CannotAssignToLoopVariable, IncompatibleRangeBounds, JumpOutsideLoop,
        UnknownLoopLabel, DuplicateLoopLabel, DuplicateWhenValue, UnknownArgumentName, ParameterAlreadyGiven, PositionalArgumentAfterMisplacedNamed,
        ReturnInDefaultValue, DefaultRefersToLaterParameter, UnitParameter, NotCallableValue, MutatingOutsideStruct, ReferenceAssembliesNotFound,
        UnreadableReference, TypeUsedAsValue, MemberNeedsUnsupportedFeature, UnusableMember, TypeNotReferenced, TypeNotInReferencedVersion,
        UndefinedTypeInNamespace, NamespaceUsedAsValue, CannotCreateType, Obsolete, ObsoleteAsError, Experimental, ImportNotFound, ImportOfMember,
        NamespaceAlias, ValueDoesNotFit, UnexpectedTypeArguments, UnitVariable, TypeNamedProgram, SelfOutsideMember, MemberNamedLikeItsType,
        MethodClashesWithAccessor, RepeatedModifier, ModifierDoesNotApply, TypeInStruct, StructListsOnlyInterfaces, ProtectedOutsideClass,
        SelfInConstructorDefault, PropertyNamedLikeCommonMember, CommonMemberDeclared, OverridesNoMember, MutatingOverride, CannotAssignToSelf,
        HidesInheritedMember, UnitProperty, InitializerWithoutBackingField, FieldDeclared, CannotAssignToFieldOfLet, UsedBeforeObjectAssigned,
        ReturnNotAllowed, ConstructorReturnsValue, SelfInDelegation, DelegationCycle, ShowsLessVisibleType, ModifiersCannotBeCombined,
        GetterChangesStruct, TopLevelPropertyUsedBeforeInitialized, CannotExtendType, SeveralBaseClasses, BaseTypeCycle, SelfInBaseArguments,
        AbstractMemberWithPart, DefaultValueInOverride, PrivateSetterOfOverridableProperty, InterfaceListedTwice, ListsOnlyInterfaces,
        InterfaceCannotHave, NoCommonReturnType, CannotImplement, SuperOutsideMember, SuperInDefaultValue, SuperTypeNotListed, AbstractMemberOfSuper,
        UnknownTypeLabel, TypeLabelWithoutObject, BaseCallWithoutBaseClass, OverridableMemberInConstruction, TypeTestNeverSucceeds,
        TypeTestAlwaysSame, TestedTypeHasNoValues, SuperOutsideClassReachesOnlyDefaults, InterfaceNotListed, ExplicitInterfaceExpected,
        ExplicitMemberImplementsNothing, ModifierOfExplicitMember, ExplicitPropertyWithSetter, OverridesExplicitImplementation,
        ImplementedExplicitlyTwice, TypeCannotBeNullable, NullComparisonAlwaysSame, DiagnosticDescriptors.Internal.InternalCompilerError,
    ];

    /// <summary>
    /// The messages with advice that has no entry in the catalog yet. A new message never belongs here.
    /// </summary>
    private static readonly DiagnosticDescriptor[] NotCoveredYet =
    [
        Lexer.InvalidUnicodeEscape, Lexer.UnterminatedEscapedIdentifier, Lexer.InvalidEscapedIdentifier, Parser.ExpectedToken, Parser.ExpectedType,
        Parser.ExpectedFunctionTypeArrow, Parser.ExpectedArrow, Parser.MissingSeparator, Parser.ExpectedName, Parser.ExpectedLabelName,
        Parser.ExpectedKeyPathMember, Parser.ExpectedIdentifier, Parser.ExpectedIdentifierAfterDot, Parser.ExpectedTokenAfter,
        Parser.ExpectedDeclarationAfterModifiers, Parser.ExpectedMemberDeclaration, Parser.ExpectedLoopAfterLabel, Parser.ExpectedTernaryBranch,
        Parser.ImportAfterDeclaration, Parser.NamespaceNotFirst, Parser.AccessorsInBraces, MissingMainFunction, MissingReturnValue,
        MissingVariableType, MainHasParameters, MainInvalidReturnType, ReturnTypeCannotBeInferred, UnassignedVariable, MissingArgument,
        ReturnTypeCannotBeInferredFromDefault, DuplicateOverload, MemberIsNotStatic, ImportedNameTaken, AmbiguousTypeName, CannotAssignToMember,
        CannotReadMember, CannotChangeMember, CannotIndex, ArgumentNeedsReference, ArgumentIsNotAReference, ReferenceNeedsVariable,
        ReferenceTypeMismatch, ReturnTypeInferenceTooDeep, ConstructorParameterUsedInMember, MissingBody, CannotCallMutatingMethod,
        SelfNeedsPlainAssignment, StructContainsItself, MissingOverride, OverridesNoSignature, OverrideReturnTypeMismatch, MissingPropertyType,
        PropertyTypeCannotBeInferred, PropertyTypeInferenceTooDeep, ComputedLet, LetWithSetter, CustomSetterWithoutInitializer,
        PropertyNotInitialized, SetterParameterType, MissingValueOfGetter, PropertyUsedBeforeAssigned, ConstructorLeavesPropertyUnassigned,
        ConstructorMustDelegate, ConstructorWithoutParametersMustDelegate, ConstructorCalledOutsideHeader, SetterNotLessVisible,
        OverrideVisibilityMismatch, SetterMissingMutating, CannotAssignToSelfInConstruction, TopLevelPropertyWithoutInitializer,
        TopLevelPropertyReadBeforeInitialized, MemberOfUnknownType, MemberOfOtherType, FinalClassExtended, BaseConstructorNotCalled,
        OpenMemberOfFinalClass, AbstractMemberOfConcreteClass, MethodMissingBody, CannotOverride, OverrideInferredReturnTypeMismatch,
        MembersNotImplemented, ConstructorPropertyHidesInherited, OverridesOtherParameters, OverridePropertyTypeMismatch, OverrideWithoutSetter,
        OverrideSetterVisibilityMismatch, InterfaceWithParentheses, MissingOverrideOfInterfaceMember, AmbiguousInterfaceMember, SuperWithoutMember,
        UndefinedNameOfKeyword, BaseConstructorCalledInHeader, BaseCallOutsideHeader, BaseCallWithPrimaryConstructor, BaseCallMissing,
        UnknownMemberOfHidingValue, StaticMemberOfHidingValue, ProtectedMemberOfOtherReceiver, PrivateInterfaceMemberWithoutBody,
        DefaultPropertyWithoutBody, SeveralDefaults, SeveralDefaultValues, AmbiguousSuperMember, CastBetweenNumbers, TestedTypeHasNoNestedType,
        DefaultChangesCopy, DefaultValueChangesCopy, ExplicitMemberMissingOverride, ExplicitMemberUsedOnType, ExplicitPropertyInConstructor,
        ExplicitPropertyWithoutValue, AccessorForMethod, ImplementationNotPublic, AmbiguousStaticMember, MemberOfNullable, SubscriptOfNullable,
        NullToNonNullable, TypeInferredFromNull, NullWithoutType, SafeCallNeedsValue, EqualsWithoutHashCode, IncrementOfSafeCall,
        CannotChangeNullable, UnneededNullOperator, OverloadsDifferOnlyInNull, CoalescingAfterRange, CoalescingBeforeRange,
    ];

    /// <summary>
    /// The names of the entries in the catalog.
    /// </summary>
    public static TheoryData<string> Hints { get; } = new(Catalog.Keys.Order(StringComparer.Ordinal));

    [Theory]
    [MemberData(nameof(Hints))]
    public async Task Hint_LeadsToAProgramThatWorks(string name)
    {
        var hint = Catalog[name];

        Assert.Equal(hint.Messages, MessagesFor(hint.Program));
        Assert.Equal(hint.MessagesAfter, MessagesFor(hint.ProgramAfter));
        if (hint.MessagesAfter is "")
            await ProgramRunner.AssertRunsAsync(hint.ProgramAfter, hint.Output, TestReferences.WithLibrary);
        else
            Assert.Empty(hint.Output);
    }

    [Fact]
    public void EveryMessage_IsInTheCatalogOrGivesNoAdvice()
    {
        var inCatalog = Catalog.Values.Select(static hint => hint.Id).ToFrozenSet();
        var undecided = typeof(DiagnosticDescriptors).GetNestedTypes()
            .SelectMany(static phase => phase.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Select(static field => Assert.IsType<DiagnosticDescriptor>(field.GetValue(null)))
            .Where(message => !inCatalog.Contains(message.Id))
            .Except([.. WithoutAdvice, .. NotCoveredYet]);

        // A message with advice needs an entry in the catalog, and any other belongs in WithoutAdvice.
        Assert.Empty(undecided.Select(static message => $"{message.Id}: {message.MessageFormat}"));
        Assert.Empty(WithoutAdvice.Where(message => inCatalog.Contains(message.Id)).Select(static message => message.Id));
        Assert.Distinct(WithoutAdvice.Concat(NotCoveredYet).Select(static message => message.Id));
        // Lower this with every message that leaves the list.
        Assert.Equal(127, NotCoveredYet.Length);
    }

    /// <summary>
    /// Compiles <paramref name="program"/> and returns each message as a line <c>id line:column: message</c>, followed by its notes.
    /// </summary>
    private static string MessagesFor(string program)
    {
        var source = SourceText.From(program);
        var diagnostics = new Compilation(source, "program", TestReferences.WithLibrary).Compile(new InMemoryAssemblyOutput());
        return string.Concat(diagnostics.SelectMany(diagnostic => diagnostic.Notes
            .Select(note => Format("note", note.Span, note.Message))
            .Prepend(Format(diagnostic.Descriptor.Id, diagnostic.Span, diagnostic.Message))));

        string Format(string id, TextSpan span, string message)
        {
            var (line, column) = source.GetLineAndColumn(span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{id} {line}:{column}: {message}\n");
        }
    }

    private static IEnumerable<Hint> ReadCatalog()
    {
        Hint? hint = null;
        foreach (var line in CompilationTests.ReadFixture("hints.diff").ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'))
        {
            if (line.StartsWith("=== ", StringComparison.Ordinal))
            {
                if (hint is not null)
                    yield return hint;
                hint = new(line[4..]);
            }
            else if (hint is null)
            {
                throw new FormatException($"'{line}' is before the first entry.");
            }
            else
            {
                hint.Add(line);
            }
        }

        if (hint is not null)
            yield return hint;
    }

    /// <summary>
    /// An entry of the catalog, for <paramref name="situation"/>.
    /// </summary>
    private sealed class Hint(string situation)
    {
        public string Messages { get; private set; } = "";

        public string Program { get; private set; } = "";

        public string ProgramAfter { get; private set; } = "";

        public string MessagesAfter { get; private set; } = "";

        public string Output { get; private set; } = "";

        public string Id => Messages.Split(' ')[0];

        public string Name => $"{Id}: {situation}";

        public void Add(string line)
        {
            var text = $"{line[2..]}\n";
            switch (line[..2])
            {
                case "  ":
                    Program += text;
                    ProgramAfter += text;
                    break;
                case "- ":
                    Program += text;
                    break;
                case "+ ":
                    ProgramAfter += text;
                    break;
                case "> ":
                    Output += text;
                    break;
                default:
                    if (Program is "")
                        Messages += $"{line}\n";
                    else
                        MessagesAfter += $"{line}\n";
                    break;
            }
        }
    }
}
