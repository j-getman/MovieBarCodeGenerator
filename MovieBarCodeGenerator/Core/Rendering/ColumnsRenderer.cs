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

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>
/// The classic barcode, or with <c>smoothed</c> one average colour per bar.
/// </summary>
public class ColumnsRenderer : IAnalysisRenderer
{
    private readonly bool _smoothed;

    public ColumnsRenderer(bool smoothed) => _smoothed = smoothed;

    public string Name => _smoothed ? "smooth" : "columns";
    public string DisplayName => _smoothed ? "Smooth" : "Columns";
    public string FileNameSuffix => "_" + Name;

    public double? TimeAt(double x, double y, int width, int height) =>
        x >= 0 && x < width && y >= 0 && y < height ? x / width : null;

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        var image = new PixelImage(settings.Width, settings.Height, settings.Colour);
        var barCount = Math.Max(1, (int)Math.Round((double)settings.Width / settings.BarWidth));
        var timeline = new Timeline(analysis, settings);
        if (_smoothed && settings.Detail < 1)
            return Wide(image, analysis, timeline, barCount, settings.Detail);
        var picks = _smoothed && timeline.PicksColours;
        var columns = picks ? null : timeline.AverageColumns(barCount);

        var bar = new Colored[settings.Height];
        var drawn = -1;
        for (int x = 0; x < settings.Width; x++)
        {
            var index = Math.Min(barCount - 1, x / settings.BarWidth);
            if (index != drawn)
            {
                if (picks)
                {
                    var one = timeline.OneColour(index, barCount);
                    var colour = image.Encode(one[0], one[1], one[2]);
                    for (int y = 0; y < bar.Length; y++)
                        bar[y] = colour;
                }
                else
                {
                    var empty = _smoothed ? 0 : timeline.BarPixels(index, barCount, bar.Length, settings.KeepShape);
                    Fill(image, bar, columns[index], empty, settings.Background);
                }
                drawn = index;
            }
            for (int y = 0; y < settings.Height; y++)
            {
                image.Set(x, y, bar[y]);
            }
        }
        return image;
    }

    /// <summary>Fewer, wider bars, down to one for every shot with the width of its length.</summary>
    private static PixelImage Wide(PixelImage image, MovieAnalysis analysis, Timeline timeline, int barCount, double detail)
    {
        timeline.Drawn(out var first, out var last);
        var shots = CutDetector.Detect(analysis)
            .Where(x => x > timeline.Start + 1e-6 && x < timeline.End - 1e-6)
            .ToList();
        var full = Math.Max(1, Math.Min(barCount, last - first));
        var count = shots.Count + 1;
        var edges = new List<int> { 0 };
        var spans = new List<(int First, int Last)>();
        if (detail <= 0)
        {
            var from = first;
            foreach (var cut in shots.Concat(new[] { timeline.End }))
            {
                var to = from;
                while (to < last && analysis.Samples[to].Time < cut - 1e-6)
                    to++;
                var edge = (int)Math.Round((cut - timeline.Start) / (timeline.End - timeline.Start) * image.Width);
                // A shot narrower than a pixel joins the next one.
                if (to > from && edge > edges[edges.Count - 1])
                {
                    spans.Add((from, to));
                    edges.Add(edge);
                    from = to;
                }
            }
            edges[edges.Count - 1] = image.Width;
        }
        else
        {
            var bars = (int)Math.Round(Math.Pow(Math.Min(count, full), 1 - detail) * Math.Pow(full, detail));
            bars = Math.Max(1, Math.Min(bars, image.Width));
            for (int i = 0; i < bars; i++)
            {
                timeline.GetSlice(i, bars, out var from, out var to);
                spans.Add((from, to));
                edges.Add((int)Math.Round((i + 1) * (double)image.Width / bars));
            }
        }

        for (int i = 0; i < spans.Count; i++)
        {
            var one = timeline.SpanColour(spans[i].First, spans[i].Last);
            var colour = image.Encode(one[0], one[1], one[2]);
            for (int y = 0; y < image.Height; y++)
            {
                for (int x = edges[i]; x < edges[i + 1]; x++)
                    image.Set(x, y, colour);
            }
        }
        return image;
    }

    private void Fill(PixelImage image, Colored[] bar, float[] column, int empty, System.Drawing.Color background)
    {
        var height = bar.Length;
        if (_smoothed)
        {
            var mean = new double[3];
            for (int k = 0; k < column.Length; k++)
                mean[k % 3] += column[k];
            var colour = image.Encode(mean[0] / MovieAnalysis.Rows, mean[1] / MovieAnalysis.Rows, mean[2] / MovieAnalysis.Rows);
            for (int y = 0; y < height; y++)
                bar[y] = colour;
            return;
        }
        var inside = height - 2 * empty;
        for (int y = 0; y < height; y++)
        {
            var at = y - empty;
            bar[y] = at < 0 || at >= inside
                ? image.Film(background.R, background.G, background.B)
                : image.Encode(Sample(column, 0, at, inside), Sample(column, 1, at, inside), Sample(column, 2, at, inside));
        }
    }

    /// <summary>Value of one channel of a column resized to <paramref name="height"/> rows.</summary>
    internal static double Sample(float[] column, int channel, int y, int height)
    {
        int y0 = y * MovieAnalysis.Rows / height;
        int y1 = Math.Max(y0 + 1, (y + 1) * MovieAnalysis.Rows / height);
        double sum = 0;
        for (int row = y0; row < y1; row++)
        {
            sum += column[row * 3 + channel];
        }
        return sum / (y1 - y0);
    }
}
