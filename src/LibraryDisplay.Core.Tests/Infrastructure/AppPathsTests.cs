using LibraryDisplay.Core.Infrastructure;

namespace LibraryDisplay.Core.Tests.Infrastructure;

public sealed class AppPathsTests
{
    [Fact]
    public void EnsureCreated_NewRoot_CreatesAllFolders()
    {
        var root = Path.Combine(Path.GetTempPath(), "ld-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(root);

            paths.EnsureCreated();

            Assert.True(Directory.Exists(paths.Covers));
            Assert.True(Directory.Exists(paths.Spines));
            Assert.True(Directory.Exists(paths.Backups));
            Assert.True(Directory.Exists(paths.Logs));
            Assert.Equal(Path.Combine(paths.Root, "library.db"), paths.Database);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void Constructor_BlankRoot_Throws()
    {
        Assert.Throws<ArgumentException>(() => new AppPaths("  "));
    }

    [Theory]
    [InlineData("12-20261206101500123.jpg")]
    [InlineData("корица на Под игото.jpg")]
    public void CoverPath_PlainName_InsideCoversFolder(string name)
    {
        var paths = new AppPaths(Path.Combine(Path.GetTempPath(), "ld-tests"));

        Assert.Equal(Path.Combine(paths.Covers, name), paths.CoverPath(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData(" ... ")]
    [InlineData(@"..\settings.json")]
    [InlineData("../library.db")]
    [InlineData(@"sub\12.jpg")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData("C:12.jpg")]
    [InlineData(@"\\server\share\12.jpg")]
    [InlineData("12.jpg:hidden")]
    [InlineData("12?.jpg")]
    public void CoverPath_UnsafeName_Null(string? name)
    {
        var paths = new AppPaths(Path.Combine(Path.GetTempPath(), "ld-tests"));

        Assert.Null(paths.CoverPath(name));
    }

    [Fact]
    public void Root_CyrillicPath_IsPreserved()
    {
        var root = Path.Combine(Path.GetTempPath(), "Библиотека");

        var paths = new AppPaths(root);

        Assert.EndsWith("Библиотека", paths.Root, StringComparison.Ordinal);
    }
}
