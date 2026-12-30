using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Declarations;

namespace Silk.Compiler.Binding;

/// <summary>
/// The declarations of the methods of an interface.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Adds <paramref name="method"/> to its interface, and reports what is wrong with it there. What it overrides is found
    /// once every interface has its members (see <see cref="MemberChecks.CheckInterfaces"/>).
    /// </summary>
    private void BindInterfaceMethod(MethodSymbol method, FunctionDeclaration declaration, bool isNameFree)
    {
        var type = method.DeclaringType;
        _declarations.CheckPrivateMember(declaration.Modifiers, declaration.Body is not null, declaration.Name.Span);
        if (_core.HasSignatureOfAny(method) || _core.HidesMethodOfAny(method))
        {
            // The methods of 'Any' are members of every value of the interface, so whether a call means this one is not known.
            if (isNameFree)
                _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, declaration.Name.Span, method.Name, "method", TypeSymbol.Any.Name);
            return;
        }

        type.AddMethod(method, replaced: null);
    }
}
