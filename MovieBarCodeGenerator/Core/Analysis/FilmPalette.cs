//Copyright 2026 MovieBarCodeGenerator contributors

//This file is part of MovieBarCodeGenerator.

//This program is free software: you can redistribute it and/or modify
//it under the terms of the GNU General Public License as published by
//the Free Software Foundation, either version 3 of the License, or
//(at your option) any later version.

//This program is distributed in the hope that it will be useful,
//but WITHOUT ANY WARRANTY; without even the implied warranty of
//MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//GNU General Public License for more details.

//You should have received a copy of the GNU General Public License
//along with this program.  If not, see <http://www.gnu.org/licenses/>.

using MovieBarCodeGenerator.Core.Colour;
using System.Collections.Generic;

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>A film, or an episode of a season, that a palette is taken from.</summary>
public class PaletteFilm
{
    public MovieAnalysis Analysis { get; set; }
    /// <summary>Null for all of it.</summary>
    public FilmRange Range { get; set; }
    /// <summary>Openings, credits and logos to leave out; may be null.</summary>
    public IReadOnlyList<Cut> Cuts { get; set; }
    public string Name { get; set; }
}

public class PaletteColor
{
    public byte R { get; set; }
    public byte G { get; set; }
    public byte B { get; set; }
    /// <summary>Share among the chosen colors, 0 to 1.</summary>
    public double Weight { get; set; }
    /// <summary>Where the color fills most of the picture: which film, and the second in it.</summary>
    public int Film { get; set; }
    public double Time { get; set; }
    public string Hex => $"#{R:x2}{G:x2}{B:x2}";
}

public class FilmPalette
{
    public string Name { get; set; }
    public int? Year { get; set; }
    public PaletteColor Ground { get; set; }
    public PaletteColor Light { get; set; }
    public List<PaletteColor> Colors { get; } = new();
}

/// <summary>
/// The striking colors of a film, from the pixels of the sampled frames (not from bar averages): strong
/// colors weigh more, but each must be there for a real share of the time, and they must differ clearly.
/// </summary>
public class PaletteFinder
{
    public const int Fewest = 4, Most = 8;
    private const int Bins = 32 * 32 * 32, Clusters = 40;

    private class Cluster
    {
        public double L, A, B;
        public byte Red, Green, Blue;
        public double Share, Time, Best;
        public int BestFilm;
        public double BestTime;
        public double Chroma => Math.Sqrt(A * A + B * B);
    }

    private readonly List<Cluster> _clusters = new();
    private PaletteColor _ground, _light;

