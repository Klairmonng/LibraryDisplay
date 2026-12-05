using System.Globalization;
using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Game.App;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Step 1–2 of adding a book (spec §4.1): search the catalogue by title, author or ISBN (Cyrillic works), then pick
/// the work. An ISBN is looked up as that exact edition. Catalogue problems are shown in plain words with manual
/// entry one click away (spec §7).
/// </summary>
public partial class SearchPage : ManagerPage
{
    private static readonly Vector2 ThumbSize = new(60, 90);
    private readonly ILogger _log = AppServices.Logger<SearchPage>();
    private LineEdit _query = null!;
    private Label _status = null!;
    private VBoxContainer _issues = null!;
    private VBoxContainer _results = null!;
    private CancellationTokenSource? _searching;

    public SearchPage(ManagerRoot root)
        : base(root)
    {
        Name = "SearchPage";
        var column = Ui.Column(12);
        AddChild(column);

        column.AddChild(Ui.Label("Add a book", "Heading"));
        column.AddChild(Ui.Label("Search by title, author or ISBN — Bulgarian (Cyrillic) titles work too.", "Muted"));

        _query = Ui.Expand(new LineEdit
        {
            Name = "Query",
            PlaceholderText = "The Hobbit · Под игото · 978-954-…",
            ClearButtonEnabled = true,
            CustomMinimumSize = new Vector2(0, 46),
        });
        _query.AddThemeFontSizeOverride("font_size", 20);
        _query.TextSubmitted += text => { _ = RunSearchAsync(text); };
        var search = Ui.Button("Search", () => _ = RunSearchAsync(_query.Text), "PrimaryButton");
        search.CustomMinimumSize = new Vector2(120, 0);
        var manual = Ui.Button("Add by hand…", OpenManual);
        column.AddChild(Ui.Row(_query, search, manual));

        _status = Ui.Label(string.Empty, "Muted", wrap: true);
        column.AddChild(_status);
        _issues = Ui.Column(4);
        column.AddChild(_issues);

        _results = Ui.Column(8);
        _results.Name = "Results";
        column.AddChild(Ui.Scroll(_results));
    }

    public IReadOnlyList<WorkSummary> Works { get; private set; } = [];
    public EditionInfo? ExactEdition { get; private set; }

    public override void Shown() => Callable.From(() =>
    {
        if (_query.IsInsideTree())
        {
            _query.GrabFocus();
        }
    }).CallDeferred();

    public void OpenManual() => Root.Push(ConfirmPage.ForManual(Root));

