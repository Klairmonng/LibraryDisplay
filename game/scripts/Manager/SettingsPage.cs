using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Layout;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Game.Desktop;
using LibraryDisplay.Game.Scene;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Settings (spec §4.5, §3.9, §6): Manager size, Google Books key, mood and background, decorations, spine text,
/// monitor and mode, search hotkey, startup and battery. Every change is saved at once and sent to the running Display.
/// </summary>
public partial class SettingsPage : ManagerPage
{
    private const int AutoMonitor = 1000; // not -1: Godot treats id -1 as "assign one"
    private const int AutoScale = 0; // the other sizes use their percent as id
    private readonly IReadOnlyList<MonitorInfo> _monitors;
    private readonly List<(DecorationCategories Category, CheckBox CheckBox)> _decorationCategories = [];
    private OptionButton _managerSize = null!;
    private LineEdit _key = null!;
    private Label _keyState = null!;
    private OptionButton _mood = null!;
    private ColorPickerButton _custom = null!;
    private Control _customRow = null!;
    private OptionButton _background = null!;
    private HSlider _opacity = null!;
    private Label _opacityValue = null!;
    private CheckBox _decorations = null!;
    private OptionButton _spineDirection = null!;
    private OptionButton _bookcaseStyle = null!;
    private OptionButton _alignment = null!;
    private OptionButton _fillMode = null!;
    private OptionButton _sortOrder = null!;
    private OptionButton _sortDirection = null!;
    private OptionButton _monitor = null!;
    private OptionButton _mode = null!;
    private LineEdit _hotkey = null!;
    private CheckBox _startup = null!;
    private CheckBox _battery = null!;
    private bool _loading;

    public SettingsPage(ManagerRoot root)
        : base(root)
    {
        Name = "SettingsPage";
        _monitors = MonitorList.All();
        var column = Ui.Column(18);
        column.AddChild(Ui.Label("Settings", "Heading"));
        column.AddChild(Ui.Label("Changes are saved straight away.", "Muted"));
        column.AddChild(SizeSection());
        column.AddChild(GoogleSection());
        column.AddChild(LookSection());
        column.AddChild(ShelvesSection());
        column.AddChild(DesktopSection());
        AddChild(Ui.Scroll(column));
    }

    public override void Shown() => Load(Context.Settings);

    private PanelContainer SizeSection()
    {
        var panel = new PanelContainer();
        var column = Ui.Column(10);
        panel.AddChild(column);
        column.AddChild(Ui.Label("Manager", "Subheading"));
        var form = Ui.Form();
        column.AddChild(form);
        var windows = ManagerScale.Resolve(null, MonitorList.SystemDpi());
        _managerSize = Ui.Options(
            new[] { ($"Automatic — like Windows ({windows} %)", AutoScale) }
                .Concat(ManagerScale.Choices.Select(percent => ($"{percent} %", percent))),
            AutoScale);
        _managerSize.ItemSelected += _ => Changed();
        Ui.AddField(form, "Text and button size", _managerSize);
        return panel;
    }

    private PanelContainer GoogleSection()
    {
        var panel = new PanelContainer();
        var column = Ui.Column(10);
        panel.AddChild(column);
        column.AddChild(Ui.Label("Google Books", "Subheading"));
        column.AddChild(Ui.Label(
            "Optional. Google Books knows many more Bulgarian and recent books than Open Library. It needs your own free API key: "
            + "Google Cloud Console → APIs & Services → enable “Books API” → Credentials → Create API key. The key is stored encrypted for your Windows account only.",
            "Muted", wrap: true));
        _key = Ui.Expand(new LineEdit { Secret = true, PlaceholderText = "Paste your API key", Name = "GoogleKey" });
        _key.TextSubmitted += _ => SaveKey();
        column.AddChild(Ui.Row(_key, Ui.Button("Save key", SaveKey, "PrimaryButton"), Ui.Button("Remove", RemoveKey)));
        _keyState = Ui.Label(string.Empty, "Muted");
        column.AddChild(_keyState);
        return panel;
    }

