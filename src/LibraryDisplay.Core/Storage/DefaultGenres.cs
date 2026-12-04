namespace LibraryDisplay.Core.Storage;

/// <summary>Genres created with a new library (spec §4.4), each with English + Bulgarian keywords.</summary>
public static class DefaultGenres
{
    public const string OtherName = "Other";

    public static IReadOnlyList<(string Name, string[] Keywords)> All { get; } =
    [
        ("Fantasy", ["fantasy", "magic", "dragons", "wizards", "фентъзи", "магия"]),
        ("Science Fiction", ["science fiction", "sci-fi", "scifi", "space opera", "dystopia", "cyberpunk", "научна фантастика", "фантастика", "антиутопия"]),
        ("Mystery & Thriller", ["mystery", "crime", "detective", "thriller", "suspense", "криминал", "криминален", "трилър", "детектив", "мистерия"]),
        ("Romance", ["romance", "love stories", "романс", "любовен роман", "любовни романи"]),
        ("Historical Fiction", ["historical fiction", "historical novel", "исторически роман", "историческа проза"]),
        ("Literary Fiction", ["literary fiction", "contemporary fiction", "literary", "художествена литература", "съвременна проза", "съвременен роман"]),
        ("Classics", ["classics", "classic literature", "класика", "класическа литература", "българска класика"]),
        ("Horror", ["horror", "ghost stories", "vampires", "ужаси", "хорър"]),
        ("Young Adult", ["young adult", "teen", "юношеска литература", "тийнейджърски"]),
        ("Children's", ["children's", "juvenile fiction", "juvenile literature", "picture books", "детска литература", "детски книги", "приказки"]),
        ("Biography & Memoir", ["biography", "autobiography", "memoir", "memoirs", "биография", "автобиография", "мемоари", "спомени"]),
        ("History", ["history", "world war", "military history", "история"]),
        ("Science & Nature", ["science", "nature", "physics", "biology", "astronomy", "mathematics", "наука", "природа", "физика", "биология", "астрономия", "научно-популярна"]),
        ("Self-help", ["self-help", "self help", "personal development", "psychology", "motivation", "самопомощ", "личностно развитие", "психология", "мотивация"]),
        ("Poetry", ["poetry", "poems", "verse", "поезия", "стихове", "стихотворения"]),
        ("Comics & Graphic Novels", ["comics", "graphic novels", "manga", "comic books", "комикси", "графичен роман", "манга"]),
        ("Non-fiction", ["nonfiction", "non-fiction", "essays", "business", "economics", "philosophy", "нехудожествена литература", "есета", "бизнес", "философия"]),
        (OtherName, []),
    ];
}
