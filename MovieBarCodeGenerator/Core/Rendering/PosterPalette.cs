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


using MovieBarCodeGenerator.Core.Analysis;
using System.Collections.Generic;
using System.Drawing;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>A few colours that stand for one or several films: vivid ones first, never two alike.</summary>
public class PosterPalette
{
    private const int Bits = 4;
    private readonly long[] _count = new long[1 << (3 * Bits)];
    private readonly long[,] _sum = new long[1 << (3 * Bits), 3];

    /// <summary>Add a film; only the drawn part counts.</summary>
    public void Add(MovieAnalysis analysis, FilmRange range = null)
    {
        foreach (var sample in analysis.Samples)
        {
            if (range != null && (sample.Time < range.Start || sample.Time > range.End))
                continue;
            for (int y = 4; y < MovieAnalysis.Rows; y += 8)
            {
                var r = ColorSpaces.ToSrgb(sample.Column[y * 3] / 65535.0);
                var g = ColorSpaces.ToSrgb(sample.Column[y * 3 + 1] / 65535.0);
                var b = ColorSpaces.ToSrgb(sample.Column[y * 3 + 2] / 65535.0);
                var bin = (r >> (8 - Bits)) << (2 * Bits) | (g >> (8 - Bits)) << Bits | b >> (8 - Bits);
                _count[bin]++;
                _sum[bin, 0] += r;
                _sum[bin, 1] += g;
                _sum[bin, 2] += b;
            }
        }
    }

    public IReadOnlyList<Color> Pick(int count = 6)
    {
        var total = _count.Sum();
        if (total == 0)
            return new Color[0];

        var colours = Enumerable.Range(0, _count.Length)
            .Where(x => _count[x] > total / 2000)
            .Select(x => (
                Colour: Color.FromArgb((int)(_sum[x, 0] / _count[x]), (int)(_sum[x, 1] / _count[x]), (int)(_sum[x, 2] / _count[x])),
                Share: (double)_count[x] / total))
            .OrderByDescending(x => Math.Pow(x.Share, 0.4) * (0.15 + Chroma(x.Colour)))
            .ToList();

        var picked = new List<Color>();
        // Ask for less difference if the film has few colours.
        foreach (var distance in new[] { 3600, 1200, 300 })
        {
            foreach (var (colour, _) in colours)
            {
                if (picked.Count < count && picked.All(x => Distance(x, colour) > distance))
                    picked.Add(colour);
            }
        }
        return picked.OrderBy(x => x.GetHue()).ToList();
    }

    private static double Chroma(Color c) => (Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B))) / 255.0;

    private static int Distance(Color a, Color b) =>
        (a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B);
}
