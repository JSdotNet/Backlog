using System.Runtime.CompilerServices;

using Bunit;

namespace Backlog.Tests;

/// <summary>
/// What a bUnit <c>WaitFor*</c> needs from the test process: ten seconds when the call names no
/// timeout of its own, and a spare pool thread for the load it waits for.
/// </summary>
/// <remarks>
/// A <c>WaitFor*</c> blocks its pool thread, and xUnit runs as many tests at once as the pool has
/// threads at the start. Once all of them wait, the loads they wait for queue until the pool slowly
/// adds a thread, and the waits run out.
/// </remarks>
internal static class BunitWaitTimeout
{
    public static TimeSpan Default { get; } = TimeSpan.FromSeconds(10);

    [ModuleInitializer]
    internal static void Configure()
    {
        BunitContext.DefaultWaitTimeout = Default;

        ThreadPool.GetMinThreads(out var workers, out var completionPorts);
        ThreadPool.SetMinThreads(Math.Max(workers, 4 * Environment.ProcessorCount), completionPorts);
    }
}
