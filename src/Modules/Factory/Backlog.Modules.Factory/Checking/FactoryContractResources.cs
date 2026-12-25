using System.Reflection;

namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// devbook's factory contract files, embedded verbatim from
/// <c>JSdotNet/devbook:plugins/delivery/resources</c> at the delivery release
/// <c>Contract/release.json</c> pins (<c>factory.schema.json</c> and <c>factory/lanes.json</c>): the schema that decides
/// <c>shape</c>, and the default lanes a repository starts from (local ADR 0094 §22).
/// </summary>
public static class FactoryContractResources
{
    private static readonly Lazy<string> SchemaText = new(() => Read("factory.schema.json"));
    private static readonly Lazy<string> DefaultLanesText = new(() => Read("lanes.json"));

    /// <summary><c>factory.schema.json</c>, as devbook ships it.</summary>
    public static string Schema => SchemaText.Value;

    /// <summary><c>factory/lanes.json</c>: the Feature, Bug and Spec lanes in the order
    /// delivery runs today.</summary>
    public static string DefaultLanes => DefaultLanesText.Value;

    private static string Read(string name)
    {
        var assembly = typeof(FactoryContractResources).Assembly;
        using var stream = assembly.GetManifestResourceStream($"Backlog.Modules.Factory.Contract.{name}")
            ?? throw new InvalidOperationException($"The factory contract file {name} is not embedded in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
