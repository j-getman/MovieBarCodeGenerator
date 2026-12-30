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
using System.Globalization;

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>How bright the lines of one frame are, one way: across (rows) or down (columns).</summary>
internal class Lines
{
    /// <summary>The level that 98% of each line does not exceed.</summary>
    public byte[] Level;
    /// <summary>The share of each line that is not black, 0 to 255.</summary>
    public byte[] Covered;
}

/// <summary>One of the shapes a film is shown in.</summary>
public class ShapeShare
{
    /// <summary>Width over height, as displayed.</summary>
    public double Aspect { get; set; }
    /// <summary>Share of the running time, 0 to 1.</summary>
    public double Share { get; set; }
}

/// <summary>
/// Films that change shape carry bars in some shots only. The few shapes of a film are learned first,
/// then each sample is given one, and its picture is stretched over the whole frame.
/// </summary>
public static class Shapes
{
    private const int BlackLevel = 12;
    private const int TooDarkToJudge = 45;
    private const int MostShapes = 4;
    private const double SmallestPicture = 0.4;

    internal static int Tolerance(int length) => Math.Max(2, length / 100);

    /// <summary>The bar this frame shows on each side, or null if it does not say.</summary>
    private static (int First, int Last)? Bars(Lines lines)
    {
        var length = lines.Level.Length;
        if (lines.Level.Max() < TooDarkToJudge)
            return null;
        int first = 0, last = length - 1;
        while (first < length && lines.Level[first] <= BlackLevel)
            first++;
        while (last > first && lines.Level[last] <= BlackLevel)
            last--;
        return (first, length - 1 - last);
    }

