using LibraryDisplay.Core.Domain;
using LibraryDisplay.Core.Storage;

namespace LibraryDisplay.Core.Demo;

/// <summary>
/// A seeded sample library (~60 books, English and Bulgarian, every format) for screenshot mode and first-run
/// previews (EM task T2.1). Summaries are short original descriptions, not publisher blurbs.
/// </summary>
public static class DemoLibrary
{
    private sealed record Entry(string Title, string Authors, string Language, BookFormat Format, int? Pages, string Color, string Genre, string Summary = "");

    private static readonly Entry[] Entries =
    [
        // Fantasy
        new("The Hobbit", "J. R. R. Tolkien", "en", BookFormat.Hardcover, 310, "#2F5D3A", "Fantasy", "A comfort-loving hobbit is swept into a quest with thirteen dwarves to reclaim a mountain from a dragon. Riddles, trolls and a curious ring change him for good."),
        new("The Fellowship of the Ring", "J. R. R. Tolkien", "en", BookFormat.Paperback, 432, "#7A1F1F", "Fantasy", "Frodo inherits a dangerous ring and sets out with eight companions to destroy it before its maker can reclaim it."),
        new("Хобит", "Дж. Р. Р. Толкин", "bg", BookFormat.Paperback, 320, "#C9A227", "Fantasy", "Билбо Бъгинс тръгва на неочаквано приключение с дванайсет джуджета и един магьосник."),
        new("A Wizard of Earthsea", "Ursula K. Le Guin", "en", BookFormat.MassMarket, 183, "#1F4E79", "Fantasy"),
        new("The Name of the Wind", "Patrick Rothfuss", "en", BookFormat.Hardcover, 662, "#8C3B1E", "Fantasy"),
        new("Mistborn", "Brandon Sanderson", "en", BookFormat.Ebook, 541, "#3B3B58", "Fantasy", "In a land of ash and mist ruled by an immortal emperor, a street thief learns she can burn metals for power and joins a crew planning the impossible heist."),
        new("Jonathan Strange & Mr Norrell", "Susanna Clarke", "en", BookFormat.Hardcover, 782, "#E8E2D0", "Fantasy"),
        new("Пътят на кралете", "Брандън Сандерсън", "bg", BookFormat.Hardcover, 1007, "#2C6E8F", "Fantasy"),
        new("The Way of Kings", "Brandon Sanderson", "en", BookFormat.Audiobook, null, "#4A7A9C", "Fantasy"),
        new("Circe", "Madeline Miller", "en", BookFormat.Paperback, 393, "#D98E04", "Fantasy"),
        new("Хари Потър и Философският камък", "Дж. К. Роулинг", "bg", BookFormat.Paperback, 296, "#9B2335", "Fantasy"),

        // Classics (BG + EN)
        new("Под игото", "Иван Вазов", "bg", BookFormat.Hardcover, 456, "#6B1E1E", "Classics", "Роман за живота в Бяла черква в навечерието на Априлското въстание. Бойчо Огнянов се завръща и се включва в подготовката на бунта."),
        new("Чичовци", "Иван Вазов", "bg", BookFormat.Paperback, 128, "#A0522D", "Classics"),
        new("Тютюн", "Димитър Димов", "bg", BookFormat.Hardcover, 712, "#B8860B", "Classics", "Сага за тютюневия бизнес и съдбите на Борис Морев и Ирина в бурните години преди и по време на войната."),
        new("Бай Ганьо", "Алеко Константинов", "bg", BookFormat.Paperback, 160, "#556B2F", "Classics"),
        new("Железният светилник", "Димитър Талев", "bg", BookFormat.Hardcover, 520, "#2F4F4F", "Classics"),
        new("Време разделно", "Антон Дончев", "bg", BookFormat.Paperback, 480, "#3E2723", "Classics"),
        new("Pride and Prejudice", "Jane Austen", "en", BookFormat.Paperback, 432, "#D8A7B1", "Classics", "Elizabeth Bennet trades barbs with the proud Mr Darcy while her mother schemes to marry off five daughters."),
        new("Jane Eyre", "Charlotte Brontë", "en", BookFormat.MassMarket, 532, "#5D3A6B", "Classics"),
        new("Moby-Dick", "Herman Melville", "en", BookFormat.Hardcover, 635, "#1C3D5A", "Classics"),
        new("Les Misérables", "Victor Hugo", "en", BookFormat.Ebook, 1463, "#3A3A3A", "Classics"),
        new("Анна Каренина", "Лев Толстой", "bg", BookFormat.Audiobook, null, "#7B2D26", "Classics", "Анна напуска съпруга си заради граф Вронски и плаща висока цена в обществото на Петербург. Паралелно Левин търси смисъла на живота в селото."),

        // Science fiction
        new("Dune", "Frank Herbert", "en", BookFormat.Paperback, 688, "#D2691E", "Science Fiction", "On the desert planet Arrakis, young Paul Atreides is drawn into a struggle over the most valuable substance in the universe."),
        new("The Left Hand of Darkness", "Ursula K. Le Guin", "en", BookFormat.MassMarket, 304, "#E6E6E6", "Science Fiction"),
        new("Foundation", "Isaac Asimov", "en", BookFormat.MassMarket, 255, "#1E90FF", "Science Fiction"),
        new("Пикник край пътя", "Аркадий и Борис Стругацки", "bg", BookFormat.Paperback, 224, "#6E8B3D", "Science Fiction"),
        new("Project Hail Mary", "Andy Weir", "en", BookFormat.Audiobook, null, "#F4C430", "Science Fiction"),
        new("Neuromancer", "William Gibson", "en", BookFormat.Ebook, 271, "#00A3A3", "Science Fiction"),
        new("Соларис", "Станислав Лем", "bg", BookFormat.Hardcover, 240, "#4B0082", "Science Fiction"),

        // Mystery & Thriller
        new("The Hound of the Baskervilles", "Arthur Conan Doyle", "en", BookFormat.Paperback, 256, "#8B0000", "Mystery & Thriller", "Sherlock Holmes and Dr Watson investigate a family curse and a spectral hound on the moors of Dartmoor."),
        new("Убийството на Роджър Акройд", "Агата Кристи", "bg", BookFormat.Paperback, 288, "#2E8B57", "Mystery & Thriller"),
        new("The Girl with the Dragon Tattoo", "Stieg Larsson", "en", BookFormat.MassMarket, 590, "#111111", "Mystery & Thriller"),
        new("Gone Girl", "Gillian Flynn", "en", BookFormat.Ebook, 432, "#5A6E7F", "Mystery & Thriller"),
        new("The Silent Patient", "Alex Michaelides", "en", BookFormat.Audiobook, null, "#20B2AA", "Mystery & Thriller"),

        // Literary fiction
        new("Norwegian Wood", "Haruki Murakami", "en", BookFormat.Paperback, 296, "#2E7D32", "Literary Fiction"),
        new("Физика на тъгата", "Георги Господинов", "bg", BookFormat.Paperback, 352, "#87CEEB", "Literary Fiction", "Разказвачът може да влиза в чужди спомени и събира тъгите на няколко поколения в един лабиринт от истории."),
        new("Времеубежище", "Георги Господинов", "bg", BookFormat.Hardcover, 336, "#FF8C00", "Literary Fiction"),
        new("The Remains of the Day", "Kazuo Ishiguro", "en", BookFormat.Hardcover, 245, "#C2B280", "Literary Fiction"),
        new("Klara and the Sun", "Kazuo Ishiguro", "en", BookFormat.Ebook, 303, "#FFD54F", "Literary Fiction"),

        // History
        new("Sapiens", "Yuval Noah Harari", "en", BookFormat.Hardcover, 443, "#C62828", "History"),
        new("История на България", "Колектив", "bg", BookFormat.Hardcover, 640, "#0B3D91", "History"),
        new("SPQR", "Mary Beard", "en", BookFormat.Paperback, 608, "#B22222", "History"),
        new("The Guns of August", "Barbara W. Tuchman", "en", BookFormat.MassMarket, 511, "#4E5B31", "History"),

        // Children's
        new("Малкият принц", "Антоан дьо Сент-Екзюпери", "bg", BookFormat.Hardcover, 96, "#1565C0", "Children's", "Малкият принц разказва на един пилот в пустинята за своята роза, за планетите и за това, че най-същественото е невидимо за очите."),
        new("Winnie-the-Pooh", "A. A. Milne", "en", BookFormat.Hardcover, 161, "#F9A825", "Children's"),
        new("Приказки", "Ангел Каралийчев", "bg", BookFormat.Paperback, 144, "#E57373", "Children's"),
        new("Matilda", "Roald Dahl", "en", BookFormat.Paperback, 240, "#7E57C2", "Children's"),

        // Poetry
        new("Стихотворения", "Христо Ботев", "bg", BookFormat.Paperback, 120, "#5D4037", "Poetry"),
        new("Leaves of Grass", "Walt Whitman", "en", BookFormat.Hardcover, 456, "#689F38", "Poetry"),
        new("Избрано", "Пейо Яворов", "bg", BookFormat.Ebook, 200, "#37474F", "Poetry"),

        // Biography & Memoir
        new("Educated", "Tara Westover", "en", BookFormat.Paperback, 352, "#90A4AE", "Biography & Memoir"),
        new("Steve Jobs", "Walter Isaacson", "en", BookFormat.Audiobook, null, "#F5F5F5", "Biography & Memoir"),
        new("Записки по българските въстания", "Захари Стоянов", "bg", BookFormat.Hardcover, 704, "#8D6E63", "Biography & Memoir"),

        // Romance
        new("Outlander", "Diana Gabaldon", "en", BookFormat.MassMarket, 850, "#AD1457", "Romance"),
        new("Me Before You", "Jojo Moyes", "en", BookFormat.Paperback, 369, "#F48FB1", "Romance"),
        new("Нормални хора", "Сали Руни", "bg", BookFormat.Paperback, 272, "#80CBC4", "Romance"),

        // Horror
        new("Dracula", "Bram Stoker", "en", BookFormat.Paperback, 418, "#4A0E0E", "Horror"),
        new("Сиянието", "Стивън Кинг", "bg", BookFormat.MassMarket, 512, "#BF360C", "Horror"),

        // Self-help
        new("Atomic Habits", "James Clear", "en", BookFormat.Hardcover, 320, "#FAFAFA", "Self-help"),
        new("Thinking, Fast and Slow", "Daniel Kahneman", "en", BookFormat.Ebook, 499, "#FFEB3B", "Self-help"),

        // Comics & Graphic Novels
        new("Maus", "Art Spiegelman", "en", BookFormat.Paperback, 296, "#212121", "Comics & Graphic Novels"),
        new("Persepolis", "Marjane Satrapi", "en", BookFormat.Paperback, 341, "#ECEFF1", "Comics & Graphic Novels"),
    ];

