using Backlog.Modules.Work.Sync;
﻿using System.Collections.Concurrent;
using System.Net;
using System.Text;

using Bunit;

using Backlog.Infrastructure.Claude;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Adapters.Sessions;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.UI;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.SharedKernel;

using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.Devbook.FileSystem;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Devices panel: what a device is, and the two ways it gets to be one.
///
/// <para>The panel drives the real <see cref="DevicePairingClient"/> against a
/// scripted service rather than a stand-in for it, because the interesting
/// behaviour is the client's as much as the screen's — that a credential is
/// stored, that a ProblemDetails code becomes a sentence somebody can act on.
/// A seam between the two would have tested neither.</para>
/// </summary>
public sealed class SettingsDevicesTests
{
    private static readonly Guid Owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Device = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void With_the_feature_off_the_devices_tab_is_offered_as_Off_and_shows_only_the_note()
    {
        using var context = RenderSettings(syncEnabled: false);

        Assert.Contains("Devices", SettingsTabs(context.Component));
        Assert.Equal("Off", SettingsMenu.Badge(context.Component, "devices"));

        SettingsMenu.Open(context.Component, "Devices");

        Assert.Empty(context.Component.FindComponents<DevicesSettings>());
        Assert.StartsWith("Sync is turned off.", context.Component.Find("[data-testid='settings-feature-off']").TextContent.Trim());
    }

    /// <summary>
    /// The page is the Sync module's, not the shell's: the shell draws it only
    /// because a host registered the section, and holds no copy of its own to fall
    /// back on when none did.
    /// </summary>
    [Fact]
    public void The_devices_tab_is_offered_only_when_the_sync_section_is_registered()
    {
        using var context = RenderSettings(syncEnabled: true, registerSection: false);

        Assert.DoesNotContain("Devices", SettingsTabs(context.Component));
        Assert.Empty(context.Component.FindComponents<DevicesSettings>());
    }

