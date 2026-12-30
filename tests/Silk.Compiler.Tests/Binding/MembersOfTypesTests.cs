using Silk.Compiler.Binding;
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
        var unknown = new UnknownMembers(types, TestReferences.Core);
        var memberTypes = new TypeInference();
        var comparison = new MemberComparison(types, memberTypes, TestReferences.Core);
        var inherited = new InheritedMembers(types, unknown, memberTypes, comparison, TestReferences.Core);
        var members = new MembersOfTypes(types, unknown, inherited, TestReferences.Core, scope);
        types.Resolve(unit.Imports, members);
        return (members, types);
    }
}
