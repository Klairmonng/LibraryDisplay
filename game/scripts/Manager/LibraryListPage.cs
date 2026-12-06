using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Game.Scene;

namespace LibraryDisplay.Game.Manager;

/// <summary>All books (spec §4.5): filter by text, genre, format and reading status; edit (incl. cover), toggle status or delete.</summary>
public partial class LibraryListPage : ManagerPage
{
    private const int AllId = 1000; // not -1: Godot treats id -1 as "assign one"
    private readonly Dictionary<Rgb, Texture2D> _swatches = [];
    private LineEdit _filter = null!;
    private OptionButton _genre = null!;
    private OptionButton _format = null!;
    private OptionButton _status = null!;
    private Tree _tree = null!;
    private Label _count = null!;
    private Button _edit = null!;
    private Button _toggleStatus = null!;
    private Button _delete = null!;
    private IReadOnlyList<Genre> _genres = [];
    private IReadOnlyList<Book> _all = [];

    public LibraryListPage(ManagerRoot root)
        : base(root)
    {
        Name = "LibraryListPage";
        var column = Ui.Column(12);
        AddChild(column);
        column.AddChild(Ui.Label("Your library", "Heading"));
        _count = Ui.Label(string.Empty, "Muted");
        column.AddChild(_count);

        _filter = Ui.Expand(new LineEdit { PlaceholderText = "Filter by title, author or ISBN (Latin or Cyrillic)", ClearButtonEnabled = true, Name = "Filter" });
        _filter.TextChanged += _ => Refresh();
        _genre = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        _genre.ItemSelected += _ => Refresh();
        _format = Ui.Options(new[] { ("All formats", AllId) }.Concat(BookFormats.All.Select(f => (f.DisplayName(), (int)f))), AllId);
        _format.CustomMinimumSize = new Vector2(180, 0);
        _format.ItemSelected += _ => Refresh();
        _status = Ui.Options(new[] { ("All statuses", AllId) }.Concat(ReadingStatuses.All.Select(s => (s.DisplayName(), (int)s))), AllId);
        _status.CustomMinimumSize = new Vector2(160, 0);
        _status.Name = "StatusFilter";
        _status.ItemSelected += _ => Refresh();
        column.AddChild(Ui.Row(_filter, _genre, _format, _status));

        _tree = new Tree
        {
            Name = "Books",
            Columns = 5,
            HideRoot = true,
            ColumnTitlesVisible = true,
            SelectMode = Tree.SelectModeEnum.Row,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _tree.SetColumnTitle(0, "Title");
        _tree.SetColumnTitle(1, "Author");
        _tree.SetColumnTitle(2, "Genre");
        _tree.SetColumnTitle(3, "Format");
        _tree.SetColumnTitle(4, "Status");
        _tree.SetColumnExpandRatio(0, 3);
        _tree.SetColumnExpandRatio(1, 2);
        _tree.SetColumnExpandRatio(2, 1);
        _tree.SetColumnExpandRatio(3, 1);
        _tree.SetColumnExpandRatio(4, 1);
        foreach (var c in new[] { 0, 1, 2, 3, 4 })
        {
            _tree.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _tree.SetColumnClipContent(c, true);
        }

        _tree.ItemSelected += UpdateButtons;
        _tree.ItemActivated += EditSelected;
        column.AddChild(_tree);

        _edit = Ui.Button("Edit / change cover…", EditSelected, "PrimaryButton");
        _toggleStatus = Ui.Button("Mark To Be Read", ToggleSelectedStatus);
        _toggleStatus.Name = "ToggleStatus";
        _delete = Ui.Button("Delete…", DeleteSelected, "DangerButton");
        column.AddChild(Ui.Row(_edit, _toggleStatus, _delete, Ui.Spacer(0, expand: true), Ui.Button("＋ Add a book", () => Root.ShowSection(ManagerSection.Add))));
    }

    public IReadOnlyList<Book> VisibleBooks { get; private set; } = [];

    public override void Shown()
    {
        _genres = Context.Genres;
        var selected = _genre.ItemCount > 0 ? _genre.GetSelectedId() : AllId;
        _genre.Clear();
        _genre.AddItem("All genres", AllId);
        for (var i = 0; i < _genres.Count; i++)
        {
            _genre.AddItem(_genres[i].Name, i);
        }

        _genre.Select(Math.Max(0, _genre.GetItemIndex(selected)));
        _all = Context.Editor.Books.GetAll();
        Refresh();
    }

    /// <summary>Applies the filter row (screenshot scenarios set the text directly).</summary>
    public void SetFilter(string text)
    {
        _filter.Text = text;
        Refresh();
    }

    private void Refresh(long? selectBookId = null)
    {
        var genreIndex = _genre.GetSelectedId();
        var formatId = _format.GetSelectedId();
        var statusId = _status.GetSelectedId();
        var options = new LibraryFilterOptions(
            _filter.Text,
            genreIndex == AllId || genreIndex >= _genres.Count ? null : _genres[genreIndex].Id,
            formatId == AllId ? null : (BookFormat)formatId,
            statusId == AllId ? null : (ReadingStatus)statusId);
        VisibleBooks = LibraryFilter.Apply(_all, options);
        var names = _genres.ToDictionary(g => g.Id, g => g.Name);

        _tree.Clear();
        var root = _tree.CreateItem();
        TreeItem? toSelect = null;
        foreach (var book in VisibleBooks)
        {
            var item = _tree.CreateItem(root);
            item.SetText(0, book.Title + (string.IsNullOrWhiteSpace(book.Subtitle) ? string.Empty : " — " + book.Subtitle));
            item.SetIcon(0, Swatch(book.SpineColor));
            item.SetMetadata(0, book.Id);
            item.SetText(1, book.Authors.Replace("; ", ", ", StringComparison.Ordinal));
            item.SetText(2, names.GetValueOrDefault(book.GenreId, "?"));
            item.SetText(3, book.Format.DisplayName());
            item.SetText(4, book.ReadingStatus.DisplayName());
            if (book.ReadingStatus == ReadingStatus.ToBeRead)
            {
                item.SetCustomColor(4, ManagerTheme.WarningText);
            }

            item.SetTooltipText(0, book.CoverFile is null ? "Plain cover" : "Has a cover image");
            if (selectBookId == book.Id)
            {
                toSelect = item;
            }
        }

        if (toSelect is not null)
        {
            toSelect.Select(0);
        }

        _count.Text = VisibleBooks.Count == _all.Count
            ? $"{_all.Count} books. Double-click a book to edit it."
            : $"Showing {VisibleBooks.Count} of {_all.Count} books.";
        UpdateButtons();
    }

    private Book? Selected
    {
        get
        {
            var item = _tree.GetSelected();
            if (item is null)
            {
                return null;
            }

            var id = item.GetMetadata(0).AsInt64();
            return _all.FirstOrDefault(b => b.Id == id);
        }
    }

    private void UpdateButtons()
    {
        var selected = Selected;
        var has = selected is not null;
        _edit.Disabled = !has;
        _toggleStatus.Disabled = !has;
        _delete.Disabled = !has;
        _toggleStatus.Text = selected?.ReadingStatus == ReadingStatus.ToBeRead
            ? "Mark Owned"
            : "Mark To Be Read";
    }

    private void EditSelected()
    {
        if (Selected is { } book)
        {
            Root.Push(ConfirmPage.ForEdit(Root, book));
        }
    }

    private void ToggleSelectedStatus()
    {
        if (Selected is not { } book)
        {
            return;
        }

        var nextStatus = book.ReadingStatus == ReadingStatus.ToBeRead
            ? ReadingStatus.Owned
            : ReadingStatus.ToBeRead;
        Context.Editor.SetReadingStatus(book.Id, nextStatus);
        Context.Notify(new LibraryChangedMessage(book.Id, LibraryChange.Updated));
        Root.Toast($"Marked “{book.Title}” as {nextStatus.DisplayName()}.");
        _all = Context.Editor.Books.GetAll();
        Refresh(book.Id);
    }

    private void DeleteSelected()
    {
        if (Selected is not { } book)
        {
            return;
        }

        Ui.Confirm(this, "Delete this book?",
            $"“{book.Title}” will be removed from your library and the Display. This cannot be undone.",
            "Delete", () =>
            {
                if (Context.Editor.Delete(book.Id))
                {
                    Context.Notify(new LibraryChangedMessage(book.Id, LibraryChange.Removed));
                    Root.Toast($"Deleted “{book.Title}”.");
                }

                Shown();
            });
    }

    public override void _ExitTree()
    {
        foreach (var texture in _swatches.Values)
        {
            texture.Dispose();
        }

        _swatches.Clear();
        base._ExitTree();
    }

    private Texture2D Swatch(Rgb color)
    {
        if (!_swatches.TryGetValue(color, out var texture))
        {
            using var image = Image.CreateEmpty(10, 22, false, Image.Format.Rgba8);
            image.Fill(color.ToColor());
            texture = ImageTexture.CreateFromImage(image);
            _swatches[color] = texture;
        }

        return texture;
    }
}
