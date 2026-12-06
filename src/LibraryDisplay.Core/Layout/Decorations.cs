namespace LibraryDisplay.Core.Layout;

/// <summary>Shelf decorations (spec §12.2). Brick figures are generic toy-brick builds.</summary>
public enum DecorationKind
{
    Bookend,
    Plant,
    Succulent,
    Candles,
    Lamp,
    Globe,
    Hourglass,
    Frame,
    BookStack,
    BrickSnowman,
    BrickTree,
    BrickRobot,
    BrickDuck,
}

/// <summary>A decoration standing on a shelf: unit within the genre, shelf (0 = top), left edge from the unit's inner left.</summary>
public sealed record DecorationPlacement(DecorationKind Kind, int UnitIndex, int Shelf, double XMm, double WidthMm, bool Mirrored, int Variant);

/// <summary>Footprint widths and how often each decoration is picked.</summary>
public static class DecorationCatalog
{
    public static double WidthMm(DecorationKind kind) => kind switch
    {
        DecorationKind.Bookend => 14,
        DecorationKind.Plant => 100,
        DecorationKind.Succulent => 70,
        DecorationKind.Candles => 85,
        DecorationKind.Lamp => 125,
        DecorationKind.Globe => 120,
        DecorationKind.Hourglass => 60,
        DecorationKind.Frame => 130,
        DecorationKind.BookStack => 200,
        DecorationKind.BrickSnowman => 80,
        DecorationKind.BrickTree => 80,
        DecorationKind.BrickRobot => 80,
        DecorationKind.BrickDuck => 105,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>Free-standing decorations and their pick weights (bookends are placed separately).</summary>
    public static IReadOnlyList<(DecorationKind Kind, int Weight)> Pool { get; } =
    [
        (DecorationKind.Plant, 3),
        (DecorationKind.Succulent, 3),
        (DecorationKind.Candles, 2),
        (DecorationKind.Lamp, 2),
        (DecorationKind.Globe, 1),
        (DecorationKind.Hourglass, 1),
        (DecorationKind.Frame, 2),
        (DecorationKind.BookStack, 2),
        (DecorationKind.BrickSnowman, 2),
        (DecorationKind.BrickTree, 1),
        (DecorationKind.BrickRobot, 1),
        (DecorationKind.BrickDuck, 1),
    ];
}

/// <summary>
/// Places decorations in free shelf space (spec §12.2): a bookend at the open end of every book run that has room,
/// then one to three items in the remaining space, never overlapping books. Deterministic per genre/unit/shelf, so
/// the shelves look the same every start. At most one lamp per unit; no kind twice on a shelf.
/// </summary>
public static class DecorationPlanner
{
    public const double BookendRoomMm = 60;
    public const double BreathingMm = 30;
    public const double MinItemSpaceMm = 70;

    public static IReadOnlyList<DecorationPlacement> Plan(long genreId, int unitCount, IReadOnlyList<BookPlacement> books, BookcaseUnitSpec spec)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(spec);
        var result = new List<DecorationPlacement>();
        var byShelf = books.GroupBy(b => (b.UnitIndex, b.Shelf)).ToDictionary(g => g.Key, g => g.ToList());

        for (var unit = 0; unit < unitCount; unit++)
        {
            var lampUsed = false;
            for (var shelf = 0; shelf < spec.ShelfCount; shelf++)
            {
                var random = new StableRandom(genreId, unit, shelf);
                double spanStart = 0, spanEnd = spec.InnerWidthMm;
                var empty = !byShelf.TryGetValue((unit, shelf), out var run);
                if (!empty)
                {
                    var left = run!.Min(b => b.XMm);
                    var right = run!.Max(b => b.XMm + b.ShelfThicknessMm);
                    var roomLeft = left;
                    var roomRight = spec.InnerWidthMm - right;
                    var bookend = DecorationCatalog.WidthMm(DecorationKind.Bookend);
                    if (Math.Max(roomLeft, roomRight) < BookendRoomMm)
                    {
                        continue;
                    }

                    if (roomRight >= roomLeft)
                    {
                        result.Add(new DecorationPlacement(DecorationKind.Bookend, unit, shelf, right + spec.GapBetweenBooksMm, bookend, Mirrored: false, random.Next(2)));
                        spanStart = right + spec.GapBetweenBooksMm + bookend + BreathingMm;
                    }
                    else
                    {
                        result.Add(new DecorationPlacement(DecorationKind.Bookend, unit, shelf, left - spec.GapBetweenBooksMm - bookend, bookend, Mirrored: true, random.Next(2)));
                        spanEnd = left - spec.GapBetweenBooksMm - bookend - BreathingMm;
                    }
                }

                var space = spanEnd - spanStart;
                if (space < MinItemSpaceMm)
                {
                    continue;
                }

                var count = empty ? (space > 650 ? 3 : 2) : (space >= 380 ? 2 : 1);
                if (!empty && count == 2 && random.Next(4) == 0)
                {
                    count = 1; // leave some shelves airy
                }

                var picked = new List<DecorationKind>();
                var used = 0.0;
                for (var i = 0; i < count; i++)
                {
                    var room = space - used - (picked.Count * BreathingMm);
                    var candidates = DecorationCatalog.Pool
                        .Where(c => DecorationCatalog.WidthMm(c.Kind) <= room
                            && !picked.Contains(c.Kind)
                            && !(c.Kind == DecorationKind.Lamp && lampUsed))
                        .ToList();
                    if (candidates.Count == 0)
                    {
                        break;
                    }

                    var kind = random.Pick(candidates);
                    picked.Add(kind);
                    used += DecorationCatalog.WidthMm(kind);
                    lampUsed |= kind == DecorationKind.Lamp;
                }

                // Spread the picked items over the span with equal slack between them (a little jitter).
                var slack = (space - used) / (picked.Count + 1);
                var x = spanStart;
                foreach (var kind in picked)
                {
                    var jitter = (random.NextDouble() - 0.5) * slack * 0.5;
                    var width = DecorationCatalog.WidthMm(kind);
                    var left = Math.Clamp(x + slack + jitter, spanStart, spanEnd - width);
                    result.Add(new DecorationPlacement(kind, unit, shelf, left, width, random.Next(2) == 1, random.Next(4)));
                    x = left + width;
                }
            }
        }

        return result;
    }

    /// <summary>SplitMix64 seeded from genre/unit/shelf — stable across runs and platforms (unlike string hashes).</summary>
    private struct StableRandom(long genreId, int unit, int shelf)
    {
        private ulong _state = Mix((ulong)genreId * 0x9E3779B97F4A7C15UL ^ ((ulong)unit << 32) ^ (ulong)shelf);

        public int Next(int maxExclusive) => (int)(NextULong() % (ulong)maxExclusive);

        public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

        public DecorationKind Pick(IReadOnlyList<(DecorationKind Kind, int Weight)> candidates)
        {
            var total = candidates.Sum(c => c.Weight);
            var roll = Next(total);
            foreach (var (kind, weight) in candidates)
            {
                if (roll < weight)
                {
                    return kind;
                }

                roll -= weight;
            }

            return candidates[^1].Kind;
        }

        private ulong NextULong()
        {
            _state += 0x9E3779B97F4A7C15UL;
            return Mix(_state);
        }

        private static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
