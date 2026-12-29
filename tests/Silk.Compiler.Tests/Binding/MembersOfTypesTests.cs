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
    /// <summary>
    /// Whether a supertype that is not known has the name is not known either, which is another answer than that nothing has it.
    /// </summary>
    [Theory]
    [InlineData("class Circle : Shape()", typeof(MemberLookup.Unknown))]
    [InlineData("class Circle : Shape(); open class Shape", typeof(MemberLookup.Missing))]
    public void LookUpMemberOfType_NothingKnownHasTheName_IsMissingOnlyIfEverySupertypeIsKnown(string source, Type answer)
    {
        var (members, types) = Declare(source);

        var lookup = members.LookUpMemberOfType(NamedType.Of(types.InOrder[0], TestReferences.Core), "Size", isStatic: false, new TopLevelScope(new GlobalScope()));

        Assert.IsType(answer, lookup);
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
