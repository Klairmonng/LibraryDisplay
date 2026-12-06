using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Manager;

public enum ConfirmMode
{
    /// <summary>From the catalogue (spec §4.1 step 5).</summary>
    New,

    /// <summary>Manual entry (spec §4.2): any script, cover from a file, a drop or a URL.</summary>
    Manual,

    /// <summary>Editing a stored book (spec §4.5), incl. changing or removing its cover.</summary>
    Edit,
}

/// <summary>
/// The book form: every field editable and auto-filled (genre suggestion, spine colour from the cover, shortened
/// summary). Owner edits to the summary or spine colour are remembered and never overwritten (spec §4.4).
/// Save checks for duplicates (same ISBN-13 + format), stores the book and cover, and tells the Display.
/// </summary>
public partial class ConfirmPage : ManagerPage, IFileDropTarget
{
    private static readonly Vector2 CoverSize = new(240, 360);
    private readonly ILogger _log = AppServices.Logger<ConfirmPage>();
    private readonly ConfirmMode _mode;
    private readonly Book? _existing;
    private readonly IReadOnlyList<Genre> _genres;
    private BookDraft _draft;

    private LineEdit _title = null!;
    private LineEdit _subtitle = null!;
    private LineEdit _authors = null!;
    private LineEdit _language = null!;
    private LineEdit _isbn = null!;
    private LineEdit _pages = null!;
    private OptionButton _format = null!;
    private OptionButton _genre = null!;
    private OptionButton _readingStatus = null!;
    private ColorPickerButton _color = null!;
    private TextEdit _summary = null!;
    private Button _resetSummary = null!;
    private Label _errors = null!;
    private Button _save = null!;

    private TextureRect _coverImage = null!;
    private ColorRect _plainCover = null!;
    private Label _plainTitle = null!;
    private Label _coverStatus = null!;
    private LineEdit _coverUrl = null!;
    private Image? _existingCoverImage;
    private ImportedCover? _newCover;
    private bool _removeCover;
    private bool _spineManual;
    private bool _summaryManual;
    private bool _quiet;
    private Task _coverTask = Task.CompletedTask;
    private FileDialog? _fileDialog;

    private ConfirmPage(ManagerRoot root, ConfirmMode mode, BookDraft draft, Book? existing)
        : base(root)
    {
        _mode = mode;
        _draft = draft;
        _existing = existing;
        _genres = Context.Genres;
        _spineManual = draft.SpineColorManual;
        _summaryManual = draft.SummaryManual;
        Name = "ConfirmPage";
        Build();
        Fill(draft);
        if (existing is not null)
        {
            LoadExistingCover(existing);
        }
        else if (draft.CoverUrl is { } url)
        {
            _coverTask = ImportFromUrlAsync(url, fromCatalogue: true);
        }

        RefreshPlainCover();
    }

    public ConfirmMode Mode => _mode;

    /// <summary>The page after a catalogue pick.</summary>
    public static ConfirmPage ForNew(ManagerRoot root, BookDraft draft) => new(root, ConfirmMode.New, draft, null);

    /// <summary>Manual entry, optionally pre-filled (screenshot scenarios).</summary>
    public static ConfirmPage ForManual(ManagerRoot root, BookDraft? draft = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new(root, ConfirmMode.Manual, draft ?? BookDraftFactory.Manual(root.Context.Genres), null);
    }

    public static ConfirmPage ForEdit(ManagerRoot root, Book book)
    {
        ArgumentNullException.ThrowIfNull(book);
        return new(root, ConfirmMode.Edit, BookDraftFactory.FromBook(book), book);
    }

    /// <summary>Completes when a cover being downloaded or decoded is ready (or failed).</summary>
    public Task WhenCoverReady() => _coverTask;

    public bool HasNewCover => _newCover is not null;

    public override void Shown() => Callable.From(() =>
    {
        if (_title.IsInsideTree())
        {
            _title.GrabFocus();
        }
    }).CallDeferred();

    public void FileDropped(string path) => _coverTask = ImportFromFileAsync(path);

