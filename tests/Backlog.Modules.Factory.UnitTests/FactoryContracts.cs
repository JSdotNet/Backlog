using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The two copies of devbook's factory contract the suites run: the release
/// <see cref="FactoryContractPinTests"/> pins, and the next one, copied to
/// <c>tests/Fixtures/factory-contract-next/</c> from the commit its <c>source.json</c> names.
/// </summary>
/// <remarks>Term: .devbook/domain/factory/domain.md#block</remarks>
internal static class FactoryContracts
{
    private static readonly string Fixtures = Path.Combine(RepositoryRoot.Root.FullName, "tests", "Fixtures");

    /// <summary>The next contract's default lanes: Structure for <c>create</c> in the Feature
    /// lane, Reproduce first in the Bug lane.</summary>
    public static string NextLanes { get; } = File.ReadAllText(Path.Combine(Fixtures, "factory-contract-next", "lanes.json"));

    public static string Lanes(bool next) => next ? NextLanes : FactoryContractResources.DefaultLanes;

    public static string Conformance(bool next) => Path.Combine(Fixtures, next ? "factory-contract-next/conformance" : "factory-conformance");

    public static string Walks(bool next) => Path.Combine(Fixtures, next ? "factory-contract-next/walks" : "factory-walks");

    /// <summary>Each contract's default lanes.</summary>
    public static TheoryData<string> OneSetOfNames() => new() { Lanes(false), Lanes(true) };

    /// <summary>Every vector of both contracts, by whether it is the next one's and its file name.</summary>
    public static TheoryData<bool, string> Vectors(Func<bool, string> folder)
    {
        var data = new TheoryData<bool, string>();
        foreach (var next in new[] { false, true })
        {
            foreach (var file in Directory.EnumerateFiles(folder(next), "*.json").Order(StringComparer.Ordinal))
            {
                data.Add(next, Path.GetFileName(file));
            }
        }

        return data;
    }
}
