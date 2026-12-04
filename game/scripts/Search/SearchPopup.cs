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
    private const int PopupWidth = 640;
    private const int EditHeight = 58;
    private const int RowHeight = 54;

    private Func<string, IReadOnlyList<SearchResult>> _query = null!;
    private IReadOnlyList<SearchResult> _results = [];
    private LineEdit _edit = null!;
    private ItemList _list = null!;
    private Label _empty = null!;
    private StyleBoxFlat _frame = null!;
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
        Name = "SearchPopup";
        Title = "Find a book";
        Borderless = true;
        AlwaysOnTop = true;
        Unresizable = true;
        Transient = true;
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
        _edit.AddThemeFontSizeOverride("font_size", 26);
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

        _list = new ItemList
        {
            Name = "Results",
            MaxTextLines = 2,
            AutoHeight = true,
            FixedIconSize = new Vector2I(12, 40),
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Visible = false,
        };
        _list.AddThemeFontOverride("font", fonts.Sans);
        _list.AddThemeFontSizeOverride("font_size", 19);
        _list.AddThemeColorOverride("font_color", new Color("#E9E1D2"));
        _list.AddThemeColorOverride("font_selected_color", Colors.White);
        _list.AddThemeConstantOverride("v_separation", 6);
        _list.AddThemeConstantOverride("icon_margin", 12);
        _list.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        _list.ItemClicked += (index, _, button) =>
        {
            if (button == (long)MouseButton.Left)
            {
                Pick((int)index);
            }
        };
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
        var selected = new StyleBoxFlat { BgColor = new Color(accent, 0.22f) };
        selected.SetCornerRadiusAll(6);
        _list.AddThemeStyleboxOverride("selected", selected);
        _list.AddThemeStyleboxOverride("selected_focus", selected);
        _list.AddThemeStyleboxOverride("hovered", new StyleBoxFlat { BgColor = new Color(accent, 0.1f) });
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
        _list.Clear();
        foreach (var result in _results)
        {
            var chip = result.Book is { } book ? book.SpineColor.ToColor() : new Color("#D8C9AC");
            var line1 = result.Book?.Title ?? result.Genre.Name;
            var line2 = result.Book is { } b
                ? (string.IsNullOrWhiteSpace(b.Authors) ? result.Genre.Name : $"{b.Authors.Replace("; ", ", ", StringComparison.Ordinal)}  ·  {result.Genre.Name}")
                : "Genre";
            var index = _list.AddItem($"{line1}\n{line2}", Chip(chip));
            _list.SetItemTooltipEnabled(index, false);
        }

        if (_results.Count > 0)
        {
            _list.Select(0);
        }

        var hasText = !string.IsNullOrWhiteSpace(text);
        _list.Visible = _results.Count > 0;
        _empty.Visible = hasText && _results.Count == 0;
        var height = EditHeight + 16 + (_results.Count > 0 ? (_results.Count * RowHeight) + 8 : 0) + (_empty.Visible ? 34 : 0);
        Size = new Vector2I(PopupWidth, height);
    }

    private void Move(int delta)
    {
        if (_results.Count == 0)
        {
            return;
        }

        var selected = _list.GetSelectedItems();
        var current = selected.Length > 0 ? selected[0] : -1;
        var next = Math.Clamp(current + delta, 0, _results.Count - 1);
        _list.Select(next);
        _list.EnsureCurrentIsVisible();
    }

    private void PickSelected()
    {
        var selected = _list.GetSelectedItems();
        if (_results.Count > 0)
        {
            Pick(selected.Length > 0 ? selected[0] : 0);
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

    private static ImageTexture Chip(Color color)
    {
        var image = Image.CreateEmpty(12, 40, false, Image.Format.Rgba8);
        image.Fill(color);
        return ImageTexture.CreateFromImage(image);
    }
}
