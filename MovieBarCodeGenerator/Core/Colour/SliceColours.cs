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
using System.Runtime.CompilerServices;

namespace MovieBarCodeGenerator.Core.Colour;

/// <summary>
/// Colours taken from the thumbnails (8 bit), for the choices the stored linear columns cannot give:
/// mixing in another space, and vivid, dominant or median colours.
/// </summary>
internal static class SliceColours
{
    private const int MostPixels = 1500;

    private static readonly ConditionalWeakTable<byte[], Dictionary<(MixSpace, int), float[]>> Profiles = new();

    /// <summary>One value per thumbnail row: the row mixed in the space, still in that space.</summary>
    private static float[] Profile(MovieAnalysis analysis, AnalysisSample sample, MixSpace mix)
    {
        var cache = Profiles.GetOrCreateValue(sample.Thumbnail);
        lock (cache)
        {
            if (cache.TryGetValue((mix, analysis.ThumbnailWidth), out var profile))
                return profile;
            int width = analysis.ThumbnailWidth, height = analysis.ThumbnailHeight;
            profile = new float[height * 3];
            var sum = new double[3];
            for (int y = 0; y < height; y++)
            {
                Array.Clear(sum, 0, 3);
                for (int x = 0; x < width; x++)
                    Add(mix, sample.Thumbnail, (y * width + x) * 3, sum);
                for (int c = 0; c < 3; c++)
                    profile[y * 3 + c] = (float)(sum[c] / width);
            }
            return cache[(mix, width)] = profile;
        }
    }

    /// <summary>Add a pixel to a sum held in the mixing space.</summary>
    private static void Add(MixSpace mix, byte[] pixels, int at, double[] sum)
    {
        if (mix == MixSpace.Srgb)
        {
            for (int c = 0; c < 3; c++)
                sum[c] += pixels[at + c] / 255.0;
            return;
        }
        double r = ColorSpaces.ToLinear(pixels[at]), g = ColorSpaces.ToLinear(pixels[at + 1]), b = ColorSpaces.ToLinear(pixels[at + 2]);
        if (mix == MixSpace.Oklab)
            ColorSpaces.ToOklab(r, g, b, out r, out g, out b);
        sum[0] += r;
        sum[1] += g;
        sum[2] += b;
    }

    private static void ToLinear(MixSpace mix, ref double a, ref double b, ref double c)
    {
        if (mix == MixSpace.Srgb)
        {
            a = RgbSpace.Srgb.Decode(a);
            b = RgbSpace.Srgb.Decode(b);
            c = RgbSpace.Srgb.Decode(c);
        }
        else if (mix == MixSpace.Oklab)
        {
            ColorSpaces.FromOklab(a, b, c, out a, out b, out c);
        }
    }

    /// <summary>The average column of samples first..last-1 mixed in the space, as linear values per row.</summary>
    public static float[] Column(MovieAnalysis analysis, int first, int last, MixSpace mix)
    {
        var height = analysis.ThumbnailHeight;
        var mean = new double[height * 3];
        for (int s = first; s < last; s++)
        {
            var profile = Profile(analysis, analysis.Samples[s], mix);
            for (int k = 0; k < mean.Length; k++)
                mean[k] += profile[k];
        }
        var column = new float[MovieAnalysis.Rows * 3];
        for (int row = 0; row < MovieAnalysis.Rows; row++)
        {
            var at = row * height / MovieAnalysis.Rows * 3;
            double a = mean[at] / (last - first), b = mean[at + 1] / (last - first), c = mean[at + 2] / (last - first);
            ToLinear(mix, ref a, ref b, ref c);
            column[row * 3] = (float)a;
            column[row * 3 + 1] = (float)b;
            column[row * 3 + 2] = (float)c;
        }
        return column;
    }

