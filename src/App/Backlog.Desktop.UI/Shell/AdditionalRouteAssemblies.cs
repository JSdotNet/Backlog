using System.Reflection;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// Assemblies the router searches for pages besides this one.
/// <para>
/// Registered only by a host with routes of its own (the desktop harness). A service, not a
/// parameter on <c>Routes</c>: a root component's parameters cross to the browser as JSON,
/// and an <see cref="Assembly"/> does not serialize.
/// </para>
/// </summary>
public sealed record AdditionalRouteAssemblies(IReadOnlyList<Assembly> Assemblies);