    public PaletteFinder(IReadOnlyList<PaletteFilm> films)
    {
        var samples = new List<(int Film, AnalysisSample Sample)>();
        for (int f = 0; f < films.Count; f++)
        {
            var film = films[f];
            samples.AddRange(film.Analysis.Samples
                .Where(s => film.Range == null || s.Time >= film.Range.Start && s.Time <= film.Range.End)
                .Where(s => film.Cuts == null || !film.Cuts.Any(c => s.Time >= c.Start && s.Time < c.End))
                .Select(s => (f, s)));
        }
        if (samples.Count == 0)
            throw new ParameterValidationException("There is no picture to take colors from.");

        // A season has far more pixels than a palette needs: look at about six million.
        var stride = (int)Math.Max(1, samples.Sum(x => (long)x.Sample.Thumbnail.Length / 3) / 6_000_000);
        var count = new long[Bins];
        var red = new long[Bins];
        var green = new long[Bins];
        var blue = new long[Bins];
        foreach (var (_, sample) in samples)
        {
            var pixels = sample.Thumbnail;
            for (int i = 0; i + 2 < pixels.Length; i += 3 * stride)
            {
                var bin = BinOf(pixels, i);
                count[bin]++;
                red[bin] += pixels[i];
                green[bin] += pixels[i + 1];
                blue[bin] += pixels[i + 2];
            }
        }

        var used = Enumerable.Range(0, Bins).Where(i => count[i] > 0).ToArray();
        var total = (double)used.Sum(i => count[i]);
        var lab = new double[used.Length][];
        var weight = new double[used.Length];
        var rgb = new (byte R, byte G, byte B)[used.Length];
        for (int n = 0; n < used.Length; n++)
        {
            var i = used[n];
            rgb[n] = ((byte)(red[i] / count[i]), (byte)(green[i] / count[i]), (byte)(blue[i] / count[i]));
            ColorSpaces.ToOklab(ColorSpaces.ToLinear(rgb[n].R), ColorSpaces.ToLinear(rgb[n].G), ColorSpaces.ToLinear(rgb[n].B),
                out var l, out var a, out var b);
            lab[n] = new double[] { l, a, b };
            weight[n] = count[i] * Math.Pow(Math.Sqrt(a * a + b * b) + 0.02, 1.5);
        }

        var owner = KMeans(lab, weight, Math.Min(Clusters, used.Length));
        var clusterOfBin = new int[Bins];
        var groups = Enumerable.Range(0, used.Length).GroupBy(n => owner[n]).ToList();
        foreach (var group in groups)
        {
            double sum = group.Sum(n => weight[n]), l = 0, a = 0, b = 0;
            foreach (var n in group)
            {
                l += lab[n][0] * weight[n] / sum;
                a += lab[n][1] * weight[n] / sum;
                b += lab[n][2] * weight[n] / sum;
            }
            // The color shown is one the film has: the common pixel color nearest to the middle of the group.
            var share = group.Sum(n => count[used[n]]) / total;
            var enough = group.Max(n => count[used[n]]) / 20;
            var nearest = group.Where(n => count[used[n]] >= enough)
                .OrderBy(n => Square(lab[n][0] - l) + Square(lab[n][1] - a) + Square(lab[n][2] - b)).First();
            foreach (var n in group)
                clusterOfBin[used[n]] = _clusters.Count;
            _clusters.Add(new Cluster
            {
                L = lab[nearest][0], A = lab[nearest][1], B = lab[nearest][2],
                Red = rgb[nearest].R, Green = rgb[nearest].G, Blue = rgb[nearest].B, Share = share,
            });
        }

        // How long each is really there, and where it is strongest.
        var here = new int[_clusters.Count];
        foreach (var (film, sample) in samples)
        {
            Array.Clear(here, 0, here.Length);
            var pixels = sample.Thumbnail;
            var seen = 0;
            for (int i = 0; i + 2 < pixels.Length; i += 3 * stride)
            {
                here[clusterOfBin[BinOf(pixels, i)]]++;
                seen++;
            }
            for (int c = 0; c < here.Length; c++)
            {
                var cover = (double)here[c] / seen;
                if (cover >= 0.02)
                    _clusters[c].Time += 1.0 / samples.Count;
                if (cover > _clusters[c].Best)
                    (_clusters[c].Best, _clusters[c].BestFilm, _clusters[c].BestTime) = (cover, film, sample.Time);
            }
        }

        // One near black and one near white of the film.
        PaletteColor Extreme(Func<double[], bool> near, Func<IEnumerable<int>, IEnumerable<int>> furthest)
        {
            var all = Enumerable.Range(0, used.Length);
            var candidates = all.Where(n => near(lab[n])).ToList();
            var pick = candidates.Count > 0 && candidates.Sum(n => count[used[n]]) >= total * 0.0005
                ? candidates.OrderByDescending(n => count[used[n]]).First()
                : furthest(all.Where(n => count[used[n]] >= total * 0.0002).DefaultIfEmpty(0)).First();
            return new PaletteColor { R = rgb[pick].R, G = rgb[pick].G, B = rgb[pick].B };
        }
        _ground = Extreme(c => c[0] < 0.22, x => x.OrderBy(n => lab[n][0]));
        // Near white, not a bright yellow.
        _light = Extreme(c => c[0] > 0.86 && Math.Sqrt(c[1] * c[1] + c[2] * c[2]) < 0.06,
            x => x.OrderByDescending(n => lab[n][0] - 2 * Math.Sqrt(lab[n][1] * lab[n][1] + lab[n][2] * lab[n][2])));
    }

    private static int BinOf(byte[] pixels, int i) => (pixels[i] >> 3) << 10 | (pixels[i + 1] >> 3) << 5 | pixels[i + 2] >> 3;

    private static double Square(double x) => x * x;

