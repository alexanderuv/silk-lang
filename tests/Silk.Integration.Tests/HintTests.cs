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
        ReturnInDefaultValue, DefaultRefersToLaterParameter, UnitParameter, NotCallableValue, MutatingOutsideStruct,
        TypeUsedAsValue, MemberNeedsUnsupportedFeature, UnusableMember,
        UndefinedTypeInNamespace, NamespaceUsedAsValue, CannotCreateType, Obsolete, ObsoleteAsError, Experimental, ImportNotFound, ImportOfMember,
        NamespaceAlias, ValueDoesNotFit, UnexpectedTypeArguments, UnitVariable, TypeNamedProgram, SelfOutsideMember, MemberNamedLikeItsType,
        MethodClashesWithAccessor, RepeatedModifier, ModifierDoesNotApply, TypeInStruct, StructListsOnlyInterfaces, ProtectedOutsideClass,
        SelfInConstructorDefault, PropertyNamedLikeCommonMember, CommonMemberDeclared, OverridesNoMember, MutatingOverride, CannotAssignToSelf,
        HidesInheritedMember, UnitProperty, InitializerWithoutBackingField, FieldDeclared, CannotAssignToFieldOfLet, UsedBeforeObjectAssigned,
        ReturnNotAllowed, ConstructorReturnsValue, SelfInDelegation, DelegationCycle, ShowsLessVisibleType, ModifiersCannotBeCombined,
        GetterChangesStruct, TopLevelPropertyUsedBeforeInitialized, CannotExtendType, SeveralBaseClasses, BaseTypeCycle, SelfInBaseArguments,
        AbstractMemberWithPart, DefaultValueInOverride, PrivateSetterOfOverridableProperty, InterfaceListedTwice, ListsOnlyInterfaces,
        InterfaceCannotHave, NoCommonReturnType, OverridesOtherParameters, SuperOutsideMember, SuperInDefaultValue, SuperTypeNotListed, AbstractMemberOfSuper,
        UnknownTypeLabel, TypeLabelWithoutObject, BaseCallWithoutBaseClass, OverridableMemberInConstruction, TypeTestNeverSucceeds,
        TypeTestAlwaysSame, TestedTypeHasNoValues, SuperOutsideClassReachesOnlyDefaults, InterfaceNotListed, ExplicitInterfaceExpected,
        ExplicitMemberImplementsNothing, ModifierOfExplicitMember, ExplicitPropertyWithSetter, OverridesExplicitImplementation,
        ImplementedExplicitlyTwice, TypeCannotBeNullable, NullComparisonAlwaysSame, DiagnosticDescriptors.Internal.InternalCompilerError,
    ];

    /// <summary>
    /// The messages without an entry in the catalog that give advice, or that no entry can cause. A new message never belongs here.
    /// </summary>
    private static readonly DiagnosticDescriptor[] NotCoveredYet =
    [
        ReferenceTypeMismatch, // #852
        SeveralDefaults, DefaultChangesCopy, // #853
        SetterNotLessVisible, AccessorForMethod, // #854
        MembersNotImplemented, // #855
        MissingMainFunction, // #856
        NullWithoutType, // #857
        // These need .NET or an assembly that is missing, broken or of another version.
        ReferenceAssembliesNotFound, UnreadableReference, TypeNotReferenced, TypeNotInReferencedVersion,
        // These need a program that is far too long for an entry.
        ReturnTypeInferenceTooDeep, PropertyTypeInferenceTooDeep,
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

        Assert.Equal(hint.Messages, Compile(hint.Program).Messages);
        var (messages, assembly) = Compile(hint.ProgramAfter);
        Assert.Equal(hint.MessagesAfter, messages);
        if (messages is "")
            ProgramRunner.AssertRan(await ProgramRunner.RunImageAsync(assembly.Image, TestReferences.WithLibrary), hint.Output);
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
        Assert.Equal(14, NotCoveredYet.Length);
    }

    /// <summary>
    /// Compiles <paramref name="program"/> and returns each message as a line <c>id line:column: message</c>, followed by its notes, and
    /// the assembly, which is not written if there are errors.
    /// </summary>
    private static (string Messages, InMemoryAssemblyOutput Assembly) Compile(string program)
    {
        var source = SourceText.From(program);
        var assembly = new InMemoryAssemblyOutput();
        var messages = new Compilation(source, "program", TestReferences.WithLibrary).Compile(assembly).SelectMany(diagnostic => diagnostic.Notes
            .Select(note => Format("note", note.Span, note.Message))
            .Prepend(Format(diagnostic.Descriptor.Id, diagnostic.Span, diagnostic.Message)));
        return (string.Concat(messages), assembly);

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
