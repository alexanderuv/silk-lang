using System.Runtime.ExceptionServices;

namespace Silk.Compiler;

/// <summary>
/// How deeply the parts of a program may nest, and the stack that takes.
/// </summary>
/// <remarks>
/// Every phase follows the nesting of the program by recursion, and a stack overflow ends the
/// process, so the two values here belong together: no phase nests deeper than
/// <see cref="MaxDepth"/>, and <see cref="RunWithEnoughStack{T}"/> has room for that in all of them.
/// <para>
/// The parser enforces the limit for the syntax tree. It counts what the later phases recurse
/// into, which includes the operands of a chain such as <c>a + b + c</c> and the entries of a
/// <c>when</c>. The later phases need no check of their own, except the binder, which binds the
/// body of a function inside that of another to infer a return type.
/// </para>
/// </remarks>
internal static class Nesting
{
    /// <summary>
    /// The number of functions, statements, expressions, types and type members that may enclose one
    /// another. It is the same on every machine, so whether a program compiles does not depend on
    /// where it is compiled, and it is more than an 8 MB stack, the usual one, had room for.
    /// </summary>
    public const int MaxDepth = 40_000;

    /// <summary>
    /// The size of the stack, in bytes. Nested calls, which take the most, need up to 10 KB a level in
    /// a debug build, so this leaves more than twice the room. It is address space: the memory of a
    /// stack is used only as far as calls reach.
    /// </summary>
    private const int StackSize = 1024 * 1024 * 1024;

    /// <summary>
    /// Runs <paramref name="compile"/> on a thread whose stack has room for a program that nests to
    /// <see cref="MaxDepth"/>, and returns its result or throws its exception.
    /// </summary>
    public static T RunWithEnoughStack<T>(Func<T> compile)
    {
        T? result = default;
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            // An exception that leaves a thread ends the process.
            try
            {
                result = compile();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        }, StackSize)
        {
            IsBackground = true,
            Name = "silk-compiler",
        };
        thread.Start();
        thread.Join();

        failure?.Throw();
        return result!;
    }
}