    [Fact]
    public void The_devices_tab_renders_the_sync_modules_component()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
        {
            var page = Assert.Single(context.Component.FindComponents<DevicesSettings>());
            Assert.Single(page.FindAll("[data-testid='devices-status']"));
        });
    }

    [Fact]
    public void An_unpaired_device_is_offered_registering_and_pairing_but_not_a_code_to_hand_out()
    {
        using var context = RenderSettings(syncEnabled: true);

        Assert.Contains("Devices", SettingsTabs(context.Component));
        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
        {
            Assert.Single(context.Component.FindAll("[data-testid='devices-register']"));
            Assert.Single(context.Component.FindAll("[data-testid='devices-pair']"));
        });

        // Nothing to hand out: only a device that is already in may invite
        // another one, and this one has no token to ask with.
        Assert.Empty(context.Component.FindAll("[data-testid='devices-generate-code']"));
        Assert.Single(context.Component.FindAll("[data-testid='devices-empty']"));
    }

    [Fact]
    public void The_status_card_says_where_the_credential_would_be_kept_before_there_is_one()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-status']")));

        var status = context.Component.Find("[data-testid='devices-status']").TextContent;
        Assert.Contains(context.Credentials.StorePath, status, StringComparison.Ordinal);
    }

    [Fact]
    public void Registering_stores_the_credential_and_the_status_card_says_who_this_device_is()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-register']")));

        var name = context.Component.Find("[data-testid='devices-name']");
        name.Input("Workshop PC");

        context.Component.Find("[data-testid='devices-register-button']").Click();

        context.Component.WaitForAssertion(() =>
        {
            Assert.Contains("Workshop PC", context.Component.Find("[data-testid='devices-paired']").TextContent, StringComparison.Ordinal);
            Assert.Contains(Owner.ToString(), context.Component.Find("[data-testid='devices-identity']").TextContent, StringComparison.OrdinalIgnoreCase);
        });

        Assert.Equal("Workshop PC", context.Credentials.Current?.DeviceName);

        // And the panel has swapped states: a registered device offers a code
        // rather than the two ways of getting in.
        Assert.Single(context.Component.FindAll("[data-testid='devices-generate-code']"));
        Assert.Empty(context.Component.FindAll("[data-testid='devices-register']"));
        Assert.Contains("Registered", context.Component.Find("[data-testid='devices-message']").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The code is shown in the format a person reads out — two groups of four —
    /// while what the clipboard gets is the code itself, because the hyphen is
    /// not part of it.
    /// </summary>
    [Fact]
    public void Generating_a_code_shows_it_grouped_with_the_time_it_has_left()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-generate-code']")));

        context.Component.Find("[data-testid='devices-generate']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Equal("K7MN-9PQR", context.Component.Find("[data-testid='devices-code-display'] code").TextContent.Trim()));

        Assert.Contains("Expires in", context.Component.Find("[data-testid='devices-code-expiry']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The time a code has left is measured on the host's clock (app-defaults
    /// ADR 0007). The service answers with a code that expires ten minutes from the real
    /// now; a clock six and a half minutes ahead of it leaves three and a half, said as four.</summary>
    [Fact]
    public void The_time_a_code_has_left_is_measured_on_the_injected_clock()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            time: new FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(6.5)));

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-generate-code']")));

        context.Component.Find("[data-testid='devices-generate']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Equal("Expires in 4 minutes.", context.Component.Find("[data-testid='devices-code-expiry']").TextContent.Trim()));
    }

    /// <summary>The countdown can redraw the page while its window closes, when the window's services
    /// can no longer be asked for anything. The time left still counts down.</summary>
    [Fact]
    public async Task A_pairing_code_still_counts_down_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(6.5));
        using var context = RenderSettings(syncEnabled: true, paired: true, time: clock, window: window);
        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-generate-code']")));
        context.Component.Find("[data-testid='devices-generate']").Click();
        context.Component.WaitForAssertion(() =>
            Assert.Equal("Expires in 4 minutes.", context.Component.Find("[data-testid='devices-code-expiry']").TextContent.Trim()));

        window.Close();
        clock.Advance(TimeSpan.FromMinutes(1));
        context.Component.FindComponent<DevicesSettings>().Render();

        Assert.Equal("Expires in 3 minutes.", context.Component.Find("[data-testid='devices-code-expiry']").TextContent.Trim());
        await ClosingWindow.AssertNoRedrawFailedAsync(context.TestContext);
    }

    [Fact]
    public void Pairing_sends_the_code_normalized_and_stores_what_comes_back()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-pair']")));

        var code = context.Component.Find("[data-testid='devices-code']");
        code.Input("k7mn-9pqr");

        context.Component.Find("[data-testid='devices-pair-button']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Contains("Paired", context.Component.Find("[data-testid='devices-message']").TextContent, StringComparison.OrdinalIgnoreCase));

        Assert.Contains("/api/sync/devices/pair", context.Service.Paths);
        Assert.Contains("\"K7MN9PQR\"", context.Service.LastBody, StringComparison.Ordinal);
        Assert.NotNull(context.Credentials.Current);
    }

    /// <summary>
    /// A code that has already let a device in comes back as a 409 with a code of
    /// its own. bUnit swallows what an event handler throws, so this asserts on
    /// the sentence the failure has to produce rather than on the absence of an
    /// exception.
    /// </summary>
    [Fact]
    public void A_code_that_was_already_used_says_so_and_leaves_the_device_unpaired()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            respond: (_, _) => Problem(HttpStatusCode.Conflict, SyncErrorCodes.PairingCodeUsed, "That code has already paired a device."));

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-pair']")));

        var code = context.Component.Find("[data-testid='devices-code']");
        code.Input("K7MN9PQR");

        context.Component.Find("[data-testid='devices-pair-button']").Click();

        context.Component.WaitForAssertion(() =>
        {
            var message = context.Component.Find("[data-testid='devices-message']");
            Assert.Contains("already paired", message.TextContent, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("alert", message.GetAttribute("role"));
        });

        Assert.Null(context.Credentials.Current);
        Assert.Single(context.Component.FindAll("[data-testid='devices-pair']"));
    }

    // --- Task sync ----------------------------------------------------------

    /// <summary>An unpaired device has no owner to replicate under, so there is
    /// nothing for the section to do.</summary>
    [Fact]
    public void An_unpaired_device_is_not_offered_the_sync_section()
    {
        using var context = RenderSettings(syncEnabled: true, paired: false);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-register']")));

        Assert.Empty(context.Component.FindAll("[data-testid='devices-sync']"));
    }

    /// <summary>A head that registered no sync-state store cannot compose the
    /// loop, and hides the section rather than offering a button that cannot
    /// work.</summary>
    [Fact]
    public void A_host_without_a_session_hides_the_section_rather_than_failing()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, registerTaskSync: false);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-status']")));

        Assert.Empty(context.Component.FindAll("[data-testid='devices-sync']"));
    }

    /// <summary>
    /// The harder half of the same rule. AddTaskSyncClient registers the worker
    /// for a head that opts in and deliberately registers no ITaskSyncStateStore,
    /// so on a head that has not chosen one the worker is registered and
    /// unconstructable - and asking for it throws rather than answering null. The
    /// screen still has to open.
    /// </summary>
    [Fact]
    public void A_session_that_cannot_be_constructed_hides_the_section_rather_than_failing()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, sessionMissingItsStore: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-status']")));

        Assert.Empty(context.Component.FindAll("[data-testid='devices-sync']"));
    }

    [Fact]
    public void Syncing_reports_what_the_exchange_did()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-sync']")));

        Assert.Contains(
            "not synced yet",
            context.Component.Find("[data-testid='devices-sync-result']").TextContent,
            StringComparison.OrdinalIgnoreCase);

        context.Component.Find("[data-testid='devices-sync-now']").Click();

        context.Component.WaitForAssertion(() =>
        {
            var line = context.Component.Find("[data-testid='devices-sync-result']").TextContent;
            Assert.Contains("Sent 1", line, StringComparison.Ordinal);
            Assert.Contains("received 0", line, StringComparison.Ordinal);
        });

        Assert.Contains("/api/sync/tasks", context.Service.Paths);
    }

    /// <summary>
    /// bUnit swallows what an event handler throws, so this asserts on the state
    /// a failure has to produce - the shared devices alert saying so, and the
    /// status line still on its untouched text - rather than on an exception.
    /// </summary>
    [Fact]
    public void A_replica_that_is_not_reachable_says_so_and_leaves_the_line_alone()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            respond: (request, _) => request.RequestUri!.AbsolutePath.EndsWith("/tasks", StringComparison.Ordinal)
                ? Problem(HttpStatusCode.ServiceUnavailable, SyncErrorCodes.ReplicaUnavailable, "The replica is not reachable yet.")
                : Token());

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-sync']")));

        context.Component.Find("[data-testid='devices-sync-now']").Click();

        context.Component.WaitForAssertion(() =>
        {
            var message = context.Component.Find("[data-testid='devices-message']");
            Assert.Contains("not reachable", message.TextContent, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("alert", message.GetAttribute("role"));
        });

        Assert.Contains(
            "not synced yet",
            context.Component.Find("[data-testid='devices-sync-result']").TextContent,
            StringComparison.OrdinalIgnoreCase);
    }

    // --- Starting over --------------------------------------------------------

    /// <summary>
    /// Both of these cost a long exchange over somebody's connection, so neither
    /// happens on one press. Cancelling has to leave the progress exactly where
    /// it was - a reset that happened anyway would be the one thing the question
    /// exists to prevent.
    /// </summary>
    [Fact]
    public void Starting_over_is_asked_before_it_is_done()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-sync-republish']")));

        var watermark = context.SyncState.Current.PushWatermark;

        context.Component.Find("[data-testid='devices-sync-republish']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Contains(
                "sent to the cloud again",
                context.Component.Find("[data-testid='devices-sync-reset-dialog']").TextContent,
                StringComparison.OrdinalIgnoreCase));

        context.Component.Find("[data-testid='devices-sync-reset-cancel']").Click();

        Assert.Equal(watermark, context.SyncState.Current.PushWatermark);
    }

    /// <summary>Confirming forgets how far this device has pushed, which is what
    /// makes every task on the machine - tombstones included - eligible again.
    /// <para>
    /// Asserted against the states the store was given rather than the one it
    /// ended on, for the reason
    /// <see cref="ForgetfulTaskSyncStateStore.Saved"/> gives: the cycle that
    /// carries the reset out immediately pushes what the reset made eligible,
    /// and advances the watermark again in doing so.
    /// </para></summary>
    [Fact]
    public void Republishing_resets_the_push_watermark()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-sync-republish']")));

        context.Component.Find("[data-testid='devices-sync-republish']").Click();
        context.Component.Find("[data-testid='devices-sync-reset-confirm']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Contains(context.SyncState.Saved, state => state.PushWatermark == DateTimeOffset.MinValue));
    }

    /// <summary>And confirming the other one forgets the feed position, which is
    /// what makes a machine that was emptied or restored read the owner's changes
    /// from the beginning again. Asserted the same way and for the same reason -
    /// the pull the reset asks for takes a fresh cursor the moment it
    /// finishes.</summary>
    [Fact]
    public void Rehydrating_clears_the_pull_cursor()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-sync-rehydrate']")));

        Assert.Equal("cursor-1", context.SyncState.Current.PullCursor);

        context.Component.Find("[data-testid='devices-sync-rehydrate']").Click();
        context.Component.Find("[data-testid='devices-sync-reset-confirm']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Contains(context.SyncState.Saved, state => state.PullCursor is null));
    }

    // --- The page's headline and cards ------------------------------------------

    /// <summary>The headline says whether this device is paired, and moves the moment
    /// registering makes it so.</summary>
    [Fact]
    public void The_headline_says_whether_this_device_is_paired()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Equal("This device is not paired.", Headline(context.Component)));

        context.Component.Find("[data-testid='devices-name']").Input("Workshop PC");
        context.Component.Find("[data-testid='devices-register-button']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Equal("This device is paired with the sync service.", Headline(context.Component)));
    }

    /// <summary>A credential the service no longer recognises opens nothing, so the
    /// headline reads as the cards under it do: not paired.</summary>
    [Fact]
    public void A_device_the_service_no_longer_knows_is_headlined_as_not_paired()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            withTokenPipeline: true,
            respond: (request, _) => IsTokenRequest(request)
                ? Problem(HttpStatusCode.Unauthorized, SyncErrorCodes.DeviceCredentialInvalid, "That device id and credential do not match a registered device.")
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
        {
            Assert.Single(context.Component.FindAll("[data-testid='devices-unregistered']"));
            Assert.Equal("This device is not paired.", Headline(context.Component));
        });
    }

    /// <summary>Each group is a card, and the cards a device draws are the ones the
    /// section declares, in the declared order: a paired device the sync cards and
    /// the code to hand out, an unpaired one the two ways in.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_cards_on_the_page_are_the_ones_its_section_declares(bool paired)
    {
        var section = new ServiceCollection().AddSyncSettings()
            .Select(descriptor => descriptor.ImplementationInstance).OfType<SettingsSection>().Single();
        Assert.Equal(
            ["Sync service", "This device", "Paired devices", "Sync tasks", "Sync sessions", "Register this device", "Pair with another device", "Let another device in"],
            section.CardTitles!);

        using var context = RenderSettings(syncEnabled: true, paired: paired, registerSessionSync: true);
        OpenDevicesTab(context.Component);

        string[] expected = paired
            ? ["This device", "Paired devices", "Sync tasks", "Sync sessions", "Let another device in"]
            : ["This device", "Register this device", "Pair with another device"];

        context.Component.WaitForAssertion(() =>
        {
            var page = Assert.Single(context.Component.FindComponents<DevicesSettings>());
            var drawn = page.FindAll(".settings-card__title").Select(title => title.TextContent.Trim()).ToArray();

            Assert.Equal(section.CardTitles!.Where(drawn.Contains), drawn);
            Assert.Subset(drawn.ToHashSet(), expected.ToHashSet());
        });

        foreach (var testId in paired
            ? new[] { "devices-status", "devices-list", "devices-sync", "devices-session-sync", "devices-generate-code" }
            : ["devices-status", "devices-register", "devices-pair"])
        {
            Assert.Single(context.Component.FindAll($"section.settings-card[data-testid='{testId}']"));
        }
    }

    private static string Headline(IRenderedComponent<Settings> component) =>
        component.Find("[data-testid='settings-headline']").TextContent.Trim();

    // --- Paired devices -------------------------------------------------------

    private static readonly Guid Phone = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Tablet = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid Laptop = Guid.Parse("55555555-5555-5555-5555-555555555555");

    /// <summary>Every device the service lists is a row, oldest first as it lists them, and
    /// each row says how the device came in. A row this desktop cannot revoke names the
    /// device that can.</summary>
    [Fact]
    public void A_paired_device_lists_every_device_of_its_owner_and_marks_itself()
    {
        var devices = Owners();
        using var context = RenderSettings(syncEnabled: true, paired: true, respond: Roster(devices));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Equal(
                ["Workshop PC", "Pixel 8", "Galaxy Tab", "Old laptop"],
                context.Component.FindAll("[data-testid='agent-row-name']").Select(name => name.TextContent.Trim())));

        var mine = Meta(context, Device);
        Assert.StartsWith("This device · Registered with GitHub sign-in", mine, StringComparison.Ordinal);
        Assert.StartsWith("Paired by this device", Meta(context, Phone), StringComparison.Ordinal);
        Assert.StartsWith("Paired by Pixel 8; revoke it there", Meta(context, Laptop), StringComparison.Ordinal);
    }

    [Fact]
    public void Revoke_is_offered_only_on_the_rows_this_device_paired()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true, respond: Roster(Owners()));

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Equal(4, context.Component.FindAll("[data-testid='devices-row']").Count));

        Assert.Empty(Row(context, Device).QuerySelectorAll("[data-testid='agent-row-revoke']"));
        Assert.Single(Row(context, Phone).QuerySelectorAll("[data-testid='agent-row-revoke']"));
        Assert.Single(Row(context, Tablet).QuerySelectorAll("[data-testid='agent-row-revoke']"));
        Assert.Empty(Row(context, Laptop).QuerySelectorAll("[data-testid='agent-row-revoke']"));
    }

    /// <summary>The first Revoke asks, in the row's own actions, and sends nothing; Keep puts
    /// the row back as it was.</summary>
    [Fact]
    public void The_first_Revoke_asks_in_place_and_Keep_restores_the_row()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true, respond: Roster(Owners()));
        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() => Assert.NotNull(Row(context, Phone)));

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();

        context.Component.WaitForAssertion(() =>
            Assert.Equal(
                "Revoke Pixel 8? It can no longer sync your backlog.",
                Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-question']")!.TextContent.Trim()));
        Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']"));
        Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-keep']"));
        Assert.Empty(context.Service.Deletes);

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-keep']")!.Click();

        context.Component.WaitForAssertion(() =>
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")));
        Assert.Empty(context.Component.FindAll("[data-testid='agent-row-revoke-question']"));
        Assert.DoesNotContain(context.Service.Methods, method => method == HttpMethod.Delete);
    }

    /// <summary>The second Revoke asks Windows Hello, then revokes that device once; its row
    /// goes and the list is read again.</summary>
    [Fact]
    public void The_second_Revoke_revokes_the_device_once_and_its_row_goes()
    {
        var consent = new ScriptedConsent(UserConsentOutcome.Verified);
        using var context = RenderSettings(syncEnabled: true, paired: true, respond: Roster(Owners()), consent: consent);
        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() => Assert.NotNull(Row(context, Phone)));

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();
        context.Component.WaitForAssertion(() =>
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")));
        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")!.Click();

        context.Component.WaitForAssertion(() =>
        {
            Assert.Null(Row(context, Phone));
            Assert.Contains("Pixel 8 is revoked", context.Component.Find("[data-testid='devices-message']").TextContent, StringComparison.Ordinal);
        });

        Assert.Equal($"/api/sync/devices/{Phone:D}", Assert.Single(context.Service.Deletes));
        Assert.Single(consent.Prompts);
        Assert.Equal(3, context.Component.FindAll("[data-testid='devices-row']").Count);
    }

    /// <summary>Windows Hello cancelled or missing: nothing is sent, the row stays with its
    /// Revoke, and the row itself says why - beside the Revoke the focus goes back to, not in
    /// the status line at the foot of the page. Asking again clears it.</summary>
    [Theory]
    [InlineData(UserConsentOutcome.Declined, "Windows Hello was cancelled")]
    [InlineData(UserConsentOutcome.NotAvailable, "Windows Hello is not available")]
    public void A_revocation_Windows_Hello_did_not_confirm_leaves_the_row_saying_why(UserConsentOutcome outcome, string reason)
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, respond: Roster(Owners()), consent: new ScriptedConsent(outcome));
        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() => Assert.NotNull(Row(context, Phone)));

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();
        context.Component.WaitForAssertion(() =>
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")));
        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")!.Click();

        context.Component.WaitForAssertion(() =>
        {
            var error = Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-error']");
            Assert.NotNull(error);
            Assert.Contains(reason, error.TextContent, StringComparison.Ordinal);
            Assert.Equal("alert", error.GetAttribute("role"));
        });

        Assert.DoesNotContain(
            context.Component.FindAll("[data-testid='devices-message']"),
            message => message.TextContent.Contains(reason, StringComparison.Ordinal));
        Assert.Single(context.Component.FindAll("[data-testid='agent-row-revoke-error']"));
        Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']"));
        Assert.Empty(context.Service.Deletes);

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();

        context.Component.WaitForAssertion(() =>
            Assert.Empty(context.Component.FindAll("[data-testid='agent-row-revoke-error']")));
    }

    /// <summary>The first Revoke's button goes when the question replaces it, so the focus
    /// moves onto the confirming Revoke; Keep, and a revocation that failed, put it back on
    /// the row's own Revoke rather than leave it on the page.</summary>
    [Fact]
    public void The_focus_follows_the_question_and_comes_back_to_the_rows_Revoke()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, respond: Roster(Owners()), consent: new ScriptedConsent(UserConsentOutcome.Declined));
        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() => Assert.NotNull(Row(context, Phone)));

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();
        context.Component.WaitForAssertion(() =>
            Assert.Equal(Reference(Row(context, Phone), "agent-row-revoke-confirm"), LastFocused(context)));

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-keep']")!.Click();
        context.Component.WaitForAssertion(() =>
            Assert.Equal(Reference(Row(context, Phone), "agent-row-revoke"), LastFocused(context)));

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();
        context.Component.WaitForAssertion(() =>
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")));
        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")!.Click();

        context.Component.WaitForAssertion(() =>
        {
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-error']"));
            Assert.Equal(Reference(Row(context, Phone), "agent-row-revoke"), LastFocused(context));
        });
    }

    /// <summary>Two devices of one name are two Revoke buttons a screen reader tells apart:
    /// each says the day its device was added, and, where that matches too, the start of
    /// its id.</summary>
    [Fact]
    public void Revoke_names_each_device_apart_when_two_share_a_name()
    {
        var day = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
        var twin = Guid.Parse("66666666-6666-6666-6666-666666666666");
        var devices = new List<DeviceSummary>
        {
            new(Device, "Workshop PC", day, null),
            new(Phone, "Pixel 8", day.AddDays(1), Device),
            new(Tablet, "Pixel 8", day.AddDays(2), Device),
            new(twin, "Pixel 8", day.AddDays(2).AddMinutes(5), Device),
        };
        using var context = RenderSettings(syncEnabled: true, paired: true, respond: Roster(devices));
        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() => Assert.NotNull(Row(context, twin)));

        string Label(Guid device) => Row(context, device).QuerySelector("[data-testid='agent-row-revoke']")!.GetAttribute("aria-label")!;
        static string Added(DateTimeOffset at) => at.ToLocalTime().ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture);

        var labels = new[] { Label(Phone), Label(Tablet), Label(twin) };
        Assert.Equal(3, labels.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal($"Revoke Pixel 8, added {Added(day.AddDays(1))}", labels[0]);
        Assert.StartsWith($"Revoke Pixel 8, added {Added(day.AddDays(2))}, id ", labels[1], StringComparison.Ordinal);

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();
        context.Component.WaitForAssertion(() => Assert.Equal(
            $"Revoke Pixel 8, added {Added(day.AddDays(1))} now",
            Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")!.GetAttribute("aria-label")));
    }

    /// <summary>While Windows Hello asks about one device, every other row's Revoke is drawn
    /// but cannot be pressed, so a second revocation never starts under the first; the
    /// answer gives them back.</summary>
    [Fact]
    public void While_one_device_is_being_revoked_the_other_rows_Revoke_waits()
    {
        var consent = new HeldConsent();
        using var context = RenderSettings(syncEnabled: true, paired: true, respond: Roster(Owners()), consent: consent);
        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() => Assert.NotNull(Row(context, Tablet)));

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();
        context.Component.WaitForAssertion(() =>
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")));
        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-confirm']")!.Click();

        context.Component.WaitForAssertion(() =>
        {
            Assert.Single(consent.Prompts);
            Assert.True(Row(context, Tablet).QuerySelector("[data-testid='agent-row-revoke']")!.HasAttribute("disabled"));
        });

        consent.Answer(UserConsentOutcome.Declined);

        context.Component.WaitForAssertion(() =>
        {
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-error']"));
            Assert.False(Row(context, Tablet).QuerySelector("[data-testid='agent-row-revoke']")!.HasAttribute("disabled"));
        });
    }

    [Fact]
    public void Only_one_row_asks_at_a_time()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true, respond: Roster(Owners()));
        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() => Assert.NotNull(Row(context, Tablet)));

        Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']")!.Click();
        context.Component.WaitForAssertion(() =>
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke-question']")));

        Row(context, Tablet).QuerySelector("[data-testid='agent-row-revoke']")!.Click();

        context.Component.WaitForAssertion(() =>
        {
            Assert.Single(context.Component.FindAll("[data-testid='agent-row-revoke-question']"));
            Assert.NotNull(Row(context, Tablet).QuerySelector("[data-testid='agent-row-revoke-question']"));
            Assert.NotNull(Row(context, Phone).QuerySelector("[data-testid='agent-row-revoke']"));
        });
    }

    [Fact]
    public void A_device_list_the_service_would_not_give_says_so_on_the_card()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            respond: (request, _) => IsListRequest(request)
                ? Problem(HttpStatusCode.ServiceUnavailable, "sync.unavailable", "The service is busy.")
                : Roster(Owners())(request, 0));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-list-unread']")));
        Assert.Empty(context.Component.FindAll("[data-testid='devices-row']"));
    }

    /// <summary>This desktop, registered with the sign-in; a phone and a tablet it paired;
    /// and a laptop the phone paired.</summary>
    private static List<DeviceSummary> Owners()
    {
        var day = new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

        return
        [
            new DeviceSummary(Device, "Workshop PC", day, null),
            new DeviceSummary(Phone, "Pixel 8", day.AddDays(1), Device),
            new DeviceSummary(Tablet, "Galaxy Tab", day.AddDays(2), Device),
            new DeviceSummary(Laptop, "Old laptop", day.AddDays(3), Phone),
        ];
    }

    /// <summary>A service holding <paramref name="devices"/>: the status counts them, the list
    /// answers them, and a revocation takes one out.</summary>
    private static Func<HttpRequestMessage, int, HttpResponseMessage> Roster(List<DeviceSummary> devices) => (request, _) =>
    {
        lock (devices)
        {
            if (IsStatusRequest(request)) return Status(devices.Count);
            if (IsListRequest(request)) return DeviceList([.. devices]);

            if (request.Method == HttpMethod.Delete)
            {
                var path = request.RequestUri!.AbsolutePath;
                var id = Guid.Parse(path[(path.LastIndexOf('/') + 1)..]);
                devices.RemoveAll(device => device.DeviceId == id);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    };

    private static AngleSharp.Dom.IElement Row(SettingsRenderContext context, Guid device) =>
        context.Component.FindAll($"[data-testid='devices-row'][data-device='{device}']").SingleOrDefault()!;

    /// <summary>The element reference bUnit wrote on a row's button.</summary>
    private static string? Reference(AngleSharp.Dom.IElement row, string testId) =>
        row.QuerySelector($"[data-testid='{testId}']")?.GetAttribute("blazor:elementreference");

    /// <summary>The element the last FocusAsync was aimed at.</summary>
    private static string? LastFocused(SettingsRenderContext context) =>
        context.TestContext.RecordedCalls()
            .LastOrDefault(invocation => invocation.Identifier.EndsWith("focus", StringComparison.Ordinal))
            .Arguments is [Microsoft.AspNetCore.Components.ElementReference reference, ..] ? reference.Id : null;

    private static string Meta(SettingsRenderContext context, Guid device) =>
        Row(context, device).QuerySelector("[data-testid='agent-row-meta']")!.TextContent.Trim();

    /// <summary>A Windows Hello that answers <paramref name="outcome"/> and keeps every prompt.</summary>
    private sealed class ScriptedConsent(UserConsentOutcome outcome) : IUserConsent
    {
        public List<string> Prompts { get; } = [];

        public Task<UserConsentOutcome> VerifyAsync(string message, CancellationToken cancellationToken = default)
        {
            Prompts.Add(message);
            return Task.FromResult(outcome);
        }

        public Task<UserConsentOutcome> VerifyEveryTimeAsync(string message, CancellationToken cancellationToken = default) =>
            VerifyAsync(message, cancellationToken);
    }

    /// <summary>A Windows Hello that keeps asking until the test answers it.</summary>
    private sealed class HeldConsent : IUserConsent
    {
        private readonly TaskCompletionSource<UserConsentOutcome> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentQueue<string> Prompts { get; } = new();

        public Task<UserConsentOutcome> VerifyAsync(string message, CancellationToken cancellationToken = default)
        {
            Prompts.Enqueue(message);
            return _answer.Task;
        }

        public Task<UserConsentOutcome> VerifyEveryTimeAsync(string message, CancellationToken cancellationToken = default) =>
            VerifyAsync(message, cancellationToken);

        public void Answer(UserConsentOutcome outcome) => _answer.TrySetResult(outcome);
    }

    // --- The session loop's card ----------------------------------------------

    /// <summary>The session loop gets a card on the same terms as the task loop:
    /// paired, recognised, and composed by the host. A head that composed none
    /// - which is every test above - shows nothing.</summary>
    [Fact]
    public void The_sessions_card_is_shown_only_where_the_host_composed_the_loop()
    {
        using var without = RenderSettings(syncEnabled: true, paired: true);
        OpenDevicesTab(without.Component);
        without.Component.WaitForAssertion(() =>
            Assert.Single(without.Component.FindAll("[data-testid='devices-sync']")));
        Assert.Empty(without.Component.FindAll("[data-testid='devices-session-sync']"));

        using var with = RenderSettings(syncEnabled: true, paired: true, registerSessionSync: true);
        OpenDevicesTab(with.Component);
        with.Component.WaitForAssertion(() =>
            Assert.Single(with.Component.FindAll("[data-testid='devices-session-sync']")));
    }

    /// <summary>Republishing sessions forgets how far this device has pushed
    /// them, asked first and asserted against the states the store was given -
    /// for the reason <see cref="ForgetfulTaskSyncStateStore.Saved"/> gives.</summary>
    [Fact]
    public void Republishing_sessions_is_asked_first_and_then_resets_the_watermark()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true, registerSessionSync: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-session-sync-republish']")));

        context.Component.Find("[data-testid='devices-session-sync-republish']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Contains(
                "session record",
                context.Component.Find("[data-testid='devices-sync-reset-dialog']").TextContent,
                StringComparison.OrdinalIgnoreCase));

        Assert.DoesNotContain(context.SessionSyncState!.Saved, state => state.PushWatermark == DateTimeOffset.MinValue);

        context.Component.Find("[data-testid='devices-sync-reset-confirm']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Contains(context.SessionSyncState.Saved, state => state.PushWatermark == DateTimeOffset.MinValue));
    }

    // --- A credential the service no longer knows ----------------------------

    /// <summary>
    /// The reproduction, end to end through the pipeline the app actually runs:
    /// the sync service was restarted, so it no longer knows a device this
    /// machine still holds a credential for. The token endpoint says so; every
    /// bearer call after it goes out unauthenticated and earns a bare 401 that
    /// says nothing. Before this, the panel went on reporting a healthy pairing
    /// and offered no way back but deleting the credential file by hand.
    /// </summary>
    [Fact]
    public void A_device_the_service_no_longer_knows_is_told_so_and_offered_a_way_back()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            withTokenPipeline: true,
            respond: (request, _) => IsTokenRequest(request)
                ? Problem(HttpStatusCode.Unauthorized, SyncErrorCodes.DeviceCredentialInvalid, "That device id and credential do not match a registered device.")
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
        {
            var notice = context.Component.Find("[data-testid='devices-unregistered']");
            Assert.Contains("no longer", notice.TextContent, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("alert", notice.GetAttribute("role"));
        });

        // Both ways back in, from a device that still has a credential - which
        // is the gate that used to be StoredDevice is null.
        Assert.Single(context.Component.FindAll("[data-testid='devices-register']"));
        Assert.Single(context.Component.FindAll("[data-testid='devices-pair']"));

        // And nothing that cannot work: a device the service refuses cannot
        // invite another one.
        Assert.Empty(context.Component.FindAll("[data-testid='devices-generate-code']"));

        // The credential is still on disk. Saying the service has forgotten this
        // device is not the same as forgetting it, and only the person decides
        // the second one.
        Assert.NotNull(context.Credentials.Current);
    }

    /// <summary>
    /// The failure mode the recovery must not create. A service that cannot be
    /// reached has said nothing about this credential, and a panel that offered
    /// to re-register over it would be telling a person their pairing is gone
    /// every time a laptop woke up on a dead network.
    /// </summary>
    [Fact]
    public void A_service_that_cannot_be_reached_leaves_the_device_paired()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            withTokenPipeline: true,
            respond: (_, _) => throw new HttpRequestException("No route to host."));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-paired']")));

        Assert.Empty(context.Component.FindAll("[data-testid='devices-unregistered']"));
        Assert.Empty(context.Component.FindAll("[data-testid='devices-register']"));
        Assert.NotNull(context.Credentials.Current);
    }

    /// <summary>
    /// The other route to the same verdict, and the one a Cosmos-backed registry
    /// will make ordinary: the token is fine, but the device behind it is gone,
    /// so the status call itself answers 401 with a code. Panel reads the code
    /// rather than the status line, because a bare 401 means something else.
    /// </summary>
    [Fact]
    public void A_status_call_that_says_the_device_is_gone_offers_a_way_back()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            respond: (_, _) => Problem(
                HttpStatusCode.Unauthorized,
                SyncErrorCodes.DeviceCredentialInvalid,
                "That device is no longer registered. Register or pair this device again."));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-unregistered']")));

        Assert.Single(context.Component.FindAll("[data-testid='devices-register']"));
    }

    /// <summary>
    /// A bare 401 is what a request with no token at all earns, which is also
    /// what a service that was merely unreachable a moment ago produces. It is
    /// not a verdict on the credential and must not read as one.
    /// </summary>
    [Fact]
    public void A_status_call_that_merely_fails_does_not_unpair_anything()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            respond: (_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-paired']")));

        Assert.Empty(context.Component.FindAll("[data-testid='devices-unregistered']"));
        Assert.NotNull(context.Credentials.Current);
    }

    /// <summary>
    /// The escape hatch that does not depend on the service saying anything -
    /// for a credential that is stale for a reason nobody will ever be told,
    /// like a service that moved or is never coming back. Destructive, so it is
    /// asked first.
    /// </summary>
    [Fact]
    public void Forgetting_this_device_asks_first_and_then_unpairs_it()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-forget']")));

        context.Component.Find("[data-testid='devices-forget']").Click();

        // Nothing is gone yet: the question is up and the credential is intact.
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-forget-dialog']")));
        Assert.NotNull(context.Credentials.Current);

        context.Component.Find("[data-testid='devices-forget-confirm']").Click();

        context.Component.WaitForAssertion(() =>
        {
            Assert.Null(context.Credentials.Current);
            Assert.Single(context.Component.FindAll("[data-testid='devices-empty']"));
            Assert.Single(context.Component.FindAll("[data-testid='devices-register']"));
        });

        Assert.Empty(context.Component.FindAll("[data-testid='devices-generate-code']"));
    }

    [Fact]
    public void Forgetting_this_device_can_be_called_off()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-forget']")));

        context.Component.Find("[data-testid='devices-forget']").Click();
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-forget-dialog']")));

        context.Component.Find("[data-testid='devices-forget-cancel']").Click();

        context.Component.WaitForAssertion(() =>
            Assert.Empty(context.Component.FindAll("[data-testid='devices-forget-dialog']")));

        Assert.NotNull(context.Credentials.Current);
        Assert.Single(context.Component.FindAll("[data-testid='devices-paired']"));
    }

    /// <summary>
    /// An unpaired device has no credential to forget, so it is not offered the
    /// control - the only thing on the panel that could destroy something.
    /// </summary>
    [Fact]
    public void An_unpaired_device_is_not_offered_a_credential_to_forget()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-empty']")));

        Assert.Empty(context.Component.FindAll("[data-testid='devices-forget']"));
    }

    /// <summary>
    /// The reproduction as it actually happens after a restart, which is not
    /// quite what the test above covers. The panel opens holding a token that
    /// has not expired, so nothing goes near the token endpoint; the service
    /// signs with a new key now, so the bearer call comes back 401 with no code
    /// at all. Nothing in that exchange is a verdict on the credential.
    /// <para>
    /// So the panel asks. A status call that failed while this device holds a
    /// credential is followed by one question to the token endpoint - the only
    /// place that can answer it - and that is what produces the state.
    /// </para>
    /// </summary>
    [Fact]
    public void A_stale_token_is_chased_back_to_the_credential_that_minted_it()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            withTokenPipeline: true,
            respond: (_, index) => index switch
            {
                // The token cached from before the restart: minted happily.
                0 => Token(),

                // The bearer call, refused because the signing key moved. Bare:
                // no code, nothing to read.
                1 => new HttpResponseMessage(HttpStatusCode.Unauthorized),

                // The question, and the answer that settles it.
                _ => Problem(
                    HttpStatusCode.Unauthorized,
                    SyncErrorCodes.DeviceCredentialInvalid,
                    "That device id and credential do not match a registered device."),
            });

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-unregistered']")));

        Assert.Single(context.Component.FindAll("[data-testid='devices-register']"));
        Assert.NotNull(context.Credentials.Current);
    }

    /// <summary>
    /// The same opening move, but the service is simply gone by the time the
    /// question is asked. It has said nothing about the credential, so the
    /// device stays paired - this is the guard on the extra call the test above
    /// introduced.
    /// </summary>
    [Fact]
    public void A_stale_token_chased_to_a_service_that_is_gone_leaves_the_device_paired()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            withTokenPipeline: true,
            respond: (_, index) => index switch
            {
                0 => Token(),
                1 => new HttpResponseMessage(HttpStatusCode.Unauthorized),
                _ => throw new HttpRequestException("No route to host."),
            });

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-paired']")));

        Assert.Empty(context.Component.FindAll("[data-testid='devices-unregistered']"));
        Assert.NotNull(context.Credentials.Current);

        // A service that answered the question with nothing has not said the
        // credential works, so there is nothing to ask the count with. Anything
        // beyond the one question would be the hammering the question exists
        // to avoid.
        Assert.Single(context.Service.Paths, path => path.EndsWith("/devices/me", StringComparison.Ordinal));
    }

    /// <summary>
    /// The ordinary outcome of the same opening move once registrations
    /// survive a restart: the credential still works, the service says so by
    /// minting a token, and the device is still paired. The refused status call
    /// is what carried the count of other devices, so the panel asks for it
    /// again - once, and only because the service has just answered that the
    /// credential is good. Before this, the card said "Paired as" and nothing
    /// about the other devices until the tab was opened a second time.
    /// </summary>
    [Fact]
    public void A_stale_token_that_the_credential_replaces_brings_the_paired_count_back_on_first_load()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            withTokenPipeline: true,
            respond: (request, index) => index switch
            {
                // The token cached from before the restart: minted happily.
                0 => Token(),

                // The bearer call, refused because the signing key moved.
                1 => new HttpResponseMessage(HttpStatusCode.Unauthorized),

                // The question, answered with a fresh token: still registered.
                2 when IsTokenRequest(request) => Token(),

                // The status call sent again with the token just minted.
                3 when IsStatusRequest(request) => Status(pairedDeviceCount: 3),

                // The status answered, so the Paired devices card reads the list.
                4 when IsListRequest(request) => DeviceList(new DeviceSummary(Device, "Workshop PC", DateTimeOffset.UtcNow, null)),

                _ => throw new InvalidOperationException($"Unexpected call #{index} to {request.RequestUri}."),
            });

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Contains(
                "2 other devices are paired.",
                context.Component.Find("[data-testid='devices-identity']").TextContent,
                StringComparison.Ordinal));

        Assert.Empty(context.Component.FindAll("[data-testid='devices-unregistered']"));
        Assert.Single(context.Component.FindAll("[data-testid='devices-generate-code']"));

        // Once. The second status call is the answer being used, not a retry
        // loop: two status calls and two token calls, in that order, and then the
        // one read of the device list that a status answer lets through.
        context.Component.WaitForAssertion(() =>
            Assert.Equal(
                ["/api/sync/devices/token", "/api/sync/devices/me", "/api/sync/devices/token", "/api/sync/devices/me", "/api/sync/devices"],
                context.Service.Paths));
    }

    private static bool IsStatusRequest(HttpRequestMessage request) =>
        request.RequestUri?.AbsolutePath.EndsWith("/devices/me", StringComparison.Ordinal) == true;

    private static bool IsListRequest(HttpRequestMessage request) =>
        request.Method == HttpMethod.Get
        && request.RequestUri?.AbsolutePath.EndsWith("/devices", StringComparison.Ordinal) == true;

    private static bool IsTokenRequest(HttpRequestMessage request) =>
        request.RequestUri?.AbsolutePath.EndsWith("/devices/token", StringComparison.Ordinal) == true;

    private static string[] SettingsTabs(IRenderedComponent<Settings> component) =>
        SettingsMenu.Pages(component);

    private static void OpenDevicesTab(IRenderedComponent<Settings> component) => OpenTab(component, "Devices");

    private static void OpenTab(IRenderedComponent<Settings> component, string title) =>
        SettingsMenu.Open(component, title);

    // --- Leaving the tab and coming back -------------------------------------

    /// <summary>
    /// A code is handed out to be typed on another device, which is exactly when
    /// somebody wanders off to another tab. Coming back has to find the code and
    /// its countdown still there, and the page has to be the same page - not one
    /// made again that asks the service who this device is a second time.
    /// </summary>
    [Fact]
    public void A_pairing_code_is_still_shown_after_visiting_another_tab()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-generate-code']")));

        context.Component.Find("[data-testid='devices-generate']").Click();
        context.Component.WaitForAssertion(() =>
            Assert.Equal("K7MN-9PQR", context.Component.Find("[data-testid='devices-code-display'] code").TextContent.Trim()));

        OpenTab(context.Component, "Features");
        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Equal("K7MN-9PQR", context.Component.Find("[data-testid='devices-code-display'] code").TextContent.Trim()));
        Assert.Contains("Expires in", context.Component.Find("[data-testid='devices-code-expiry']").TextContent, StringComparison.Ordinal);
        Assert.Single(context.Service.Paths, path => path.EndsWith("/devices/me", StringComparison.Ordinal));
    }

    [Fact]
    public void A_typed_device_name_survives_visiting_another_tab()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-register']")));

        context.Component.Find("[data-testid='devices-name']").Input("Workshop PC");

        OpenTab(context.Component, "Features");
        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Equal("Workshop PC", context.Component.Find("[data-testid='devices-name']").GetAttribute("value")));
    }

    /// <summary>The page lives as long as the settings screen and no longer: a
    /// screen opened again starts with no code on it.</summary>
    [Fact]
    public async Task Opening_settings_again_starts_the_devices_page_afresh()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-generate-code']")));
        context.Component.Find("[data-testid='devices-generate']").Click();
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-code-display']")));

        // Closed first, as leaving for the tasks closes it: one settings screen is
        // on screen at a time, and its headline outlet is the one by that name.
        await context.TestContext.DisposeComponentsAsync();
        var reopened = context.TestContext.Render<Settings>();
        OpenDevicesTab(reopened);

        reopened.WaitForAssertion(() =>
            Assert.Single(reopened.FindAll("[data-testid='devices-generate-code']")));
        Assert.Empty(reopened.FindAll("[data-testid='devices-code-display']"));
    }

    /// <summary>The token answer, so a script that only covers the route under
    /// test still lets the authentication handler mint one.</summary>
    private static HttpResponseMessage Token() =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""{"accessToken":"a-token","expiresAt":"{{DateTimeOffset.UtcNow.AddMinutes(30):O}}","tokenType":"Bearer"}""",
                Encoding.UTF8,
                "application/json")
        };

    /// <summary>The status answer for the paired device, with the count the
    /// card's second sentence is made from.</summary>
    private static HttpResponseMessage Status(int pairedDeviceCount) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""{"ownerId":"{{Owner}}","deviceId":"{{Device}}","deviceName":"Workshop PC","pairedDeviceCount":{{pairedDeviceCount}}}""",
                Encoding.UTF8,
                "application/json")
        };

    private static HttpResponseMessage Problem(HttpStatusCode status, string code, string detail) =>
        new(status)
        {
            Content = new StringContent(
                $$"""
                {"type":"https://backlog.jsdotnet.dev/problems/{{code}}","title":"Pairing failed","status":{{(int)status}},"detail":"{{detail}}","code":"{{code}}"}
                """,
                Encoding.UTF8,
                "application/problem+json")
        };

    /// <summary>
    /// The installed app with nothing set: the error the person sees otherwise
    /// is "No such host is known (sync:443)", and this line is what explains it.
    /// </summary>
    [Fact]
    public void With_no_sync_service_configured_the_devices_tab_says_so_and_how_to_fix_it()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='sync-service-settings']")));

        var status = context.Component.Find("[data-testid='sync-service-status']").TextContent;
        Assert.Contains("No sync service", status, StringComparison.Ordinal);
        Assert.Contains(SyncServiceEndpoint.EnvironmentVariable, status, StringComparison.Ordinal);
        Assert.Contains(context.SyncSettings!.SettingsPath, context.Component.Find("[data-testid='sync-service-settings']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Under_the_apphost_the_devices_tab_says_the_service_is_found_by_discovery()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            environment: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["services__sync__https__0"] = "https://localhost:5555"
            });

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='sync-service-status']")));

        Assert.Contains("Aspire", context.Component.Find("[data-testid='sync-service-status']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Entering_a_sync_service_url_stores_it_and_the_status_line_names_it()
    {
        using var context = RenderSettings(syncEnabled: true);

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='sync-service-url-input']")));

        var input = context.Component.Find("[data-testid='sync-service-url-input']");
        input.Input("https://sync.example.test/");
        input.Change();

        context.Component.WaitForAssertion(() =>
            Assert.Contains("https://sync.example.test", context.Component.Find("[data-testid='sync-service-status']").TextContent, StringComparison.Ordinal));
        Assert.Equal("https://sync.example.test", context.SyncSettings!.Current.ServiceUrl);

        // And the page is holding a client made after the change, not the one it
        // opened with - the base address lives on the client, not the setting.
        Assert.Equal(2, context.PairingClientsResolved!.Value);
    }

    [Fact]
    public void A_sync_service_url_that_is_not_one_is_refused_and_the_stored_value_kept()
    {
        using var context = RenderSettings(syncEnabled: true);
        context.SyncSettings!.SetServiceUrl("https://kept.example.test");

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='sync-service-url-input']")));

        var input = context.Component.Find("[data-testid='sync-service-url-input']");
        input.Input("sync.example.test");
        input.Change();

        context.Component.WaitForAssertion(() =>
            Assert.Contains("http", context.Component.Find("[data-testid='sync-service-status']").TextContent, StringComparison.Ordinal));
        Assert.Contains("setting__status--error", context.Component.Find("[data-testid='sync-service-status']").ClassName, StringComparison.Ordinal);
        Assert.Equal("https://kept.example.test", context.SyncSettings.Current.ServiceUrl);

        // What was typed stays put with the message beside it, so it can be
        // fixed rather than typed again - and a second commit of the same
        // text, which Enter produces, repeats the refusal rather than clearing it.
        Assert.Equal("sync.example.test", context.Component.Find("[data-testid='sync-service-url-input']").GetAttribute("value"));
        input.Change();
        Assert.Contains("setting__status--error", context.Component.Find("[data-testid='sync-service-status']").ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void Clearing_the_sync_service_url_falls_back_to_the_environment()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            environment: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [SyncServiceEndpoint.EnvironmentVariable] = "https://env.example.test"
            });
        context.SyncSettings!.SetServiceUrl("https://typed.example.test");

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='sync-service-url-input']")));

        var input = context.Component.Find("[data-testid='sync-service-url-input']");
        input.Input("");
        input.Change();

        context.Component.WaitForAssertion(() =>
        {
            var status = context.Component.Find("[data-testid='sync-service-status']").TextContent;
            Assert.Contains("https://env.example.test", status, StringComparison.Ordinal);
            Assert.Contains(SyncServiceEndpoint.EnvironmentVariable, status, StringComparison.Ordinal);
        });
        Assert.Null(context.SyncSettings.Current.ServiceUrl);
    }

    /// <summary>A device whose key is kept in software rather than a TPM (local ADR 0093
    /// §16) is told what that costs: a copy of the profile signs in as this device. The
    /// heading says where the key is, not why - a TPM may be missing, or merely
    /// unavailable, and the harness keeps its key in software on purpose.</summary>
    [Fact]
    public void A_device_whose_key_is_in_software_is_warned_that_a_copy_of_the_profile_could_sign_in()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, keyBound: true, keys: new FixedKeyStore(DeviceKeyProtection.Software));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
        {
            var warning = context.Component.Find("[data-testid='devices-key-in-software']");
            Assert.Contains("This device's key is kept in software", warning.TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("no TPM", warning.TextContent, StringComparison.Ordinal);
            Assert.Contains("copy of your Windows profile", warning.TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>The note under the card says what protects the key, and does not claim
    /// a software key cannot be copied out.</summary>
    [Fact]
    public void A_key_in_software_is_not_described_as_impossible_to_copy()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, keyBound: true, keys: new FixedKeyStore(DeviceKeyProtection.Software));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
        {
            var note = context.Component.Find("[data-testid='devices-credential-note']").TextContent;
            Assert.Contains("kept in software", note, StringComparison.Ordinal);
            Assert.DoesNotContain("cannot be copied", note, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void A_key_in_the_TPM_is_described_as_one_that_cannot_be_copied_out()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, keyBound: true, keys: new FixedKeyStore(DeviceKeyProtection.Hardware));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Contains(
                "cannot be copied out",
                context.Component.Find("[data-testid='devices-credential-note']").TextContent,
                StringComparison.Ordinal));
    }

    /// <summary>Before pairing there is no key to describe, so the note says nothing
    /// about one.</summary>
    [Fact]
    public void An_unpaired_device_with_a_key_store_is_told_nothing_about_a_key()
    {
        using var context = RenderSettings(syncEnabled: true, keys: new FixedKeyStore(DeviceKeyProtection.Hardware));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.DoesNotContain(
                "key",
                context.Component.Find("[data-testid='devices-credential-note']").TextContent,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A device bound to a key this machine cannot use - a TPM in lockout or
    /// reset - cannot sync. The card says so, and offers the way
    /// back a refused credential gets: register again, or pair.</summary>
    [Fact]
    public void A_device_whose_key_cannot_be_used_is_told_so_and_offered_a_way_back()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            keyBound: true,
            withTokenPipeline: true,
            keys: new BrokenKeyStore(),
            respond: (_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
        {
            var notice = context.Component.Find("[data-testid='devices-key-unavailable']");
            Assert.Contains("key", notice.TextContent, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("alert", notice.GetAttribute("role"));
        });

        Assert.Empty(context.Component.FindAll("[data-testid='devices-unregistered']"));
        Assert.Single(context.Component.FindAll("[data-testid='devices-register']"));
        Assert.Single(context.Component.FindAll("[data-testid='devices-pair']"));
        Assert.Empty(context.Component.FindAll("[data-testid='devices-generate-code']"));
        Assert.NotNull(context.Credentials.Current);
    }

    /// <summary>The key is gone and the service has also refused this device: one alert,
    /// the key's, since that is what has to come back first. Two error alerts saying
    /// different things about one device would leave nobody sure which to act on.</summary>
    [Fact]
    public void A_device_whose_key_cannot_be_used_and_was_refused_shows_only_the_key_alert()
    {
        using var context = RenderSettings(
            syncEnabled: true,
            paired: true,
            keyBound: true,
            withTokenPipeline: true,
            keys: new BrokenKeyStore(),
            respond: (request, _) => IsStatusRequest(request)
                ? Problem(HttpStatusCode.Unauthorized, SyncErrorCodes.DeviceCredentialInvalid, "That device id and credential do not match a registered device.")
                : new HttpResponseMessage(HttpStatusCode.Unauthorized));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-key-unavailable']")));
        context.Component.WaitForAssertion(() =>
            Assert.Contains(context.Service.Paths, path => path.EndsWith("/devices/me", StringComparison.Ordinal)));

        context.Component.WaitForAssertion(() =>
        {
            Assert.Single(context.Component.FindAll("[data-testid='devices-key-unavailable']"));
            Assert.Empty(context.Component.FindAll("[data-testid='devices-unregistered']"));
            Assert.Contains("cannot sign in without its key", context.Component.Find("[data-testid='devices-paired']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>The token provider moves a device on a secret onto its key on a background
    /// fetch, while the page is open: the warning about a key kept in software appears
    /// then, without the page being opened again.</summary>
    [Fact]
    public async Task A_device_moved_onto_a_software_key_in_the_background_is_warned_without_a_reload()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, keyBound: false, keys: new FixedKeyStore(DeviceKeyProtection.Software));

        OpenDevicesTab(context.Component);
        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-paired']")));
        Assert.Empty(context.Component.FindAll("[data-testid='devices-key-in-software']"));

        var migrated = context.Credentials.Current! with { Credential = null };
        await Task.Run(() => context.Credentials.SaveAsync(migrated), TestContext.Current.CancellationToken);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-key-in-software']")));
    }

    [Fact]
    public void A_device_whose_key_is_in_the_TPM_shows_no_warning()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, keyBound: true, keys: new FixedKeyStore(DeviceKeyProtection.Hardware));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-paired']")));
        Assert.Empty(context.Component.FindAll("[data-testid='devices-key-in-software']"));
    }

    /// <summary>An unpaired device is not warned, and its key is not made just to
    /// render the page.</summary>
    [Fact]
    public void An_unpaired_device_is_not_warned_and_its_key_is_left_alone()
    {
        var keys = new FixedKeyStore(DeviceKeyProtection.Software);
        using var context = RenderSettings(syncEnabled: true, keys: keys);

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Single(context.Component.FindAll("[data-testid='devices-empty']")));
        Assert.Empty(context.Component.FindAll("[data-testid='devices-key-in-software']"));
        Assert.Equal(0, keys.Asked);
    }

    /// <summary>A device bound to its key holds no secret, so the note under the card
    /// no longer says a credential is kept.</summary>
    [Fact]
    public void A_key_bound_device_is_told_it_stores_no_secret()
    {
        using var context = RenderSettings(
            syncEnabled: true, paired: true, keyBound: true, keys: new FixedKeyStore(DeviceKeyProtection.Hardware));

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
        {
            var note = context.Component.Find("[data-testid='devices-credential-note']").TextContent;
            Assert.Contains("stores no password-like secret", note, StringComparison.Ordinal);
            Assert.DoesNotContain("registration credential is kept", note, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void A_device_on_a_host_without_a_key_is_still_told_where_its_credential_is()
    {
        using var context = RenderSettings(syncEnabled: true, paired: true);

        OpenDevicesTab(context.Component);

        context.Component.WaitForAssertion(() =>
            Assert.Contains(
                "registration credential is kept",
                context.Component.Find("[data-testid='devices-credential-note']").TextContent,
                StringComparison.Ordinal));
        Assert.Empty(context.Component.FindAll("[data-testid='devices-key-in-software']"));
    }

    /// <summary>A key store that answers a fixed protection, and counts how often it
    /// was asked to open its key.</summary>
    private sealed class FixedKeyStore(DeviceKeyProtection protection) : IDeviceKeyStore, IDisposable
    {
        private readonly InMemoryDeviceKeyStore _inner = new();

        public int Asked { get; private set; }

        public DeviceKeyProtection Protection
        {
            get
            {
                Asked++;
                return protection;
            }
        }

        public IDeviceKey GetOrCreate()
        {
            Asked++;
            return _inner.GetOrCreate();
        }

        public void Dispose() => _inner.Dispose();
    }

    /// <summary>A key store whose key cannot be opened, as with a TPM in lockout.</summary>
    private sealed class BrokenKeyStore : IDeviceKeyStore
    {
        public DeviceKeyProtection Protection =>
            throw new System.Security.Cryptography.CryptographicException("The TPM is locked out.");

        public IDeviceKey GetOrCreate() =>
            throw new System.Security.Cryptography.CryptographicException("The TPM is locked out.");
    }

    private static SettingsRenderContext RenderSettings(
        bool syncEnabled,
        bool paired = false,
        bool registerTaskSync = true,
        bool registerSessionSync = false,
        bool sessionMissingItsStore = false,
        Func<HttpRequestMessage, int, HttpResponseMessage>? respond = null,
        bool withTokenPipeline = false,
        Dictionary<string, string>? environment = null,
        bool registerSection = true,
        IDeviceKeyStore? keys = null,
        bool keyBound = false,
        IUserConsent? consent = null,
        TimeProvider? time = null,
        ClosingWindow? window = null)
    {
        var temp = new TemporaryDirectory("backlog-settings-devices-tests");
        var root = temp.Path;

        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        _ = features.SetEnabled(TasksFeatures.GitHubIntegration, false);
        _ = features.SetEnabled(AppFeatures.UsageMetrics, false);
        _ = features.SetEnabled(SyncFeatures.Sync, syncEnabled);

        var githubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, _) = GitHubSettings.ParseText("JSdotNet/Backlog");
        _ = githubSettings.SetRepositories(repositories);
        var github = new GitHubIntegration(githubSettings, new StubGitHubClient(), new StubProbe());

        var credentials = paired
            ? new InMemoryDeviceCredentialStore(new DeviceCredential(Owner, Device, "Workshop PC", keyBound ? null : "a-registration-credential"))
            : new InMemoryDeviceCredentialStore();

        var service = new ScriptedSyncService(respond);

        // The real provider and handler in front of the scripted service, the
        // way the app composes them - opt-in, because every test written before
        // the credential-rejected state wants the panel's client to talk to the
        // service unauthenticated and never reach the token endpoint.
        HttpMessageHandler pipeline = service;
        SyncTokenProvider? tokens = null;
        ServiceProvider? tokenServices = null;

        if (withTokenPipeline)
        {
            var tokenCollection = new ServiceCollection();
            tokenCollection
                .AddHttpClient(SyncTokenProvider.HttpClientName, client => client.BaseAddress = new Uri("https://sync.test"))
                .ConfigurePrimaryHttpMessageHandler(() => service);

            tokenServices = tokenCollection.BuildServiceProvider();
            tokens = new SyncTokenProvider(
                tokenServices.GetRequiredService<IHttpClientFactory>(),
                credentials,
                TimeProvider.System,
                keys);

            pipeline = new SyncAuthenticationHandler(tokens) { InnerHandler = service };
        }

        var http = new HttpClient(pipeline) { BaseAddress = new Uri("https://sync.test") };

        var testContext = new BunitContext();

        // CopyButton beside the pairing code reaches for the clipboard through JS.
        // Nothing here presses it, but a strict interop would fail the render.
        testContext.JSInterop.Mode = JSRuntimeMode.Loose;

        testContext.Services.AddSingleton(store);
        testContext.Services.AddSingleton<IAppFeatureSettings>(features);
        testContext.Services.AddSingleton<IWorkingHoursSettings>(
            new WorkingHoursSettingsStore(Path.Combine(root, "working-hours", "working-hours.json")));
        testContext.Services.AddSingleton<IUsageResetSettings>(
            new Backlog.Modules.Insights.FileSystem.UsageResetSettingsStore(Path.Combine(root, "usage-reset", "usage-reset.json")));
        testContext.Services.AddSingleton<ICaptureSourceSettings>(
            new CaptureSourcesSettingsStore(Path.Combine(root, "capture", "capture-sources.json")));
        testContext.Services.AddSingleton(new ClaudeSettingsStore(Path.Combine(root, "claude", "claude.json")));
        testContext.Services.AddSingleton(github);
        testContext.Services.AddSingleton<FeedbackReporter>();
        testContext.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        testContext.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(githubSettings, store));
        testContext.Services.AddSingleton(new DevbookSourceSelection(githubSettings, new StubBranchCatalog()));
        testContext.Services.AddSingleton<IDeviceCredentialStore>(credentials);
        if (keys is not null) testContext.Services.AddSingleton(keys);
        // Transient, the way AddSyncClient registers it, and counted: the page
        // has to ask for a fresh one after the service URL changes, because the
        // one it opened with keeps the base address it was configured with.
        var pairingClientsResolved = new Counter();
        testContext.Services.AddTransient(_ =>
        {
            pairingClientsResolved.Value++;
            return new DevicePairingClient(
                http,
                credentials,
                browser: new NoBrowser(),
                stepUp: consent is null ? null : new DeviceStepUp(consent));
        });
        if (tokens is not null) testContext.Services.AddSingleton(tokens);

        // Where the service is, as the installed app sees it: a settings file of
        // this test's own and an environment the test controls, so the status
        // line can be asserted against each rung of the resolution.
        var syncSettings = new SyncServiceSettingsStore(Path.Combine(root, "sync", "sync-service.json"));
        var environmentLookup = environment ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        testContext.Services.AddSingleton(syncSettings);
        testContext.Services.AddSingleton(new SyncServiceEndpoint(syncSettings, name => environmentLookup.GetValueOrDefault(name)));

        // Somewhere for the session to keep a watermark, and something for the
        // two starting-over actions to be asserted against. Seeded with progress
        // rather than left at nothing, because "the watermark was reset" is only
        // visible against a watermark that was somewhere - and seeded in the past
        // rather than the future, because a watermark ahead of the one seeded
        // task would leave every push with nothing to send.
        var syncState = new ForgetfulTaskSyncStateStore(new TaskSyncState(DateTimeOffset.UnixEpoch, "cursor-1"));

        // The real session and the real worker over the same scripted wire, for
        // the reason the pairing client is real here: the interesting behaviour
        // is the exchange's as much as the screen's, and a seam between the two
        // would have tested neither.
        if (registerTaskSync)
        {
            var tasks = new OneTaskRepository();

            testContext.Services.AddSingleton(_ => new TaskSyncSession(
                new TaskSyncClient(http),
                new TaskFeedMerge(new TaskReplication(tasks)),
                new TaskReplication(tasks),
                syncState,
                credentials,
                TimeProvider.System));

            // Registered by its factory rather than as an instance in the
            // unconstructable case, because that is the shape AddTaskSyncClient
            // leaves behind on a head with no sync-state store: the worker
            // resolves, its store does not, and the container throws.
            testContext.Services.AddSingleton(sp => new TaskSyncWorker(
                sp,
                features,
                credentials,
                sessionMissingItsStore
                    ? sp.GetRequiredService<ITaskSyncStateStore>()
                    : syncState,
                new FakeTimeProvider()));
        }

        // The session loop, on the same footing as the task loop above and only
        // when a test asks: most of this screen's tests are not about it, and a
        // card they did not ask for is a card their selectors could trip on.
        var sessionSyncState = new ForgetfulSessionSyncStateStore(
            new SessionSyncState(DateTimeOffset.UnixEpoch, "cursor-1", Owner, Device));

        if (registerSessionSync)
        {
            testContext.Services.AddSingleton(_ => new SessionSyncSession(
                new SessionSyncClient(http),
                new SessionReplication(new OneSessionSource(), new NoAliases(), new ForgetfulReplicatedSessionStore()),
                sessionSyncState,
                credentials,
                TimeProvider.System));

            testContext.Services.AddSingleton(sp => new SessionSyncWorker(
                sp,
                features,
                credentials,
                sessionSyncState,
                new FakeTimeProvider()));
        }

        // The page itself, the way the shared desktop composition registers it:
        // the shell draws the Devices tab only because this section is here.
        if (registerSection) testContext.Services.AddSyncSettings();

        if (time is not null) testContext.Services.AddSingleton(time);
        if (time is not null) window?.Add(testContext.Services, time);

        var component = testContext.Render<Settings>();
        return new SettingsRenderContext(
            temp, testContext, component, credentials, service, http, syncState, tokens, tokenServices, syncSettings, pairingClientsResolved)
        {
            SessionSyncState = sessionSyncState
        };
    }

    private sealed class Counter
    {
        public int Value { get; set; }
    }

    private sealed record SettingsRenderContext(
        TemporaryDirectory Temp,
        BunitContext TestContext,
        IRenderedComponent<Settings> Component,
        InMemoryDeviceCredentialStore Credentials,
        ScriptedSyncService Service,
        HttpClient Http,
        ForgetfulTaskSyncStateStore SyncState,
        SyncTokenProvider? Tokens = null,
        ServiceProvider? TokenServices = null,
        SyncServiceSettingsStore? SyncSettings = null,
        Counter? PairingClientsResolved = null) : IDisposable
    {
        public ForgetfulSessionSyncStateStore? SessionSyncState { get; init; }

        public void Dispose()
        {
            TestContext.Dispose();
            Http.Dispose();
            Tokens?.Dispose();
            TokenServices?.Dispose();
            Temp.Dispose();
        }
    }

    /// <summary>A browser the Development enrolment never opens: the start answers the
    /// loopback itself.</summary>
    private sealed class NoBrowser : ISystemBrowser
    {
        public Task OpenAsync(Uri address, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException($"No browser should open, but {address} was.");
    }

    /// <summary>The sync service the panel talks to: registration and pairing
    /// hand back a credential, codes hand back a code, and everything else is the
    /// device's own status.</summary>
    internal sealed class ScriptedSyncService(Func<HttpRequestMessage, int, HttpResponseMessage>? respond) : HttpMessageHandler
    {
        private int _count;

        public List<string> Paths { get; } = [];

        public List<HttpMethod> Methods { get; } = [];

        /// <summary>The path of every DELETE, in order.</summary>
        public List<string> Deletes { get; } = [];

        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            Paths.Add(path);
            Methods.Add(request.Method);
            if (request.Method == HttpMethod.Delete) Deletes.Add(path);

            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            // The enrolment start a Development service answers (local ADR 0093 §15): no
            // owner configured, so straight back to the device's loopback with a code.
            if (path.EndsWith("/enrolment/start", StringComparison.Ordinal))
            {
                using var start = System.Text.Json.JsonDocument.Parse(LastBody);
                var redirect = start.RootElement.GetProperty("redirectUri").GetString();
                var state = Uri.EscapeDataString(start.RootElement.GetProperty("state").GetString()!);
                return Json(HttpStatusCode.OK, $$"""{"signInAddress":"{{redirect}}?code=one-time-code&state={{state}}"}""");
            }

            if (respond is not null) return respond(request, _count++);

            _count++;

            if (path.EndsWith("/devices/codes", StringComparison.Ordinal))
            {
                return Json(
                    HttpStatusCode.Created,
                    $$"""{"code":"K7MN9PQR","expiresAt":"{{DateTimeOffset.UtcNow.AddMinutes(10):O}}"}""");
            }

            if (path.EndsWith("/devices/me", StringComparison.Ordinal))
            {
                return Json(
                    HttpStatusCode.OK,
                    $$"""{"ownerId":"{{Owner}}","deviceId":"{{Device}}","deviceName":"Workshop PC","pairedDeviceCount":2}""");
            }

            if (path.EndsWith("/devices/token", StringComparison.Ordinal))
            {
                return Json(
                    HttpStatusCode.OK,
                    $$"""{"accessToken":"a-token","expiresAt":"{{DateTimeOffset.UtcNow.AddMinutes(30):O}}","tokenType":"Bearer"}""");
            }

            // The owner's devices: this one alone, registered with the GitHub sign-in.
            if (request.Method == HttpMethod.Get && path.EndsWith("/devices", StringComparison.Ordinal))
            {
                return DeviceList(new DeviceSummary(Device, "Workshop PC", DateTimeOffset.UtcNow.AddDays(-30), null));
            }

            if (request.Method == HttpMethod.Delete)
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (path.EndsWith("/sessions", StringComparison.Ordinal))
            {
                return request.Method == HttpMethod.Post
                    ? Json(HttpStatusCode.OK, """{"accepted":1}""")
                    : Json(HttpStatusCode.OK, """{"sessions":[],"since":"cursor-1","hasMore":false}""");
            }

            // One route, two directions: the method is what tells them apart, the
            // same way the service's own mapping does.
            if (path.EndsWith("/tasks", StringComparison.Ordinal))
            {
                return request.Method == HttpMethod.Post
                    ? Json(HttpStatusCode.OK, """{"accepted":1}""")
                    : Json(HttpStatusCode.OK, """{"tasks":[],"since":"cursor-1","hasMore":false}""");
            }

            return Json(
                HttpStatusCode.Created,
                $$"""{"ownerId":"{{Owner}}","deviceId":"{{Device}}","credential":"a-registration-credential"}""");
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    /// <summary>The device list as the service answers it to this device.</summary>
    private static HttpResponseMessage DeviceList(params DeviceSummary[] devices) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                System.Text.Json.JsonSerializer.Serialize(
                    new DeviceListResponse(Device, devices),
                    new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)),
                Encoding.UTF8,
                "application/json")
        };

    /// <summary>One task, stamped now, so a push has exactly one thing to
    /// send and the reported count is a number a test can name.</summary>
    // Differs from InMemoryTaskRepository: holds one task stamped now, so a push sends exactly one.
    private sealed class OneTaskRepository : ITaskRepository
    {
        private readonly Dictionary<Guid, TaskItem> _tasks;

        public OneTaskRepository()
        {
            var task = new TaskItem("Something to send", string.Empty, EntryType.Task);
            _tasks = new Dictionary<Guid, TaskItem> { [task.Id] = task };
        }

        public Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default)
        {
            _tasks[task.Id] = task;
            return Task.CompletedTask;
        }

        public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_tasks.TryGetValue(id, out var task) && task.DeletedAt is null ? task : null);

        public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_tasks.TryGetValue(id, out var task) ? task : null);

        public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TaskItem>>([.. _tasks.Values.Where(task => task.DeletedAt is null)]);

        // The sync read, tombstones included — which is what the push actually
        // selects through.
        public Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(
            DateTimeOffset since,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TaskItem>>(
                [.. _tasks.Values.Where(task => task.UpdatedAt > since).OrderBy(task => task.UpdatedAt)]);
    }

    /// <summary>Progress that lives for the render and no longer. Nothing here
    /// asserts across a restart; what the panel needs is somewhere for the
    /// session to put a watermark, and somewhere the two starting-over actions
    /// can be seen to have cleared one.</summary>
    internal sealed class ForgetfulTaskSyncStateStore(TaskSyncState? initial = null) : ITaskSyncStateStore
    {
        private readonly List<TaskSyncState> _saved = [];

        public event Action? Changed;

        public TaskSyncState Current { get; private set; } = initial ?? new(DateTimeOffset.MinValue, null);

        public string StorePath => "in memory";

        /// <summary>
        /// Every state this store was ever given, in order.
        /// <para>
        /// The two starting-over actions have to be asserted against this rather
        /// than against <see cref="Current"/>, because a reset is an event and
        /// not a resting state: the cycle that carries one out goes straight on
        /// to push and pull, so the watermark it cleared is advanced again and
        /// the cursor it forgot is replaced - by the very exchange the reset
        /// asked for. Asserting the resting state would be asserting that the
        /// reset did not work.
        /// </para>
        /// <para>
        /// Copied under the lock because the cycle that writes these runs on the
        /// thread pool while the test reads them.
        /// </para>
        /// </summary>
        public IReadOnlyList<TaskSyncState> Saved
        {
            get { lock (_saved) return [.. _saved]; }
        }

        public void Save(TaskSyncState state)
        {
            lock (_saved) _saved.Add(state);

            Current = state;
            Changed?.Invoke();
        }
    }

    /// <inheritdoc cref="ForgetfulTaskSyncStateStore"/>
    internal sealed class ForgetfulSessionSyncStateStore(SessionSyncState? initial = null) : ISessionSyncStateStore
    {
        private readonly List<SessionSyncState> _saved = [];

        public event Action? Changed;

        public SessionSyncState Current { get; private set; } = initial ?? new(DateTimeOffset.MinValue, null);

        public string StorePath => "in memory";

        public IReadOnlyList<SessionSyncState> Saved
        {
            get { lock (_saved) return [.. _saved]; }
        }

        public void Save(SessionSyncState state)
        {
            lock (_saved) _saved.Add(state);

            Current = state;
            Changed?.Invoke();
        }
    }

    private sealed class ForgetfulReplicatedSessionStore : IReplicatedSessionStore
    {
        public event Action? Changed;

        public ReplicatedSessions Current { get; private set; } = ReplicatedSessions.Empty;

        public string StorePath => "in memory";

        public void Save(IReadOnlyList<SessionRecordEntry> entries)
        {
            Current = new ReplicatedSessions([.. Current.Entries, .. entries], Current.Dropped);
            Changed?.Invoke();
        }
    }

    /// <summary>One local session, active now, so a push has exactly one record
    /// to send and the reported count is a number a test can name.</summary>
    // Differs from StubSessionSource: builds its one session at each reading, so it is always active now.
    private sealed class OneSessionSource : IAgentSessionSource
    {
        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default) =>
            GetSessionsAsync(cancellationToken);

        public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AgentSessionCatalog(
                [
                    new AgentSession(
                        "session-1",
                        AgentSessionKind.Claude,
                        "this-machine",
                        "This machine",
                        "Untitled",
                        @"C:\work\backlog",
                        null,
                        null,
                        DateTimeOffset.UtcNow.AddMinutes(-30),
                        DateTimeOffset.UtcNow,
                        AgentSessionState.Running,
                        null,
                        AgentSessionOrigin.Local)
                ],
                [],
                1));
    }

    private sealed class NoAliases : ISessionRepositoryAliases
    {
        public string? AliasFor(string repository) => null;
    }
}