    /// <summary>The one colour of samples first..last-1, linear.</summary>
    public static double[] One(MovieAnalysis analysis, int first, int last, ColourFrom from, MixSpace mix)
    {
        if (from == ColourFrom.Average)
        {
            var sum = new double[3];
            var height = analysis.ThumbnailHeight;
            for (int s = first; s < last; s++)
            {
                var profile = Profile(analysis, analysis.Samples[s], mix);
                for (int k = 0; k < profile.Length; k++)
                    sum[k % 3] += profile[k];
            }
            var count = (double)height * (last - first);
            double a = sum[0] / count, b = sum[1] / count, c = sum[2] / count;
            ToLinear(mix, ref a, ref b, ref c);
            return new[] { a, b, c };
        }

        // An even sprinkle of pixels over all frames of the slice.
        var perFrame = analysis.ThumbnailWidth * analysis.ThumbnailHeight;
        var total = (long)perFrame * (last - first);
        var step = Math.Max(1, total / MostPixels);
        var pixels = new List<double[]>();
        for (long p = step / 2; p < total; p += step)
        {
            var thumbnail = analysis.Samples[first + (int)(p / perFrame)].Thumbnail;
            var at = (int)(p % perFrame) * 3;
            ColorSpaces.ToOklab(ColorSpaces.ToLinear(thumbnail[at]), ColorSpaces.ToLinear(thumbnail[at + 1]),
                ColorSpaces.ToLinear(thumbnail[at + 2]), out var l, out var a, out var b);
            pixels.Add(new[] { l, a, b });
        }

        var lab = from == ColourFrom.Vivid ? Vivid(pixels) : from == ColourFrom.Median ? Median(pixels) : Dominant(pixels);
        ColorSpaces.FromOklab(lab[0], lab[1], lab[2], out var red, out var green, out var blue);
        return new[] { red, green, blue };
    }

    private static double[] Vivid(List<double[]> pixels)
    {
        var sum = new double[3];
        double weights = 0;
        foreach (var p in pixels)
        {
            var weight = Math.Pow(Math.Sqrt(p[1] * p[1] + p[2] * p[2]) + 0.01, 1.5) * (0.15 + Math.Min(1, Math.Max(0, p[0])));
            weights += weight;
            for (int c = 0; c < 3; c++)
                sum[c] += p[c] * weight;
        }
        return sum.Select(x => x / weights).ToArray();
    }

    private static double[] Median(List<double[]> pixels) =>
        Enumerable.Range(0, 3).Select(c =>
        {
            var values = pixels.Select(x => x[c]).ToArray();
            Array.Sort(values);
            return (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
        }).ToArray();

    /// <summary>The centre of the largest of five k-means clusters.</summary>
    private static double[] Dominant(List<double[]> pixels)
    {
        const int Clusters = 5;
        var sorted = pixels.OrderBy(x => x[0]).ToList();
        var centres = Enumerable.Range(0, Clusters).Select(k => (double[])sorted[(int)((k + 0.5) / Clusters * sorted.Count)].Clone()).ToArray();
        var counts = new int[Clusters];
        for (int iteration = 0; iteration < 6; iteration++)
        {
            var sums = new double[Clusters, 3];
            Array.Clear(counts, 0, Clusters);
            foreach (var p in pixels)
            {
                var best = 0;
                var distance = double.MaxValue;
                for (int k = 0; k < Clusters; k++)
                {
                    double l = p[0] - centres[k][0], a = p[1] - centres[k][1], b = p[2] - centres[k][2];
                    if (l * l + a * a + b * b < distance)
                    {
                        distance = l * l + a * a + b * b;
                        best = k;
                    }
                }
                counts[best]++;
                for (int c = 0; c < 3; c++)
                    sums[best, c] += p[c];
            }
            for (int k = 0; k < Clusters; k++)
            {
                for (int c = 0; c < 3 && counts[k] > 0; c++)
                    centres[k][c] = sums[k, c] / counts[k];
            }
        }
        return centres[Array.IndexOf(counts, counts.Max())];
    }
}