    /// <summary>Writes the draft into the fields.</summary>
    public void Fill(BookDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        _quiet = true;
        _draft = draft;
        _title.Text = draft.Title;
        _subtitle.Text = draft.Subtitle ?? string.Empty;
        _authors.Text = draft.Authors;
        _language.Text = draft.Language ?? string.Empty;
        _isbn.Text = draft.Isbn ?? string.Empty;
        _pages.Text = draft.PageCount?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        _format.Select(_format.GetItemIndex((int)draft.Format));
        _genre.Select(Math.Max(0, _genre.GetItemIndex(IndexOfGenre(draft.GenreId))));
        _readingStatus.Select(Math.Max(0, _readingStatus.GetItemIndex((int)draft.ReadingStatus)));
        _summary.Text = draft.Summary;
        _spineManual = draft.SpineColorManual;
        _summaryManual = draft.SummaryManual;
        _color.Color = (draft.SpineColorManual || _mode == ConfirmMode.Edit ? draft.SpineColor : AutoColor()).ToColor();
        _resetSummary.Visible = !string.IsNullOrWhiteSpace(draft.DescriptionRaw);
        _quiet = false;
        RefreshPlainCover();
    }

    /// <summary>Saves (asks first when the book is already in the library).</summary>
    public async void Save()
    {
        try
        {
            if (!_coverTask.IsCompleted)
            {
                _errors.Text = "Waiting for the cover…";
                await _coverTask;
            }

            var draft = ReadDraft(out var problems);
            problems.AddRange(draft.Validate());
            _errors.Text = string.Join("\n", problems);
            if (problems.Count > 0)
            {
                return;
            }

            var duplicate = Context.Editor.FindDuplicates(draft, _existing?.Id).FirstOrDefault();
            if (duplicate is not null)
            {
                Ui.Confirm(this, "Already in your library",
                    $"You already have “{duplicate.Title}” as {duplicate.Format.DisplayName().ToLowerInvariant()} with this ISBN. Add it anyway?",
                    _mode == ConfirmMode.Edit ? "Save anyway" : "Add anyway",
                    () => Store(draft));
                return;
            }

            Store(draft);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Saving failed");
            _errors.Text = "Saving failed — details are in the log. Nothing was lost; try again.";
        }
    }

    private void Store(BookDraft draft)
    {
        try
        {
            var genreName = _genres.FirstOrDefault(g => g.Id == draft.GenreId)?.Name ?? "Other";
            if (_mode == ConfirmMode.Edit && _existing is not null)
            {
                var cover = _newCover is not null ? new CoverUpdate(_newCover.Jpeg) : _removeCover ? CoverUpdate.Remove : null;
                var book = Context.Editor.Update(_existing.Id, draft, cover);
                Context.Notify(new LibraryChangedMessage(book.Id, LibraryChange.Updated));
                Root.Toast($"Saved “{book.Title}”.");
                Root.Back();
            }
            else
            {
                var book = Context.Editor.Add(draft, _newCover?.Jpeg);
                Context.Notify(new LibraryChangedMessage(book.Id, LibraryChange.Added));
                Root.Toast($"Added “{book.Title}” to {genreName}. It slides onto its shelf on the Display.");
                Root.BackToStart();
            }
        }
        catch (SqliteException ex)
        {
            _log.LogError(ex, "Database error while saving");
            _errors.Text = "The library is busy right now — try again in a moment. Nothing was lost.";
        }
    }

    private void DeleteBook()
    {
        if (_existing is null)
        {
            return;
        }

        Ui.Confirm(this, "Delete this book?",
            $"“{_existing.Title}” will be removed from your library and the Display. This cannot be undone.",
            "Delete", () =>
            {
                if (Context.Editor.Delete(_existing.Id))
                {
                    Context.Notify(new LibraryChangedMessage(_existing.Id, LibraryChange.Removed));
                    Root.Toast($"Deleted “{_existing.Title}”.");
                }

                Root.Back();
            });
    }

    private BookDraft ReadDraft(out List<string> problems)
    {
        problems = [];
        if (!BookDraftRules.TryParseOptionalInt(_pages.Text, out var pages))
        {
            problems.Add("Pages must be a whole number — or leave it empty.");
        }

        return _draft with
        {
            Title = _title.Text,
            Subtitle = _subtitle.Text,
            Authors = _authors.Text,
            Language = _language.Text,
            Isbn = _isbn.Text,
            PageCount = pages,
            Format = (BookFormat)_format.GetSelectedId(),
            GenreId = _genres[_genre.GetSelectedId()].Id,
            ReadingStatus = (ReadingStatus)_readingStatus.GetSelectedId(),
            SpineColor = _color.Color.ToRgb(),
            SpineColorManual = _spineManual,
            Summary = _summary.Text,
            SummaryManual = _summaryManual,
        };
    }

