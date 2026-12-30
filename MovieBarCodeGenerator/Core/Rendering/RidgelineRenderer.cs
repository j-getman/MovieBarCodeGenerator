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
/// Stacked traces on black: height is brightness, colour is the colour of the frame.
/// Brightness is stretched to the range of the film, and dark colours are lifted to stay visible.
/// </summary>
public class RidgelineRenderer : IAnalysisRenderer
{
    private const int MaxPoints = 700;
    private const double HeadRoom = 2.6;
    private const double FirstBaseline = 2.8;

    public string Name => "ridgeline";
    public string DisplayName => "Ridgeline";
    public string FileNameSuffix => "_" + Name;

    private static int RowCount(int width, int height) =>
        Math.Max(4, Math.Min(36, (int)Math.Round(height / Math.Max(32.0, width / 48.0))));

    public double? TimeAt(double x, double y, int width, int height)
    {
        if (x < 0 || x >= width || y < 0 || y >= height)
            return null;
        var rows = RowCount(width, height);
        // Traces rise above their baseline, so a point belongs to the first baseline below it.
        var row = (int)Math.Ceiling(y / (height / (rows + HeadRoom)) - FirstBaseline - 0.5);
        row = Math.Max(0, Math.Min(rows - 1, row));
        return (row + x / width) / rows;
    }

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        int width = settings.Width, height = settings.Height;
        var rows = RowCount(width, height);
        var points = Math.Max(16, Math.Min(width, MaxPoints));
        var columns = new Timeline(analysis, settings).AverageColumns(rows * points);

        var lightness = new double[columns.Length];
        var colour = new double[columns.Length][];
        for (int i = 0; i < columns.Length; i++)
        {
            double r = 0, g = 0, b = 0;
            for (int y = 0; y < MovieAnalysis.Rows; y++)
            {
                r += columns[i][y * 3];
                g += columns[i][y * 3 + 1];
                b += columns[i][y * 3 + 2];
            }
            ColorSpaces.ToOklab(r / MovieAnalysis.Rows, g / MovieAnalysis.Rows, b / MovieAnalysis.Rows,
                out var l, out var a, out var bb);
            lightness[i] = l;
            ColorSpaces.FromOklab(Math.Max(l, 0.55), a, bb, out r, out g, out b);
            colour[i] = new[] { r, g, b };
        }

        var sorted = (double[])lightness.Clone();
        Array.Sort(sorted);
        double low = sorted[(int)(0.02 * (sorted.Length - 1))], high = sorted[(int)(0.98 * (sorted.Length - 1))];
        var range = Math.Max(high - low, 0.12);

        var canvas = new float[width * height * 3];
        var pitch = height / (rows + HeadRoom);
        var amplitude = pitch * 2.4;
        var thickness = Math.Max(1.0, height / 650.0);
        var smoothing = Math.Max(1, width / 320);
        var curve = new double[width];

        for (int row = 0; row < rows; row++)
        {
            var baseline = pitch * (row + FirstBaseline);
            for (int x = 0; x < width; x++)
            {
                double sum = 0;
                for (int k = x - smoothing; k <= x + smoothing; k++)
                {
                    var i = row * points + (int)((long)Math.Max(0, Math.Min(width - 1, k)) * points / width);
                    sum += Math.Max(0, Math.Min(1.15, (lightness[i] - low) / range));
                }
                curve[x] = baseline - sum / (2 * smoothing + 1) * amplitude;
            }

            for (int x = 0; x < width; x++)
            {
                var c = colour[row * points + (int)((long)x * points / width)];
                var here = curve[x];
                var before = (curve[Math.Max(0, x - 1)] + here) / 2;
                var after = (curve[Math.Min(width - 1, x + 1)] + here) / 2;
                var top = Math.Min(here, Math.Min(before, after));
                var bottom = Math.Max(here, Math.Max(before, after));
                var y0 = Math.Max(0, (int)(top - thickness - 1));
                var y1 = Math.Min(height, (int)(baseline + pitch * 0.5) + 1);
                for (int y = y0; y < y1; y++)
                {
                    var centre = y + 0.5;
                    var below = centre < baseline + pitch * 0.5 ? Clamp(centre - here + 0.5) : 0;
                    var fade = Clamp(1 - (centre - here) / (pitch * 1.6)) * below;
                    var cover = Clamp(thickness / 2 + 0.5 - Math.Max(top - centre, centre - bottom));
                    for (int channel = 0; channel < 3; channel++)
                    {
                        var p = (y * width + x) * 3 + channel;
                        // Hide the rows behind, wash with the colour of this one, then draw the line.
                        var value = canvas[p] * (1 - below) + c[channel] * 0.16 * fade * fade;
                        canvas[p] = (float)(value * (1 - cover) + c[channel] * cover);
                    }
                }
            }
        }

        var image = new PixelImage(width, height, settings.Colour);
        for (int p = 0; p < canvas.Length; p += 3)
        {
            image.Set(p / 3 % width, p / 3 / width, image.Encode(canvas[p], canvas[p + 1], canvas[p + 2]));
        }
        return image;
    }

    private static double Clamp(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
}
