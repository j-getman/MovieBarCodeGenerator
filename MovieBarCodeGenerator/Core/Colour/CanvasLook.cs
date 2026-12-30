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

namespace MovieBarCodeGenerator.Core.Colour;

/// <summary>
/// Fits an adapting look to a film. A dark film gets a little more lift than a middling one and a bright one
/// less, so that it is not washed out; contrast turns around the film's own middle; a film that is already
/// strongly colored gets less added saturation.
/// </summary>
public static class CanvasLook
{
    public const double LeastLift = 0.3, MostLift = 1.2;

    public static ColourSettings Fit(ColourSettings colour, MovieAnalysis analysis, double start = 0, double? end = null)
    {
        Measure(analysis, start, end ?? analysis.Duration, out var lightness, out var chroma);
        var result = colour.Copy();
        result.Adapt = false;
        var scale = Math.Max(LeastLift, Math.Min(MostLift, 1 + (0.38 - lightness) * 1.6));
        result.Lift = colour.Lift * scale;
        result.Punch = colour.Punch * Math.Min(1, scale);
        result.Pivot = Math.Max(15, Math.Min(75, lightness * 100));
        if (result.Saturation > 0)
            result.Saturation *= Math.Max(0, Math.Min(1, 1 - (chroma - 0.09) * 10));
        return result;
    }

    /// <summary>The median OKLab lightness and chroma of the sampled frames.</summary>
    public static void Measure(MovieAnalysis analysis, double start, double end, out double lightness, out double chroma)
    {
        var lightnesses = new List<double>();
        var chromas = new List<double>();
        foreach (var sample in analysis.Samples)
        {
            if (sample.Time < start - 1e-6 || sample.Time >= end)
                continue;
            double r = 0, g = 0, b = 0;
            var column = sample.Column;
            for (int k = 0; k < column.Length; k += 3)
            {
                r += column[k];
                g += column[k + 1];
                b += column[k + 2];
            }
            var scale = 3.0 / (65535.0 * column.Length);
            ColorSpaces.ToOklab(r * scale, g * scale, b * scale, out var l, out var a, out var bb);
            lightnesses.Add(l);
            chromas.Add(Math.Sqrt(a * a + bb * bb));
        }
        double Median(List<double> values, double otherwise)
        {
            values.Sort();
            return values.Count == 0 ? otherwise : values[values.Count / 2];
        }
        lightness = Median(lightnesses, 0.38);
        chroma = Median(chromas, 0);
    }
}