    // ── Layout ─────────────────────────────────────────────────────────────────────────────────────────────

    private void Build()
    {
        var page = Ui.Column(12);
        AddChild(page);
        var header = Ui.Row(BackButton());
        page.AddChild(header);
        page.AddChild(Ui.Label(_mode switch
        {
            ConfirmMode.New => "Check the details",
            ConfirmMode.Manual => "Add a book by hand",
            _ => "Edit book",
        }, "Heading"));
        page.AddChild(Ui.Label(_mode switch
        {
            ConfirmMode.New => "Everything is editable. The genre was suggested from the catalogue's subjects.",
            ConfirmMode.Manual => "Any language or script. For the cover choose an image file, drop one on this window, or paste an image address (for example from a bookshop page).",
            _ => "Change any field or the cover. The Display updates when you save.",
        }, "Muted", wrap: true));

        var body = Ui.Row();
        body.AddThemeConstantOverride("separation", 28);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        body.AddChild(BuildCoverColumn());
        var formMargin = new MarginContainer();
        formMargin.AddThemeConstantOverride("margin_right", 18); // keeps the fields clear of the scroll bar
        formMargin.AddChild(BuildForm());
        body.AddChild(Ui.Expand(Ui.Scroll(formMargin)));
        page.AddChild(body);

        _errors = Ui.Label(string.Empty, "Error", wrap: true);
        page.AddChild(_errors);
        _save = Ui.Button(_mode == ConfirmMode.Edit ? "Save changes" : "Add to my library", Save, "PrimaryButton");
        _save.CustomMinimumSize = new Vector2(220, 46);
        _save.Name = "Save";
        var buttons = Ui.Row(_save, Ui.Button("Cancel", Root.Back));
        if (_mode == ConfirmMode.Edit)
        {
            buttons.AddChild(Ui.Spacer(0, expand: true));
            buttons.AddChild(Ui.Button("Delete book…", DeleteBook, "DangerButton"));
        }

        page.AddChild(buttons);
    }

    private VBoxContainer BuildCoverColumn()
    {
        var column = Ui.Column(8);
        column.CustomMinimumSize = new Vector2(CoverSize.X, 0);

        var frame = new Control { CustomMinimumSize = CoverSize, Name = "Cover" };
        _plainCover = new ColorRect { CustomMinimumSize = CoverSize, Size = CoverSize };
        _plainTitle = Ui.Label(string.Empty);
        _plainTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _plainTitle.SetAnchorsPreset(LayoutPreset.FullRect);
        _plainTitle.OffsetLeft = 18;
        _plainTitle.OffsetRight = -18;
        _plainTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _plainTitle.VerticalAlignment = VerticalAlignment.Center;
        _plainTitle.AddThemeFontOverride("font", Context.Fonts.SerifBold);
        _plainTitle.AddThemeFontSizeOverride("font_size", 24);
        _plainCover.AddChild(_plainTitle);
        frame.AddChild(_plainCover);
        _coverImage = Ui.CoverRect(CoverSize);
        _coverImage.Size = CoverSize;
        frame.AddChild(_coverImage);
        column.AddChild(frame);

        _coverStatus = Ui.Label(string.Empty, "Muted", wrap: true);
        _coverStatus.CustomMinimumSize = new Vector2(CoverSize.X, 0);
        column.AddChild(_coverStatus);
        column.AddChild(Ui.Button("Choose image file…", ChooseFile));
        _coverUrl = new LineEdit { PlaceholderText = "or paste an image address", ClearButtonEnabled = true };
        _coverUrl.TextSubmitted += _ => UseUrl();
        column.AddChild(_coverUrl);
        column.AddChild(Ui.Button("Use this address", UseUrl));
        column.AddChild(Ui.Button("Use a plain cover", RemoveCover));
        return column;
    }

