namespace LibraryDisplay.Core.Layout;

/// <summary>One bookcase unit in the carousel row.</summary>
public sealed record CarouselUnit(int Index, long GenreId, int UnitInGenre, double CenterXMm);

/// <summary>
/// The row of bookcase units (spec §3.1): units of one genre stand side by side, genres are separated by a gap.
/// The camera centres on one unit at a time; no wrap-around. Positions are millimetres, unit 0 centred at 0.
/// </summary>
public sealed class CarouselModel
{
    public const double DefaultGenreGapMm = 120;

    private readonly List<CarouselUnit> _units = [];

    public CarouselModel(IEnumerable<GenreSection> sections, BookcaseUnitSpec spec, double genreGapMm = DefaultGenreGapMm)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(spec);
        UnitWidthMm = spec.OuterWidthMm;
        GenreGapMm = genreGapMm;
        var x = 0.0;
        foreach (var section in sections)
        {
            for (var u = 0; u < section.UnitCount; u++)
            {
                if (_units.Count > 0)
                {
                    x += UnitWidthMm + (u == 0 ? genreGapMm : 0);
                }

                _units.Add(new CarouselUnit(_units.Count, section.Genre.Id, u, x));
            }
        }
    }

    public IReadOnlyList<CarouselUnit> Units => _units;
    public int Count => _units.Count;
    public double UnitWidthMm { get; }
    public double GenreGapMm { get; }

    public double CenterOf(int unitIndex) => _units[Clamp(unitIndex)].CenterXMm;

    public int Clamp(int unitIndex) => _units.Count == 0 ? 0 : Math.Clamp(unitIndex, 0, _units.Count - 1);

    /// <summary>First unit of a genre, or null when the genre has no books (hidden).</summary>
    public int? FirstUnitOf(long genreId)
    {
        var unit = _units.Find(u => u.GenreId == genreId);
        return unit?.Index;
    }

    /// <summary>The unit whose centre is nearest a camera position.</summary>
    public int NearestUnit(double cameraXMm)
    {
        if (_units.Count == 0)
        {
            return 0;
        }

        var best = 0;
        for (var i = 1; i < _units.Count; i++)
        {
            if (Math.Abs(_units[i].CenterXMm - cameraXMm) < Math.Abs(_units[best].CenterXMm - cameraXMm))
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>The unit standing at a horizontal position (within its outer width), or null (genre gaps, ends).</summary>
    public int? UnitAt(double xMm)
    {
        var nearest = NearestUnit(xMm);
        return _units.Count > 0 && Math.Abs(_units[nearest].CenterXMm - xMm) <= UnitWidthMm / 2 ? nearest : null;
    }

    /// <summary>Gap in front of each unit (0 inside a genre, the genre gap between genres) — used by travel sampling.</summary>
    public double GapBefore(int unitIndex) =>
        unitIndex <= 0 || unitIndex >= _units.Count ? 0 : (_units[unitIndex].UnitInGenre == 0 ? GenreGapMm : 0);
}
