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
/// Shot changes, found by comparing successive samples: they are only as exact as the sampling.
/// </summary>
public static class CutDetector
{
    private const int GridWidth = 16;
    private const int GridHeight = 9;

    /// <returns>The times at which a new shot starts.</returns>
    public static IReadOnlyList<double> Detect(MovieAnalysis analysis)
    {
        var samples = analysis.Samples;
        var difference = new double[samples.Count];
        double[] previous = null;
        for (int i = 0; i < samples.Count; i++)
        {
            var grid = Grid(analysis, samples[i]);
            if (previous != null)
            {
                double sum = 0;
                for (int k = 0; k < grid.Length; k++)
                {
                    sum += Math.Abs(grid[k] - previous[k]);
                }
                difference[i] = sum / (GridWidth * GridHeight);
            }
            previous = grid;
        }

        var cuts = new List<double>();
        for (int i = 1; i < samples.Count; i++)
        {
            if (difference[i] <= 0.07)
                continue;

            // A cut stands out from its neighbourhood; a long camera move does not.
            var near = new List<double>();
            for (int n = Math.Max(1, i - 12); n < Math.Min(samples.Count, i + 13); n++)
            {
                if (n != i)
                    near.Add(difference[n]);
            }
            near.Sort();
            if (near.Count > 0 && difference[i] < 3 * near[near.Count / 2] + 0.03)
                continue;
            if (cuts.Count > 0 && samples[i].Time - cuts[cuts.Count - 1] < 0.25)
                continue;
            cuts.Add(samples[i].Time);
        }
        return cuts;
    }

    /// <summary>The thumbnail reduced to a 16x9 grid of OKLab values.</summary>
    private static double[] Grid(MovieAnalysis analysis, AnalysisSample sample)
    {
        int width = analysis.ThumbnailWidth, height = analysis.ThumbnailHeight;
        var result = new double[GridWidth * GridHeight * 3];
        for (int gy = 0; gy < GridHeight; gy++)
        {
            for (int gx = 0; gx < GridWidth; gx++)
            {
                // One pixel from the middle of each cell is enough to tell two shots apart.
                var x = Math.Min(width - 1, (2 * gx + 1) * width / (2 * GridWidth));
                var y = Math.Min(height - 1, (2 * gy + 1) * height / (2 * GridHeight));
                var p = (y * width + x) * 3;
                ColorSpaces.ToOklab(
                    ColorSpaces.ToLinear(sample.Thumbnail[p]),
                    ColorSpaces.ToLinear(sample.Thumbnail[p + 1]),
                    ColorSpaces.ToLinear(sample.Thumbnail[p + 2]),
                    out var l, out var a, out var b);
                var i = (gy * GridWidth + gx) * 3;
                result[i] = l;
                result[i + 1] = a;
                result[i + 2] = b;
            }
        }
        return result;
    }
}
