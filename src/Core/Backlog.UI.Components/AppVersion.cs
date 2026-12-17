using System.Reflection;

namespace Backlog.UI.Components;

/// <summary>
/// Formats a version for display, favouring the informational version (which
/// carries the semantic version stamped at build time) and falling back to the
/// assembly version. Here rather than beside the update service because the storybook and
/// the mobile harness show a version too and may not reference that service.
/// </summary>
public static class AppVersion
{
    /// <summary>The display version of the entry (or this) assembly.</summary>
    public static string OfEntryAssembly() =>
        Of(Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly());

    /// <summary>The display version of a specific assembly.</summary>
    public static string Of(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        return Normalize(informational)
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";
    }

    /// <summary>
    /// Trims the source-revision suffix the SDK appends to the informational
    /// version (e.g. <c>1.2.3+abc1234</c> becomes <c>1.2.3</c>) and rejects
    /// blank values.
    /// </summary>
    public static string? Normalize(string? informationalVersion)
    {
        if (string.IsNullOrWhiteSpace(informationalVersion))
        {
            return null;
        }

        var plus = informationalVersion.IndexOf('+');
        var trimmed = plus >= 0 ? informationalVersion[..plus] : informationalVersion;
        trimmed = trimmed.Trim();

        return trimmed.Length == 0 ? null : trimmed;
    }
}
