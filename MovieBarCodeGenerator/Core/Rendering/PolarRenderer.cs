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
/// "spiral": time runs along a spiral. Either can be seen whole, in part, or close enough to fill the frame.
/// </summary>
public class PolarRenderer : ICircular
{
    private const double RingHole = 0.16;
    private const double SpiralHole = 0.14;
    private const int SpiralTurns = 11;
    private const double SpiralFill = 0.8;
    private const int SpiralSteps = 4000;
    private const double Fill = 0.96;
    private const int Sub = 3;

    private readonly bool _spiral;

    public PolarRenderer(bool spiral, CircleShape shape = null, string name = null, string displayName = null)
    {
        _spiral = spiral;
        Shape = shape ?? new CircleShape();
        Name = name ?? (spiral ? "spiral" : "rings");
        DisplayName = displayName ?? (spiral ? "Spiral" : "Rings");
    }

    public CircleShape Shape { get; }
    public string Name { get; }
    public string DisplayName { get; }
    public string FileNameSuffix => "_" + Name;

    public ICircular With(CircleShape shape) => new PolarRenderer(_spiral, shape, Name, DisplayName);

    private CircleShape.Placed Place(int width, int height)
    {
        var shape = Shape;
        // A spiral has no parts: it always goes all the way around.
        if (_spiral && shape.Arc < 360)
        {
            shape = shape.Copy();
            shape.Arc = 360;
        }
        return shape.Place(width, height, _spiral ? SpiralHole : RingHole, Fill);
    }

