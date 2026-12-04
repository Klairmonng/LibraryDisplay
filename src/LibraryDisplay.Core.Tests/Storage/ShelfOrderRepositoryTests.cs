using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Storage;

namespace LibraryDisplay.Core.Tests.Storage;

public sealed class ShelfOrderRepositoryTests : DatabaseTestBase
{
    private ShelfOrderRepository Shelves => new(Database);

    [Fact]
    public void NewGenres_AreRainbowByDefault()
    {
        Assert.All(Genres.GetAll(), g => Assert.Equal(GenreOrder.Rainbow, g.Order));
        Assert.Equal(Migrations.LatestVersion, Database.SchemaVersion);
    }

    [Fact]
    public void SaveGenre_StoresSlotsAndSwitchesToManual()
    {
        var classics = Genres.GetAll().First(g => g.Name == "Classics").Id;
        var a = Books.Insert(NewBook("Под игото", classics));
        var b = Books.Insert(NewBook("Тютюн", classics));

        Shelves.SaveGenre(classics, new Dictionary<long, ShelfSlot> { [a] = new(2, 1), [b] = new(2, 0) });

        Assert.Equal(GenreOrder.Manual, Genres.Get(classics)!.Order);
        var stored = Shelves.GetAll();
        Assert.Equal(new ShelfSlot(2, 1), stored[a]);
        Assert.Equal(new ShelfSlot(2, 0), stored[b]);
    }

    [Fact]
    public void SaveGenre_IgnoresBooksOfOtherGenres()
    {
        var all = Genres.GetAll();
        var classics = all.First(g => g.Name == "Classics").Id;
        var fantasy = all.First(g => g.Name == "Fantasy").Id;
        var stranger = Books.Insert(NewBook("Хобит", fantasy));

        Shelves.SaveGenre(classics, new Dictionary<long, ShelfSlot> { [stranger] = new(0, 0) });

        Assert.Empty(Shelves.GetAll());
    }

    [Fact]
    public void ResetGenre_RemovesSlotsAndReturnsToRainbow()
    {
        var classics = Genres.GetAll().First(g => g.Name == "Classics").Id;
        var a = Books.Insert(NewBook("Под игото", classics));
        Shelves.SaveGenre(classics, new Dictionary<long, ShelfSlot> { [a] = new(0, 0) });

        Shelves.ResetGenre(classics);

        Assert.Equal(GenreOrder.Rainbow, Genres.Get(classics)!.Order);
        Assert.Empty(Shelves.GetAll());
    }

    [Fact]
    public void DeletingABook_RemovesItsSlot()
    {
        var classics = Genres.GetAll().First(g => g.Name == "Classics").Id;
        var a = Books.Insert(NewBook("Под игото", classics));
        Shelves.SaveGenre(classics, new Dictionary<long, ShelfSlot> { [a] = new(0, 0) });

        Books.Delete(a);

        Assert.Empty(Shelves.GetAll());
    }

    [Fact]
    public void SaveGenre_CountsAsAChangeForBackups()
    {
        var classics = Genres.GetAll().First(g => g.Name == "Classics").Id;
        var a = Books.Insert(NewBook("Под игото", classics));
        var before = Database.ChangeCount;

        Shelves.SaveGenre(classics, new Dictionary<long, ShelfSlot> { [a] = new(0, 0) });

        Assert.True(Database.ChangeCount > before);
    }
}
