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

public class HdrMatchResult
{
    /// <summary>HDR brightness (reference white, nits) that evens out the lightness.</summary>
    public int White { get; set; }
    /// <summary>Saturation slider value for the HDR copy.</summary>
    public double Saturation { get; set; }
    /// <summary>Scenes that were found in both copies and used.</summary>
    public int Pairs { get; set; }
    /// <summary>A value hit the end of its sensible range: the copies still differ.</summary>
    public bool Limited { get; set; }
}

/// <summary>Fits how an HDR copy is brought to SDR so that it looks like the SDR copy.</summary>
public static class HdrMatch
{
    public const int LeastPairs = 20;
    public const double LeastSaturation = -25, MostSaturation = 40;

    private class Frame
    {
        public double At, Lightness, Chroma;
        public double[] Shape;
    }

    private static List<Frame> Frames(MovieAnalysis analysis)
    {
        var frames = new List<Frame>();
        foreach (var sample in analysis.Samples)
        {
            var pixels = sample.Thumbnail;
            var count = pixels.Length / 3;
            var frame = new Frame { At = sample.Time / analysis.Duration, Shape = new double[count] };
            for (int i = 0; i < count; i++)
            {
                ColorSpaces.ToOklab(ColorSpaces.ToLinear(pixels[3 * i]), ColorSpaces.ToLinear(pixels[3 * i + 1]),
                    ColorSpaces.ToLinear(pixels[3 * i + 2]), out var l, out var a, out var b);
                frame.Shape[i] = l;
                frame.Lightness += l / count;
                frame.Chroma += Math.Sqrt(a * a + b * b) / count;
            }
            // Zero mean and unit length, so that a product is a correlation whatever the brightness.
            double squares = 0;
            for (int i = 0; i < count; i++)
            {
                frame.Shape[i] -= frame.Lightness;
                squares += frame.Shape[i] * frame.Shape[i];
            }
            // Flat frames correlate with anything; black ones say nothing about brightness.
            if (frame.Lightness < 0.08 || Math.Sqrt(squares / count) < 0.03)
                continue;
            var length = Math.Sqrt(squares);
            for (int i = 0; i < count; i++)
                frame.Shape[i] /= length;
            frames.Add(frame);
        }
        return frames;
    }

    /// <summary>The same scenes in both copies: the most alike frame near the same place in the film.</summary>
    private static List<(Frame Hdr, Frame Sdr)> Align(MovieAnalysis hdr, MovieAnalysis sdr)
    {
        var others = Frames(sdr).OrderBy(x => x.At).ToList();
        var pairs = new List<(Frame, Frame)>();
        var first = 0;
        foreach (var frame in Frames(hdr).OrderBy(x => x.At))
        {
            // Copies differ in logos and credits; 3% of a two hour film is over three minutes.
            while (first < others.Count && others[first].At < frame.At - 0.03)
                first++;
            Frame best = null;
            var alike = 0.85;
            for (int k = first; k < others.Count && others[k].At <= frame.At + 0.03; k++)
            {
                if (others[k].Shape.Length != frame.Shape.Length)
                    continue;
                double product = 0;
                for (int i = 0; i < frame.Shape.Length; i++)
                    product += frame.Shape[i] * others[k].Shape[i];
                if (product > alike)
                    (best, alike) = (others[k], product);
            }
            if (best != null)
                pairs.Add((frame, best));
        }
        return pairs;
    }

    /// <summary>The middle value, which outliers hardly move.</summary>
    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(x => x).ToList();
        return sorted.Count == 0 ? 1 : (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2;
    }

    /// <param name="white">The reference white the HDR analysis was made with.</param>
    /// <returns>Null when too few scenes are found in both copies.</returns>
    public static HdrMatchResult Fit(MovieAnalysis hdr, MovieAnalysis sdr, int white)
    {
        var pairs = Align(hdr, sdr);
        if (pairs.Count < LeastPairs)
            return null;

        // Below half of white the tone map is a straight line, and OKLab goes with the cube root of light.
        var lightness = Median(pairs.Select(x => x.Sdr.Lightness / x.Hdr.Lightness));
        var wanted = white / Math.Pow(lightness, 3);
        var fitted = (int)Math.Round(Math.Min(AnalysisSettings.HighestWhite, Math.Max(AnalysisSettings.LowestWhite, wanted)) / 5) * 5;

        // Colour grows with brightness, so compare after the new white.
        var grown = Math.Pow((double)white / fitted, 1.0 / 3);
        var colourful = pairs.Where(x => x.Hdr.Chroma > 0.01).ToList();
        var saturation = colourful.Count < LeastPairs ? 0 : (Median(colourful.Select(x => x.Sdr.Chroma / (x.Hdr.Chroma * grown))) - 1) * 100;
        var clamped = Math.Round(Math.Min(MostSaturation, Math.Max(LeastSaturation, saturation)));

        return new HdrMatchResult
        {
            White = fitted,
            Saturation = clamped,
            Pairs = pairs.Count,
            Limited = wanted < AnalysisSettings.LowestWhite - 5 || wanted > AnalysisSettings.HighestWhite + 5 || Math.Abs(saturation - clamped) > 2,
        };
    }
}