    public double? TimeAt(double x, double y, int width, int height)
    {
        var placed = Place(width, height);
        var dx = (x - placed.X) / placed.Radius;
        var dy = (y - placed.Y) / placed.Radius;
        var radius = Math.Sqrt(dx * dx + dy * dy);
        var along = placed.Along(dx, dy);
        double time;
        if (_spiral)
        {
            if (!Locate(placed, radius, along, out time, out _))
                return null;
        }
        else
        {
            if (radius < placed.Inner || radius > 1 || along > 1)
                return null;
            time = (radius - placed.Inner) / (1 - placed.Inner);
        }
        time = Math.Max(0, Math.Min(1, time));
        return placed.Inward ? 1 - time : time;
    }

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        var placed = Place(settings.Width, settings.Height);
        return _spiral ? Spiral(analysis, settings, placed) : Rings(analysis, settings, placed);
    }

    // What no ring covers stays black.
    private PixelImage Rings(MovieAnalysis analysis, RenderSettings settings, CircleShape.Placed placed)
    {
        int width = settings.Width, height = settings.Height;
        var image = new PixelImage(width, height, settings.Colour);
        double half = placed.Radius, inner = placed.Inner;
        var integral = new ColumnIntegral(analysis, settings, 2 * half * (1 - inner));
        var colour = new double[3];
        var pixel = 1 / half;
        var partial = placed.Span < 1 - 1e-9;
        // A little over a pixel of film behind each pixel: sharp, and fine rings cannot beat against the grid.
        var footprint = 1.25 * pixel / (1 - inner);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double cx = (x + 0.5 - placed.X) / half, cy = (y + 0.5 - placed.Y) / half;
                var radius = Math.Sqrt(cx * cx + cy * cy);
                var along = placed.Along(cx, cy);
                double share = 1;
                if (!placed.Filled || placed.Inner > 0)
                {
                    var reach = pixel / (2 * Math.PI * Math.Max(radius, pixel) * placed.Span);
                    var edge = Math.Abs(radius - 1) < pixel && !placed.Filled || Math.Abs(radius - inner) < pixel
                        || partial && !placed.Filled && (along < reach || along > 1 - reach);
                    if (edge)
                    {
                        var covered = 0;
                        for (int s = 0; s < Sub * Sub; s++)
                        {
                            var dx = (x + (s % Sub + 0.5) / Sub - placed.X) / half;
                            var dy = (y + (s / Sub + 0.5) / Sub - placed.Y) / half;
                            var r = Math.Sqrt(dx * dx + dy * dy);
                            if (r >= inner && (placed.Filled || r <= 1 && placed.Along(dx, dy) <= 1))
                                covered++;
                        }
                        share = covered / (double)(Sub * Sub);
                    }
                    else if (radius < inner || !placed.Filled && (radius > 1 || along > 1))
                    {
                        share = 0;
                    }
                }

                Array.Clear(colour, 0, 3);
                if (share > 0)
                {
                    if (along > 1)
                        along = along - 1 < (1 / placed.Span - 1) / 2 ? 1 : 0;
                    var across = placed.Mirrored ? 1 - Math.Abs(1 - 2 * along) : along;
                    var row = (int)(across * (MovieAnalysis.Rows - 1));
                    var time = (Math.Min(1, Math.Max(inner, radius)) - inner) / (1 - inner);
                    if (placed.Inward)
                        time = 1 - time;
                    // The ends of the film must not fade: keep the whole footprint inside it.
                    var from = Math.Max(0, Math.Min(1 - footprint, time - footprint / 2));
                    integral.Add(colour, from, from + footprint, row, share);
                }
                if (settings.OnPaper && share < 1)
                    AddPaper(colour, settings, 1 - share);
                image.Set(x, y, image.Encode(colour[0], colour[1], colour[2]));
            }
        }
        return image;
    }

    private PixelImage Spiral(MovieAnalysis analysis, RenderSettings settings, CircleShape.Placed placed)
    {
        int width = settings.Width, height = settings.Height;
        var image = new PixelImage(width, height, settings.Colour);
        var half = placed.Radius;
        var columns = new Timeline(analysis, settings).AverageColumns(SpiralSteps);
        var colour = new double[3];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Array.Clear(colour, 0, 3);
                var covered = 0;
                // Four samples per pixel, mixed in linear light, give smooth edges.
                for (int s = 0; s < 4; s++)
                {
                    var dx = (x + 0.25 + 0.5 * (s % 2) - placed.X) / half;
                    var dy = (y + 0.25 + 0.5 * (s / 2) - placed.Y) / half;
                    if (Locate(placed, Math.Sqrt(dx * dx + dy * dy), placed.Along(dx, dy), out var time, out var across))
                    {
                        covered++;
                        if (placed.Inward)
                            time = 1 - time;
                        var column = columns[Math.Max(0, Math.Min(SpiralSteps - 1, (int)(time * SpiralSteps)))];
                        var row = (int)(across * (MovieAnalysis.Rows - 1)) * 3;
                        colour[0] += column[row];
                        colour[1] += column[row + 1];
                        colour[2] += column[row + 2];
                    }
                }
                if (settings.OnPaper && covered < 4)
                    AddPaper(colour, settings, 4 - covered);
                image.Set(x, y, image.Encode(colour[0] / 4, colour[1] / 4, colour[2] / 4));
            }
        }
        return image;
    }

    private static void AddPaper(double[] colour, RenderSettings settings, double share)
    {
        colour[0] += ColorSpaces.ToLinear(settings.Background.R) * share;
        colour[1] += ColorSpaces.ToLinear(settings.Background.G) * share;
        colour[2] += ColorSpaces.ToLinear(settings.Background.B) * share;
    }

    /// <param name="time">Fraction of the film.</param>
    /// <param name="across">Position in the column, 0 (top of the frame) to 1.</param>
    private static bool Locate(CircleShape.Placed placed, double radius, double angle, out double time, out double across)
    {
        // Seen from outside the frame, each turn is only the stretch in view, read like lines of text.
        var inner = placed.Inner;
        var turns = placed.Filled ? SpiralTurns + 3 : SpiralTurns;
        var pitch = (1 - inner) / turns;
        var s = (radius - inner) / pitch - angle;
        var turn = Math.Floor(s);
        var position = turn + angle;
        if (placed.Filled)
        {
            time = Math.Max(0, Math.Min(1, position / turns));
            across = 1 - (s - turn) / SpiralFill;
            return radius >= inner && s - turn < SpiralFill;
        }

        var middle = inner + position * pitch;
        var outer = inner + turns * pitch;
        // Proportional to the length of the spiral, so that a minute is as long at the end as at the start.
        time = (middle * middle - inner * inner) / (outer * outer - inner * inner);
        across = 1 - (s - turn) / SpiralFill;
        return position >= 0 && position < turns && s - turn < SpiralFill;
    }
}