    private VBoxContainer BuildForm()
    {
        var column = Ui.Column(12);
        var form = Ui.Form();
        column.AddChild(form);

        _title = new LineEdit { Name = "Title", PlaceholderText = "Required" };
        _title.TextChanged += _ => RefreshPlainCover();
        Ui.AddField(form, "Title", _title);
        _subtitle = new LineEdit();
        Ui.AddField(form, "Subtitle", _subtitle);
        _authors = new LineEdit { PlaceholderText = "Separate several authors with ;" };
        Ui.AddField(form, "Author(s)", _authors);

        _format = Ui.Options(BookFormats.All.Select(f => (f.DisplayName(), (int)f)), (int)_draft.Format);
        Ui.AddField(form, "Format", _format);
        _genre = Ui.Options(_genres.Select((g, i) => (g.Name, i)), 0);
        Ui.AddField(form, "Genre", _genre);
        _readingStatus = Ui.Options(ReadingStatuses.All.Select(s => (s.DisplayName(), (int)s)), (int)_draft.ReadingStatus);
        _readingStatus.Name = "ReadingStatus";
        Ui.AddField(form, "Reading status", _readingStatus);

        _language = new LineEdit { PlaceholderText = "bg, en, …", MaxLength = 2, CustomMinimumSize = new Vector2(90, 0) };
        _pages = new LineEdit { PlaceholderText = "e.g. 320", CustomMinimumSize = new Vector2(110, 0) };
        _isbn = new LineEdit { PlaceholderText = "ISBN-10 or ISBN-13 (optional)" };
        Ui.AddField(form, "ISBN", _isbn);
        var small = Ui.Row(_language, Ui.Label("Pages", "Muted"), _pages);
        Ui.AddField(form, "Language", small);

        _color = new ColorPickerButton { EditAlpha = false, CustomMinimumSize = new Vector2(90, 38), Name = "SpineColor" };
        _color.ColorChanged += _ =>
        {
            if (!_quiet)
            {
                _spineManual = true;
                RefreshPlainCover();
            }
        };
        var autoColor = Ui.Button("From cover", () =>
        {
            _spineManual = false;
            SetColorQuietly(AutoColor());
        });
        autoColor.TooltipText = "Pick the spine colour from the cover again";
        Ui.AddField(form, "Spine colour", Ui.Row(_color, autoColor));

        _summary = new TextEdit
        {
            Name = "Summary",
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(0, 150),
            PlaceholderText = "A few sentences shown on the open book's page",
        };
        _summary.TextChanged += () =>
        {
            if (!_quiet)
            {
                _summaryManual = true;
            }
        };
        Ui.AddField(form, "Summary", _summary);
        _resetSummary = Ui.Button("Use the catalogue summary", () =>
        {
            _quiet = true;
            _summary.Text = _draft.AutoSummary;
            _summaryManual = false;
            _quiet = false;
        });
        Ui.AddField(form, string.Empty, Ui.Row(_resetSummary));
        return column;
    }

    // ── Cover ──────────────────────────────────────────────────────────────────────────────────────────────

    private void ChooseFile()
    {
        if (_fileDialog is null)
        {
            _fileDialog = new FileDialog
            {
                FileMode = FileDialog.FileModeEnum.OpenFile,
                Access = FileDialog.AccessEnum.Filesystem,
                UseNativeDialog = true,
                Title = "Choose a cover image",
                Filters = ["*.jpg, *.jpeg, *.png, *.webp ; Images"],
            };
            _fileDialog.FileSelected += path => _coverTask = ImportFromFileAsync(path);
            AddChild(_fileDialog);
        }

        _fileDialog.PopupCentered(new Vector2I(900, 600));
    }

    private void UseUrl()
    {
        var url = _coverUrl.Text.Trim();
        if (url.Length > 0)
        {
            _coverTask = ImportFromUrlAsync(url, fromCatalogue: false);
        }
    }

    private void RemoveCover()
    {
        _newCover = null;
        _removeCover = true;
        _coverImage.Texture = null;
        _coverStatus.Text = "A plain cover in the spine colour will be used.";
        if (!_spineManual)
        {
            SetColorQuietly(AutoColor());
        }

        RefreshPlainCover();
    }

    private async Task ImportFromFileAsync(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                _coverStatus.Text = "That file could not be found.";
                return;
            }

