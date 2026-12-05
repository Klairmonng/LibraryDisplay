using Godot;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Game.Scene;

namespace LibraryDisplay.Game.Search;

/// <summary>
/// The pop-up search box (spec §3.8): a small native top-level window at the top-centre of the Display's monitor
/// (a wallpaper cannot take typing). Results update as you type (top 8) with a spine-colour chip, title, author
/// and genre; ↑ ↓ Enter or a click picks; Esc or clicking outside closes it. Owned by the Display window, so it
/// shows no taskbar button.
/// </summary>
public partial class SearchPopup : Window
{
    private const int PopupWidth = 720;
    private const int EditHeight = 62;
    private const int RowHeight = 58;
    private const int RowGap = 4;

    private Func<string, IReadOnlyList<SearchResult>> _query = null!;
    private IReadOnlyList<SearchResult> _results = [];
    private LineEdit _edit = null!;
    private VBoxContainer _list = null!;
    private Label _empty = null!;
    private StyleBoxFlat _frame = null!;
    private StyleBoxFlat _selectedRow = new() { BgColor = new Color("#8FB8FF", 0.22f) };
    private readonly StyleBoxEmpty _plainRow = new();
    private FontLibrary _fonts = null!;
    private int _selected = -1;
    private bool _closing;

    /// <summary>Raised with the picked result after the pop-up has closed.</summary>
    public event Action<SearchResult>? Picked;

    /// <summary>Raised whenever the pop-up closes (picked or dismissed).</summary>
    public event Action? Closed;

    public IReadOnlyList<SearchResult> Results => _results;

    public void Setup(Func<string, IReadOnlyList<SearchResult>> query, FontLibrary fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        _query = query;
        _fonts = fonts;
        Name = "SearchPopup";
        Title = "Find a book";
        Borderless = true;
        Unresizable = true;
        Transient = true; // owned by the Display window: above it, no taskbar button (cannot also be "on top")
        Exclusive = false;
        Visible = false;
        Size = new Vector2I(PopupWidth, EditHeight + 16);

        _frame = new StyleBoxFlat
        {
            BgColor = new Color("#16171C"),
            BorderColor = new Color("#8FB8FF"),
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
        };
        _frame.SetBorderWidthAll(2);
        _frame.SetCornerRadiusAll(10);
        var panel = new PanelContainer { Name = "Frame" };
        panel.AddThemeStyleboxOverride("panel", _frame);
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(panel);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        panel.AddChild(column);

        _edit = new LineEdit
        {
            Name = "Query",
            PlaceholderText = "Title, author or genre…",
            CustomMinimumSize = new Vector2(0, EditHeight - 8),
            ClearButtonEnabled = true,
            CaretBlink = true,
        };
        _edit.AddThemeFontOverride("font", fonts.Sans);
        _edit.AddThemeFontSizeOverride("font_size", 28);
        _edit.AddThemeColorOverride("font_color", new Color("#F3E9D6"));
        _edit.AddThemeColorOverride("font_placeholder_color", new Color("#F3E9D6", 0.4f));
        var editStyle = new StyleBoxFlat { BgColor = new Color("#22242B"), ContentMarginLeft = 12, ContentMarginRight = 12 };
        editStyle.SetCornerRadiusAll(6);
        _edit.AddThemeStyleboxOverride("normal", editStyle);
        _edit.AddThemeStyleboxOverride("focus", editStyle);
        _edit.TextChanged += Search;
        _edit.TextSubmitted += _ => PickSelected();
        _edit.GuiInput += OnEditInput;
        column.AddChild(_edit);

        _selectedRow.SetCornerRadiusAll(6);
        _list = new VBoxContainer { Name = "Results", Visible = false };
        _list.AddThemeConstantOverride("separation", RowGap);
        column.AddChild(_list);

        _empty = new Label { Text = "Nothing found", Visible = false, HorizontalAlignment = HorizontalAlignment.Center };
        _empty.AddThemeFontOverride("font", fonts.Sans);
        _empty.AddThemeFontSizeOverride("font_size", 18);
        _empty.AddThemeColorOverride("font_color", new Color("#F3E9D6", 0.5f));
        column.AddChild(_empty);

        FocusExited += () => CallDeferred(MethodName.Dismiss);
        CloseRequested += Dismiss;
    }

    public void SetAccent(Color accent)
    {
        _frame.BorderColor = accent;
        _selectedRow.BgColor = new Color(accent, 0.22f);
    }

    /// <summary>
    /// Wallpaper mode: the Display window is a child of the desktop, so the pop-up cannot be owned by it; it becomes
    /// a free "always on top" window instead. Only changed while hidden (Godot refuses on-top + transient).
    /// </summary>
    public void SetDesktopMode(bool desktop)
    {
        if (Visible || desktop == !Transient)
        {
            return;
        }

        if (desktop)
        {
            Transient = false;
            AlwaysOnTop = true;
        }
        else
        {
            AlwaysOnTop = false;
            Transient = true;
        }
    }

