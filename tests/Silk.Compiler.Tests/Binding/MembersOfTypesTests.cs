using System.Collections.Immutable;
using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

public sealed class MembersOfTypesTests
{
    private const string Shapes =
        """
        interface Named
        interface Drawn : Named
        open class Shape
        class Circle : Shape(), Drawn
        """;

    /// <summary>
    /// The error of a name that nothing has may suggest a similar one of these types, so it must know which were searched.
    /// </summary>
    [Theory]
    [InlineData("Circle", false, "Circle, Shape, Drawn, Named")]
    [InlineData("Circle", true, "Circle, Shape")]
    [InlineData("Shape", false, "Shape")]
    [InlineData("Drawn", false, "Drawn, Named")]
    [InlineData("Drawn", true, "Drawn, Named")]
    public void LookUpMemberOfType_NothingHasTheName_SaysWhichTypesWereSearched(string type, bool isStatic, string searched)
    {
        var (members, types) = Declare(Shapes);
        var usedOn = NamedType.Of(types.InOrder.Single(declared => declared.Name == type), TestReferences.Core);

        var lookup = members.LookUpMemberOfType(usedOn, "Size", default, isStatic, new TopLevelScope(new GlobalScope()));

        var missing = Assert.IsType<MemberLookup.Missing>(lookup);
        var reason = Assert.IsType<MissingMember.NotFound>(missing.Reason);
        Assert.Equal(searched, string.Join(", ", reason.Searched.Select(static type => type.Name)));
    }

    /// <summary>
    /// Whether a supertype that is not known has the name is not known either, which is another answer than that nothing has it.
    /// </summary>
    [Fact]
    public void LookUpMemberOfType_SupertypeIsNotKnown_IsUnknown()
    {
        var (members, types) = Declare("class Circle : Shape()");

        var lookup = members.LookUpMemberOfType(NamedType.Of(types.InOrder[0], TestReferences.Core), "Size", default, isStatic: false, new TopLevelScope(new GlobalScope()));

        Assert.IsType<MemberLookup.Unknown>(lookup);
    }

    private static (MembersOfTypes Members, ProgramTypes Types) Declare(string source)
    {
        var unit = new Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source))).Parse();
        var scope = new TopLevelScope(new GlobalScope());
        var types = new ProgramTypes(new TypeDeclarations(unit, scope, TestReferences.Core), scope, TestReferences.Core);
        var members = new MembersOfTypes(types, new UnknownMembers(types, TestReferences.Core), new NoMembersFromInterfaces(), TestReferences.Core, scope);
        types.Resolve(unit.Imports, members);
        return (members, types);
    }

    /// <summary>
    /// The interfaces of these programs have no members.
    /// </summary>
    private sealed class NoMembersFromInterfaces : IMembersFromInterfaces
    {
        public NamedTypeSymbol? FindInterfaceWith(NamedType type, string name, UseSite site) => null;

        public ImmutableArray<FunctionSymbol> MethodsOf(NamedType type, string name, ImmutableArray<FunctionSymbol> leftOut, UseSite site) => [];

        public IEnumerable<ValueSymbol> LeftOutMembersOf(NamedType type, string name, bool isThroughType, Func<ValueSymbol, bool>? isOverridden) => [];

        public bool IsReplaced(MetadataTypeSymbol type, ValueSymbol member) => false;

        public MemberLookup UnlessAmbiguous(NamedType type, ValueMemberSymbol member, UseSite site) => new MemberLookup.Found(member);

        public MemberLookup? LookUpExplicit(NamedType type, string name, bool isCall, UseSite site) => null;
    }
}
