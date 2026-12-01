using Backlog.SharedKernel.Storage;

namespace Backlog.SharedKernel.UnitTests;

/// <summary>
/// Where a path on this machine really is, and how two paths compare here: the file system's
/// own rule for case, and every link on the way — a junction, a symbolic link to a folder or a
/// file, a chain of them, a relative one — followed to the file it leads to, so a check that a
/// file sits inside a folder judges the file and not its spelling.
/// </summary>
public sealed class LocalPathsTests : IDisposable
{
    private readonly TemporaryDirectory _root = new("backlog-local-paths");

    public void Dispose() => _root.Dispose();

    [Fact]
    public void Paths_compare_by_the_file_systems_own_rule_for_case()
    {
        var ignoresCase = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

        Assert.Equal(ignoresCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal, LocalPaths.Comparison);
        Assert.Equal(ignoresCase, LocalPaths.Comparer.Equals("Shots/Board.png", "shots/board.png"));
        Assert.True(LocalPaths.Comparer.Equals("shots/board.png", "shots/board.png"));
    }

    [Fact]
    public void A_file_reached_without_a_link_is_its_own_real_path()
    {
        var file = File("shots", "board.png");

        Assert.Equal(file, LocalPaths.RealPath(file));
    }

    [Fact]
    public void A_file_reached_through_a_linked_folder_is_the_file_in_the_folder_it_leads_to()
    {
        var file = File("elsewhere", "board.png");
        DirectoryLinks.Create(_root.Combine("linked"), _root.Combine("elsewhere"));

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("linked", "board.png")));
    }

    [Fact]
    public void A_chain_of_linked_folders_is_followed_to_its_end()
    {
        var file = File("end", "board.png");
        DirectoryLinks.Create(_root.Combine("middle"), _root.Combine("end"));
        DirectoryLinks.Create(_root.Combine("start"), _root.Combine("middle"));

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("start", "board.png")));
    }

    [Fact]
    public void A_link_inside_a_linked_folder_is_followed_too()
    {
        var file = File("deep", "board.png");
        Directory.CreateDirectory(_root.Combine("outer"));
        DirectoryLinks.Create(_root.Combine("outer", "inner"), _root.Combine("deep"));
        DirectoryLinks.Create(_root.Combine("top"), _root.Combine("outer"));

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("top", "inner", "board.png")));
    }

    /// <summary>A relative link leads from the folder it sits in. Only a symbolic link can be
    /// relative; skipped where this machine will not make one without elevation.</summary>
    [Fact]
    public void A_relative_link_leads_from_the_folder_it_sits_in()
    {
        var file = File("elsewhere", "board.png");
        Directory.CreateDirectory(_root.Combine("shots"));
        DirectoryLinks.CreateSymbolicLinkOrSkip(_root.Combine("shots", "linked"), Path.Combine("..", "elsewhere"));

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("shots", "linked", "board.png")));
    }

    /// <summary>Skipped where this machine will not make a file link without elevation.</summary>
    [Fact]
    public void A_file_link_is_the_file_it_leads_to()
    {
        var file = File("elsewhere", "secret.key");
        Directory.CreateDirectory(_root.Combine("shots"));
        DirectoryLinks.CreateFileLinkOrSkip(_root.Combine("shots", "board.png"), file);

        Assert.Equal(file, LocalPaths.RealPath(_root.Combine("shots", "board.png")));
    }

    [Fact]
    public void Links_that_lead_to_each_other_have_no_real_path()
    {
        DirectoryLinks.Create(_root.Combine("ping"), _root.Combine("pong"));
        DirectoryLinks.Create(_root.Combine("pong"), _root.Combine("ping"));

        Assert.Null(LocalPaths.RealPath(_root.Combine("ping", "board.png")));
    }

    [Fact]
    public void A_missing_file_has_no_real_path()
    {
        Assert.Null(LocalPaths.RealPath(_root.Combine("shots", "gone.png")));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("shots/board.png")]
    [InlineData("../board.png")]
    public void A_path_that_is_not_fully_qualified_has_no_real_path(string path)
    {
        Assert.Null(LocalPaths.RealPath(path));
    }

    /// <summary>A link to a network share is never followed: looking at the share would hand it
    /// this machine's credentials. Windows only; skipped where this machine will not make a
    /// symbolic link without elevation, or offers no share.</summary>
    [Fact]
    public void A_link_to_a_network_share_has_no_real_path()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A network share is a Windows path.");

        // This machine's own drive, as a share: a file that is really there, so only refusing the
        // link answers null.
        var file = File("elsewhere", "board.png");
        var share = @"\\localhost\" + file[0] + "$" + Path.GetDirectoryName(file)![2..];
        if (!Directory.Exists(share)) Assert.Skip("This machine does not offer its own drive as a share.");
        DirectoryLinks.CreateSymbolicLinkOrSkip(_root.Combine("share"), share);

        Assert.Null(LocalPaths.RealPath(_root.Combine("share", "board.png")));
    }

    /// <summary>A path on a network share handed in is never walked: looking at it would hand the
    /// share this machine's credentials. Windows only; skipped where this machine offers no share
    /// of its own drive.</summary>
    [Fact]
    public void A_path_on_a_network_share_has_no_real_path()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A network share is a Windows path.");

        var file = File("elsewhere", "board.png");
        var shared = @"\\localhost\" + file[0] + "$" + file[2..];
        if (!System.IO.File.Exists(shared)) Assert.Skip("This machine does not offer its own drive as a share.");

        Assert.Null(LocalPaths.RealPath(shared));
    }

    /// <summary>The file system's own answer for an opened file is the file it opened. Windows
    /// only: elsewhere there is no such answer, and null says so.</summary>
    [Fact]
    public void The_final_path_of_an_opened_file_is_the_file()
    {
        var file = File("shots", "board.png");

        using var handle = System.IO.File.OpenHandle(file);

        AssertFinal(file, LocalPaths.FinalPath(handle));
    }

    [Fact]
    public void The_final_path_of_a_file_opened_through_a_junction_is_the_file_it_leads_to()
    {
        var file = File("elsewhere", "board.png");
        DirectoryLinks.Create(_root.Combine("linked"), _root.Combine("elsewhere"));

        using var handle = System.IO.File.OpenHandle(_root.Combine("linked", "board.png"));

        AssertFinal(file, LocalPaths.FinalPath(handle));
    }

    /// <summary>Skipped where this machine will not make a file link without elevation.</summary>
    [Fact]
    public void The_final_path_of_a_file_opened_through_a_symbolic_link_is_its_target()
    {
        var file = File("elsewhere", "secret.key");
        Directory.CreateDirectory(_root.Combine("shots"));
        DirectoryLinks.CreateFileLinkOrSkip(_root.Combine("shots", "board.png"), file);

        using var handle = System.IO.File.OpenHandle(_root.Combine("shots", "board.png"));

        AssertFinal(file, LocalPaths.FinalPath(handle));
    }

    [Fact]
    public void The_final_path_of_a_folder_reached_through_a_junction_is_the_folder_it_leads_to()
    {
        Directory.CreateDirectory(_root.Combine("elsewhere"));
        DirectoryLinks.Create(_root.Combine("linked"), _root.Combine("elsewhere"));

        AssertFinal(_root.Combine("elsewhere"), LocalPaths.FinalPath(_root.Combine("linked")));
        AssertFinal(_root.Combine("elsewhere"), LocalPaths.FinalPath(_root.Combine("elsewhere")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("shots")]
    [InlineData("../shots")]
    public void A_path_that_is_not_fully_qualified_has_no_final_path(string path)
    {
        Assert.Null(LocalPaths.FinalPath(path));
    }

    [Fact]
    public void A_missing_folder_has_no_final_path()
    {
        Assert.Null(LocalPaths.FinalPath(_root.Combine("gone")));
    }

    /// <summary>A share is never opened: opening it would hand it this machine's credentials.
    /// Windows only; skipped where this machine offers no share of its own drive.</summary>
    [Fact]
    public void A_folder_on_a_network_share_has_no_final_path()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A network share is a Windows path.");

        Directory.CreateDirectory(_root.Combine("shots"));
        var share = @"\\localhost\" + _root.Path[0] + "$" + _root.Combine("shots")[2..];
        if (!Directory.Exists(share)) Assert.Skip("This machine does not offer its own drive as a share.");

        Assert.Null(LocalPaths.FinalPath(share));
    }

    /// <summary>The spelling a reader stores and later compares a handle with: the long one, where
    /// a path is given in its short (8.3) spelling. Skipped where the volume keeps no short names.</summary>
    [Fact]
    public void The_canonical_path_of_a_short_spelling_is_the_long_one()
    {
        var file = File("a-folder-with-a-long-name", "board.png");

        var canonical = LocalPaths.CanonicalPath(PathSpellings.ShortNameOrSkip(file));

        Assert.Equal(LocalPaths.FinalPath(file), canonical, LocalPaths.Comparer);
        Assert.Contains("a-folder-with-a-long-name", canonical, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A path past the old 260-character bound is answered as any other: .NET opens one,
    /// so the final path of one must be asked too.</summary>
    [Fact]
    public void A_file_past_max_path_has_its_canonical_path()
    {
        var file = File(Path.Combine(new string('a', 120), new string('b', 120)), new string('c', 60) + ".png");
        Assert.True(file.Length > 260);

        var canonical = LocalPaths.CanonicalPath(file);

        Assert.NotNull(canonical);
        Assert.EndsWith(new string('c', 60) + ".png", canonical, StringComparison.Ordinal);
    }

    [Fact]
    public void The_canonical_path_of_a_file_reached_through_a_junction_is_the_file_it_leads_to()
    {
        var file = File("elsewhere", "board.png");
        DirectoryLinks.Create(_root.Combine("linked"), _root.Combine("elsewhere"));

        Assert.Equal(LocalPaths.CanonicalPath(file), LocalPaths.CanonicalPath(_root.Combine("linked", "board.png")), LocalPaths.Comparer);
        Assert.Null(LocalPaths.CanonicalPath(_root.Combine("linked", "gone.png")));
    }

    [Fact]
    public async Task A_file_opened_through_a_junction_is_really_the_file_it_leads_to()
    {
        var file = File("elsewhere", "board.png");
        DirectoryLinks.Create(_root.Combine("linked"), _root.Combine("elsewhere"));

        using var opened = LocalPaths.OpenReal(_root.Combine("linked", "board.png"));
        Assert.NotNull(opened);
        Assert.Equal([1], await ReadAllAsync(opened.Stream));

        Assert.Equal(LocalPaths.CanonicalPath(file), opened.RealPath(), LocalPaths.Comparer);
    }

    [Fact]
    public void A_file_opened_without_a_link_is_really_itself()
    {
        var file = File("shots", "board.png");

        using var opened = LocalPaths.OpenReal(file);

        Assert.Equal(LocalPaths.CanonicalPath(file), opened!.RealPath(), LocalPaths.Comparer);
    }

    [Fact]
    public void A_missing_file_or_a_relative_path_is_never_opened()
    {
        File("shots", "board.png");

        Assert.Null(LocalPaths.OpenReal(_root.Combine("shots", "gone.png")));
        Assert.Null(LocalPaths.OpenReal(Path.Combine("shots", "board.png")));
    }

    /// <summary>A share is never opened. Windows only; skipped where this machine offers no share
    /// of its own drive.</summary>
    [Fact]
    public void A_file_on_a_network_share_is_never_opened()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A network share is a Windows path.");

        var file = File("elsewhere", "board.png");
        var shared = @"\\localhost\" + file[0] + "$" + file[2..];
        if (!System.IO.File.Exists(shared)) Assert.Skip("This machine does not offer its own drive as a share.");

        Assert.Null(LocalPaths.OpenReal(shared));
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, TestContext.Current.CancellationToken);
        return copy.ToArray();
    }

    [Fact]
    public void A_file_in_plain_folders_below_the_root_passes_through_no_link()
    {
        var file = File(Path.Combine("shots", "deep"), "board.png");

        Assert.False(LocalPaths.PassesThroughLink(_root.Path, file));
    }

    [Fact]
    public void A_file_below_a_junction_under_the_root_passes_through_a_link()
    {
        File("elsewhere", "board.png");
        Directory.CreateDirectory(_root.Combine("clone"));
        DirectoryLinks.Create(_root.Combine("clone", "shots"), _root.Combine("elsewhere"));

        Assert.True(LocalPaths.PassesThroughLink(_root.Combine("clone"), _root.Combine("clone", "shots", "board.png")));
    }

    /// <summary>Skipped where this machine will not make a file link without elevation.</summary>
    [Fact]
    public void A_file_that_is_a_symbolic_link_passes_through_a_link()
    {
        var file = File("elsewhere", "secret.key");
        Directory.CreateDirectory(_root.Combine("clone"));
        DirectoryLinks.CreateFileLinkOrSkip(_root.Combine("clone", "board.png"), file);

        Assert.True(LocalPaths.PassesThroughLink(_root.Combine("clone"), _root.Combine("clone", "board.png")));
    }

    /// <summary>Skipped where this machine will not make a symbolic link without elevation.</summary>
    [Fact]
    public void A_file_below_a_symbolic_link_folder_passes_through_a_link()
    {
        File("elsewhere", "board.png");
        Directory.CreateDirectory(_root.Combine("clone"));
        DirectoryLinks.CreateSymbolicLinkOrSkip(_root.Combine("clone", "shots"), _root.Combine("elsewhere"));

        Assert.True(LocalPaths.PassesThroughLink(_root.Combine("clone"), _root.Combine("clone", "shots", "board.png")));
    }

    [Fact]
    public void A_root_that_is_itself_a_junction_is_not_asked()
    {
        File(Path.Combine("real", "shots"), "board.png");
        DirectoryLinks.Create(_root.Combine("clone"), _root.Combine("real"));

        Assert.False(LocalPaths.PassesThroughLink(_root.Combine("clone"), _root.Combine("clone", "shots", "board.png")));
    }

    [Fact]
    public void A_missing_file_in_plain_folders_passes_through_no_link()
    {
        Directory.CreateDirectory(_root.Combine("shots"));

        Assert.False(LocalPaths.PassesThroughLink(_root.Path, _root.Combine("shots", "gone.png")));
    }

    /// <summary>A missing file below a link is still reached through it, so the answer for a path
    /// is the same whether or not the file is there.</summary>
    [Fact]
    public void A_missing_file_below_a_junction_passes_through_a_link()
    {
        Directory.CreateDirectory(_root.Combine("elsewhere"));
        Directory.CreateDirectory(_root.Combine("clone"));
        DirectoryLinks.Create(_root.Combine("clone", "shots"), _root.Combine("elsewhere"));

        Assert.True(LocalPaths.PassesThroughLink(_root.Combine("clone"), _root.Combine("clone", "shots", "gone.png")));
    }

    /// <summary>A link to a share is found before anything below it is looked at, so the share is
    /// never reached. Windows only; skipped where this machine will not make a symbolic link
    /// without elevation, or offers no share of its own drive.</summary>
    [Fact]
    public void A_folder_link_to_a_network_share_passes_through_a_link()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("A network share is a Windows path.");

        File("elsewhere", "board.png");
        var share = @"\\localhost\" + _root.Path[0] + "$" + _root.Combine("elsewhere")[2..];
        if (!Directory.Exists(share)) Assert.Skip("This machine does not offer its own drive as a share.");
        Directory.CreateDirectory(_root.Combine("clone"));
        DirectoryLinks.CreateSymbolicLinkOrSkip(_root.Combine("clone", "shots"), share);

        Assert.True(LocalPaths.PassesThroughLink(_root.Combine("clone"), _root.Combine("clone", "shots", "board.png")));
    }

    /// <summary>Windows answers the path with its own case and long names — a temp folder may be
    /// spelled with a short (8.3) one, as on a CI runner — so the answer is held to the expected
    /// path's own answer, which passes through no link, and to its spelling below the test's
    /// folder; elsewhere there is no answer at all.</summary>
    private void AssertFinal(string expected, string? actual)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Null(actual);
            return;
        }

        Assert.NotNull(actual);
        Assert.False(actual.StartsWith(@"\\", StringComparison.Ordinal), $"{actual} keeps its device prefix.");
        Assert.EndsWith(Path.DirectorySeparatorChar + Path.GetRelativePath(_root.Path, expected), actual, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(LocalPaths.FinalPath(expected), actual, LocalPaths.Comparer);
    }

    private string File(string folder, string name)
    {
        Directory.CreateDirectory(_root.Combine(folder));
        var path = _root.Combine(folder, name);
        System.IO.File.WriteAllBytes(path, [1]);
        return path;
    }
}
