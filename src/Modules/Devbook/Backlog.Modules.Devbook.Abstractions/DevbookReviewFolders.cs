using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// How a review folder (local ADR 0077 §2) is named to the folder source: by the key
/// <c>review/&lt;path&gt;</c>, the same key its Devbook tab carries, so a caller
/// resolves, lists and prepares one through <see cref="IDevbookFolderSource"/> as it
/// does a section, with no member of its own.
/// <para>
/// The prefix is a stored value — the pane keeps its tab in navigation state — so a
/// later rename has to migrate it. No section key starts with it: section keys are
/// <c>instructions</c> and dotted folders such as <c>.arc42</c>.
/// </para>
/// </summary>
public static class DevbookReviewFolders
{
    /// <summary>What every review folder's key starts with.</summary>
    public const string KeyPrefix = "review/";

    /// <summary>The key of the review folder at <paramref name="path"/>:
    /// <c>review/defaults</c> for <c>defaults</c>. The path is kept as the registry
    /// spells it.</summary>
    public static string Key(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return KeyPrefix + path;
    }

    /// <summary>Whether <paramref name="key"/> names a review folder.</summary>
    public static bool IsKey(string? key) => TryParseKey(key, out _);

    /// <summary>The path a review folder's key names, or false for any other key.</summary>
    public static bool TryParseKey(string? key, out string path)
    {
        path = string.Empty;
        if (key is null
            || key.Length <= KeyPrefix.Length
            || !key.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        path = key[KeyPrefix.Length..];
        return true;
    }

    /// <summary>
    /// The folder setting a resolved review folder's location carries: keyed by the
    /// review key, named and placed by the path, and with no legacy spot or override.
    /// It is never stored and never joins a repository's sections, which
    /// <see cref="DevbookFolderSetting.Normalize"/> would drop it from anyway.
    /// </summary>
    public static DevbookFolderSetting Setting(string path) =>
        new(Key(path), path, path, SupportsPathOverride: false);
}