    /// <summary>The bar of each sample, in lines per side; null if the film keeps one shape.</summary>
    /// <param name="shots">The index of the first sample of each shot, ascending.</param>
    /// <param name="widened">The frames were cut wider than usual, so even a single smaller shape is applied.</param>
    internal static int[] Find(IReadOnlyList<Lines> frames, IReadOnlyList<int> shots, bool widened)
    {
        var count = frames.Count;
        var length = frames[0].Level.Length;
        var tolerance = Tolerance(length);
        var seen = frames.Select(Bars).ToList();
        // Mattes are centred: only frames with the same bar on both sides teach a shape.
        var even = seen.Select(x => x is { } b && Math.Abs(b.First - b.Last) <= tolerance
            && length - (b.First + b.Last) >= length * SmallestPicture
                ? Math.Min(b.First, b.Last) < tolerance ? 0 : (b.First + b.Last) / 2
                : (int?)null).ToList();

        var shapes = new List<(int Bar, int Support)>();
        var left = Enumerable.Range(0, count).Where(i => even[i] != null).ToList();
        while (left.Count > 0 && shapes.Count < MostShapes)
        {
            var bar = left.GroupBy(i => even[i].Value)
                .OrderByDescending(g => left.Count(i => Math.Abs(even[i].Value - g.Key) <= tolerance))
                .ThenByDescending(g => g.Count()).First().Key;
            var members = left.Where(i => Math.Abs(even[i].Value - bar) <= tolerance).ToList();
            left.RemoveAll(i => Math.Abs(even[i].Value - bar) <= tolerance);
            if (members.Count < Math.Max(6, count / 50) || !members.Any(i => members.Contains(i + 1) && members.Contains(i + 2)))
                continue;
            // A real matte has picture right up to it; lettering and lit objects in the dark do not.
            if (bar > 0)
            {
                var full = members.Count(i => frames[i].Covered[Math.Min(length - 1, bar + 2)] >= 128
                    && frames[i].Covered[Math.Max(0, length - 3 - bar)] >= 128);
                if (full * 3 < members.Count)
                    continue;
            }
            shapes.Add((bar, members.Count));
        }
        if (shapes.Count == 0 || shapes.Count == 1 && (!widened || shapes[0].Bar == 0))
            return null;

        var bars = shapes.Select(x => x.Bar).OrderBy(x => x).ToList();
        var narrowest = bars[bars.Count - 1];
        var labels = new int?[count];
        for (int i = 0; i < count; i++)
        {
            if (even[i] is { } e && bars.Any(x => Math.Abs(x - e) <= tolerance))
            {
                labels[i] = bars.OrderBy(x => Math.Abs(x - e)).First();
            }
            else if (seen[i] is { } s && s.First < narrowest - tolerance && s.Last < narrowest - tolerance)
            {
                // Light on both sides outside the narrowest shape: it is a taller one.
                var reach = Math.Max(s.First, s.Last) + tolerance;
                labels[i] = bars.Where(x => x <= reach).DefaultIfEmpty(bars[0]).Max();
            }
            // Dark frames, fades and a subtitle in one bar say nothing.
        }

        var shotOf = new int[count];
        for (int shot = 0; shot < shots.Count; shot++)
        {
            var from = shots[shot];
            var to = shot + 1 < shots.Count ? shots[shot + 1] : count;
            for (int i = from; i < to; i++)
                shotOf[i] = shot;
            var known = Enumerable.Range(from, to - from).Where(i => labels[i] != null).Select(i => labels[i].Value).ToList();
            if (known.Count == 0)
                continue;
            var winner = known.GroupBy(x => x).OrderByDescending(g => g.Count()).First();
            if (winner.Count() >= known.Count * 0.8)
            {
                for (int i = from; i < to; i++)
                    labels[i] = winner.Key;
            }
        }

        // What says nothing takes after its own shot, then after what came before.
        for (int i = 1; i < count; i++)
        {
            if (labels[i] == null && shotOf[i] == shotOf[i - 1])
                labels[i] = labels[i - 1];
        }
        for (int i = count - 2; i >= 0; i--)
        {
            if (labels[i] == null && shotOf[i] == shotOf[i + 1])
                labels[i] = labels[i + 1];
        }
        for (int i = 1; i < count; i++)
            labels[i] ??= labels[i - 1];
        for (int i = count - 2; i >= 0; i--)
            labels[i] ??= labels[i + 1];
        if (labels[0] == null)
            return null;
        for (int i = 1; i + 1 < count; i++)
        {
            if (labels[i] != labels[i - 1] && labels[i - 1] == labels[i + 1])
                labels[i] = labels[i - 1];
        }

        var result = labels.Select(x => x.Value).ToArray();
        // Beside a change of shape, a dark picture can pass for the taller one and keep black bars. Unless a
        // sample shows picture there on both sides, it takes the narrower shape: losing a strip is the lesser harm.
        bool Shows(int i, int bar)
        {
            var zone = bar - tolerance;
            var lit = new int[2];
            for (int line = 0; line < zone; line++)
            {
                if (frames[i].Level[line] > BlackLevel)
                    lit[0]++;
                if (frames[i].Level[length - 1 - line] > BlackLevel)
                    lit[1]++;
            }
            return zone <= 0 || lit[0] * 4 >= zone && lit[1] * 4 >= zone;
        }
        // And wherever a narrower shape would cut away nothing but black, it is taken.
        bool Black(int i, int bar) => Enumerable.Range(0, Math.Max(0, bar - tolerance))
            .All(line => frames[i].Level[line] <= BlackLevel && frames[i].Level[length - 1 - line] <= BlackLevel);
        for (int i = 0; i < count; i++)
        {
            var darkest = bars.Where(x => x > result[i] && Black(i, x)).DefaultIfEmpty(result[i]).Max();
            result[i] = darkest;
        }
        for (int i = 1; i < count; i++)
        {
            if (result[i] < result[i - 1] && !Shows(i, result[i - 1]))
                result[i] = result[i - 1];
        }
        for (int i = count - 2; i >= 0; i--)
        {
            if (result[i] < result[i + 1] && !Shows(i, result[i + 1]))
                result[i] = result[i + 1];
        }
        var used = result.GroupBy(x => x).Count(g => g.Count() >= Math.Max(2, count / 100));
        if (used < 2 && (!widened || result.All(x => x == 0)))
            return null;
        return result;
    }

