using System.ComponentModel;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>Records every command asked for and starts none: each fails as one that is not on this PC.</summary>
internal sealed class NoProcessRunner : IDevToolProcessRunner
{
    public List<string> Ran { get; } = [];

    public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
    {
        lock (Ran) Ran.Add(launch.FileName);
        throw new Win32Exception(2, $"An error occurred trying to start process '{launch.FileName}'.");
    }
}
