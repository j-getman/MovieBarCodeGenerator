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
        var image = new PixelImage(settings.Width, settings.Height, settings.Colour);
        var barCount = Math.Max(1, (int)Math.Round((double)settings.Width / settings.BarWidth));
        var timeline = new Timeline(analysis, settings);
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