            if (info.Length > CoverRules.MaxBytes)
            {
                _coverStatus.Text = CoverRules.TooLargeMessage;
                return;
            }

            _coverStatus.Text = "Reading the image…";
            var bytes = await File.ReadAllBytesAsync(path);
            await ApplyCoverAsync(bytes, $"Cover from {info.Name}.");
        }
        catch (IOException ex)
        {
            _log.LogWarning("Cover file could not be read: {Error}", ex.Message);
            _coverStatus.Text = "That file could not be read.";
        }
        catch (UnauthorizedAccessException)
        {
            _coverStatus.Text = "That file could not be read (no permission).";
        }
    }

    private async Task ImportFromUrlAsync(string url, bool fromCatalogue)
    {
        _coverStatus.Text = "Downloading the cover…";
        var bytes = await Context.Covers.DownloadAsync(url);
        if (!IsInstanceValid(this))
        {
            return;
        }

        if (!bytes.IsOk)
        {
            _coverStatus.Text = fromCatalogue
                ? $"The catalogue cover could not be downloaded ({bytes.Message}) A plain cover will be used unless you add an image."
                : bytes.Message ?? "The image could not be downloaded.";
            return;
        }

        await ApplyCoverAsync(bytes.Value!, fromCatalogue ? "Cover from the catalogue." : "Cover from the web address.");
    }

    public override void _ExitTree()
    {
        _existingCoverImage?.Dispose();
        _existingCoverImage = null;
        _newCover?.Preview.Dispose();
        _newCover = null;
        base._ExitTree();
    }

    private async Task ApplyCoverAsync(byte[] bytes, string message)
    {
        try
        {
            var cover = await ImageImport.PrepareAsync(bytes);
            if (!IsInstanceValid(this))
            {
                cover.Preview.Dispose();
                return;
            }

            _newCover?.Preview.Dispose();
            _newCover = cover;
            _removeCover = false;
            _coverImage.Texture = ImageTexture.CreateFromImage(cover.Preview);
            _coverStatus.Text = message;
            if (!_spineManual)
            {
                SetColorQuietly(cover.SpineColor);
            }

            RefreshPlainCover();
        }
        catch (CoverImportException ex)
        {
            _coverStatus.Text = ex.Message;
        }
    }

    private void LoadExistingCover(Book book)
    {
        var path = Context.Editor.CoverPath(book);
        if (path is null || !File.Exists(path))
        {
            return;
        }

        var image = Image.LoadFromFile(path);
        if (image is null || image.IsEmpty())
        {
            return;
        }

        _existingCoverImage?.Dispose();
        _existingCoverImage = image;
        _coverImage.Texture = ImageTexture.CreateFromImage(image);
        _coverStatus.Text = "Current cover.";
    }

    /// <summary>The colour the spine gets when the owner has not picked one.</summary>
    private Rgb AutoColor()
    {
        if (_newCover is not null)
        {
            return _newCover.SpineColor;
        }

        if (!_removeCover && _existingCoverImage is not null)
        {
            return ImageImport.SpineColorOf(_existingCoverImage);
        }

        return BookDraftRules.FallbackSpineColor(_title?.Text ?? _draft.Title);
    }

    private void SetColorQuietly(Rgb color)
    {
        _quiet = true;
        _color.Color = color.ToColor();
        _quiet = false;
        RefreshPlainCover();
    }

    private void RefreshPlainCover()
    {
        if (_plainCover is null || _title is null)
        {
            return;
        }

        var hasImage = _coverImage.Texture is not null;
        _plainCover.Visible = !hasImage;
        if (!hasImage && !_spineManual && !_quiet)
        {
            _quiet = true;
            _color.Color = AutoColor().ToColor();
            _quiet = false;
        }

        _plainCover.Color = _color.Color;
        _plainTitle.Text = _title.Text;
        _plainTitle.AddThemeColorOverride("font_color", Core.Colors.TextContrast.TextColorFor(_color.Color.ToRgb()).ToColor());
    }

    private int IndexOfGenre(long genreId)
    {
        for (var i = 0; i < _genres.Count; i++)
        {
            if (_genres[i].Id == genreId)
            {
                return i;
            }
        }

        return _genres.Count - 1;
    }
}