    public static int Count => Entries.Length;

    /// <summary>
    /// Inserts the demo books if the library has none. <paramref name="extraFantasyCopies"/> repeats the Fantasy
    /// shelf that many more times (to exercise genres that grow into several bookcases). Returns books inserted.
    /// </summary>
    public static int SeedIfEmpty(LibraryDatabase database, TimeProvider? clock = null, int extraFantasyCopies = 0)
    {
        ArgumentNullException.ThrowIfNull(database);
        var books = new BookRepository(database);
        if (books.GetAll().Count > 0)
        {
            return 0;
        }

        var genres = new GenreRepository(database).GetAll().ToDictionary(g => g.Name, g => g.Id, StringComparer.Ordinal);
        var otherId = new GenreRepository(database).GetOther().Id;
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var inserted = 0;
        var entries = Entries.Concat(Enumerable.Range(0, extraFantasyCopies).SelectMany(_ => Entries.Where(e => e.Genre == "Fantasy")));
        foreach (var entry in entries)
        {
            books.Insert(new Book
            {
                Title = entry.Title,
                Authors = entry.Authors,
                Language = entry.Language,
                Format = entry.Format,
                Source = BookSource.Manual,
                PageCount = entry.Pages,
                SpineColor = Rgb.ParseHex(entry.Color),
                GenreId = genres.TryGetValue(entry.Genre, out var id) ? id : otherId,
                Summary = entry.Summary,
                AddedAt = now.AddMinutes(-inserted),
            });
            inserted++;
        }

        return inserted;
    }
}
