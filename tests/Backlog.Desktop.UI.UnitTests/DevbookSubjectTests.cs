namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// What a workflow subject is called, under <c>devbook.decision@1</c>: a change
/// proposal by its folder name, a decision record by its path and pull request,
/// a debt record by its path — and the id every device derives from that name.
/// <para>
/// The id is the load-bearing part. Two devices that each set a state on the
/// same subject before either has synced must end up writing one replica
/// document, not two, so the id is a function of the repository alias and the
/// subject's key rather than a fresh Guid. The expected ids below were computed
/// outside .NET (Python's <c>hashlib</c> and <c>uuid</c>) from the rule the
/// record states, so the test does not recompute them the way the code does.
/// </para>
/// </summary>
public sealed class DevbookSubjectTests
{
    private const string Repository = "JSdotNet/Backlog";

    [Fact]
    public void Each_kind_has_its_canonical_key()
    {
        Assert.Equal("proposal:pay-by-card", DevbookSubject.Proposal("pay-by-card").CanonicalKey);
        Assert.Equal("decision:.devbook/arc42/adr/0044-subject-state.md#1607", DevbookSubject.Decision(".devbook/arc42/adr/0044-subject-state.md", 1607).CanonicalKey);
        Assert.Equal("debt:.devbook/arc42/tdr/0001-almanac.md", DevbookSubject.Debt(".devbook/arc42/tdr/0001-almanac.md").CanonicalKey);
    }

    [Fact]
    public void A_record_path_is_spelled_one_way()
    {
        var spelled = DevbookSubject.Debt(@" ./.devbook\arc42\tdr\0001-almanac.md ");

        Assert.Equal(DevbookSubject.Debt(".devbook/arc42/tdr/0001-almanac.md"), spelled);
        Assert.Equal(".devbook/arc42/tdr/0001-almanac.md", DevbookSubject.Debt("/.devbook/arc42/tdr/0001-almanac.md").Key);
    }

    [Fact]
    public void Each_kind_offers_the_states_the_contract_closes()
    {
        Assert.Equal(["draft", "approved", "accepted"], DevbookSubject.StatesOf(DevbookSubjectKind.Proposal));
        Assert.Equal(["proposed", "decided", "declined"], DevbookSubject.StatesOf(DevbookSubjectKind.Decision));
        Assert.Equal(["identified", "planned", "in-progress", "resolved"], DevbookSubject.StatesOf(DevbookSubjectKind.Debt));
        Assert.Equal(DevbookSubject.StatesOf(DevbookSubjectKind.Debt), DevbookSubject.Debt(".devbook/arc42/tdr/0001-almanac.md").States);
    }

