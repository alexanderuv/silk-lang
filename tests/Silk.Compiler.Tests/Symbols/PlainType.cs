using Silk.Compiler.Symbols;

namespace Silk.Compiler.Tests.Symbols;

/// <summary>
/// A type of which only the name matters.
/// </summary>
internal sealed class PlainType(string @namespace, string name, int arity = 0) : NamedTypeSymbol(@namespace, name, arity)
{
    public override NamedTypeSymbol? DeclaringType => null;

    public override Visibility Visibility => Visibility.Public;

    public override bool CanBeNamed => true;

    public override bool IsFromSilk => true;

    public override bool IsAbstract => false;

    public override bool MayBeExtended => false;

    public override bool IsReadOnly => false;

    public override IEnumerable<MemberSymbol> InstanceMembers => [];

    public override IEnumerable<string> NamesOfMembers => [];

    public override IEnumerable<OwnMember> OwnMembersNamed(string name) => [];

    public override IEnumerable<MemberSymbol> ExplicitMembers => [];

    public override IEnumerable<NamedTypeSymbol> AllInterfaces => [];

    public override NamedTypeSymbol? BaseClass => null;

    public override IEnumerable<NamedTypeSymbol> InterfacesOfObject => [];

    public override ValueMemberSymbol? FindProperty(string name) => null;

    public override bool HasPublicProperty(string name) => false;

    public override bool CanUse(NamedTypeSymbol other) => true;
}
