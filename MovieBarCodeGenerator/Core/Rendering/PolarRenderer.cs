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
/// "rings": time grows outwards from the centre, the height of the frame runs around each ring.
/// "spiral": time runs along a spiral.
/// </summary>
public class PolarRenderer : IAnalysisRenderer
{
    private const double RingHole = 0.16;
    private const double SpiralHole = 0.14;
    private const int SpiralTurns = 11;
    private const double SpiralFill = 0.8;
    private const int SpiralSteps = 4000;

    private readonly bool _spiral;

    public PolarRenderer(bool spiral) => _spiral = spiral;

    public string Name => _spiral ? "spiral" : "rings";
    public string DisplayName => _spiral ? "Spiral" : "Rings";
    public string FileNameSuffix => "_" + Name;

    private static double HalfSize(int width, int height) => Math.Min(width, height) / 2.0 * 0.96;

    public double? TimeAt(double x, double y, int width, int height)
    {
        var half = HalfSize(width, height);
        var dx = (x - width / 2.0) / half;
        var dy = (y - height / 2.0) / half;
        var angle = Math.Atan2(dx, -dy) / (2 * Math.PI);
        if (angle < 0)
            angle += 1;
        return Locate(Math.Sqrt(dx * dx + dy * dy), angle, out var time, out _)
            ? Math.Max(0, Math.Min(1, time))
            : null;
    }

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        int width = settings.Width, height = settings.Height;
        var image = new PixelImage(width, height, settings.Colour);
        var half = HalfSize(width, height);
        var steps = _spiral ? SpiralSteps : Math.Max(2, (int)(half * (1 - RingHole)));
        var columns = new Timeline(analysis, settings).AverageColumns(steps);

        var colour = new double[3];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Array.Clear(colour, 0, 3);
                // Four samples per pixel, mixed in linear light, give smooth edges.
                for (int s = 0; s < 4; s++)
                {
                    var dx = (x + 0.25 + 0.5 * (s % 2) - width / 2.0) / half;
                    var dy = (y + 0.25 + 0.5 * (s / 2) - height / 2.0) / half;
                    var radius = Math.Sqrt(dx * dx + dy * dy);
                    var angle = Math.Atan2(dx, -dy) / (2 * Math.PI); // clockwise from the top
                    if (angle < 0)
                        angle += 1;

                    if (Locate(radius, angle, out var time, out var across))
                    {
                        var column = columns[Math.Max(0, Math.Min(steps - 1, (int)(time * steps)))];
                        var row = (int)(across * (MovieAnalysis.Rows - 1)) * 3;
                        colour[0] += column[row];
                        colour[1] += column[row + 1];
                        colour[2] += column[row + 2];
                    }
                }
                image.Set(x, y, image.Encode(colour[0] / 4, colour[1] / 4, colour[2] / 4));
            }
        }
        return image;
    }

    /// <param name="time">Fraction of the film.</param>
    /// <param name="across">Position in the column, 0 (top of the frame) to 1.</param>
    private bool Locate(double radius, double angle, out double time, out double across)
    {
        if (!_spiral)
        {
            time = (radius - RingHole) / (1 - RingHole);
            across = 1 - Math.Abs(1 - 2 * angle);
            return time >= 0 && time < 1;
        }

        var pitch = (1 - SpiralHole) / SpiralTurns;
        var s = (radius - SpiralHole) / pitch - angle;
        var turn = Math.Floor(s);
        var position = turn + angle;
        var middle = SpiralHole + position * pitch;
        var outer = SpiralHole + SpiralTurns * pitch;
        // Proportional to the length of the spiral, so that a minute is as long at the end as at the start.
        time = (middle * middle - SpiralHole * SpiralHole) / (outer * outer - SpiralHole * SpiralHole);
        across = 1 - (s - turn) / SpiralFill;
        return position >= 0 && position < SpiralTurns && s - turn < SpiralFill;
    }
}
