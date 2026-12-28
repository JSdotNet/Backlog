using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The two copies of devbook's factory contract the suites run: the release
/// <see cref="FactoryContractPinTests"/> pins, and the last one with the earlier block names, kept in
/// <c>tests/Fixtures/factory-contract-earlier/</c> from the commit its <c>source.json</c> names,
/// because Backlog still takes a file that uses them.
/// </summary>
/// <remarks>Term: .devbook/domain/factory/domain.md#block</remarks>
internal static class FactoryContracts
{
    private static readonly string Fixtures = Path.Combine(RepositoryRoot.Root.FullName, "tests", "Fixtures");

    /// <summary>The earlier contract's default lanes: Plan for <c>create</c> in the Feature lane,
    /// Implement first in the Bug lane.</summary>
    public static string EarlierLanes { get; } = File.ReadAllText(Path.Combine(Fixtures, "factory-contract-earlier", "lanes.json"));

    public static string Lanes(bool earlier) => earlier ? EarlierLanes : FactoryContractResources.DefaultLanes;

    public static string Conformance(bool earlier) => Path.Combine(Fixtures, earlier ? "factory-contract-earlier/conformance" : "factory-conformance");

    public static string Walks(bool earlier) => Path.Combine(Fixtures, earlier ? "factory-contract-earlier/walks" : "factory-walks");

    /// <summary>Each contract's default lanes.</summary>
    public static TheoryData<string> OneSetOfNames() => new() { Lanes(false), Lanes(true) };

    /// <summary>Every vector of both contracts, by whether it is the earlier one's and its file name.</summary>
    public static TheoryData<bool, string> Vectors(Func<bool, string> folder)
    {
        var data = new TheoryData<bool, string>();
        foreach (var earlier in new[] { false, true })
        {
            foreach (var file in Directory.EnumerateFiles(folder(earlier), "*.json").Order(StringComparer.Ordinal))
            {
                data.Add(earlier, Path.GetFileName(file));
            }
        }

        return data;
    }
}
