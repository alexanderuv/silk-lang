namespace Silk.Compiler;

/// <summary>
/// How deeply a program may nest, and the stack that takes, because every phase follows the nesting by recursion and a
/// stack overflow ends the process.
/// </summary>
/// <remarks>
/// The parser enforces the limit for everything that later phases recurse into, such as the operands of <c>a + b + c</c>.
/// Only the binder needs a check of its own, because it binds one function inside another to infer a return type.
/// </remarks>
internal static class Nesting
{
    /// <summary>
    /// The number of constructs that may be inside one another. It is the same on every machine, so that where a
    /// program is compiled makes no difference.
    /// </summary>
    public const int MaxDepth = 40_000;

    /// <summary>
    /// In bytes. A level takes up to 10 KB in a debug build, so this is more than twice what is needed, and only the
    /// part that is used takes memory.
    /// </summary>
    private const int StackSize = 1024 * 1024 * 1024;

    /// <summary>
    /// Runs <paramref name="compile"/> on a thread with enough stack for <see cref="MaxDepth"/>, and returns its result
    /// or throws its exception.
    /// </summary>
    public static T RunWithEnoughStack<T>(Func<T> compile)
    {
        // The task keeps an exception, which would end the process if it left the thread.
        var task = new Task<T>(compile);
        var thread = new Thread(task.RunSynchronously, StackSize)
        {
            IsBackground = true,
            Name = "silk-compiler",
        };
        thread.Start();
        thread.Join();
        return task.GetAwaiter().GetResult();
    }
}
