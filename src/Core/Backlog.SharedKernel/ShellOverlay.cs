namespace Backlog.SharedKernel;

/// <summary>
/// A part of the desktop shell a module brings that is on every screen and no
/// screen of its own: a window-wide shortcut and the box it opens, such as the
/// Brain journal's Ctrl+J quick jot (local ADR 0092 §15).
/// The layout renders every one registered beside the routed page, so it outlives a
/// route and a takeover; the component takes no parameter.
/// </summary>
/// <param name="Id">The overlay's stable, lower-case id, such as
/// <c>brain-quick-jot</c>.</param>
/// <param name="Component">The Razor component that renders it.</param>
public sealed record ShellOverlay(string Id, Type Component);
