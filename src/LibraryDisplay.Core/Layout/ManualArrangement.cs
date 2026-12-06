namespace LibraryDisplay.Core.Layout;

/// <summary>Where the owner put a book: slot = unit × shelves + shelf (0 = top shelf of the first unit), position on that shelf.</summary>
public readonly record struct ShelfSlot(int Slot, int Position);

/// <summary>Pure rules for the owner's own arrangement (spec §12.3).</summary>
public static class ManualArrangement
{
    /// <summary>Freezes what is on screen: each book keeps its shelf and its left-to-right position.</summary>
    public static Dictionary<long, ShelfSlot> FromPlacements(IEnumerable<BookPlacement> placements, int shelfCount)
    {
        ArgumentNullException.ThrowIfNull(placements);
        var result = new Dictionary<long, ShelfSlot>();
        foreach (var shelf in placements.GroupBy(p => (p.UnitIndex * shelfCount) + p.Shelf))
        {
            var position = 0;
            foreach (var placement in shelf.OrderBy(p => p.XMm))
            {
                result[placement.BookId] = new ShelfSlot(shelf.Key, position++);
            }
        }

        return result;
    }

    /// <summary>
    /// Moves <paramref name="bookId"/> to <paramref name="targetSlot"/> before the book now at
    /// <paramref name="targetIndex"/> (clamped; an index past the end appends). Positions are renumbered 0..n−1 on
    /// both shelves; other shelves are untouched.
    /// </summary>
    public static Dictionary<long, ShelfSlot> Move(IReadOnlyDictionary<long, ShelfSlot> current, long bookId, int targetSlot, int targetIndex)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentOutOfRangeException.ThrowIfNegative(targetSlot);
        var result = current.ToDictionary(kv => kv.Key, kv => kv.Value);
        int? sourceSlot = result.TryGetValue(bookId, out var from) ? from.Slot : null;
        result.Remove(bookId);

        var target = ShelfOrder(result, targetSlot);
        target.Insert(Math.Clamp(targetIndex, 0, target.Count), bookId);
        Renumber(result, targetSlot, target);

        if (sourceSlot is { } source && source != targetSlot)
        {
            Renumber(result, source, ShelfOrder(result, source));
        }

        return result;
    }

    /// <summary>Slot number of a shelf in the genre's <paramref name="unitInGenre"/>-th unit.</summary>
    public static int SlotOf(int unitInGenre, int shelf, int shelfCount) => (unitInGenre * shelfCount) + shelf;

    /// <summary>
    /// Where a book dropped at <paramref name="xMm"/> goes on a shelf: the number of other books on that shelf
    /// whose centre lies left of the drop point (the moving book itself is skipped).
    /// </summary>
    public static int InsertionIndex(IEnumerable<BookPlacement> shelfBooks, double xMm, long movingBookId)
    {
        ArgumentNullException.ThrowIfNull(shelfBooks);
        return shelfBooks.Count(p => p.BookId != movingBookId && p.XMm + (p.ShelfThicknessMm / 2) < xMm);
    }

    /// <summary>True when two arrangements put every book in the same place.</summary>
    public static bool SameAs(IReadOnlyDictionary<long, ShelfSlot> a, IReadOnlyDictionary<long, ShelfSlot> b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var other) && other == kv.Value);
    }

    private static List<long> ShelfOrder(Dictionary<long, ShelfSlot> slots, int slot) =>
        slots.Where(kv => kv.Value.Slot == slot).OrderBy(kv => kv.Value.Position).ThenBy(kv => kv.Key).Select(kv => kv.Key).ToList();

    private static void Renumber(Dictionary<long, ShelfSlot> slots, int slot, List<long> order)
    {
        for (var i = 0; i < order.Count; i++)
        {
            slots[order[i]] = new ShelfSlot(slot, i);
        }
    }
}
