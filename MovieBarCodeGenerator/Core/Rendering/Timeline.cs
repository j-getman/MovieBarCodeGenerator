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
using MovieBarCodeGenerator.Core.Colour;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>
/// Divides the drawn part of a film into equal slices of time.
/// </summary>
public class Timeline
{
    private readonly MovieAnalysis _analysis;

    public double Start { get; }
    public double End { get; }

    private readonly ColourSettings _colour;

    public Timeline(MovieAnalysis analysis, RenderSettings settings)
    {
        _analysis = analysis;
        _colour = settings.Colour;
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

    /// <summary>The height of each bar, in pixels of a picture that high, of slice i; 0 when stretched over them.</summary>
    public int BarPixels(int i, int count, int height, bool keepShape)
    {
        if (!keepShape)
            return 0;
        GetSlice(i, count, out var first, out var last);
        return (int)Math.Round((double)_analysis.Samples[(first + last - 1) / 2].BarY * height / MovieAnalysis.Rows);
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
    /// The average column of each slice: [slice][row * 3 + channel], linear light 0..1, with the colour
    /// adjustments (which may leave that range for wider output spaces).
    /// </summary>
    public float[][] AverageColumns(int count)
    {
        var columns = _colour == null || _colour.Mix == MixSpace.Linear ? LinearColumns(count) : MixedColumns(count);
        if (_colour != null && _colour.Adjusts)
        {
            foreach (var column in columns)
                Adjust(column);
        }
        return columns;
    }

    /// <summary>Whether the styles that show one colour per moment need <see cref="OneColour"/>.</summary>
    public bool PicksColours => _colour != null && (_colour.From != ColourFrom.Average || _colour.Mix != MixSpace.Linear);

    /// <summary>The one colour of slice i out of count, linear, with the adjustments.</summary>
    public double[] OneColour(int i, int count)
    {
        GetSlice(i, count, out var first, out var last);
        var colour = SliceColours.One(_analysis, first, last, _colour.From, _colour.Mix);
        if (_colour.Adjusts)
            Grade.Apply(_colour, ref colour[0], ref colour[1], ref colour[2]);
        return colour;
    }

    /// <summary>The samples from first (included) to last (excluded) as one linear colour, with the adjustments.</summary>
    public double[] SpanColour(int first, int last)
    {
        var colour = SliceColours.One(_analysis, first, last, _colour?.From ?? ColourFrom.Average, _colour?.Mix ?? MixSpace.Linear);
        if (_colour != null && _colour.Adjusts)
            Grade.Apply(_colour, ref colour[0], ref colour[1], ref colour[2]);
        return colour;
    }

    /// <summary>The samples inside the drawn part: from first (included) to last (excluded), never empty.</summary>
    public void Drawn(out int first, out int last) => GetSlice(0, 1, out first, out last);

    private void Adjust(float[] column)
    {
        float lastRed = float.NaN, lastGreen = 0, lastBlue = 0;
        double r = 0, g = 0, b = 0;
        for (int k = 0; k < column.Length; k += 3)
        {
            // Neighbouring rows are often equal: adjust each run once.
            if (column[k] != lastRed || column[k + 1] != lastGreen || column[k + 2] != lastBlue)
            {
                (lastRed, lastGreen, lastBlue) = (column[k], column[k + 1], column[k + 2]);
                (r, g, b) = (lastRed, lastGreen, lastBlue);
                Grade.Apply(_colour, ref r, ref g, ref b);
            }
            column[k] = (float)r;
            column[k + 1] = (float)g;
            column[k + 2] = (float)b;
        }
    }

    private float[][] MixedColumns(int count)
    {
        var result = new float[count][];
        for (int i = 0; i < count; i++)
        {
            GetSlice(i, count, out var first, out var last);
            result[i] = SliceColours.Column(_analysis, first, last, _colour.Mix);
        }
        return result;
    }

    private float[][] LinearColumns(int count)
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
