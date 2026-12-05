using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Core.Storage;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Genres editor (spec §4.4): each genre is a bookcase. Add, rename, reorder, edit keywords (English and Bulgarian);
/// deleting moves the genre's books to Other, which itself cannot be deleted.
/// </summary>
public partial class GenresPage : ManagerPage
{
    private ItemList _list = null!;
    private LineEdit _name = null!;
    private TextEdit _keywords = null!;
    private Label _detailNote = null!;
    private Label _error = null!;
    private Button _save = null!;
    private Button _up = null!;
    private Button _down = null!;
    private Button _delete = null!;
    private LineEdit _newName = null!;
    private IReadOnlyList<Genre> _genres = [];
    private Dictionary<long, int> _counts = [];

    public GenresPage(ManagerRoot root)
        : base(root)
    {
        Name = "GenresPage";
        var column = Ui.Column(12);
        AddChild(column);
        column.AddChild(Ui.Label("Genres", "Heading"));
        column.AddChild(Ui.Label(
            "Each genre is a bookcase on the Display, in this order. Keywords (English and Bulgarian) decide which genre a new book is suggested for.",
            "Muted", wrap: true));

        var body = Ui.Row();
        body.AddThemeConstantOverride("separation", 24);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        column.AddChild(body);

        var left = Ui.Column(8);
        left.CustomMinimumSize = new Vector2(330, 0);
        _list = new ItemList { Name = "Genres", SizeFlagsVertical = SizeFlags.ExpandFill };
        _list.ItemSelected += _ => ShowSelected();
        left.AddChild(_list);
        _newName = Ui.Expand(new LineEdit { PlaceholderText = "New genre name", Name = "NewGenre" });
        _newName.TextSubmitted += _ => AddGenre();
        left.AddChild(Ui.Row(_newName, Ui.Button("Add", AddGenre)));
        body.AddChild(left);

        var right = Ui.Expand(Ui.Column(10));
        right.AddChild(Ui.Label("Name", "Muted"));
        _name = new LineEdit { Name = "Name" };
        right.AddChild(_name);
        right.AddChild(Ui.Label("Keywords — separated by commas", "Muted"));
        _keywords = new TextEdit { WrapMode = TextEdit.LineWrappingMode.Boundary, CustomMinimumSize = new Vector2(0, 150), Name = "Keywords" };
        right.AddChild(_keywords);
        _detailNote = Ui.Label(string.Empty, "Muted", wrap: true);
        right.AddChild(_detailNote);
        _error = Ui.Label(string.Empty, "Error", wrap: true);
        right.AddChild(_error);
        _save = Ui.Button("Save genre", SaveSelected, "PrimaryButton");
        _up = Ui.Button("▲ Move up", () => Move(-1));
        _down = Ui.Button("▼ Move down", () => Move(+1));
        _delete = Ui.Button("Delete genre…", DeleteSelected, "DangerButton");
        right.AddChild(Ui.Row(_save, _up, _down, Ui.Spacer(0, expand: true), _delete));
        body.AddChild(right);
    }

    public override void Shown() => Reload(selectId: null);

    private Genre? Selected
    {
        get
        {
            var selected = _list.GetSelectedItems();
            return selected.Length == 0 ? null : _genres[selected[0]];
        }
    }

    private void Reload(long? selectId)
    {
        _genres = Context.Genres;
        _counts = Context.Editor.Books.GetAll().GroupBy(b => b.GenreId).ToDictionary(g => g.Key, g => g.Count());
        _list.Clear();
        foreach (var genre in _genres)
        {
            var count = _counts.GetValueOrDefault(genre.Id);
            _list.AddItem($"{genre.Name}   ({count} book{(count == 1 ? string.Empty : "s")})");
        }

        var index = selectId is null ? 0 : _genres.ToList().FindIndex(g => g.Id == selectId);
        if (_genres.Count > 0)
        {
            _list.Select(Math.Max(0, index));
        }

        ShowSelected();
    }

    private void ShowSelected()
    {
        _error.Text = string.Empty;
        if (Selected is not { } genre)
        {
            return;
        }

        _name.Text = genre.Name;
        _keywords.Text = string.Join(", ", genre.Keywords);
        var isOther = genre.IsOther;
        _name.Editable = !isOther;
        _keywords.Editable = !isOther;
        _save.Disabled = isOther;
        _delete.Disabled = isOther;
        var position = _genres.ToList().IndexOf(genre);
        _up.Disabled = isOther || position == 0;
        _down.Disabled = isOther || position >= _genres.Count - 2;
        _detailNote.Text = isOther
            ? "Books that match no other genre go here. Other always comes last and cannot be renamed or deleted."
            : genre.Order == GenreOrder.Manual ? "Shelves in your own order (arranged by dragging on the Display)." : "Shelves in rainbow order by spine colour.";
    }

    private void SaveSelected()
    {
        if (Selected is not { } genre || genre.IsOther)
        {
            return;
        }

        if (GenreRules.ValidateName(_name.Text, _genres, genre.Id) is { } problem)
        {
            _error.Text = problem;
            return;
        }

        Context.Editor.Genres.Update(genre with { Name = _name.Text.Trim(), Keywords = GenreRules.ParseKeywords(_keywords.Text) });
        Changed($"Saved “{_name.Text.Trim()}”.", genre.Id);
    }

    private void AddGenre()
    {
        if (GenreRules.ValidateName(_newName.Text, _genres) is { } problem)
        {
            Root.Toast(problem, problem: true);
            return;
        }

        var genre = Context.Editor.Genres.Add(_newName.Text.Trim(), []);
        _newName.Text = string.Empty;
        Changed($"Added “{genre.Name}”. Add keywords so books are suggested for it.", genre.Id);
    }

    private void Move(int delta)
    {
        if (Selected is not { } genre)
        {
            return;
        }

        Context.Editor.Genres.Reorder(GenreRules.Move(_genres, genre.Id, delta));
        Changed(null, genre.Id);
    }

    private void DeleteSelected()
    {
        if (Selected is not { } genre || genre.IsOther)
        {
            return;
        }

        var count = _counts.GetValueOrDefault(genre.Id);
        Ui.Confirm(this, "Delete this genre?",
            count == 0
                ? $"“{genre.Name}” has no books. Delete it?"
                : $"“{genre.Name}” has {count} book{(count == 1 ? string.Empty : "s")}. They will move to Other.",
            "Delete genre", () =>
            {
                var moved = Context.Editor.Genres.Delete(genre.Id);
                Changed(moved == 0 ? $"Deleted “{genre.Name}”." : $"Deleted “{genre.Name}”; {moved} books moved to {DefaultGenres.OtherName}.", null);
            });
    }

    private void Changed(string? message, long? selectId)
    {
        Context.Notify(new GenresChangedMessage());
        if (message is not null)
        {
            Root.Toast(message);
        }

        Reload(selectId);
    }
}
