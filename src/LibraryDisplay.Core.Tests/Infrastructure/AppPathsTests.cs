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

    [Fact]
    public void Root_CyrillicPath_IsPreserved()
    {
        var root = Path.Combine(Path.GetTempPath(), "Библиотека");

        var paths = new AppPaths(root);

        Assert.EndsWith("Библиотека", paths.Root, StringComparison.Ordinal);
    }
}
