namespace Backlog.Modules.DevPc.Cli.Setup;

/// <summary>
/// The PATH this process looks programs up in and hands to every command it starts. Windows sets it once,
/// when the process starts, so a program installed since then is found only after <see cref="Refresh"/>.
/// </summary>
/// <remarks>Rule: .devbook/domain/dev-pc-management/requirements.md#requirement-a-step-finds-the-programs-the-run-installed</remarks>
/// <param name="read">The PATH of the process, the user or the PC; null when it has none.</param>
/// <param name="write">Sets the PATH of the process.</param>
internal sealed class ProcessPath(Func<EnvironmentVariableTarget, string?> read, Action<string> write)
{
    private const string Variable = "Path";
    private const char Separator = ';';

    /// <summary>The PATH of the running process, over the one the registry holds for the PC and the user.</summary>
    public static ProcessPath Windows { get; } = new(
        target => Environment.GetEnvironmentVariable(Variable, target),
        value => Environment.SetEnvironmentVariable(Variable, value));

    /// <summary>Takes over the PC's and the user's PATH as they are now, as a new terminal would, and keeps
    /// after them each folder only this process has.</summary>
    public void Refresh()
    {
        var installed = Folders(EnvironmentVariableTarget.Machine).Concat(Folders(EnvironmentVariableTarget.User)).ToList();
        if (installed.Count == 0)
        {
            return;
        }

        write(string.Join(Separator, installed.Concat(Folders(EnvironmentVariableTarget.Process)).DistinctBy(Normal, StringComparer.OrdinalIgnoreCase)));
    }

    private string[] Folders(EnvironmentVariableTarget target) =>
        (read(target) ?? string.Empty).Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string Normal(string folder) => folder.TrimEnd('\\');
}
