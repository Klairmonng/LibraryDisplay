using Godot;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Manager;

/// <summary>A screen in the Manager. Pages are plain controls; <see cref="Shown"/> runs each time one comes to the front.</summary>
public abstract partial class ManagerPage : MarginContainer
{
    protected ManagerPage(ManagerRoot root)
    {
        Root = root;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
        {
            AddThemeConstantOverride(side, 28);
        }
    }

    protected ManagerRoot Root { get; }

    protected ManagerContext Context => Root.Context;

    public virtual void Shown()
    {
    }

    /// <summary>"← Back" for pages pushed on top of another.</summary>
    protected Button BackButton() => Ui.Button("←  Back", Root.Back);
}

/// <summary>
/// The Manager window (spec §4): a sidebar (Add a book · Library · Import CSV · Genres · Settings) and a page area. The add flow
/// (search → format &amp; cover → confirm) is a small stack with Back; picking a sidebar section clears it.
/// A short message strip at the bottom confirms saves and reports problems.
/// </summary>
public partial class ManagerRoot : Control
{
    private readonly Stack<ManagerPage> _stack = new();
    private readonly Dictionary<ManagerSection, Button> _nav = [];
    private ILogger _log = null!;
    private MarginContainer _host = null!;
    private Label _toast = null!;
    private PanelContainer _toastPanel = null!;
    private double _toastLeft;
    private SearchPage? _search;

    public ManagerContext Context { get; private set; } = null!;
    public ManagerSection Section { get; private set; }
    public ManagerPage? Current => _stack.Count > 0 ? _stack.Peek() : null;
    public string LastToast { get; private set; } = string.Empty;

    public SearchPage Search => _search ??= new SearchPage(this);

    public void Setup(bool offline, ManagerSection startSection = ManagerSection.Add)
    {
        _log = AppServices.Logger<ManagerRoot>();
        var fonts = new FontLibrary();
        Context = new ManagerContext(fonts, offline);
        Name = "ManagerRoot";
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = ManagerTheme.Build(fonts, Context.Settings.ResolveMood().Accent.ToColor());
        GetWindow().Theme = Theme; // dialogs and popups are native windows: give them the theme too
        RenderingServer.SetDefaultClearColor(ManagerTheme.Background);

        var background = new ColorRect { Color = ManagerTheme.Background, MouseFilter = MouseFilterEnum.Ignore };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        var layout = new HBoxContainer();
        layout.AddThemeConstantOverride("separation", 0);
        layout.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(layout);
        layout.AddChild(BuildSidebar());

        var main = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        main.AddThemeConstantOverride("separation", 0);
        layout.AddChild(main);
        _host = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        main.AddChild(_host);

        _toastPanel = new PanelContainer { Visible = false, ThemeTypeVariation = "Card" };
        _toast = Ui.Label(string.Empty, wrap: true);
        _toastPanel.AddChild(_toast);
        var toastMargin = new MarginContainer();
        foreach (var side in new[] { "margin_left", "margin_right", "margin_bottom" })
        {
            toastMargin.AddThemeConstantOverride(side, 20);
        }

        toastMargin.AddChild(_toastPanel);
        main.AddChild(toastMargin);

        GetWindow().FilesDropped += OnFilesDropped;
        ShowSection(startSection);
    }

    public override void _Process(double delta)
    {
        if (_toastLeft > 0)
        {
            _toastLeft -= delta;
            if (_toastLeft <= 0)
            {
                _toastPanel.Visible = false;
            }
        }
    }

