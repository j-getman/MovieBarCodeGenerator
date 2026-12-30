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
/// The barcode wrapped around an empty centre: each moment is a spoke, with the top of the frame at the
/// outer edge. A whole disc starting at twelve o'clock, or any part of one.
/// </summary>
public class DiscRenderer : ICircular
{
    /// <summary>Radius of the empty centre as a share of the disc.</summary>
    public const double Hole = 0.235;
    /// <summary>Share of the shorter side the disc covers, leaving a small margin.</summary>
    public const double Fill = 0.96;
    private const int Sub = 3; // sub samples per pixel and axis, at the edges

    public DiscRenderer(CircleShape shape = null, string name = "disc", string displayName = "Disc")
    {
        Shape = shape ?? new CircleShape();
        Name = name;
        DisplayName = displayName;
    }

    public CircleShape Shape { get; }
    public string Name { get; }
    public string DisplayName { get; }
    public string FileNameSuffix => "_" + Name;

    public ICircular With(CircleShape shape) => new DiscRenderer(shape, Name, DisplayName);

    // A disc is always seen whole: the framings that fill the frame are for rings and spirals.
    private CircleShape.Placed Place(int width, int height)
    {
        var shape = Shape;
        if (shape.Framing != CircleFraming.Whole)
        {
            shape = shape.Copy();
            shape.Framing = CircleFraming.Whole;
        }
        return shape.Place(width, height, Hole, Fill);
    }

    public double? TimeAt(double x, double y, int width, int height)
    {
        var placed = Place(width, height);
        double dx = (x - placed.X) / placed.Radius, dy = (y - placed.Y) / placed.Radius;
        var radius = Math.Sqrt(dx * dx + dy * dy);
        var along = placed.Along(dx, dy);
        return radius >= placed.Inner && radius <= 1 && along <= 1 ? along : null;
    }

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        int width = settings.Width, height = settings.Height;
        var image = new PixelImage(width, height, settings.Colour);
        var placed = Place(width, height);
        double half = placed.Radius, inner = placed.Inner;
        var integral = new ColumnIntegral(analysis, settings, 2 * Math.PI * half * placed.Span);

        var linearBackground = new double[]
        {
            ColorSpaces.ToLinear(settings.Background.R), ColorSpaces.ToLinear(settings.Background.G), ColorSpaces.ToLinear(settings.Background.B),
        };
        var paper = image.Encode(linearBackground[0], linearBackground[1], linearBackground[2]);
        var colour = new double[3];
        var pixel = 1 / half;
        var partial = placed.Span < 1 - 1e-9;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double cx = (x + 0.5 - placed.X) / half, cy = (y + 0.5 - placed.Y) / half;
                var centre = Math.Sqrt(cx * cx + cy * cy);
                if (centre > 1 + pixel || centre < inner - pixel)
                {
                    image.Set(x, y, paper);
                    continue;
                }

                // The share of the pixel inside the ring; only pixels on an edge need counting.
                var along = placed.Along(cx, cy);
                var reach = pixel / (2 * Math.PI * Math.Max(centre, pixel) * placed.Span);
                var edge = centre > 1 - pixel || centre < inner + pixel
                    || partial && (along < reach || along > 1 - reach);
                double share = along <= 1 && centre <= 1 && centre >= inner ? 1 : 0;
                if (edge)
                {
                    var covered = 0;
                    for (int s = 0; s < Sub * Sub; s++)
                    {
                        var dx = (x + (s % Sub + 0.5) / Sub - placed.X) / half;
                        var dy = (y + (s / Sub + 0.5) / Sub - placed.Y) / half;
                        var radius = Math.Sqrt(dx * dx + dy * dy);
                        if (radius <= 1 && radius >= inner && placed.Along(dx, dy) <= 1)
                            covered++;
                    }
                    share = covered / (double)(Sub * Sub);
                }
                if (share == 0)
                {
                    image.Set(x, y, paper);
                    continue;
                }

                // Outside a part disc: take the colour of the nearer end.
                if (along > 1)
                    along = along - 1 < (1 / placed.Span - 1) / 2 ? 1 : 0;
                var row = (1 - (Math.Min(1, Math.Max(inner, centre)) - inner) / (1 - inner)) * (MovieAnalysis.Rows - 1);
                var above = (int)row;
                var below = Math.Min(MovieAnalysis.Rows - 1, above + 1);
                var mix = row - above;
                // Near the centre a pixel spans many spokes: their average, not one of them.
                var footprint = Math.Min(1, reach);
                Array.Clear(colour, 0, 3);
                integral.Add(colour, along - footprint / 2, along + footprint / 2, above, 1 - mix);
                integral.Add(colour, along - footprint / 2, along + footprint / 2, below, mix);
                image.Set(x, y, image.Encode(
                    colour[0] * share + linearBackground[0] * (1 - share),
                    colour[1] * share + linearBackground[1] * (1 - share),
                    colour[2] * share + linearBackground[2] * (1 - share)));
            }
        }
        return image;
    }
}
