using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.UnitTests;

/// <summary>
/// The one rule both ends of the factory configuration exchange run (local ADR 0094 §22):
/// what a factory record must be for the service to store it. The desktop leaves out of its
/// push whatever this refuses, and the endpoint refuses a batch carrying one, so each case
/// here is a change that would otherwise take its whole batch down on every cycle.
/// </summary>
public class FactoryConfigurationRecordLimitsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Id = Guid.Parse("3c9e2f41-7b0a-5d12-8e4f-1a2b3c4d5e6f");

    private const string Lanes = """{"lanes":[{"name":"build","agents":2}]}""";

    private static FactoryConfigurationVersionPayload Version(int number, string? configuration = Lanes, string by = "DEV-TOWER", int? revertedFrom = null) =>
        new(number, configuration!, by, Noon.AddMinutes(number), revertedFrom);

    private static FactoryConfigurationChange Change(
        IReadOnlyList<FactoryConfigurationVersionPayload>? versions = null,
        string alias = "JSdotNet/Backlog",
        string kind = FactoryConfigurationRecordLimits.ConfigurationKind,
        Guid? id = null) =>
        new(id ?? Id, Noon, new FactoryConfigurationPayload(alias, kind, versions ?? [Version(1)]));

    [Fact]
    public void A_record_of_valid_versions_is_stored()
    {
        Assert.Null(FactoryConfigurationRecordLimits.WhyRefused(Change()));
        Assert.Null(FactoryConfigurationRecordLimits.WhyRefused(Change([Version(1), Version(2), Version(3, revertedFrom: 1)])));
    }

    /// <summary>Numbers rise but need not be dense: the Factory store drops the oldest past
    /// forty, so a record may start at 7.</summary>
    [Fact]
    public void A_record_whose_oldest_versions_were_dropped_is_stored()
    {
        Assert.Null(FactoryConfigurationRecordLimits.WhyRefused(Change([Version(7), Version(9)])));
    }

    [Fact]
    public void A_record_at_its_bounds_is_stored()
    {
        var full = new string('x', FactoryConfigurationRecordLimits.ConfigurationLength);
        var versions = Enumerable.Range(1, FactoryConfigurationRecordLimits.MaxVersions)
            .Select(number => Version(number, full, by: new string('b', FactoryConfigurationRecordLimits.ByLength)))
            .ToList();

        Assert.Null(FactoryConfigurationRecordLimits.WhyRefused(
            Change(versions, alias: new string('a', FactoryConfigurationRecordLimits.RepositoryAliasLength))));
    }

    [Theory]
    [InlineData("no record")]
    [InlineData("empty id")]
    [InlineData("blank repository alias")]
    [InlineData("unknown kind")]
    [InlineData("kind in another case")]
    [InlineData("autonomy kind in another case")]
    [InlineData("autonomy record of two versions")]
    [InlineData("autonomy record as a revert")]
    [InlineData("no versions")]
    [InlineData("null versions")]
    [InlineData("too many versions")]
    [InlineData("null version")]
    [InlineData("version zero")]
    [InlineData("versions out of order")]
    [InlineData("repeated version")]
    [InlineData("blank configuration")]
    [InlineData("configuration too long")]
    [InlineData("blank by")]
    [InlineData("by too long")]
    [InlineData("revert to a later version")]
    [InlineData("revert to itself")]
    [InlineData("revert to version zero")]
    [InlineData("repository alias too long")]
    public void A_record_no_device_could_file_is_refused(string fault)
    {
        var change = fault switch
        {
            "no record" => new FactoryConfigurationChange(Id, Noon, null!),
            "empty id" => Change(id: Guid.Empty),
            "blank repository alias" => Change(alias: " "),
            "unknown kind" => Change(kind: "lanes"),
            "autonomy kind in another case" => Change(kind: "Autonomy"),
            "autonomy record of two versions" => Change([Version(1), Version(2)], kind: FactoryConfigurationRecordLimits.AutonomyKind),
            "autonomy record as a revert" => Change([Version(2, revertedFrom: 1)], kind: FactoryConfigurationRecordLimits.AutonomyKind),
            "kind in another case" => Change(kind: "Configuration"),
            "no versions" => Change([]),
            "null versions" => new FactoryConfigurationChange(Id, Noon, new FactoryConfigurationPayload("JSdotNet/Backlog", "configuration", null!)),
            "too many versions" => Change([.. Enumerable.Range(1, FactoryConfigurationRecordLimits.MaxVersions + 1).Select(number => Version(number))]),
            "null version" => Change([Version(1), null!]),
            "version zero" => Change([Version(0)]),
            "versions out of order" => Change([Version(2), Version(1)]),
            "repeated version" => Change([Version(1), Version(1)]),
            "blank configuration" => Change([Version(1, " ")]),
            "configuration too long" => Change([Version(1, new string('x', FactoryConfigurationRecordLimits.ConfigurationLength + 1))]),
            "blank by" => Change([Version(1, by: "")]),
            "by too long" => Change([Version(1, by: new string('b', FactoryConfigurationRecordLimits.ByLength + 1))]),
            "revert to a later version" => Change([Version(1), Version(2, revertedFrom: 3)]),
            "revert to itself" => Change([Version(1), Version(2, revertedFrom: 2)]),
            "revert to version zero" => Change([Version(1), Version(2, revertedFrom: 0)]),
            "repository alias too long" => Change(alias: new string('a', FactoryConfigurationRecordLimits.RepositoryAliasLength + 1)),
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, null),
        };

        Assert.False(string.IsNullOrWhiteSpace(FactoryConfigurationRecordLimits.WhyRefused(change)));
    }

    /// <summary>A reason goes back in a <c>400</c> and into the desktop's warning, so it names
    /// the field and never echoes what the caller sent.</summary>
    [Fact]
    public void A_reason_never_repeats_the_callers_value()
    {
        var secret = "\"secret-lane-" + new string('z', FactoryConfigurationRecordLimits.ConfigurationLength) + "\"";

        var reason = FactoryConfigurationRecordLimits.WhyRefused(Change([Version(1, secret)]));

        Assert.NotNull(reason);
        Assert.DoesNotContain("secret-lane", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void The_wire_knows_the_lanes_and_the_autonomy_record()
    {
        Assert.Equal(["configuration", "autonomy"], FactoryConfigurationRecordLimits.Kinds);
    }

    /// <summary>The autonomy record travels as one version whose text is the record as JSON
    /// (local ADR 0094 §22), held to the same alias, size and by bounds as a configuration.</summary>
    [Fact]
    public void An_autonomy_record_of_one_version_is_stored()
    {
        Assert.Null(FactoryConfigurationRecordLimits.WhyRefused(
            Change([Version(1, """{"level":"assisted"}""")], kind: FactoryConfigurationRecordLimits.AutonomyKind)));
    }
}