    public override void _ExitTree()
    {
        foreach (var page in _stack)
        {
            if (page is ImportCsvPage import)
            {
                import.CancelEnrichment(waitBriefly: true);
            }
        }

        FreeDetachedPages();
        Context?.Dispose();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape } && _stack.Count > 1)
        {
            Back();
            GetViewport().SetInputAsHandled();
        }
    }

    public void ShowSection(ManagerSection section)
    {
        Section = section;
        foreach (var (key, button) in _nav)
        {
            button.ButtonPressed = key == section;
        }

        ManagerPage page = section switch
        {
            ManagerSection.Add => Search,
            ManagerSection.Library => new LibraryListPage(this),
            ManagerSection.Import => new ImportCsvPage(this),
            ManagerSection.Genres => new GenresPage(this),
            _ => new SettingsPage(this),
        };
        while (_stack.Count > 0)
        {
            Detach(_stack.Pop());
        }

        Push(page);
    }

    /// <summary>Shows <paramref name="page"/> on top; Back returns to the page below.</summary>
    public void Push(ManagerPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (Current is { } below)
        {
            _host.RemoveChild(below);
        }

        _stack.Push(page);
        _host.AddChild(page);
        page.Shown();
    }

    public void Back()
    {
        if (_stack.Count <= 1)
        {
            return;
        }

        Detach(_stack.Pop());
        var page = _stack.Peek();
        _host.AddChild(page);
        page.Shown();
    }

    /// <summary>Back to the first page of the current section (after a save).</summary>
    public void BackToStart()
    {
        while (_stack.Count > 1)
        {
            Detach(_stack.Pop());
        }

        var page = _stack.Peek();
        if (page.GetParent() is null)
        {
            _host.AddChild(page);
        }

        page.Shown();
    }

    /// <summary>A message at the bottom for a few seconds.</summary>
    public void Toast(string message, bool problem = false)
    {
        LastToast = message;
        _toast.Text = message;
        _toast.ThemeTypeVariation = problem ? "Warning" : string.Empty;
        _toastPanel.Visible = true;
        _toastLeft = problem ? 8 : 4;
        _log.LogInformation("Toast: {Message}", message);
    }

    private void Detach(ManagerPage page)
    {
        if (page is ImportCsvPage import)
        {
            import.CancelEnrichment();
        }

        if (page.GetParent() == _host)
        {
            _host.RemoveChild(page);
        }

        if (page != _search)
        {
            page.QueueFree();
        }
    }

    /// <summary>
    /// Pages under the top of the stack, and the search page kept across sections, are out of the tree, so it does not
    /// free them; Godot reports them as leaked at exit otherwise.
    /// </summary>
    private void FreeDetachedPages()
    {
        var pages = new HashSet<ManagerPage>(_stack);
        if (_search is not null)
        {
            pages.Add(_search);
        }

        foreach (var page in pages.Where(page => page.GetParent() is null))
        {
            page.Free();
        }
    }

    private Control BuildSidebar()
    {
        var sidebar = new PanelContainer { ThemeTypeVariation = "Sidebar", CustomMinimumSize = new Vector2(230, 0) };
        var column = Ui.Column(6);
        sidebar.AddChild(column);

        var title = Ui.Label("Library", "Heading");
        var subtitle = Ui.Label("Manager", "Muted");
        column.AddChild(title);
        column.AddChild(subtitle);
        column.AddChild(Ui.Spacer(18));

        var group = new ButtonGroup();
        foreach (var (section, text) in new[]
                 {
                     (ManagerSection.Add, "＋  Add a book"),
                     (ManagerSection.Library, "▤  Library"),
                     (ManagerSection.Import, "↓  Import CSV"),
                     (ManagerSection.Genres, "◫  Genres"),
                     (ManagerSection.Settings, "⚙  Settings"),
                 })
        {
            var button = Ui.Button(text, () => ShowSection(section), "NavButton");
            button.ToggleMode = true;
            button.ButtonGroup = group;
            button.Alignment = HorizontalAlignment.Left;
            button.Name = "Nav" + section;
            _nav[section] = button;
            column.AddChild(button);
        }

        column.AddChild(Ui.Spacer(0, expand: true));
        column.AddChild(Ui.Label("Changes appear on the Display right away.", "Muted", wrap: true));
        return sidebar;
    }

    private void OnFilesDropped(string[] files)
    {
        if (files.Length > 0 && Current is IFileDropTarget target)
        {
            target.FileDropped(files[0]);
        }
        else if (files.Length > 0)
        {
            Toast("Drop a cover image on a book's details page, or a CSV file on Import CSV.", problem: true);
        }
    }
}

/// <summary>A page that accepts a file dropped on the window (cover image or CSV file from Explorer).</summary>
public interface IFileDropTarget
{
    void FileDropped(string path);
}
