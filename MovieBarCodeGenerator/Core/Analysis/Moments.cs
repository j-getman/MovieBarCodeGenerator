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

using System.Collections.Generic;

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>
/// The moments of a film worth showing: spread over it, from longer shots, different in color from one
/// another, and not from credits, near black or blurred frames. Read from the scan alone.
/// </summary>
public static class Moments
{
    private class Look
    {
        public double Time, Score, R, G, B;
    }

    /// <summary>One moment in each of <paramref name="count"/> equal parts of the range that has a fit one.</summary>
    public static List<double> Pick(MovieAnalysis analysis, FilmRange range, int count)
    {
        var looks = Candidates(analysis, range);
        var result = new List<double>();
        var chosen = new List<Look>();
        for (int part = 0; part < count; part++)
        {
            double from = range.Start + range.Length * part / count, to = range.Start + range.Length * (part + 1) / count;
            Look best = null;
            var bestScore = 0.0;
            foreach (var look in looks.Where(x => x.Time >= from && x.Time < to))
            {
                var distance = chosen.Count == 0 ? 1 : chosen.Min(x => Math.Sqrt(
                    (x.R - look.R) * (x.R - look.R) + (x.G - look.G) * (x.G - look.G) + (x.B - look.B) * (x.B - look.B)));
                var score = look.Score * (0.05 + distance);
                if (score > bestScore)
                    (best, bestScore) = (look, score);
            }
            if (best == null)
                continue;
            chosen.Add(best);
            result.Add(best.Time);
        }
        return result;
    }

    private static List<Look> Candidates(MovieAnalysis analysis, FilmRange range)
    {
        var credits = CanvasTrim.Detect(analysis);
        var shots = CutDetector.Detect(analysis).OrderBy(x => x).ToList();
        shots.Insert(0, 0);
        shots.Add(analysis.Duration);
        var looks = new List<Look>();
        var shot = 0;
        foreach (var sample in analysis.Samples)
        {
            var time = sample.Time;
            while (shot + 2 < shots.Count && time >= shots[shot + 1])
                shot++;
            if (time < range.Start || time >= range.End || credits.Any(x => time >= x.Start && time <= x.End))
                continue;
            double length = shots[shot + 1] - shots[shot], into = time - shots[shot], left = shots[shot + 1] - time;
            var look = Measure(sample.Thumbnail, analysis.ThumbnailWidth, out var light, out var sharpness, out var chroma);
            if (light < 0.15 || sharpness < 0.006)
                continue;
            look.Time = time;
            // The middle of a shot, away from the fades and dissolves at its ends.
            var middle = length > 0 ? 0.3 + Math.Max(0, Math.Min(into, left)) / length : 1;
            look.Score = Math.Pow(Math.Max(0.5, length), 0.3) * Math.Pow(0.02 + chroma, 0.3) * middle;
            looks.Add(look);
        }
        return looks;
    }

    private static Look Measure(byte[] thumbnail, int width, out double light, out double sharpness, out double chroma)
    {
        double r = 0, g = 0, b = 0, edges = 0, colour = 0;
        var pixels = thumbnail.Length / 3;
        var lumas = new double[pixels];
        for (int i = 0; i < pixels; i++)
        {
            double pr = thumbnail[i * 3] / 255.0, pg = thumbnail[i * 3 + 1] / 255.0, pb = thumbnail[i * 3 + 2] / 255.0;
            r += pr;
            g += pg;
            b += pb;
            var luma = 0.21 * pr + 0.72 * pg + 0.07 * pb;
            // Change from the pixel to the left and the one above.
            if (i % width != 0)
                edges += Math.Abs(luma - lumas[i - 1]);
            if (i >= width)
                edges += Math.Abs(luma - lumas[i - width]);
            lumas[i] = luma;
            colour += Math.Max(pr, Math.Max(pg, pb)) - Math.Min(pr, Math.Min(pg, pb));
        }
        var look = new Look { R = r / pixels, G = g / pixels, B = b / pixels };
        light = 0.21 * look.R + 0.72 * look.G + 0.07 * look.B;
        sharpness = edges / pixels;
        chroma = colour / pixels;
        return look;
    }
}
