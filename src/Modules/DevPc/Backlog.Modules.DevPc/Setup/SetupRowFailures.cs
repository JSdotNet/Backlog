namespace Backlog.Modules.DevPc.Setup;

/// <summary>How a step of several rows says which of them failed and why.</summary>
internal static class SetupRowFailures
{
    /// <summary>How many of <paramref name="total"/> rows failed, then each by name with its reason, without a
    /// closing full stop, which the screen adds.</summary>
    public static string Describe(IReadOnlyList<(string Name, string Reason)> failures, int total) =>
        $"{failures.Count} of {total} failed. {string.Join(" ", failures.Select(failure => $"{Named(failure.Name, failure.Reason).TrimEnd('.', ' ')}."))}".TrimEnd('.');

    /// <summary><paramref name="message"/> with the row's name before it, unless it opens with the name itself.</summary>
    public static string Named(string name, string message) =>
        message.StartsWith(name, StringComparison.OrdinalIgnoreCase) ? message : $"{name}: {message}";
}
