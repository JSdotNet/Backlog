using Backlog.Modules.Devbook.Abstractions;

using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The repository card's "Evidence source" fields: the ref a repository's published
/// evidence is read from and the folder inside it, saved on the registry row as a field
/// is left. Asserted against the store, which is what the Devbook and Sessions viewers
/// read through the folder source.
/// </summary>
public sealed class SettingsEvidenceSourceTests
{
    private const string RefField = "[data-testid='repo-evidence-ref-input']";
    private const string PrefixField = "[data-testid='repo-evidence-prefix-input']";

    [Fact]
    public void A_repository_nobody_configured_shows_the_default_ref()
    {
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        Assert.Equal(DevbookEvidence.DefaultRef, settings.Component.Find(RefField).GetAttribute("value"));
        Assert.Equal(string.Empty, settings.Component.Find(PrefixField).GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void Leaving_the_fields_saves_the_ref_and_the_folder()
    {
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        settings.Component.Find(RefField).Input(" evidence/release ");
        settings.Component.Find(RefField).Change(" evidence/release ");
        settings.Component.Find(PrefixField).Input("/main/");
        settings.Component.Find(PrefixField).Change("/main/");

        settings.Component.WaitForAssertion(() =>
        {
            var stored = settings.GitHub.Current.Find("backlog")!;
            Assert.Equal("evidence/release", stored.EvidenceRef);
            Assert.Equal("main", stored.EvidencePrefix);
            Assert.Equal("main", settings.Component.Find(PrefixField).GetAttribute("value"));
        });
    }

    [Fact]
    public void Emptying_the_ref_turns_the_source_off_and_the_default_typed_out_is_no_choice()
    {
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        settings.Component.Find(RefField).Input("");
        settings.Component.Find(RefField).Change("");
        settings.Component.WaitForAssertion(() => Assert.Equal(string.Empty, settings.GitHub.Current.Find("backlog")!.EvidenceRef));

        settings.Component.Find(RefField).Input(DevbookEvidence.DefaultRef);
        settings.Component.Find(RefField).Change(DevbookEvidence.DefaultRef);
        settings.Component.WaitForAssertion(() => Assert.Null(settings.GitHub.Current.Find("backlog")!.EvidenceRef));
    }

    [Fact]
    public void A_ref_git_would_not_take_is_refused_under_the_field_and_nothing_saved()
    {
        using var settings = SettingsRepositoryColourTests.RenderSettings();
        SettingsRepositoryColourTests.OpenRepositoryCard(settings.Component);

        settings.Component.Find(RefField).Input("evidence main");
        settings.Component.Find(RefField).Change("evidence main");

        settings.Component.WaitForAssertion(() =>
        {
            Assert.Null(settings.GitHub.Current.Find("backlog")!.EvidenceRef);
            Assert.Contains("not a branch name", settings.Component.Find("[data-testid='repo-evidence-source']").TextContent, StringComparison.Ordinal);
        });
    }
}
