using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// A claim the reader opened from the Quality tab: the Proof fold under its heading
/// opens itself once, wherever the chapter is drawn. Cascaded by the pane; with none,
/// or for any other chapter, a fold stays folded until the reader opens it.
/// </summary>
/// <param name="Address">The claim's address, <c>&lt;path&gt;#&lt;anchor&gt;</c>, in either layout.</param>
/// <param name="Sequence">Which request it was, so the same claim opened again opens its fold again.</param>
public sealed record DevbookProofOpening(string Address, int Sequence)
{
    /// <summary>Whether the request names the chapter at <paramref name="address"/>:
    /// the same anchor in the same file, <c>.devbook/domain/…</c> and <c>.domain/…</c> alike.</summary>
    public bool Opens(string? address)
    {
        if (string.IsNullOrEmpty(address)) return false;

        var (path, anchor) = Split(Address);
        var (otherPath, otherAnchor) = Split(address);
        return anchor.Length > 0
            && string.Equals(anchor, otherAnchor, StringComparison.OrdinalIgnoreCase)
            && string.Equals(DevbookLayout.ConventionalPath(path), DevbookLayout.ConventionalPath(otherPath), StringComparison.OrdinalIgnoreCase);
    }

    private static (string Path, string Anchor) Split(string address)
    {
        var hash = address.IndexOf('#');
        return hash < 0 ? (address, string.Empty) : (address[..hash], address[(hash + 1)..]);
    }
}
