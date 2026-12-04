using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Colors;

/// <summary>
/// Picks a spine colour from a small cover image (spec §4.4): weighted k-means (k = 5) in OKLab with deterministic
/// seeding and 10 iterations; pixels in the left 12 % strip count twice (spines usually continue the cover's left
/// edge); cluster score = pixel share × (1 + chroma); the highest score wins.
/// </summary>
public static class SpineColorExtractor
{
    public const int ClusterCount = 5;
    public const int Iterations = 10;
    public const double LeftStripFraction = 0.12;
    private const byte MinAlpha = 128;

    /// <param name="rgba">Row-major RGBA8 pixels (the Godot layer passes a 64 × 96 downscale).</param>
    public static Rgb Extract(ReadOnlySpan<byte> rgba, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (rgba.Length < width * height * 4)
        {
            throw new ArgumentException($"Expected {width * height * 4} bytes of RGBA, got {rgba.Length}.", nameof(rgba));
        }

        var (points, weights) = Sample(rgba, width, height);
        if (points.Count == 0)
        {
            return Rgb.NeutralGrey;
        }

        var centroids = Seed(points, weights, Math.Min(ClusterCount, points.Count));
        var assignment = new int[points.Count];
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            Assign(points, centroids, assignment);
            if (!Update(points, weights, assignment, centroids))
            {
                break;
            }
        }

        Assign(points, centroids, assignment);
        var clusterWeight = new double[centroids.Count];
        var totalWeight = 0.0;
        for (var i = 0; i < points.Count; i++)
        {
            clusterWeight[assignment[i]] += weights[i];
            totalWeight += weights[i];
        }

        var bestIndex = -1;
        var bestScore = double.MinValue;
        for (var c = 0; c < centroids.Count; c++)
        {
            if (clusterWeight[c] <= 0)
            {
                continue;
            }

            var chroma = Math.Sqrt((centroids[c].A * centroids[c].A) + (centroids[c].B * centroids[c].B));
            var score = clusterWeight[c] / totalWeight * (1 + chroma);
            if (score > bestScore + 1e-12)
            {
                bestScore = score;
                bestIndex = c;
            }
        }

        return ColorSpaces.ToRgbClamped(centroids[bestIndex]);
    }

    private static (List<Oklab> Points, List<double> Weights) Sample(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var points = new List<Oklab>(width * height);
        var weights = new List<double>(width * height);
        var stripWidth = Math.Max(1, (int)Math.Round(width * LeftStripFraction));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var o = ((y * width) + x) * 4;
                if (rgba[o + 3] < MinAlpha)
                {
                    continue;
                }

                points.Add(ColorSpaces.ToOklab(new Rgb(rgba[o], rgba[o + 1], rgba[o + 2])));
                weights.Add(x < stripWidth ? 2.0 : 1.0);
            }
        }

        return (points, weights);
    }

    /// <summary>Deterministic farthest-point seeding, starting from the pixel nearest the weighted mean.</summary>
    private static List<Oklab> Seed(List<Oklab> points, List<double> weights, int k)
    {
        double l = 0, a = 0, b = 0, w = 0;
        for (var i = 0; i < points.Count; i++)
        {
            l += points[i].L * weights[i];
            a += points[i].A * weights[i];
            b += points[i].B * weights[i];
            w += weights[i];
        }

        var mean = new Oklab(l / w, a / w, b / w);
        var first = 0;
        var firstDistance = double.MaxValue;
        for (var i = 0; i < points.Count; i++)
        {
            var d = Distance(points[i], mean);
            if (d < firstDistance)
            {
                firstDistance = d;
                first = i;
            }
        }

        var centroids = new List<Oklab> { points[first] };
        var nearest = points.Select(p => Distance(p, points[first])).ToArray();
        while (centroids.Count < k)
        {
            var farthest = -1;
            var farthestDistance = 1e-9;
            for (var i = 0; i < points.Count; i++)
            {
                if (nearest[i] > farthestDistance)
                {
                    farthestDistance = nearest[i];
                    farthest = i;
                }
            }

            if (farthest < 0)
            {
                break; // fewer distinct colours than k
            }

            centroids.Add(points[farthest]);
            for (var i = 0; i < points.Count; i++)
            {
                nearest[i] = Math.Min(nearest[i], Distance(points[i], points[farthest]));
            }
        }

        return centroids;
    }

    private static void Assign(List<Oklab> points, List<Oklab> centroids, int[] assignment)
    {
        for (var i = 0; i < points.Count; i++)
        {
            var best = 0;
            var bestDistance = double.MaxValue;
            for (var c = 0; c < centroids.Count; c++)
            {
                var d = Distance(points[i], centroids[c]);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }

            assignment[i] = best;
        }
    }

    /// <summary>Moves centroids to their weighted means; returns false when nothing moved.</summary>
    private static bool Update(List<Oklab> points, List<double> weights, int[] assignment, List<Oklab> centroids)
    {
        var sums = new (double L, double A, double B, double W)[centroids.Count];
        for (var i = 0; i < points.Count; i++)
        {
            ref var s = ref sums[assignment[i]];
            s.L += points[i].L * weights[i];
            s.A += points[i].A * weights[i];
            s.B += points[i].B * weights[i];
            s.W += weights[i];
        }

        var moved = false;
        for (var c = 0; c < centroids.Count; c++)
        {
            if (sums[c].W <= 0)
            {
                continue;
            }

            var next = new Oklab(sums[c].L / sums[c].W, sums[c].A / sums[c].W, sums[c].B / sums[c].W);
            if (Distance(next, centroids[c]) > 1e-12)
            {
                moved = true;
            }

            centroids[c] = next;
        }

        return moved;
    }

    private static double Distance(Oklab x, Oklab y)
    {
        var dl = x.L - y.L;
        var da = x.A - y.A;
        var db = x.B - y.B;
        return (dl * dl) + (da * da) + (db * db);
    }
}
