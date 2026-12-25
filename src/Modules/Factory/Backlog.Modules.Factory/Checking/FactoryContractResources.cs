using System.Reflection;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// devbook's factory contract files, embedded from
/// <c>JSdotNet/devbook:plugins/delivery/resources</c> at delivery 1.46.0, with
/// <c>architecture</c> added beside the <c>arc42</c> kind and nothing else changed
/// (<c>factory.schema.json</c> and <c>factory/lanes.json</c>): the schema that decides
/// <c>shape</c>, and the default lanes a repository starts from (local ADR 0094 §22).
/// </summary>
public static class FactoryContractResources
{
    private static readonly Lazy<string> SchemaText = new(() => Read("factory.schema.json"));
    private static readonly Lazy<string> DefaultLanesText = new(() => Read("lanes.json"));

    /// <summary><c>factory.schema.json</c>: what a configuration may hold.</summary>
    public static string Schema => SchemaText.Value;

    /// <summary><c>factory/lanes.json</c>: the Feature, Bug and Spec lanes in the order
    /// delivery runs today.</summary>
    public static string DefaultLanes => DefaultLanesText.Value;

    /// <summary>
    /// <see cref="DefaultLanes"/> with the architecture kind under its one stored spelling: what a
    /// repository that commits no file is drawn with. An edit of it is proposed as the
    /// repository's file, which its delivery release reads, and a release accepts one spelling.
    /// </summary>
    public static string BuiltInLanes { get; } = DefaultLanesText.Value.Replace($", \"{DevbookPaths.ArchitectureFolder}\"", string.Empty, StringComparison.Ordinal);

    private static string Read(string name)
    {
        var assembly = typeof(FactoryContractResources).Assembly;
        using var stream = assembly.GetManifestResourceStream($"Backlog.Modules.Factory.Contract.{name}")
            ?? throw new InvalidOperationException($"The factory contract file {name} is not embedded in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
