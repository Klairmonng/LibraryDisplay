using System.Text;
using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Import;
using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Core.Search;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Scene;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Bulk CSV import (Goodreads, StoryGraph, Calibre, generic) with live shelf filtering and preview, plus resumable
/// background enrichment for covers and summaries.
/// </summary>
public partial class ImportCsvPage : ManagerPage, IFileDropTarget
{
    private const int MaxPreviewRows = 100;
    private const int EnrichmentBatchNotifySize = 10;

    private readonly ILogger _log = AppServices.Logger<ImportCsvPage>();
    private readonly List<(string Shelf, CheckBox Box)> _shelfBoxes = [];
    private IReadOnlyList<Genre> _genres = [];
    private CsvImportPreview? _preview;
    private string? _loadedCsvText;
    private string? _loadedSourceLabel;

    private Label _fileSummary = null!;
    private Label _error = null!;
    private Button _importButton = null!;
    private CheckBox _skipDuplicates = null!;
    private CheckBox _importTbr = null!;
    private OptionButton _defaultGenre = null!;
    private VBoxContainer _shelvesSection = null!;
    private ScrollContainer _shelvesScroll = null!;
    private HFlowContainer _shelvesFlow = null!;
    private Tree _previewTree = null!;
    private Label _previewLimitNote = null!;

    private Label _pendingLabel = null!;
    private Button _enrichButton = null!;
    private ProgressBar _progressBar = null!;
    private Label _enrichmentStatus = null!;

    private FileDialog? _fileDialog;
    private CancellationTokenSource? _enrichmentCts;
    private Task? _enrichmentTask;
    private bool _enriching;

    public ImportCsvPage(ManagerRoot root)
        : base(root)
    {
        Name = "ImportCsvPage";
        Build();
        RefreshGenres();
        RefreshPreview();
        RefreshEnrichmentSummary();
    }

    public override void Shown()
    {
        RefreshGenres();
        if (!_enriching)
        {
            RefreshEnrichmentSummary();
        }
    }

    public override void _ExitTree()
    {
        CancelEnrichment();
        base._ExitTree();
    }

    /// <summary>Cancels any running background enrichment task cleanly, optionally waiting briefly for shutdown.</summary>
    public void CancelEnrichment(bool waitBriefly = false)
    {
        var cts = Volatile.Read(ref _enrichmentCts);
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        if (waitBriefly && Volatile.Read(ref _enrichmentTask) is { IsCompleted: false } task)
        {
            try
            {
                task.Wait(TimeSpan.FromMilliseconds(400));
            }
            catch (AggregateException)
            {
            }
        }
    }

    public void FileDropped(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            ShowError("Drop a .csv file to import.");
            return;
        }

