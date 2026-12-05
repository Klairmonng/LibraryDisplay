using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Step 3–4 (spec §4.1): which format do you own, then which cover is yours — editions of that format first
/// (normalised, §4.3), unknown-format editions after them, every cover of the work when none match. Kindle offers
/// the work's covers (e-book editions are rarely listed). A plain generated cover is always an option.
/// </summary>
public partial class FormatEditionPage : ManagerPage
{
    private static readonly Vector2 CoverSize = new(132, 198);
    private readonly ILogger _log = AppServices.Logger<FormatEditionPage>();
    private readonly WorkSummary _work;
    private readonly EditionInfo? _pinned;
    private readonly Dictionary<BookFormat, Button> _formatButtons = [];
    private readonly CancellationTokenSource _life = new();
    private Label _status = null!;
    private Label _notice = null!;
    private HFlowContainer _grid = null!;
    private Task? _loading;
    private IReadOnlyList<EditionInfo> _editions = [];
    private WorkDetails? _details;

    public FormatEditionPage(ManagerRoot root, WorkSummary work, EditionInfo? pinned)
        : base(root)
    {
        _work = work;
        _pinned = pinned;
        Name = "FormatEditionPage";
        var column = Ui.Column(12);
        AddChild(column);

        column.AddChild(Ui.Row(BackButton()));
        var heading = Ui.Label(work.Title, "Heading", wrap: true);
        column.AddChild(heading);
        var byline = work.Authors.Count > 0 ? string.Join(", ", work.Authors.Take(3)) : "Unknown author";
        if (work.FirstPublishYear is { } year)
        {
            byline += $"  ·  {year}";
        }

        column.AddChild(Ui.Label(byline, "Muted"));
        column.AddChild(Ui.Spacer(4));
        column.AddChild(Ui.Label("Which format do you own?", "Subheading"));

        var formats = Ui.Row();
        var group = new ButtonGroup();
        foreach (var format in BookFormats.All)
        {
            var button = Ui.Button(format.DisplayName(), () => ShowFormat(format));
            button.ToggleMode = true;
            button.ButtonGroup = group;
            button.CustomMinimumSize = new Vector2(150, 44);
            button.Name = "Format" + format;
            _formatButtons[format] = button;
            formats.AddChild(button);
        }

        column.AddChild(formats);
        _status = Ui.Label("Loading editions…", "Muted", wrap: true);
        column.AddChild(_status);
        _notice = Ui.Label(string.Empty, "Warning", wrap: true);
        _notice.Visible = false;
        column.AddChild(_notice);

        _grid = new HFlowContainer { Name = "Covers" };
        column.AddChild(Ui.Scroll(_grid));
    }

    public BookFormat? Format { get; private set; }

    public CoverChoices? Choices { get; private set; }