    /// <summary>Opens at the top-centre of <paramref name="area"/> (the Display's monitor or window, screen pixels).</summary>
    public void Open(Rect2I area)
    {
        _closing = false;
        _edit.Text = string.Empty;
        Search(string.Empty);
        Position = new Vector2I(area.Position.X + ((area.Size.X - PopupWidth) / 2), area.Position.Y + Math.Min(90, area.Size.Y / 10));
        Show();
        GrabFocus();
        _edit.GrabFocus();
    }

    /// <summary>Types into the box as a user would (screenshot scenarios).</summary>
    public void TypeForTest(string text)
    {
        _edit.Text = text;
        _edit.CaretColumn = text.Length;
        Search(text);
    }

    /// <summary>Picks a result as a click would (screenshot scenarios).</summary>
    public void PickForTest(int index) => Pick(index);

    public void Dismiss()
    {
        if (_closing || !Visible)
        {
            return;
        }

        _closing = true;
        Hide();
        Closed?.Invoke();
    }

    private void OnEditInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true } key)
        {
            return;
        }

        switch (key.Keycode)
        {
            case Key.Down:
                Move(1);
                break;
            case Key.Up:
                Move(-1);
                break;
            case Key.Escape:
                Dismiss();
                break;
            default:
                return;
        }

        _edit.AcceptEvent();
    }

    private void Search(string text)
    {
        _results = _query(text);
        foreach (var row in _list.GetChildren())
        {
            _list.RemoveChild(row);
            row.QueueFree();
        }

        for (var i = 0; i < _results.Count; i++)
        {
            _list.AddChild(Row(_results[i], i));
        }

        Select(_results.Count > 0 ? 0 : -1);
        var hasText = !string.IsNullOrWhiteSpace(text);
        _list.Visible = _results.Count > 0;
        _empty.Visible = hasText && _results.Count == 0;
        var height = EditHeight + 16 + (_results.Count > 0 ? (_results.Count * (RowHeight + RowGap)) + 6 : 0) + (_empty.Visible ? 34 : 0);
        Size = new Vector2I(PopupWidth, height);
    }

    /// <summary>One result: spine-colour chip, title on the first line, author · genre (or "Genre") on the second.</summary>
    private PanelContainer Row(SearchResult result, int index)
    {
        var book = result.Book;
        var language = book?.Language ?? string.Empty;
        var row = new PanelContainer { Name = $"Row{index}", CustomMinimumSize = new Vector2(0, RowHeight), MouseFilter = Control.MouseFilterEnum.Stop };
        row.AddThemeStyleboxOverride("panel", _plainRow);
        row.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Pick(index);
            }
            else if (e is InputEventMouseMotion)
            {
                Select(index);
            }
        };

        var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 12);
        row.AddChild(line);
        line.AddChild(new ColorRect
        {
            Color = book?.SpineColor.ToColor() ?? new Color("#D8C9AC"),
            CustomMinimumSize = new Vector2(12, RowHeight - 14),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });

        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 0);
        line.AddChild(text);
        var authors = book is null ? string.Empty : book.Authors.Replace("; ", ", ", StringComparison.Ordinal);
        text.AddChild(Text(book?.Title ?? result.Genre.Name, _fonts.SansBold, 21, new Color("#F3E9D6"), language));
        text.AddChild(Text(
            book is null ? "Genre" : authors.Length > 0 ? $"{authors}  ·  {result.Genre.Name}" : result.Genre.Name,
            _fonts.Sans,
            16,
            new Color("#F3E9D6", 0.62f),
            language));
        return row;
    }

    private static Label Text(string text, Font font, int size, Color color, string language)
    {
        var label = new Label
        {
            Text = text,
            Language = language,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            ClipText = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private void Select(int index)
    {
        _selected = index;
        var rows = _list.GetChildren();
        for (var i = 0; i < rows.Count; i++)
        {
            ((PanelContainer)rows[i]).AddThemeStyleboxOverride("panel", i == index ? _selectedRow : _plainRow);
        }
    }

    private void Move(int delta)
    {
        if (_results.Count > 0)
        {
            Select(Math.Clamp(_selected + delta, 0, _results.Count - 1));
        }
    }

    private void PickSelected()
    {
        if (_results.Count > 0)
        {
            Pick(Math.Max(0, _selected));
        }
    }

    private void Pick(int index)
    {
        if (index < 0 || index >= _results.Count)
        {
            return;
        }

        var result = _results[index];
        Dismiss();
        Picked?.Invoke(result);
    }
}
