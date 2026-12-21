using Backlog.Modules.DevPc.Adapters.Disk;
using Backlog.Modules.DevPc.Adapters.FileSystem;
using Backlog.Modules.DevPc.Disk;
using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

/// <summary>
/// Settings' Disk space section (.devbook/domain/dev-pc-management/features.md#disk-space): a limit per
/// drive beside the drive's free share now, saved to the settings file and checked against at once.
/// </summary>
public sealed class DiskLimitFieldsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-disk-limits");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
    private readonly DevPcsSettingsStore _settings;
    private readonly DiskSpaceCoordinator _disk;

    public DiskLimitFieldsTests()
    {
        _settings = new DevPcsSettingsStore(_temp.Combine("settings.json"));
        var simulated = SimulatedDisk.Sample(_time, TimeSpan.Zero);
        _disk = new DiskSpaceCoordinator(_settings, simulated, simulated, simulated, _time);
    }

    public void Dispose()
    {
        _disk.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public async Task Each_drive_has_its_limit_beside_its_free_share_now()
    {
        await _disk.CheckAsync(TestContext.Current.CancellationToken);
        using var context = Context();

        var fields = context.Render<DiskLimitFields>();

        Assert.Equal("Warn when C: has less free than", fields.Find("[data-testid=devpcs-settings-limit-c] label").TextContent.Trim());
        Assert.Equal("Now 23% free", fields.Find("[data-testid=devpcs-settings-limit-c] .field__help").TextContent.Trim());
        Assert.Equal("Now 12% free", fields.Find("[data-testid=devpcs-settings-limit-d] .field__help").TextContent.Trim());
        Assert.Equal("15", fields.Find("[data-testid=devpcs-settings-limit-d] input").GetAttribute("value"));
    }

    [Fact]
    public async Task A_changed_limit_is_saved_and_the_drives_are_checked_against_it()
    {
        await _disk.CheckAsync(TestContext.Current.CancellationToken);
        using var context = Context();
        string? saved = null;
        var fields = context.Render<DiskLimitFields>(parameters => parameters.Add(p => p.Saved, message => saved = message));

        await fields.InvokeAsync(() => fields.Find("[data-testid=devpcs-settings-limit-c] input").ChangeAsync(new ChangeEventArgs { Value = "25" }));

        Assert.Equal("All changes saved", saved);
        Assert.Equal(25, _settings.Load().DiskLimits.For("C:"));
        Assert.Contains(_disk.Current.LowDrives, drive => drive.Name == "C:");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("100")]
    [InlineData("12.5")]
    [InlineData("")]
    public async Task A_limit_outside_1_to_99_is_refused_and_nothing_is_saved(string value)
    {
        await _disk.CheckAsync(TestContext.Current.CancellationToken);
        using var context = Context();
        string? saved = null;
        var fields = context.Render<DiskLimitFields>(parameters => parameters.Add(p => p.Saved, message => saved = message));

        await fields.InvokeAsync(() => fields.Find("[data-testid=devpcs-settings-limit-c] input").ChangeAsync(new ChangeEventArgs { Value = value }));

        Assert.Null(saved);
        Assert.Contains(DiskLimitFields.RangeMessage, fields.Find("[data-testid=devpcs-settings-limit-c]").TextContent, StringComparison.Ordinal);
        Assert.False(File.Exists(_settings.Path));
    }

    private BunitContext Context()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<IDiskSpace>(_disk);
        context.Services.AddSingleton<IDevPcsSettingsStore>(_settings);
        return context;
    }
}
