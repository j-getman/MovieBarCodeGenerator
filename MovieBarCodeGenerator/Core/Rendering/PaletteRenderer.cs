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
using MovieBarCodeGenerator.Core.Analysis;
using MovieBarCodeGenerator.Core.Colour;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>The five dominant colours of each moment, stacked by share, light on top.</summary>
public class PaletteRenderer : IAnalysisRenderer
{
    private const int Colours = 5;
    private const int MaxBars = 720;

    public string Name => "palette";
    public string DisplayName => "Palette";
    public string FileNameSuffix => "_" + Name;

    public double? TimeAt(double x, double y, int width, int height) =>
        x >= 0 && x < width && y >= 0 && y < height ? x / width : null;

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        var image = new PixelImage(settings.Width, settings.Height, settings.Colour);
        var timeline = new Timeline(analysis, settings);
        var barCount = Math.Max(1, Math.Min(MaxBars, (int)Math.Round((double)settings.Width / settings.BarWidth)));

        var bar = new Colored[settings.Height];
        var drawn = -1;
        for (int x = 0; x < settings.Width; x++)
        {
            var index = (int)((long)x * barCount / settings.Width);
            if (index != drawn)
            {
                timeline.GetSlice(index, barCount, out var first, out var last);
                FillBar(image, bar, Cluster(Pixels(analysis, first, last)), settings.Colour);
                drawn = index;
            }
            for (int y = 0; y < settings.Height; y++)
            {
                image.Set(x, y, bar[y]);
            }
        }
        return image;
    }

    /// <summary>OKLab values of some pixels of up to three frames of the slice.</summary>
    private static List<double[]> Pixels(MovieAnalysis analysis, int first, int last)
    {
        var result = new List<double[]>();
        for (int i = 0; i < 3; i++)
        {
            var thumbnail = analysis.Samples[first + (last - first - 1) * i / 2].Thumbnail;
            var count = thumbnail.Length / 3;
            var step = Math.Max(1, count / 256);
            for (int p = step / 2; p < count; p += step)
            {
                ColorSpaces.ToOklab(
                    ColorSpaces.ToLinear(thumbnail[p * 3]),
                    ColorSpaces.ToLinear(thumbnail[p * 3 + 1]),
                    ColorSpaces.ToLinear(thumbnail[p * 3 + 2]),
                    out var l, out var a, out var b);
                result.Add(new[] { l, a, b });
            }
        }
        return result;
    }

    /// <summary>k-means, started from evenly spaced lightness values so that results are repeatable.</summary>
    private static List<(double[] Colour, double Share)> Cluster(List<double[]> pixels)
    {
        var sorted = pixels.OrderBy(x => x[0]).ToList();
        var centres = new double[Colours][];
        for (int k = 0; k < Colours; k++)
        {
            centres[k] = (double[])sorted[(int)((k + 0.5) / Colours * sorted.Count)].Clone();
        }

        var counts = new int[Colours];
        for (int iteration = 0; iteration < 6; iteration++)
        {
            var sums = new double[Colours, 3];
            Array.Clear(counts, 0, Colours);
            foreach (var p in pixels)
            {
                int best = 0;
                var bestDistance = double.MaxValue;
                for (int k = 0; k < Colours; k++)
                {
                    double l = p[0] - centres[k][0], a = p[1] - centres[k][1], b = p[2] - centres[k][2];
                    var distance = l * l + a * a + b * b;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = k;
                    }
                }
                counts[best]++;
                for (int c = 0; c < 3; c++)
                {
                    sums[best, c] += p[c];
                }
            }
            for (int k = 0; k < Colours; k++)
            {
                for (int c = 0; c < 3 && counts[k] > 0; c++)
                {
                    centres[k][c] = sums[k, c] / counts[k];
                }
            }
        }

        return centres
            .Select((x, k) => (Colour: x, Share: (double)counts[k] / pixels.Count))
            .OrderByDescending(x => x.Colour[0])
            .ToList();
    }

    private static void FillBar(PixelImage image, Colored[] bar, List<(double[] Colour, double Share)> palette, ColourSettings settings)
    {
        var height = bar.Length;
        int y = 0;
        double total = 0;
        for (int k = 0; k < palette.Count; k++)
        {
            var colour = palette[k].Colour;
            ColorSpaces.FromOklab(colour[0], colour[1], colour[2], out var r, out var g, out var b);
            if (settings?.Adjusts == true)
                Grade.Apply(settings, ref r, ref g, ref b);
            var encoded = image.Encode(r, g, b);
            total += palette[k].Share;
            var end = k == palette.Count - 1 ? height : (int)Math.Round(total * height);
            for (; y < end && y < height; y++)
            {
                bar[y] = encoded;
            }
        }
    }
}
