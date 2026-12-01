namespace Backlog.SharedKernel;

/// <summary>
/// A part of the desktop shell a module brings that is on every screen and no
/// screen of its own: a window-wide shortcut and the box it opens, such as the
/// Brain journal's Ctrl+J quick jot (local ADR 0076 §7).
/// <para>
/// A module registers one in the container from its <c>.UI</c> project's
/// registration, as it registers a <see cref="ShellSurface"/>. The shell's layout
/// renders every one registered through a <c>DynamicComponent</c>, beside the
/// routed page and outside it, so it outlives a route and a takeover alike. The
/// component takes no parameter: everything it needs it takes from the container.
/// A host that registers none renders nothing.
/// </para>
/// </summary>
/// <param name="Id">The overlay's stable, lower-case id, such as
/// <c>brain-quick-jot</c>.</param>
/// <param name="Component">The Razor component that renders it.</param>
public sealed record ShellOverlay(string Id, Type Component);
