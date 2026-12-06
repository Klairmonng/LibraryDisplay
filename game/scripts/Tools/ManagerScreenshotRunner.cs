using Godot;
using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Editing;
using LibraryDisplay.Core.Infrastructure;
using LibraryDisplay.Game.App;
using LibraryDisplay.Game.Manager;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.Tools;

/// <summary>
/// Manager screenshot scenarios (<c>--screenshot manager-…</c>): drive the real pages and save one PNG.
/// Live-catalogue scenarios (search, editions, confirm, isbn) need the internet. "manager-save" really saves a
/// manual book (Тютюн) in its own data folder and shows it in the library list.
/// </summary>
public partial class ManagerScreenshotRunner : Node
{
    public static readonly Vector2I OutputSize = new(1600, 900);

    public static bool IsManagerScenario(string scenario) => scenario.StartsWith("manager", StringComparison.Ordinal);

    public async Task<int> RunAsync(ManagerRoot root, string scenario, string? outPath)
    {
        ArgumentNullException.ThrowIfNull(root);
        var log = AppServices.Logger<ManagerScreenshotRunner>();
        OS.LowProcessorUsageMode = false;
        try
        {
            await PlayAsync(root, scenario, log);
            await SettleAsync(root);

            var image = GetViewport().GetTexture().GetImage();
            var path = Path.GetFullPath(outPath ?? Path.Combine("screenshots", scenario + ".png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (image.SavePng(path) != Error.Ok)
            {
                log.LogError("Saving {Path} failed", path);
                return 2;
            }

            log.LogInformation("SCREENSHOT {Scenario} -> {Path} ({Width}x{Height}); page={Page} toast=\"{Toast}\"",
                scenario, path, image.GetWidth(), image.GetHeight(), root.Current?.Name, root.LastToast);
            return 0;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Screenshot {Scenario} failed", scenario);
            return 1;
        }
    }

    private static async Task PlayAsync(ManagerRoot root, string scenario, ILogger log)
    {
        switch (scenario)
        {
            case "manager" or "manager-search-empty":
                return;
            case "manager-search-en":
                await root.Search.RunSearchAsync("the hobbit tolkien");
                log.LogInformation("SEARCH works={Count}", root.Search.Works.Count);
                return;
            case "manager-search-bg":
                await root.Search.RunSearchAsync("Под игото Вазов");
                log.LogInformation("SEARCH works={Count}", root.Search.Works.Count);
                return;
            case "manager-isbn":
                await root.Search.RunSearchAsync("978-0-261-10221-7");
                log.LogInformation("SEARCH exact={Exact}", root.Search.ExactEdition?.Title);
                return;
            case "manager-editions-hc" or "manager-editions-pb" or "manager-confirm":
                await OpenHobbitAsync(root, scenario == "manager-editions-pb" ? BookFormat.Paperback : BookFormat.Hardcover, log);
                if (scenario == "manager-confirm" && root.Current is FormatEditionPage editions && editions.Choices?.Items.Count > 0)
                {
                    editions.Pick(editions.Choices.Items[0]);
                    if (root.Current is ConfirmPage confirm)
                    {
                        await confirm.WhenCoverReady();
                        log.LogInformation("CONFIRM cover={Cover}", confirm.HasNewCover);
                    }
                }

                return;
            case "manager-manual":
                root.Push(ConfirmPage.ForManual(root, Tyutyun(root)));
                return;
            case "manager-save":
                await SaveTyutyunAsync(root, log);
                return;
            case "manager-library":
                root.ShowSection(ManagerSection.Library);
                return;
            case "manager-library-filter":
                root.ShowSection(ManagerSection.Library);
                ((LibraryListPage)root.Current!).SetFilter("vazov");
                return;
            case "manager-edit":
                root.ShowSection(ManagerSection.Library);
                var book = root.Context.Editor.Books.GetAll().First(b => b.Title == "Под игото");
                root.Push(ConfirmPage.ForEdit(root, book));
                return;
            case "manager-genres":
                root.ShowSection(ManagerSection.Genres);
                return;
            case "manager-import":
                root.ShowSection(ManagerSection.Import);
                if (root.Current is ImportCsvPage importPage)
                {
                    importPage.LoadCsvText(SampleGoodreadsCsv, "goodreads_library_export.csv");
                }

                return;
            case "manager-settings":
                root.ShowSection(ManagerSection.Settings);
                return;
            default:
                throw new ArgumentException($"Unknown manager scenario '{scenario}'.", nameof(scenario));
        }
    }

    private static async Task OpenHobbitAsync(ManagerRoot root, BookFormat format, ILogger log)
    {
        await root.Search.RunSearchAsync("the hobbit tolkien");
        var work = root.Search.Works.FirstOrDefault(w => w.Title.StartsWith("The Hobbit", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("The Hobbit was not found (offline?).");
        root.Search.Open(work);
        var page = (FormatEditionPage)root.Current!;
        await page.WhenLoaded();
        page.ShowFormat(format);
        log.LogInformation("EDITIONS {Format}: covers={Count} matching={Matching} all={All}",
            format, page.Choices?.Items.Count, page.Choices?.Items.Count(c => c.FormatMatches), page.Choices?.ShowingAllCovers);
    }

    private const string SampleGoodreadsCsv =
        "Title,Author,Additional Authors,ISBN,ISBN13,Binding,Number of Pages,Bookshelves,Exclusive Shelf\n"
        + "\"Под игото\",\"Иван Вазов\",,\"\",\"\",Hardcover,456,\"classics, bulgarian\",read\n"
        + "\"The Name of the Wind\",\"Patrick Rothfuss\",,\"0756404746\",\"=\"\"9780756404741\"\"\",Paperback,662,\"fantasy, favorites\",read\n"
        + "\"Project Hail Mary\",\"Andy Weir\",,\"0593135202\",\"=\"\"9780593135204\"\"\",Hardcover,476,\"sci-fi\",to-read\n"
        + "\"Piranesi\",\"Susanna Clarke\",,\"163557563X\",\"=\"\"9781635575637\"\"\",Hardcover,272,\"fantasy\",to-read\n"
        + "\"The Left Hand of Darkness\",\"Ursula K. Le Guin\",,\"0441478123\",\"=\"\"9780441478125\"\"\",Paperback,304,\"sci-fi, classics\",read\n"
        + "\"Atomic Habits\",\"James Clear\",,\"0735211299\",\"=\"\"9780735211292\"\"\",Kindle Edition,320,\"non-fiction\",read\n";

    private static BookDraft Tyutyun(ManagerRoot root) => BookDraftFactory.Manual(root.Context.Genres) with
    {
        Title = "Тютюн",
        Authors = "Димитър Димов",
        Language = "bg",
        Format = BookFormat.Hardcover,
        PageCount = 720,
        GenreId = root.Context.Genres.First(g => g.Name == "Classics").Id,
        Summary = "Роман за съдбите на хора, свързани с тютюневата индустрия в България преди и по време на Втората световна война.",
        SummaryManual = true,
    };

    private static async Task SaveTyutyunAsync(ManagerRoot root, ILogger log)
    {
        foreach (var old in root.Context.Editor.Books.GetAll().Where(b => b.Title == "Тютюн"))
        {
            root.Context.Editor.Delete(old.Id); // every run starts clean
        }

        var page = ConfirmPage.ForManual(root, Tyutyun(root));
        root.Push(page);
        page.Save();
        await Task.Delay(200);
        var saved = root.Context.Editor.Books.GetAll().Where(b => b.Title == "Тютюн").ToList();
        log.LogInformation("SAVE saved={Count} id={Id} genre={Genre} colour={Colour}",
            saved.Count, saved.FirstOrDefault()?.Id, saved.FirstOrDefault()?.GenreId, saved.FirstOrDefault()?.SpineColor);
        root.ShowSection(ManagerSection.Library);
        ((LibraryListPage)root.Current!).SetFilter("tyutyun");
    }

    /// <summary>Waits for thumbnails (max 20 s) and a few frames for layout.</summary>
    private async Task SettleAsync(ManagerRoot root)
    {
        var start = Time.GetTicksMsec();
        do
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        while (root.Context.Thumbnails.Pending > 0 && Time.GetTicksMsec() - start < 20000);

        for (var i = 0; i < 6; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }
}
