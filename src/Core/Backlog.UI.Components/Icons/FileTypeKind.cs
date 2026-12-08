namespace Backlog.UI.Components.Icons;

/// <summary>The drawings <see cref="FileTypeIcon"/> has, one per kind of file it
/// tells apart; <see cref="FileTypeIcon.KindFor"/> picks one from a name.</summary>
public enum FileTypeKind
{
    /// <summary>The plain page — an unknown extension, or none.</summary>
    File,
    Code,
    Json,
    Text,
    Image,
    Config,
    Terminal
}