    [Fact]
    public void A_decision_record_needs_its_pull_request()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DevbookSubject.Decision(".devbook/arc42/adr/0044-subject-state.md", 0));
        Assert.Throws<ArgumentException>(() => new DevbookSubject(DevbookSubjectKind.Decision, ".devbook/arc42/adr/0044-subject-state.md"));
        Assert.Throws<ArgumentException>(() => new DevbookSubject(DevbookSubjectKind.Debt, ".devbook/arc42/tdr/0001-almanac.md", 12));
        Assert.Throws<ArgumentException>(() => DevbookSubject.Proposal("  "));
    }

    /// <summary>The alias is digested as <see cref="DevbookSubject.AliasKey"/>
    /// spells it — trimmed and lower-cased — so the expected values below are over
    /// <c>jsdotnet/backlog</c>.</summary>
    [Fact]
    public void The_id_is_the_same_on_every_device_for_the_same_subject()
    {
        Assert.Equal(
            Guid.Parse("c9af5e7c-6767-5050-a766-af14b187e9c1"),
            DevbookSubject.IdFor(Repository, DevbookSubject.Debt(".devbook/arc42/tdr/0001-almanac.md")));
        Assert.Equal(
            Guid.Parse("d983c893-ecbd-56d1-9a8c-1bfc8cbdcdd0"),
            DevbookSubject.IdFor(Repository, DevbookSubject.Proposal("pay-by-card")));
        Assert.Equal(
            Guid.Parse("e1fc062b-3217-5414-9d6e-002053268964"),
            DevbookSubject.IdFor(null, DevbookSubject.Decision(".devbook/arc42/adr/0044-subject-state.md", 1607)));
    }

    [Fact]
    public void Another_repository_or_pull_request_is_another_subject()
    {
        var debt = DevbookSubject.Debt(".devbook/arc42/tdr/0001-almanac.md");

        Assert.NotEqual(DevbookSubject.IdFor(Repository, debt), DevbookSubject.IdFor("JSdotNet/devbook", debt));
        Assert.NotEqual(
            DevbookSubject.IdFor(Repository, DevbookSubject.Decision(".devbook/arc42/adr/0044-subject-state.md", 1607)),
            DevbookSubject.IdFor(Repository, DevbookSubject.Decision(".devbook/arc42/adr/0044-subject-state.md", 1608)));
    }

    /// <summary>A repository alias is matched without regard to case everywhere a
    /// store looks one up, so it has to be digested the same way: two spellings of
    /// one alias are one subject, never two states.</summary>
    [Fact]
    public void An_alias_names_one_repository_whatever_its_case()
    {
        var debt = DevbookSubject.Debt(".devbook/arc42/tdr/0001-almanac.md");

        Assert.Equal(DevbookSubject.IdFor(Repository, debt), DevbookSubject.IdFor(" jsdotnet/BACKLOG ", debt));
        Assert.Equal("jsdotnet/backlog", DevbookSubject.AliasKey("  JSdotNet/Backlog "));
        Assert.Equal(string.Empty, DevbookSubject.AliasKey(null));
        Assert.Equal(string.Empty, DevbookSubject.AliasKey("   "));
    }

    /// <summary>A proposal is keyed by its folder name under
    /// <c>openspec/changes/</c>, and the same name is read off disk to fingerprint
    /// the change — so a path, a parent step or the archive folder is no
    /// name.</summary>
    [Theory]
    [InlineData("changes/pay-by-card")]
    [InlineData(@"changes\pay-by-card")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("C:x")]
    [InlineData("../../secrets")]
    [InlineData("pay..by-card")]
    [InlineData("archive")]
    [InlineData("Archive")]
    public void A_proposal_name_that_is_no_folder_name_is_refused(string name)
    {
        Assert.False(DevbookSubject.IsProposalName(name));
        Assert.Throws<ArgumentException>(() => DevbookSubject.Proposal(name));
    }

    [Fact]
    public void A_proposal_name_is_a_folder_name() =>
        Assert.True(DevbookSubject.IsProposalName("pay-by-card"));

    /// <summary>Who sets a state is the host's to say, and the host already names
    /// its person one way — the machine label a remark is written by — so a state
    /// and a remark set on the same machine carry the same name.</summary>
    [Fact]
    public void A_state_is_set_by_the_same_host_name_a_remark_is_written_by()
    {
        Assert.Equal(Environment.MachineName, DevbookLocalAuthor.Name);
        Assert.Equal(DevbookLocalAuthor.Name, DevbookAnnotationComments.LocalAuthor);
    }

    [Theory]
    [InlineData(".devbook/arc42/adr/0044-subject-state.md", DevbookSubjectKind.Decision)]
    [InlineData(".arc42/adr/0001-decision.md", DevbookSubjectKind.Decision)]
    [InlineData(@".devbook\arc42\tdr\0001-almanac.md", DevbookSubjectKind.Debt)]
    [InlineData(".arc42/tdr/0002-conventions.md", DevbookSubjectKind.Debt)]
    public void A_record_under_adr_or_tdr_is_a_subject(string path, DevbookSubjectKind kind) =>
        Assert.Equal(kind, DevbookSubjects.Classify(path));

    [Theory]
    [InlineData(".devbook/architecture/adr/README.md")]
    [InlineData(".devbook/arc42/tdr/README.md")]
    [InlineData(".devbook/arc42/adr/index.md")]
    [InlineData(".devbook/arc42/adr/guidelines/0004-result-objects.md")]
    [InlineData(".devbook/arc42/adr/history/0044-subject-state.md")]
    [InlineData(".arc42/adr/history/guidelines/0004-result-objects.md")]
    [InlineData(".devbook/architecture/05-building-block-view.md")]
    [InlineData(".devbook/domain/devbook/domain.md")]
    [InlineData(".devbook/arc42/adr/diagram.png")]
    public void An_ordinary_chapter_is_no_subject(string path) =>
        Assert.Null(DevbookSubjects.Classify(path));

    /// <summary>Local ADR 0089 §5: a Markdown file directly in an
    /// <c>adr/</c> or <c>tdr/</c> folder anywhere inside a review folder is a record
    /// too.</summary>
    [Theory]
    [InlineData("defaults/arc42/adr/0001-tokens.md", DevbookSubjectKind.Decision)]
    [InlineData("defaults/arc42/tdr/0001-spacing.md", DevbookSubjectKind.Debt)]
    [InlineData("defaults/adr/0002-colours.md", DevbookSubjectKind.Decision)]
    [InlineData(@"defaults\arc42\adr\0001-tokens.md", DevbookSubjectKind.Decision)]
    [InlineData("docs/review/deep/tdr/0003-old.md", DevbookSubjectKind.Debt)]
    public void A_record_in_adr_or_tdr_inside_a_review_folder_is_a_subject(string path, DevbookSubjectKind kind) =>
        Assert.Equal(kind, DevbookSubjects.Classify(path, ReviewFolders));

    [Theory]
    [InlineData("defaults/arc42/adr/README.md")]
    [InlineData("defaults/arc42/tdr/index.md")]
    [InlineData("defaults/arc42/adr/guidelines/0004-result-objects.md")]
    [InlineData("defaults/arc42/adr/history/0001-tokens.md")]
    [InlineData("defaults/arc42/adr/history/guidelines/0004-result-objects.md")]
    [InlineData("defaults/guides/setup.md")]
    [InlineData("defaults/arc42/adr/diagram.png")]
    [InlineData("defaults/arc42/05-building-block-view.md")]
    [InlineData("other/adr/0001-elsewhere.md")]
    [InlineData("defaults-old/adr/0001-beside.md")]
    public void Any_other_file_in_or_beside_a_review_folder_is_no_subject(string path) =>
        Assert.Null(DevbookSubjects.Classify(path, ReviewFolders));

    [Fact]
    public void Without_review_folders_a_record_outside_the_devbook_is_no_subject()
    {
        Assert.Null(DevbookSubjects.Classify("defaults/arc42/adr/0001-tokens.md"));
        Assert.Null(DevbookSubjects.Classify("defaults/arc42/adr/0001-tokens.md", []));
    }

    [Fact]
    public void A_devbook_record_stays_a_subject_when_review_folders_are_given() =>
        Assert.Equal(DevbookSubjectKind.Decision, DevbookSubjects.Classify(".arc42/adr/0001-decision.md", ReviewFolders));

    /// <summary>The scenario "A section points into the review folder": the file keys
    /// under the section's name from either tab, and that key is the record.</summary>
    [Fact]
    public void A_record_a_section_also_reads_is_one_subject_under_the_sections_key()
    {
        var folders = DevbookFolderSetting.Defaults()
            .Select(folder => folder.Key == ".arc42" ? folder with { Path = "defaults/arc42" } : folder)
            .ToList();

        var key = DevbookChapterKey.Canonical("defaults/arc42/tdr/0001-spacing.md", folders);

        Assert.Equal(".arc42/tdr/0001-spacing.md", key);
        Assert.Equal(DevbookSubjectKind.Debt, DevbookSubjects.Classify(key, ReviewFolders));
    }

    private static readonly string[] ReviewFolders = ["defaults", "docs/review"];
}
