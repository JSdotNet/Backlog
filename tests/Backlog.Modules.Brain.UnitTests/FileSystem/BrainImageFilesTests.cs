namespace Backlog.Modules.Brain.UnitTests.FileSystem;

/// <summary>Which image files in the Brain folder a cover or a slide photo may name.</summary>
public sealed class BrainImageFilesTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-image-files-tests");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void An_image_file_onedrive_marked_is_found()
    {
        var path = _temp.Combine("slide.png");
        File.WriteAllBytes(path, [1, 2, 3]);
        CloudReparsePoints.MarkFileOrSkip(path);

        Assert.Equal(path, BrainImageFiles.FileAt(_temp.Path, "slide.png")?.FullName);
    }
}