    public override void Shown()
    {
        _loading ??= LoadAsync();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete)
        {
            _life.Cancel();
        }
    }

    /// <summary>Waits for editions and work details (screenshot scenarios).</summary>
    public Task WhenLoaded() => _loading ?? Task.CompletedTask;

    /// <summary>Shows the covers for <paramref name="format"/> (after loading).</summary>
    public void ShowFormat(BookFormat format)
    {
        Format = format;
        _formatButtons[format].SetPressedNoSignal(true);
        if (_loading is { IsCompleted: false })
        {
            return; // shown when loading finishes
        }

        Choices = CoverChoices.For(_editions, format, _pinned, CoverPreference.For(_work));
        foreach (var child in _grid.GetChildren())
        {
            child.QueueFree();
        }

        _status.Text = Choices.Items.Count switch
        {
            0 => "No covers found for this book — it will get a plain cover in its spine colour (you can add an image on the next page).",
            _ => "Pick the cover that matches your copy:",
        };
        _notice.Visible = Choices.ShowingAllCovers;
        _notice.Text = $"No {format.DisplayName().ToLowerInvariant()} edition has a cover, so here are all covers of this book.";
        if (format == BookFormat.Ebook)
        {
            _notice.Visible = true;
            _notice.Text = "E-book editions are rarely listed: pick the cover your Kindle shows (usually the same as the print one).";
        }

        foreach (var choice in Choices.Items)
        {
            _grid.AddChild(CoverCard(choice));
        }

        _grid.AddChild(PlainCard());
    }

    /// <summary>Continues to the confirm page with this cover (screenshot scenarios call it too).</summary>
    public void Pick(CoverChoice? choice)
    {
        if (Format is not { } format)
        {
            return;
        }

        var genres = Context.Genres;
        BookDraft draft;
        if (choice is not null)
        {
            draft = BookDraftFactory.FromEdition(choice.Edition, format, genres, _work, _details);
        }
        else
        {
            var best = _pinned ?? FormatNormalizer.ForFormat(_editions, e => e.PhysicalFormat, format).FirstOrDefault();
            draft = (best is null
                ? BookDraftFactory.FromWork(_work, format, genres, _details)
                : BookDraftFactory.FromEdition(best, format, genres, _work, _details)) with { CoverUrl = null };
        }

        _log.LogInformation("Picked {Format} with {Cover}", format, choice is null ? "plain cover" : "catalogue cover");
        Root.Push(ConfirmPage.ForNew(Root, draft));
    }

    private async Task LoadAsync()
    {
        var token = _life.Token;
        try
        {
            if (_pinned is { WorkRef: null })
            {
                _editions = [_pinned]; // an ISBN hit without a work: that edition is all there is
                _details = new WorkDetails(_pinned.Description, _pinned.Subjects);
            }
            else
            {
                var provider = Context.Catalogue.ProviderFor(_work.Source);
                var editionsTask = provider.GetEditionsAsync(_work.WorkRef, token);
                var detailsTask = provider.GetWorkDetailsAsync(_work.WorkRef, token);
                var editions = await editionsTask;
                var details = await detailsTask;
                _editions = editions.IsOk ? editions.Value! : _pinned is null ? [] : [_pinned];
                _details = details.IsOk ? details.Value : null;
                if (!editions.IsOk)
                {
                    _notice.Visible = true;
                    _notice.Text = MetadataAggregator.MessageFor(_work.Source, editions.Status);
                }
            }

            _log.LogInformation("Editions loaded: {Count}, details={Details}", _editions.Count, _details is not null);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        var preselect = Format ?? _pinned?.Format;
        if (preselect is { } format)
        {
            ShowFormat(format);
        }
        else
        {
            _status.Text = "Pick a format to see its covers.";
        }
    }

    private Button CoverCard(CoverChoice choice)
    {
        var card = new Button { ThemeTypeVariation = "CardButton", Name = "Cover", TooltipText = choice.Caption };
        card.CustomMinimumSize = new Vector2(CoverSize.X + 20, CoverSize.Y + 66);
        card.Pressed += () => Pick(choice);
        var column = Ui.Column(4);
        column.SetAnchorsPreset(LayoutPreset.FullRect);
        column.OffsetLeft = 10;
        column.OffsetTop = 10;
        column.OffsetRight = -10;
        column.OffsetBottom = -6;
        var frame = new ColorRect { Color = ManagerTheme.Field, CustomMinimumSize = CoverSize };
        var image = Ui.CoverRect(CoverSize);
        image.SetAnchorsPreset(LayoutPreset.FullRect);
        frame.AddChild(image);
        column.AddChild(frame);
        var caption = Ui.Label(choice.Caption, choice.FormatMatches ? null : "Muted");
        caption.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        caption.MaxLinesVisible = 2;
        caption.CustomMinimumSize = new Vector2(CoverSize.X, 0);
        caption.AddThemeFontSizeOverride("font_size", 14);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(caption);
        card.AddChild(column);
        Ui.PassMouseThrough(card);
        _ = LoadCoverAsync(image, choice.ThumbUrl);
        return card;
    }

    private Button PlainCard()
    {
        var card = new Button { ThemeTypeVariation = "CardButton", Name = "PlainCover" };
        card.CustomMinimumSize = new Vector2(CoverSize.X + 20, CoverSize.Y + 66);
        card.Pressed += () => Pick(null);
        var column = Ui.Column(4);
        column.SetAnchorsPreset(LayoutPreset.FullRect);
        column.OffsetLeft = 10;
        column.OffsetTop = 10;
        column.OffsetRight = -10;
        column.OffsetBottom = -6;
        var plain = new ColorRect { Color = BookDraftRules.FallbackSpineColor(_work.Title).ToColor(), CustomMinimumSize = CoverSize };
        var title = Ui.Label(_work.Title, wrap: true);
        title.SetAnchorsPreset(LayoutPreset.FullRect);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.VerticalAlignment = VerticalAlignment.Center;
        title.AddThemeFontOverride("font", Context.Fonts.SerifBold);
        plain.AddChild(title);
        column.AddChild(plain);
        var caption = Ui.Label("Plain cover", "Muted");
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.AddThemeFontSizeOverride("font_size", 14);
        column.AddChild(caption);
        card.AddChild(column);
        Ui.PassMouseThrough(card);
        return card;
    }

    private async Task LoadCoverAsync(TextureRect target, string? url)
    {
        try
        {
            var texture = await Context.Thumbnails.LoadAsync(url, _life.Token);
            if (IsInstanceValid(target))
            {
                target.Texture = texture;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
