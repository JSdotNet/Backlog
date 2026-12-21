namespace Backlog.Modules.DevPc.Abstractions;

/// <summary>
/// The PC whose choices and last run the tools pane keeps, as the host names it to Dev PC
/// (local ADR 0073 §7, local ADR 0103): the module keys the per-PC folder by
/// <see cref="Key"/> and never learns what identity the host built it from.
/// </summary>
/// <param name="Key">What the per-PC folder under the tool list is named: a value that
/// survives a rename. The Backlog host passes the machine's device identity in its
/// <c>D</c> form, so every build and every host name the same folder.</param>
/// <param name="Name">What the operating system calls the PC now. Only read to find the
/// folder an older build named after the PC, for the one-time adoption.</param>
public sealed record PcFolder(string Key, string Name)
{
    /// <summary>The key, refused when blank: a blank key would put the per-PC file
    /// beside the shared list.</summary>
    public string Key { get; } = string.IsNullOrWhiteSpace(Key)
        ? throw new ArgumentException("A PC folder needs a key.", nameof(Key))
        : Key;
}