    /// <summary>The sample with its picture stretched over the whole frame.</summary>
    internal static AnalysisSample Stretch(AnalysisSample sample, int thumbnailWidth, int thumbnailHeight, int barY, int barX)
    {
        var rows = MovieAnalysis.Rows;
        var result = new AnalysisSample
        {
            Time = sample.Time, BarY = barY, BarX = barX,
            Column = sample.Column, Slit = sample.Slit, Thumbnail = sample.Thumbnail,
        };
        if (barY == 0 && barX == 0)
            return result;

        // The line at the edge of a bar is half bar: leave it out.
        double top = barY > 0 ? barY + 1 : 0, height = rows - 2 * top;
        // Side bars are black, which is nothing in linear light: take their share out of the average.
        var gain = (double)MovieAnalysis.Columns / (MovieAnalysis.Columns - 2 * barX);
        result.Column = new ushort[rows * 3];
        result.Slit = new byte[rows * 3];
        for (int y = 0; y < rows; y++)
        {
            double from = top + y * height / rows, to = top + (y + 1) * height / rows;
            var nearest = (int)((from + to) / 2);
            for (int c = 0; c < 3; c++)
            {
                double sum = 0;
                for (int s = (int)from; s < to; s++)
                    sum += sample.Column[s * 3 + c] * (Math.Min(to, s + 1) - Math.Max(from, s));
                result.Column[y * 3 + c] = (ushort)Math.Min(65535, sum / (to - from) * gain + 0.5);
                result.Slit[y * 3 + c] = sample.Slit[nearest * 3 + c];
            }
        }

        var x0 = barX > 0 ? (barX + 1) * thumbnailWidth / (double)MovieAnalysis.Columns : 0;
        var y0 = top * thumbnailHeight / rows;
        result.Thumbnail = new byte[sample.Thumbnail.Length];
        for (int y = 0; y < thumbnailHeight; y++)
        {
            var sy = (int)(y0 + (y + 0.5) * (thumbnailHeight - 2 * y0) / thumbnailHeight);
            for (int x = 0; x < thumbnailWidth; x++)
            {
                var sx = (int)(x0 + (x + 0.5) * (thumbnailWidth - 2 * x0) / thumbnailWidth);
                Array.Copy(sample.Thumbnail, (sy * thumbnailWidth + sx) * 3, result.Thumbnail, (y * thumbnailWidth + x) * 3, 3);
            }
        }
        return result;
    }

    /// <summary>The shapes of a film, the most seen first.</summary>
    public static IReadOnlyList<ShapeShare> Of(MovieAnalysis analysis)
    {
        if (analysis.Samples.Count == 0 || analysis.ThumbnailHeight == 0)
            return new List<ShapeShare>();
        var frame = (double)analysis.ThumbnailWidth / analysis.ThumbnailHeight;
        return analysis.Samples.GroupBy(x => (x.BarY, x.BarX))
            .Select(g => new ShapeShare
            {
                Aspect = frame * (1 - 2.0 * g.Key.BarX / MovieAnalysis.Columns) / (1 - 2.0 * g.Key.BarY / MovieAnalysis.Rows),
                Share = (double)g.Count() / analysis.Samples.Count,
            })
            .OrderByDescending(x => x.Share)
            .ToList();
    }

    public static string List(IReadOnlyList<ShapeShare> shapes) => string.Join(", ",
        shapes.Select(x => $"{x.Aspect.ToString("0.00", CultureInfo.InvariantCulture)}:1 for {Math.Round(x.Share * 100)}%"));

    /// <summary>A line for the status bar and the log; null for a film of one shape.</summary>
    public static string Note(MovieAnalysis analysis) =>
        analysis.ChangesShape ? $"This film changes shape: {List(Of(analysis))}." : null;
}