    private PanelContainer LookSection()
    {
        var panel = new PanelContainer();
        var column = Ui.Column(10);
        panel.AddChild(column);
        column.AddChild(Ui.Label("Look", "Subheading"));
        var form = Ui.Form();
        column.AddChild(form);

        _mood = Ui.Options(Moods.Presets.Select(m => (m.Name, (int)m.Id)).Append(("Custom colour", (int)MoodId.Custom)), (int)Moods.DefaultId);
        _mood.ItemSelected += _ => Changed();
        Ui.AddField(form, "Mood", _mood);

        _custom = new ColorPickerButton { EditAlpha = false, CustomMinimumSize = new Vector2(90, 38) };
        _custom.PopupClosed += Changed;
        _customRow = Ui.Row(_custom, Ui.Label("Used by the “Custom colour” mood; the accent is derived from it.", "Muted"));
        Ui.AddField(form, "Custom colour", _customRow);

        _background = Ui.Options([("Solid colour", (int)BackgroundStyle.Solid), ("See-through", (int)BackgroundStyle.SeeThrough)], 0);
        _background.ItemSelected += _ => Changed();
        Ui.AddField(form, "Background", _background);
        _opacity = new HSlider
        {
            MinValue = BackgroundSetting.MinOpacity,
            MaxValue = BackgroundSetting.MaxOpacity,
            Step = 5,
            CustomMinimumSize = new Vector2(260, 24),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _opacity.DragEnded += _ => Changed();
        _opacity.ValueChanged += v => _opacityValue.Text = $"{v:0} % tint";
        _opacityValue = Ui.Label(string.Empty, "Muted");
        Ui.AddField(form, "Tint strength", Ui.Row(_opacity, _opacityValue));

        _decorations = new CheckBox { Text = "Plants, candles, bookends and little figures in empty shelf space" };
        _decorations.Toggled += _ => Changed();
        var categoriesFlow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        categoriesFlow.AddThemeConstantOverride("v_separation", 4);
        foreach (var (category, label) in new[]
                 {
                     (DecorationCategories.Bookends, "Bookends"),
                     (DecorationCategories.Plants, "Plants"),
                     (DecorationCategories.Lights, "Lights & candles"),
                     (DecorationCategories.Ornaments, "Ornaments"),
                     (DecorationCategories.BrickFigures, "Brick figures"),
                 })
        {
            var checkBox = new CheckBox { Text = label };
            checkBox.Toggled += _ => Changed();
            _decorationCategories.Add((category, checkBox));
            categoriesFlow.AddChild(checkBox);
        }

        var categoriesIndent = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        categoriesIndent.AddThemeConstantOverride("margin_left", 24);
        categoriesIndent.AddChild(categoriesFlow);
        Ui.AddField(form, "Decorations", Ui.Column(6, _decorations, categoriesIndent));

        _spineDirection = Ui.Options([("Top to bottom (English style)", (int)SpineTextDirection.TopToBottom), ("Bottom to top (Bulgarian style)", (int)SpineTextDirection.BottomToTop)], 0);
        _spineDirection.ItemSelected += _ => Changed();
        Ui.AddField(form, "Spine text", _spineDirection);
        return panel;
    }

    private PanelContainer ShelvesSection()
    {
        var panel = new PanelContainer();
        var column = Ui.Column(10);
        panel.AddChild(column);
        column.AddChild(Ui.Label("Shelves & Bookcases", "Subheading"));
        var form = Ui.Form();
        column.AddChild(form);

        _bookcaseStyle = Ui.Options(
            new[] { (BookcaseStyle.Auto.DisplayName(), (int)BookcaseStyle.Auto) }
                .Concat(BookcaseStyles.Concrete.Select(style => (style.DisplayName(), (int)style))),
            (int)BookcaseStyle.Auto);
        _bookcaseStyle.ItemSelected += _ => Changed();
        Ui.AddField(form, "Bookcase style", _bookcaseStyle);

        _alignment = Ui.Options(
            [
                ("Alternating (left / right)", (int)ShelfAlignment.Alternating),
                ("Left", (int)ShelfAlignment.Left),
                ("Right", (int)ShelfAlignment.Right),
                ("Centred", (int)ShelfAlignment.Center),
            ],
            (int)ShelfAlignment.Alternating);
        _alignment.ItemSelected += _ => Changed();
        Ui.AddField(form, "Row alignment", _alignment);

        _fillMode = Ui.Options(
            [
                ("Spread evenly across shelves", (int)ShelfFillMode.Spread),
                ("Fill from top shelf", (int)ShelfFillMode.TopDown),
            ],
            (int)ShelfFillMode.Spread);
        _fillMode.ItemSelected += _ => Changed();
        Ui.AddField(form, "Shelf fill", _fillMode);

        _sortOrder = Ui.Options(
            [
                ("Spine colour (rainbow)", (int)ShelfSortOrder.Rainbow),
                ("Author", (int)ShelfSortOrder.Author),
                ("Title", (int)ShelfSortOrder.Title),
                ("Height", (int)ShelfSortOrder.Height),
            ],
            (int)ShelfSortOrder.Rainbow);
        _sortOrder.ItemSelected += _ => Changed();
        Ui.AddField(form, "Book order", _sortOrder);

        _sortDirection = Ui.Options(
            [
                ("Ascending (A–Z / left to right)", (int)SortDirection.Ascending),
                ("Descending (Z–A / right to left)", (int)SortDirection.Descending),
            ],
            (int)SortDirection.Ascending);
        _sortDirection.ItemSelected += _ => Changed();
        Ui.AddField(form, "Order direction", _sortDirection);
        return panel;
    }

    private PanelContainer DesktopSection()
    {
        var panel = new PanelContainer();
        var column = Ui.Column(10);
        panel.AddChild(column);
        column.AddChild(Ui.Label("Desktop", "Subheading"));
        var form = Ui.Form();
        column.AddChild(form);

        _monitor = Ui.Options(
            new[] { ("Automatic — the first monitor that is not the main one", AutoMonitor) }
                .Concat(_monitors.Select((m, i) => (m.Label, i))),
            AutoMonitor);
        _monitor.ItemSelected += _ => Changed();
        Ui.AddField(form, "Monitor", _monitor);

        _mode = Ui.Options([("Wallpaper — behind the desktop icons", (int)DisplayMode.Wallpaper), ("Window — a normal full-screen window", (int)DisplayMode.Window)], 0);
        _mode.ItemSelected += _ => Changed();
        Ui.AddField(form, "Show as", _mode);

        _hotkey = new LineEdit { PlaceholderText = AppSettings.DefaultSearchHotkey, CustomMinimumSize = new Vector2(200, 0) };
        _hotkey.TextSubmitted += _ => Changed();
        _hotkey.FocusExited += Changed;
        Ui.AddField(form, "Find-a-book key", Ui.Row(_hotkey, Ui.Label("e.g. Ctrl+Alt+F", "Muted")));

        _startup = new CheckBox { Text = "Start Library Display with Windows" };
        _startup.Toggled += _ => Changed();
        Ui.AddField(form, "Startup", _startup);
        _battery = new CheckBox { Text = "Pause the Display while the PC runs on battery" };
        _battery.Toggled += _ => Changed();
        Ui.AddField(form, "Battery", _battery);
        column.AddChild(Ui.Label(
            "Monitor, Show as and the find-a-book key apply at once.",
            "Muted", wrap: true));
        return panel;
    }

    private void Load(AppSettings settings)
    {
        _loading = true;
        _managerSize.Select(_managerSize.GetItemIndex(settings.ManagerScalePercent ?? AutoScale));
        _keyState.Text = Context.HasGoogleKey ? "A key is saved — Google Books is searched too." : "No key — searching Open Library only.";
        _mood.Select(_mood.GetItemIndex((int)settings.Mood));
        _custom.Color = settings.CustomColor.ToColor();
        _custom.Disabled = settings.Mood != MoodId.Custom;
        var background = settings.BackgroundFor(settings.Mood);
        _background.Select(_background.GetItemIndex((int)background.Style));
        _opacity.Value = background.OpacityPercent;
        _opacity.Editable = background.Style == BackgroundStyle.SeeThrough;
        _opacityValue.Text = $"{background.OpacityPercent} % tint";
        _decorations.ButtonPressed = settings.ShowDecorations;
        foreach (var (category, checkBox) in _decorationCategories)
        {
            checkBox.ButtonPressed = (settings.DecorationCategories & category) != 0;
            checkBox.Disabled = !settings.ShowDecorations;
        }

        _spineDirection.Select(_spineDirection.GetItemIndex((int)settings.SpineTextDirection));
        _bookcaseStyle.Select(Math.Max(0, _bookcaseStyle.GetItemIndex((int)settings.GlobalBookcaseStyle)));
        _alignment.Select(Math.Max(0, _alignment.GetItemIndex((int)settings.ShelfAlignment)));
        _fillMode.Select(Math.Max(0, _fillMode.GetItemIndex((int)settings.ShelfFillMode)));
        _sortOrder.Select(Math.Max(0, _sortOrder.GetItemIndex((int)settings.ShelfSortOrder)));
        _sortDirection.Select(Math.Max(0, _sortDirection.GetItemIndex((int)settings.SortDirection)));
        var monitorIndex = settings.MonitorDevice is null ? AutoMonitor : _monitors.ToList().FindIndex(m => string.Equals(m.Device, settings.MonitorDevice, StringComparison.OrdinalIgnoreCase));
        _monitor.Select(Math.Max(0, _monitor.GetItemIndex(monitorIndex)));
        _mode.Select(_mode.GetItemIndex((int)settings.Mode));
        _hotkey.Text = settings.SearchHotkey;
        _startup.ButtonPressed = settings.StartWithWindows;
        _battery.ButtonPressed = settings.PauseOnBattery;
        _loading = false;
    }

    private void Changed()
    {
        if (_loading)
        {
            return;
        }

        var current = Context.Settings;
        var mood = (MoodId)_mood.GetSelectedId();
        var moodChanged = mood != current.Mood;
        var monitorId = _monitor.GetSelectedId();
        var size = _managerSize.GetSelectedId();
        var next = current with
        {
            Mood = mood,
            CustomColor = _custom.Color.ToRgb(),
            ShowDecorations = _decorations.ButtonPressed,
            DecorationCategories = SelectedDecorationCategories(),
            SpineTextDirection = (SpineTextDirection)_spineDirection.GetSelectedId(),
            GlobalBookcaseStyle = (BookcaseStyle)_bookcaseStyle.GetSelectedId(),
            ShelfAlignment = (ShelfAlignment)_alignment.GetSelectedId(),
            ShelfFillMode = (ShelfFillMode)_fillMode.GetSelectedId(),
            ShelfSortOrder = (ShelfSortOrder)_sortOrder.GetSelectedId(),
            SortDirection = (SortDirection)_sortDirection.GetSelectedId(),
            MonitorDevice = monitorId == AutoMonitor ? null : _monitors[monitorId].Device,
            MonitorIndex = monitorId == AutoMonitor ? null : monitorId,
            Mode = (DisplayMode)_mode.GetSelectedId(),
            SearchHotkey = string.IsNullOrWhiteSpace(_hotkey.Text) ? AppSettings.DefaultSearchHotkey : _hotkey.Text.Trim(),
            StartWithWindows = _startup.ButtonPressed,
            PauseOnBattery = _battery.ButtonPressed,
            ManagerScalePercent = size == AutoScale ? null : size,
        };

        // The background row edits the mood shown; switching mood shows that mood's own background.
        if (!moodChanged)
        {
            next = next.WithBackground(mood, new BackgroundSetting((BackgroundStyle)_background.GetSelectedId(), (int)_opacity.Value));
        }

        if (next == current)
        {
            return;
        }

        Context.SaveSettings(next);
        if (!Context.Offline) // screenshots draw at a fixed size
        {
            ManagerWindow.Rescale(GetWindow(), ManagerWindow.ScaleFor(Context.Settings));
        }

        Root.Toast("Settings saved.");
        Load(Context.Settings);
    }

    private DecorationCategories SelectedDecorationCategories()
    {
        var categories = DecorationCategories.None;
        foreach (var (category, checkBox) in _decorationCategories)
        {
            if (checkBox.ButtonPressed)
            {
                categories |= category;
            }
        }

        return categories;
    }

    private void SaveKey()
    {
        var key = _key.Text.Trim();
        if (key.Length == 0)
        {
            Root.Toast("Paste the key first.", problem: true);
            return;
        }

        if (key.Length < 20 || key.Any(char.IsWhiteSpace))
        {
            Root.Toast("That does not look like a Google API key (they are about 39 letters and digits).", problem: true);
            return;
        }

        Context.SaveGoogleKey(key);
        _key.Text = string.Empty;
        Root.Toast("Google Books key saved.");
        Load(Context.Settings);
    }

    private void RemoveKey()
    {
        Context.SaveGoogleKey(null);
        Root.Toast("Google Books key removed.");
        Load(Context.Settings);
    }
}
