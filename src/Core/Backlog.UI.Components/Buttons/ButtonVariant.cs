namespace Backlog.UI.Components.Buttons;

public enum ButtonVariant
{
    Primary,
    Secondary,
    Ghost,
    Danger,

    /// <summary>No variant modifier at all. For hosts that already dress plain
    /// `.btn` themselves and would be restyled by an unasked-for modifier.</summary>
    None
}

/// <summary>
/// There are two button sizes, because the product uses two.
/// </summary>
public enum ButtonSize
{
    /// <summary>The metrics `.btn` already carries. Emits no modifier, so a host
    /// that dresses plain `.btn` itself is not restyled by one it never asked
    /// for.</summary>
    Default,

    /// <summary>Tighter padding and smaller text, for dense rows and toolbars.</summary>
    Small
}