        LoadFile(path);
    }

    /// <summary>Parses CSV text and updates the preview (also used by screenshot scenarios).</summary>
    public void LoadCsvText(string csvText, string? sourceLabel = null)
    {
        ArgumentNullException.ThrowIfNull(csvText);
        ShowError(string.Empty);
        _loadedCsvText = csvText;
        _loadedSourceLabel = sourceLabel;
        var existing = Context.Editor.Books.GetAll();
        _preview = CsvImportParser.BuildPreview(csvText, existing);
        RebuildShelfCheckboxes(_preview.AvailableShelves);
        RefreshPreview();
    }

    // ── Layout ─────────────────────────────────────────────────────────────────────────────────────────────

    private void Build()
    {
        var page = Ui.Column(12);
        AddChild(page);
        page.AddChild(Ui.Label("Import CSV", "Heading"));
        page.AddChild(Ui.Label(
            "Import Goodreads, StoryGraph, Calibre, or generic CSV — drop a .csv file here or pick one.",
            "Muted", wrap: true));

        page.AddChild(BuildImportSection());
        page.AddChild(BuildEnrichmentSection());
    }

    private PanelContainer BuildImportSection()
    {
        var panel = new PanelContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        var column = Ui.Column(10);
        panel.AddChild(column);

        var choose = Ui.Button("Choose CSV file…", ChooseFile);
        choose.Name = "ChooseCsv";
        _fileSummary = Ui.Label(string.Empty, "Muted", wrap: true);
        _fileSummary.VerticalAlignment = VerticalAlignment.Center;
        _importButton = Ui.Button("Import books", RunImport, "PrimaryButton");
        _importButton.Name = "ImportBooks";
        _importButton.CustomMinimumSize = new Vector2(180, 0);
        column.AddChild(Ui.Row(choose, _fileSummary, _importButton));

        _error = Ui.Label(string.Empty, "Error", wrap: true);
        _error.Visible = false;
        column.AddChild(_error);

        _skipDuplicates = new CheckBox { Text = "Skip duplicates", ButtonPressed = true, Name = "SkipDuplicates" };
        _skipDuplicates.Toggled += _ => RefreshPreview();
        _importTbr = new CheckBox { Text = "Import 'to-read' shelves as To Be Read", ButtonPressed = true, Name = "ImportTbr" };
        _importTbr.Toggled += _ => RefreshPreview();
        _defaultGenre = new OptionButton { CustomMinimumSize = new Vector2(180, 0), FitToLongestItem = false, Name = "DefaultGenre" };
        column.AddChild(Ui.Row(_skipDuplicates, _importTbr, Ui.Spacer(0, expand: true), Ui.Label("Default genre", "Muted"), _defaultGenre));

        _shelvesSection = Ui.Column(4);
        _shelvesSection.Visible = false;
        _shelvesSection.AddChild(Ui.Label("Shelves to include", "Muted"));
        _shelvesFlow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _shelvesFlow.AddThemeConstantOverride("v_separation", 4);
        _shelvesScroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, 38),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _shelvesScroll.AddChild(_shelvesFlow);
        _shelvesSection.AddChild(_shelvesScroll);
        column.AddChild(_shelvesSection);

        _previewTree = new Tree
        {
            Name = "PreviewRows",
            Columns = 5,
            HideRoot = true,
            ColumnTitlesVisible = true,
            SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(0, 180),
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        _previewTree.SetColumnTitle(0, "Title");
        _previewTree.SetColumnTitle(1, "Author");
        _previewTree.SetColumnTitle(2, "Format");
        _previewTree.SetColumnTitle(3, "Status");
        _previewTree.SetColumnTitle(4, "Note");
        _previewTree.SetColumnExpandRatio(0, 3);
        _previewTree.SetColumnExpandRatio(1, 2);
        _previewTree.SetColumnExpandRatio(2, 1);
        _previewTree.SetColumnExpandRatio(3, 1);
        _previewTree.SetColumnExpandRatio(4, 2);
        foreach (var c in new[] { 0, 1, 2, 3, 4 })
        {
            _previewTree.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _previewTree.SetColumnClipContent(c, true);
        }

        column.AddChild(_previewTree);

        _previewLimitNote = Ui.Label(string.Empty, "Muted");
        _previewLimitNote.Visible = false;
        column.AddChild(_previewLimitNote);
        return panel;
    }

    private PanelContainer BuildEnrichmentSection()
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var column = Ui.Column(8);
        panel.AddChild(column);

        _pendingLabel = Ui.Label(string.Empty, "Muted");
        _pendingLabel.Name = "PendingEnrichment";
        column.AddChild(Ui.Row(Ui.Label("Background enrichment", "Subheading"), Ui.Spacer(0, expand: true), _pendingLabel));
        column.AddChild(Ui.Label(
            "Downloads missing covers and summaries from the catalogue. Stop anytime and resume later.",
            "Muted", wrap: true));

        _enrichButton = Ui.Button("Start enrichment", ToggleEnrichment);
        _enrichButton.Name = "EnrichToggle";
        _enrichButton.CustomMinimumSize = new Vector2(180, 0);

        var accent = Context.Settings.ResolveMood().Accent.ToColor();
        _progressBar = new ProgressBar
        {
            Name = "EnrichmentProgress",
            MinValue = 0,
            MaxValue = 1,
            Value = 0,
            ShowPercentage = true,
            CustomMinimumSize = new Vector2(0, 28),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _progressBar.AddThemeStyleboxOverride("background", ManagerTheme.Box(ManagerTheme.Field, 4, pad: 0));
        _progressBar.AddThemeStyleboxOverride("fill", ManagerTheme.Box(accent.Darkened(0.15f), 4, pad: 0));
        column.AddChild(Ui.Row(_enrichButton, _progressBar));

        _enrichmentStatus = Ui.Label(string.Empty, "Muted", wrap: true);
        _enrichmentStatus.Name = "EnrichmentStatus";
        column.AddChild(_enrichmentStatus);
        return panel;
    }

    // ── CSV loading & preview ──────────────────────────────────────────────────────────────────────────────

    private void ChooseFile()
    {
        if (_fileDialog is null)
        {
            _fileDialog = new FileDialog
            {
                FileMode = FileDialog.FileModeEnum.OpenFile,
                Access = FileDialog.AccessEnum.Filesystem,
                UseNativeDialog = true,
                Title = "Choose a CSV file",
                Filters = ["*.csv ; CSV files"],
            };
            _fileDialog.FileSelected += LoadFile;
            AddChild(_fileDialog);
        }

        _fileDialog.PopupCentered(new Vector2I(900, 600));
    }

    private void LoadFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                ShowError("That CSV file could not be found.");
                return;
            }

            var text = File.ReadAllText(path, Encoding.UTF8);
            LoadCsvText(text, Path.GetFileName(path));
        }
        catch (IOException ex)
        {
            _log.LogWarning("CSV file could not be read: {Error}", ex.Message);
            ShowError("That CSV file could not be read.");
        }
        catch (UnauthorizedAccessException)
        {
            ShowError("That CSV file could not be read (no permission).");
        }
        catch (ArgumentException)
        {
            ShowError("That file path is not valid.");
        }
        catch (NotSupportedException)
        {
            ShowError("That file path is not supported.");
        }
    }

    private void RefreshGenres()
    {
        var previousGenreId = _defaultGenre.ItemCount > 0 && _defaultGenre.GetSelectedId() is >= 0 and var oldIdx && oldIdx < _genres.Count
            ? _genres[oldIdx].Id
            : (long?)null;

        _genres = Context.Genres;
        _defaultGenre.Clear();
        var otherIndex = 0;
        var selectedIndex = -1;
        for (var i = 0; i < _genres.Count; i++)
        {
            _defaultGenre.AddItem(_genres[i].Name, i);
            if (_genres[i].IsOther)
            {
                otherIndex = i;
            }

            if (previousGenreId == _genres[i].Id)
            {
                selectedIndex = i;
            }
        }

        if (_genres.Count > 0)
        {
            _defaultGenre.Select(selectedIndex >= 0 ? selectedIndex : otherIndex);
        }
    }

    private void RebuildShelfCheckboxes(IReadOnlyList<string> shelves)
    {
        _shelfBoxes.Clear();
        foreach (var child in _shelvesFlow.GetChildren())
        {
            _shelvesFlow.RemoveChild(child);
            child.QueueFree();
        }

        _shelvesSection.Visible = shelves.Count > 0;
        _shelvesScroll.CustomMinimumSize = new Vector2(0, shelves.Count > 8 ? 72 : 38);
        foreach (var shelf in shelves)
        {
            var box = new CheckBox { Text = shelf, ButtonPressed = true };
            box.Toggled += _ => RefreshPreview();
            _shelfBoxes.Add((shelf, box));
            _shelvesFlow.AddChild(box);
        }
    }

    private void RefreshPreview()
    {
        _previewTree.Clear();
        if (_preview is null)
        {
            _fileSummary.Text = "No CSV file loaded yet.";
            _previewLimitNote.Visible = false;
            _importButton.Text = "Import books";
            _importButton.Disabled = true;
            return;
        }

        var hasShelves = _shelfBoxes.Count > 0;
        var checkedShelves = _shelfBoxes.Where(x => x.Box.ButtonPressed).Select(x => x.Shelf).ToList();
        var noneSelected = hasShelves && checkedShelves.Count == 0;
        var filterByShelves = hasShelves && checkedShelves.Count > 0 && checkedShelves.Count < _shelfBoxes.Count;
        var selectedFolded = filterByShelves
            ? new HashSet<string>(checkedShelves.Select(TextFolding.Fold).Where(s => s.Length > 0), StringComparer.Ordinal)
            : null;

        var skipDuplicates = _skipDuplicates.ButtonPressed;
        var importTbr = _importTbr.ButtonPressed;
        var importableCount = 0;
        var tbrCount = 0;
        var duplicateCount = _preview.DuplicateRowNumbers.Count + _preview.IntraCsvDuplicateRowNumbers.Count;

        var root = _previewTree.CreateItem();
        var displayed = 0;
        foreach (var row in _preview.Rows)
        {
            var isExistingDuplicate = _preview.DuplicateRowNumbers.Contains(row.RowNumber);
            var isIntraDuplicate = _preview.IntraCsvDuplicateRowNumbers.Contains(row.RowNumber);
            var isDuplicate = isExistingDuplicate || isIntraDuplicate;
            var filteredOut = noneSelected || (selectedFolded is not null && !row.Shelves.Any(s => selectedFolded.Contains(TextFolding.Fold(s))));
            var effectiveStatus = importTbr ? row.ReadingStatus : ReadingStatus.Owned;

            if (row.ReadingStatus == ReadingStatus.ToBeRead)
            {
                tbrCount++;
            }

            var willImport = !string.IsNullOrWhiteSpace(row.Title) && !filteredOut && !(skipDuplicates && isDuplicate);
            if (willImport)
            {
                importableCount++;
            }

            if (displayed >= MaxPreviewRows)
            {
                continue;
            }

            displayed++;
            var item = _previewTree.CreateItem(root);
            item.SetText(0, row.Title);
            item.SetText(1, row.Authors.Replace("; ", ", ", StringComparison.Ordinal));
            item.SetText(2, (row.Format ?? BookFormat.Paperback).DisplayName());
            item.SetText(3, effectiveStatus.DisplayName());
            item.SetText(4, BuildRowNote(isExistingDuplicate, isIntraDuplicate, effectiveStatus, filteredOut, row.Warning));

            if (!willImport)
            {
                for (var c = 0; c < 5; c++)
                {
                    item.SetCustomColor(c, ManagerTheme.MutedText);
                }
            }
            else if (effectiveStatus == ReadingStatus.ToBeRead)
            {
                item.SetCustomColor(3, ManagerTheme.WarningText);
            }

            if (willImport && !string.IsNullOrWhiteSpace(row.Warning))
            {
                item.SetCustomColor(4, ManagerTheme.WarningText);
            }
        }

        var prefix = string.IsNullOrWhiteSpace(_loadedSourceLabel) ? string.Empty : $"{_loadedSourceLabel} — ";
        _fileSummary.Text = $"{prefix}{_preview.Format.DisplayName()} · {_preview.Rows.Count} rows · {importableCount} to import · {duplicateCount} duplicates · {tbrCount} TBR · {_preview.InvalidRowCount} invalid";
        _previewLimitNote.Visible = _preview.Rows.Count > MaxPreviewRows;
        if (_previewLimitNote.Visible)
        {
            _previewLimitNote.Text = $"Showing first {MaxPreviewRows} of {_preview.Rows.Count} rows.";
        }

        _importButton.Text = importableCount > 0 ? $"Import {importableCount} {(importableCount == 1 ? "book" : "books")}" : "Import books";
        _importButton.Disabled = importableCount == 0 || _enriching;
    }

    private static string BuildRowNote(
        bool isExistingDuplicate,
        bool isIntraDuplicate,
        ReadingStatus effectiveStatus,
        bool filteredOut,
        string? warning)
    {
        var notes = new List<string>(4);
        if (isExistingDuplicate)
        {
            notes.Add("Duplicate");
        }
        else if (isIntraDuplicate)
        {
            notes.Add("Duplicate (in CSV)");
        }

        if (effectiveStatus == ReadingStatus.ToBeRead)
        {
            notes.Add("TBR");
        }

        if (filteredOut)
        {
            notes.Add("Filtered out");
        }

        if (!string.IsNullOrWhiteSpace(warning))
        {
            notes.Add(warning);
        }

        return string.Join(" · ", notes);
    }

    private void RunImport()
    {
        if (_preview is null || _enriching)
        {
            return;
        }

        var hasShelves = _shelfBoxes.Count > 0;
        var checkedShelves = _shelfBoxes.Where(x => x.Box.ButtonPressed).Select(x => x.Shelf).ToList();
        if (hasShelves && checkedShelves.Count == 0)
        {
            return;
        }

        IReadOnlyCollection<string>? selectedShelves = hasShelves && checkedShelves.Count < _shelfBoxes.Count
            ? checkedShelves
            : null;
        var genreIdx = _defaultGenre.GetSelectedId();
        long? defaultGenreId = genreIdx >= 0 && genreIdx < _genres.Count ? _genres[genreIdx].Id : null;

        var options = new CsvImportOptions
        {
            SelectedShelves = selectedShelves,
            SkipDuplicates = _skipDuplicates.ButtonPressed,
            ImportTbrAsToBeRead = _importTbr.ButtonPressed,
            DefaultGenreId = defaultGenreId,
        };

        try
        {
            ShowError(string.Empty);
            var result = CsvBulkImporter.Import(_preview, options, _genres, Context.Editor.Books);
            Context.Notify(new LibraryReloadedMessage());
            Root.Toast($"Imported {result.ImportedCount} books (skipped {result.SkippedDuplicates} duplicates)");

            if (_loadedCsvText is not null)
            {
                _preview = CsvImportParser.BuildPreview(_loadedCsvText, Context.Editor.Books.GetAll());
                RefreshPreview();
            }

            RefreshEnrichmentSummary();
        }
        catch (SqliteException ex)
        {
            _log.LogError(ex, "Database error while importing CSV");
            ShowError("The library is busy right now — try again in a moment. Nothing was imported.");
        }
    }

    private void ShowError(string message)
    {
        _error.Text = message;
        _error.Visible = !string.IsNullOrWhiteSpace(message);
    }

    // ── Background enrichment ──────────────────────────────────────────────────────────────────────────────

    private void RefreshEnrichmentSummary()
    {
        var pending = Context.Enrichment.CountPending();
        _pendingLabel.Text = $"{pending} books missing covers or summaries";
        if (!_enriching)
        {
            _enrichButton.Text = "Start enrichment";
            _enrichButton.Disabled = pending == 0;
            if (pending == 0 && string.IsNullOrWhiteSpace(_enrichmentStatus.Text))
            {
                _enrichmentStatus.Text = "All books already have covers and summaries.";
            }
        }
    }

    private void ToggleEnrichment()
    {
        if (_enriching)
        {
            _enrichButton.Disabled = true;
            _enrichmentStatus.Text = "Stopping enrichment…";
            CancelEnrichment();
            return;
        }

        var pending = Context.Enrichment.CountPending();
        if (pending == 0)
        {
            RefreshEnrichmentSummary();
            return;
        }

        _enriching = true;
        _importButton.Disabled = true;
        _enrichButton.Text = "Stop enrichment";
        _progressBar.MaxValue = pending;
        _progressBar.Value = 0;
        _enrichmentStatus.Text = $"Starting enrichment for {pending} books…";

        var cts = new CancellationTokenSource();
        Interlocked.Exchange(ref _enrichmentCts, cts);
        var enrichment = Context.Enrichment;
        var token = cts.Token;

        _enrichmentTask = Task.Run(async () =>
        {
            EnrichmentProgress? finalProgress = null;
            var canceled = false;
            string? errorMessage = null;
            try
            {
                var progress = new CallbackProgress<EnrichmentProgress>(
                    p => Callable.From(() => ApplyProgress(p)).CallDeferred());
                finalProgress = await enrichment.EnrichPendingAsync(
                    ImportCoverAsync,
                    progress,
                    OnBatchChangedAsync,
                    EnrichmentBatchNotifySize,
                    token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
#pragma warning disable CA1031 // Background enrichment errors must be surfaced to the UI, not crash the thread pool.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.LogError(ex, "Background enrichment failed");
                errorMessage = "Enrichment stopped due to an error — details are in the log.";
            }
            finally
            {
                Interlocked.CompareExchange(ref _enrichmentCts, null, cts);
                cts.Dispose();
                Callable.From(() => OnEnrichmentFinished(finalProgress, canceled, errorMessage)).CallDeferred();
            }
        });
    }

    private static Task<EnrichedCover?> ImportCoverAsync(byte[] rawBytes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var imported = ImageImport.Prepare(rawBytes);
            try
            {
                return Task.FromResult<EnrichedCover?>(new EnrichedCover(imported.Jpeg, imported.SpineColor));
            }
            finally
            {
                imported.Preview.Dispose();
            }
        }
        catch (CoverImportException)
        {
            return Task.FromResult<EnrichedCover?>(null);
        }
    }

    private Task OnBatchChangedAsync()
    {
        Context.Notify(new LibraryReloadedMessage());
        return Task.CompletedTask;
    }

    private void ApplyProgress(EnrichmentProgress p)
    {
        if (!IsInstanceValid(this))
        {
            return;
        }

        _progressBar.MaxValue = Math.Max(1, p.Total);
        _progressBar.Value = p.Completed;
        var remaining = Math.Max(0, p.Total - p.Completed);
        _pendingLabel.Text = $"{remaining} remaining in current run";
        _enrichmentStatus.Text = string.IsNullOrWhiteSpace(p.CurrentTitle)
            ? $"Processed {p.Completed} of {p.Total} ({p.Enriched} enriched, {p.Failed} unchanged)."
            : $"({p.Completed}/{p.Total}) {p.CurrentTitle} — {p.Enriched} enriched, {p.Failed} unchanged";
    }

    private void OnEnrichmentFinished(EnrichmentProgress? result, bool canceled, string? errorMessage)
    {
        if (!IsInstanceValid(this))
        {
            return;
        }

        _enriching = false;
        _enrichButton.Disabled = false;

        if (errorMessage is not null)
        {
            _enrichmentStatus.Text = errorMessage;
        }
        else if (canceled)
        {
            _enrichmentStatus.Text = "Enrichment stopped. You can resume anytime.";
        }
        else if (result is not null)
        {
            _progressBar.MaxValue = Math.Max(1, result.Total);
            _progressBar.Value = result.Completed;
            _enrichmentStatus.Text = $"Done: {result.Enriched} enriched, {result.Failed} unchanged out of {result.Total}.";
            Root.Toast($"Enrichment finished: {result.Enriched} books updated.");
        }

        RefreshEnrichmentSummary();
        RefreshPreview();
    }

    private sealed class CallbackProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
