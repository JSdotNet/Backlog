namespace Backlog.SharedKernel;

/// <summary>
/// A control a module puts on the desktop shell's footer band, beside the version and before
/// the save state, such as Sync's status phrase and the Sync activity window it opens. The
/// footer renders every one registered, in registration order, and knows nothing of what they
/// read; the component takes no parameter. The footer is on every route and in every window, so
/// an item that has nothing to say renders nothing.
/// </summary>
/// <param name="Id">The item's stable, lower-case id, such as <c>sync-status</c>.</param>
/// <param name="Component">The Razor component that renders it.</param>
/// <remarks>Spec: .devbook/architecture/05-building-block-view.md; the shell is chrome only: local ADR 0085 §5</remarks>
public sealed record ShellFooterItem(string Id, Type Component);