    /// <summary>Runs a search and fills the list (also used by screenshot scenarios).</summary>
    public async Task RunSearchAsync(string text)
    {
        var query = text.Trim();
        _query.Text = query;
        if (query.Length == 0)
        {
            return;
        }

        _searching?.Cancel();
        _searching = new CancellationTokenSource();
        var token = _searching.Token;
        Clear();
        _status.Text = IsbnParser.TryParse(query, out _) ? "Looking up that ISBN…" : "Searching…";

        SearchOutcome outcome;
        try
        {
            outcome = await Context.Catalogue.SearchAsync(query, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        _log.LogInformation("Search ({Length} chars): status={Status} works={Works} exact={Exact} issues={Issues}",
            query.Length, outcome.Status, outcome.Works.Count, outcome.ExactEdition is not null, outcome.Issues.Count);
        ShowOutcome(query, outcome, token);
    }

    /// <summary>Opens the format &amp; cover step for a result.</summary>
    public void Open(WorkSummary work, EditionInfo? pinned = null) => Root.Push(new FormatEditionPage(Root, work, pinned));

    private void ShowOutcome(string query, SearchOutcome outcome, CancellationToken token)
    {
        foreach (var issue in outcome.Issues)
        {
            _issues.AddChild(Ui.Label(issue.Message, "Warning", wrap: true));
        }

        if (!Context.Catalogue.HasGoogle && Transliterator.ContainsCyrillic(query))
        {
            _issues.AddChild(Ui.Label(
                "Tip: Bulgarian books are often missing from Open Library. Add a free Google Books key in Settings for better results — or add the book by hand.",
                "Muted", wrap: true));
        }

        ExactEdition = outcome.ExactEdition;
        if (outcome.ExactEdition is { } edition)
        {
            Works = [WorkOf(edition)];
            _status.Text = "Found this edition:";
            AddRow(Works[0], edition, token);
            return;
        }

        Works = outcome.Works;
        if (outcome.Status != LookupStatus.Ok)
        {
            _status.Text = outcome.Issues.Count > 0 ? string.Empty : MetadataAggregator.MessageFor(BookSource.OpenLibrary, outcome.Status);
            _results.AddChild(ManualHint("Add it by hand instead…"));
            return;
        }

        if (Works.Count == 0)
        {
            _status.Text = IsbnParser.TryParse(query, out _)
                ? "No catalogue knows that ISBN. Check the digits, search by title, or add the book by hand."
                : "Nothing found. Check the spelling, try the author's name, or add the book by hand.";
            _results.AddChild(ManualHint("Add it by hand…"));
            return;
        }

        _status.Text = Works.Count == 1 ? "1 book found — pick yours:" : $"{Works.Count} books found — pick yours:";
        foreach (var work in Works)
        {
            AddRow(work, null, token);
        }

        _results.AddChild(ManualHint("Not in the list? Add it by hand…"));
    }

    private void AddRow(WorkSummary work, EditionInfo? edition, CancellationToken token)
    {
        var button = new Button { ThemeTypeVariation = "CardButton", CustomMinimumSize = new Vector2(0, ThumbSize.Y + 18), Name = "Result" };
        button.Pressed += () => Open(work, edition);
        var row = Ui.Row();
        row.SetAnchorsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = 10;
        row.OffsetTop = 8;
        row.OffsetRight = -10;
        row.OffsetBottom = -8;
        var thumb = Ui.CoverRect(ThumbSize);
        var placeholder = new ColorRect { Color = ManagerTheme.Field, CustomMinimumSize = ThumbSize };
        var cover = new Control { CustomMinimumSize = ThumbSize };
        cover.AddChild(placeholder);
        cover.AddChild(thumb);
        row.AddChild(cover);

        var text = Ui.Column(2);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var title = Ui.Label(work.Title, "Subheading");
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        title.ClipText = true;
        text.AddChild(title);
        if (!string.IsNullOrWhiteSpace(work.Subtitle))
        {
            text.AddChild(Ui.Label(work.Subtitle, "Muted"));
        }

        text.AddChild(Ui.Label(work.Authors.Count > 0 ? string.Join(", ", work.Authors.Take(3)) : "Unknown author"));
        text.AddChild(Ui.Label(Details(work, edition), "Muted"));
        row.AddChild(text);
        button.AddChild(row);
        Ui.PassMouseThrough(button);
        _results.AddChild(button);

        _ = LoadThumbAsync(thumb, edition?.CoverThumbUrl ?? work.CoverThumbUrl ?? work.CoverUrl, token);
    }

    private async Task LoadThumbAsync(TextureRect target, string? url, CancellationToken token)
    {
        try
        {
            var texture = await Context.Thumbnails.LoadAsync(url, token);
            if (!token.IsCancellationRequested && IsInstanceValid(target))
            {
                target.Texture = texture;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private Button ManualHint(string text)
    {
        var button = Ui.Button(text, OpenManual);
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        return button;
    }

    private void Clear()
    {
        Works = [];
        ExactEdition = null;
        foreach (var child in _results.GetChildren().Concat(_issues.GetChildren()))
        {
            child.QueueFree();
        }
    }

    private static string Details(WorkSummary work, EditionInfo? edition)
    {
        var parts = new List<string>();
        if (edition is not null)
        {
            parts.Add("ISBN " + (edition.Isbn13 ?? edition.Isbn10));
            parts.Add(edition.Format?.DisplayName() ?? "format unknown");
            if (edition.Publisher is { } publisher)
            {
                parts.Add(publisher);
            }
        }
        else if (work.FirstPublishYear is { } year)
        {
            parts.Add(year.ToString(CultureInfo.InvariantCulture));
        }

        if (work.Languages.Count > 0)
        {
            parts.Add(string.Join(", ", work.Languages.Take(4)));
        }

        if (work.EditionCount > 1)
        {
            parts.Add($"{work.EditionCount} editions");
        }

        parts.Add(work.Source == BookSource.GoogleBooks ? "Google Books" : "Open Library");
        return string.Join("  ·  ", parts);
    }

    private static WorkSummary WorkOf(EditionInfo edition) => new()
    {
        Source = edition.Source,
        WorkRef = edition.WorkRef ?? edition.EditionRef,
        Title = edition.Title,
        Subtitle = edition.Subtitle,
        Authors = edition.Authors,
        Languages = edition.Language is null ? [] : [edition.Language],
        CoverUrl = edition.CoverUrl,
        CoverThumbUrl = edition.CoverThumbUrl,
        EditionCount = 1,
        Isbn13s = edition.Isbn13 is null ? [] : [edition.Isbn13],
    };
}
