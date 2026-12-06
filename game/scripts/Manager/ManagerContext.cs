using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Import;
using LibraryDisplay.Core.Ipc;
using LibraryDisplay.Core.Metadata;
using LibraryDisplay.Core.Settings;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Desktop;
using LibraryDisplay.Game.Scene;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Manager;

/// <summary>
/// Services the Manager's pages share: the library editor, the catalogue (Open Library + Google Books when keyed),
/// cover downloads, settings and the pipe to the Display. Created once by <see cref="ManagerRoot"/>.
/// </summary>
public sealed class ManagerContext : IDisposable
{
    private readonly ILogger _log = AppServices.Logger<ManagerContext>();
    private readonly string? _pipeName;
    private ProviderHttp? _openLibraryHttp;
    private ProviderHttp? _googleHttp;

    public ManagerContext(FontLibrary fonts, bool offline = false)
    {
        Fonts = fonts;
        Offline = offline;
        Editor = new LibraryEditor(AppServices.Database, AppServices.Paths, logger: AppServices.Logger<LibraryEditor>());
        Covers = new CoverDownloader(CoverDownloader.CreateDefaultClient(), AppServices.Logger<CoverDownloader>());
        Thumbnails = new ThumbnailLoader(Covers);
        Settings = AppServices.Settings;
        if (AppServices.Arguments.Mode == Core.Infrastructure.AppMode.Manager)
        {
            _pipeName = PipeNames.PipeName(PipeNames.CurrentUserSid());
        }

        RebuildCatalogue();
    }

    public FontLibrary Fonts { get; }
    public LibraryEditor Editor { get; }
    public CoverDownloader Covers { get; }
    public ThumbnailLoader Thumbnails { get; }
    public MetadataAggregator Catalogue { get; private set; } = null!;
    public EnrichmentService Enrichment { get; private set; } = null!;

    /// <summary>Screenshot mode: no settings file is written and nothing is sent to a Display.</summary>
    public bool Offline { get; }

    public AppSettings Settings { get; private set; }

    public bool HasGoogleKey => GoogleKey is not null;

    public IReadOnlyList<Genre> Genres => Editor.Genres.GetAll().OrderBy(g => g.SortOrder).ThenBy(g => g.Id).ToList();

    private string? GoogleKey => AppServices.SettingsStore?.ReadGoogleApiKey(Settings);

    /// <summary>Saves settings, rebuilds the catalogue when the key changed and tells the Display.</summary>
    public void SaveSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var keyChanged = settings.GoogleApiKeyProtected != Settings.GoogleApiKeyProtected;
        Settings = settings.Normalized();
        AppServices.Settings = Settings;
        if (!Offline)
        {
            AppServices.SettingsStore?.Save(Settings);
            StartupSync.Apply(Settings, skip: AppServices.IsDemo || AppServices.Arguments.DataRoot is not null, AppServices.Logger<ManagerContext>());
        }

        if (keyChanged)
        {
            RebuildCatalogue();
        }

        Notify(new SettingsChangedMessage());
    }

    /// <summary>Encrypts and stores the Google Books key (blank removes it).</summary>
    public void SaveGoogleKey(string? key)
    {
        var store = AppServices.SettingsStore;
        if (store is null)
        {
            return;
        }

        SaveSettings(store.WithGoogleApiKey(Settings, key));
    }

    /// <summary>Tells a running Display (if any) about a change; never blocks the interface or fails loudly.</summary>
    public void Notify(IpcMessage message)
    {
        if (_pipeName is null || Offline)
        {
            return;
        }

        var name = _pipeName;
        _ = Task.Run(async () =>
        {
            var delivered = await PipeClient.TrySendAsync(name, message).ConfigureAwait(false);
            _log.LogInformation("Notified Display: {Type} delivered={Delivered}", message.Type, delivered);
        });
    }

    public void Dispose()
    {
        Thumbnails.Dispose();
        _openLibraryHttp?.Dispose();
        _googleHttp?.Dispose();
    }

    private void RebuildCatalogue()
    {
        _openLibraryHttp ??= new ProviderHttp(ProviderHttp.CreateDefaultClient(), new RateGate(TimeSpan.FromSeconds(1)), AppServices.Logger<ProviderHttp>());
        _googleHttp?.Dispose();
        _googleHttp = null;
        GoogleBooksProvider? google = null;
        if (GoogleKey is { } key)
        {
            _googleHttp = new ProviderHttp(ProviderHttp.CreateDefaultClient(), new RateGate(TimeSpan.FromSeconds(1)), AppServices.Logger<ProviderHttp>());
            google = new GoogleBooksProvider(_googleHttp, key);
        }

        Catalogue = new MetadataAggregator(new OpenLibraryProvider(_openLibraryHttp), google);
        Enrichment = new EnrichmentService(Editor.Books, Editor, Catalogue, Covers, AppServices.Logger<EnrichmentService>());
        _log.LogInformation("Catalogue ready: Open Library{Google}", google is null ? string.Empty : " + Google Books");
    }
}
