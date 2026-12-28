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

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>
/// Divides the drawn part of a film into equal slices of time.
/// </summary>
public class Timeline
{
    private readonly MovieAnalysis _analysis;

    public double Start { get; }
    public double End { get; }

    public Timeline(MovieAnalysis analysis, RenderSettings settings)
    {
        _analysis = analysis;
        Start = Math.Max(0, settings.Start);
        End = Math.Min(analysis.Duration, settings.End ?? analysis.Duration);
        if (End <= Start)
        {
            throw new ArgumentException("Nothing of the film is left to draw.");
        }
    }

    /// <summary>The samples of slice i out of count: from first (included) to last (excluded), never empty.</summary>
    public void GetSlice(int i, int count, out int first, out int last)
    {
        var length = (End - Start) / count;
        first = IndexOfFirstAtOrAfter(Start + i * length - 1e-6);
        last = IndexOfFirstAtOrAfter(Start + (i + 1) * length - 1e-6);
        if (last <= first)
        {
            // Fewer samples than slices: repeat the sample shown at the middle of the slice.
            var index = IndexOfFirstAtOrAfter(Start + (i + 0.5) * length + 1e-6) - 1;
            first = Math.Max(0, Math.Min(index, _analysis.Samples.Count - 1));
            last = first + 1;
        }
    }

    private int IndexOfFirstAtOrAfter(double time)
    {
        int low = 0, high = _analysis.Samples.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_analysis.Samples[middle].Time < time)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    /// <summary>
    /// The average column of each slice: [slice][row * 3 + channel], linear light 0..1.
    /// </summary>
    public float[][] AverageColumns(int count)
    {
        var result = new float[count][];
        for (int i = 0; i < count; i++)
        {
            GetSlice(i, count, out var first, out var last);
            var column = new float[MovieAnalysis.Rows * 3];
            for (int s = first; s < last; s++)
            {
                var source = _analysis.Samples[s].Column;
                for (int k = 0; k < column.Length; k++)
                {
                    column[k] += source[k];
                }
            }
            var scale = 1f / (65535f * (last - first));
            for (int k = 0; k < column.Length; k++)
            {
                column[k] *= scale;
            }
            result[i] = column;
        }
        return result;
    }
}
