using Silk.Compiler.Binding;

namespace Silk.Compiler.Tests;

/// <summary>
/// Reads the bodies of bound functions.
/// </summary>
internal static class BoundFunctionExtensions
{
    extension(BoundFunction function)
    {
        /// <summary>
        /// Gets the body of the function, asserting that it has one.
        /// </summary>
        public BoundBlockStatement Block => Assert.IsType<BoundBlockStatement>(function.Body);

        /// <summary>
        /// Gets the statements in the body of the function, asserting that it has one.
        /// </summary>
        public IReadOnlyList<BoundStatement> Statements => function.Block.Statements;
    }
}