    private static int[] KMeans(double[][] points, double[] weight, int k)
    {
        double Distance(double[] p, double[] q) => 0.6 * Square(p[0] - q[0]) + Square(p[1] - q[1]) + Square(p[2] - q[2]);

        // Start far apart, so that a small but vivid color gets a group of its own. No chance involved.
        var means = new List<double[]> { points[Array.IndexOf(weight, weight.Max())] };
        var away = points.Select(p => Distance(p, means[0])).ToArray();
        while (means.Count < k)
        {
            var next = 0;
            for (int n = 1; n < points.Length; n++)
            {
                if (away[n] * Math.Sqrt(weight[n]) > away[next] * Math.Sqrt(weight[next]))
                    next = n;
            }
            means.Add(points[next]);
            for (int n = 0; n < points.Length; n++)
                away[n] = Math.Min(away[n], Distance(points[n], means[means.Count - 1]));
        }

        var owner = new int[points.Length];
        for (int round = 0; round < 20; round++)
        {
            for (int n = 0; n < points.Length; n++)
            {
                var best = double.MaxValue;
                for (int j = 0; j < means.Count; j++)
                {
                    var d = Distance(points[n], means[j]);
                    if (d < best)
                        (best, owner[n]) = (d, j);
                }
            }
            var sums = means.Select(_ => new double[4]).ToArray();
            for (int n = 0; n < points.Length; n++)
            {
                for (int c = 0; c < 3; c++)
                    sums[owner[n]][c] += points[n][c] * weight[n];
                sums[owner[n]][3] += weight[n];
            }
            for (int j = 0; j < means.Count; j++)
            {
                if (sums[j][3] > 0)
                    means[j] = new[] { sums[j][0] / sums[j][3], sums[j][1] / sums[j][3], sums[j][2] / sums[j][3] };
            }
        }
        return owner;
    }

    private static bool Differ(Cluster a, byte r, byte g, byte b, double by)
    {
        ColorSpaces.ToOklab(ColorSpaces.ToLinear(r), ColorSpaces.ToLinear(g), ColorSpaces.ToLinear(b), out var l, out var x, out var y);
        return Math.Sqrt(Square((a.L - l) * 0.7) + Square((a.A - x) * 1.6) + Square((a.B - y) * 1.6)) > by;
    }

    /// <param name="howMany">4 to 8.</param>
    /// <param name="striking">0 for the most common colors, 1 for the most striking.</param>
    /// <param name="locked">Colors to keep, in any order.</param>
    /// <param name="rejected">Colors not to offer again.</param>
    public FilmPalette Find(
        int howMany, double striking, IReadOnlyList<PaletteColor> locked = null, IReadOnlyList<PaletteColor> rejected = null)
    {
        howMany = Math.Min(Most, Math.Max(Fewest, howMany));
        striking = Math.Min(1, Math.Max(0, striking));
        var candidates = _clusters.Where(x => x.Share >= 0.0008 && x.Time >= 0.01).ToList();
        if (candidates.Count < howMany)
            candidates = _clusters.ToList();
        var common = candidates.Select(x => x.Share).DefaultIfEmpty(1).Max();
        double Vivid(Cluster x) => x.Chroma * Math.Pow(x.Share + 0.002, 0.22) + 1e-6;
        var vivid = candidates.Select(Vivid).DefaultIfEmpty(1).Max();
        double Score(Cluster x)
        {
            // Skin and greys are most of most films: size alone must not put them first.
            var plain = (1 - 0.6 * Grade.SkinShare(x.A, x.B)) * Math.Min(1, Math.Max(0.15, x.Chroma / 0.06));
            return Math.Pow(x.Share / common, 1 - striking) * Math.Pow(Vivid(x) / vivid, striking) * Math.Pow(plain, 2 - striking);
        }

        var chosen = (locked ?? new PaletteColor[0]).Take(howMany)
            .Select(x => (Color: x, Cluster: Nearest(x))).ToList();
        foreach (var apart in new[] { 0.13, 0.08, 0.04, 0.0 })
        {
            foreach (var cluster in candidates.OrderByDescending(Score))
            {
                if (chosen.Count >= howMany)
                    break;
                if (chosen.All(x => Differ(cluster, x.Color.R, x.Color.G, x.Color.B, apart))
                    && (rejected == null || rejected.All(x => Differ(cluster, x.R, x.G, x.B, 0.01))))
                {
                    chosen.Add((Of(cluster), cluster));
                }
            }
        }

        var result = new FilmPalette { Ground = _ground, Light = _light };
        var sum = chosen.Sum(x => x.Cluster.Share);
        foreach (var (color, cluster) in chosen.OrderByDescending(x => x.Cluster.Share))
        {
            var entry = Of(cluster);
            (entry.R, entry.G, entry.B) = (color.R, color.G, color.B);
            entry.Weight = sum > 0 ? cluster.Share / sum : 0;
            result.Colors.Add(entry);
        }
        return result;
    }

    private Cluster Nearest(PaletteColor color) => _clusters.OrderBy(x =>
        Square(x.Red - color.R) + Square(x.Green - color.G) + Square(x.Blue - color.B)).First();

    private static PaletteColor Of(Cluster x) =>
        new() { R = x.Red, G = x.Green, B = x.Blue, Film = x.BestFilm, Time = x.BestTime };
}
