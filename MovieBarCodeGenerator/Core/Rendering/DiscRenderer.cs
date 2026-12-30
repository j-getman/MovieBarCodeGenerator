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
/// The barcode wrapped clockwise around an empty centre, starting at twelve o'clock:
/// each moment is a spoke, with the top of the frame at the outer edge.
/// </summary>
public class DiscRenderer : IAnalysisRenderer
{
    /// <summary>Radius of the empty centre as a share of the disc.</summary>
    public const double Hole = 0.235;
    /// <summary>Share of the shorter side the disc covers, leaving a small margin.</summary>
    public const double Fill = 0.96;
    private const int MaxSpokes = 4000;
    private const int Sub = 3; // sub samples per pixel and axis, at the edges

    public string Name => "disc";
    public string DisplayName => "Disc";
    public string FileNameSuffix => "_" + Name;

    public double? TimeAt(double x, double y, int width, int height)
    {
        var half = Math.Min(width, height) / 2.0 * Fill;
        double dx = (x - width / 2.0) / half, dy = (y - height / 2.0) / half;
        var radius = Math.Sqrt(dx * dx + dy * dy);
        return radius >= Hole && radius <= 1 ? Turn(dx, dy) : null;
    }

    private static double Turn(double dx, double dy)
    {
        var turn = Math.Atan2(dx, -dy) / (2 * Math.PI);
        return turn < 0 ? turn + 1 : turn;
    }

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        int width = settings.Width, height = settings.Height;
        var image = new PixelImage(width, height, settings.Colour);
        var half = Math.Min(width, height) / 2.0 * Fill;
        var spokes = (int)Math.Max(360, Math.Min(MaxSpokes, 2 * Math.PI * half));
        var columns = new Timeline(analysis, settings).AverageColumns(spokes);

        var background = new[] { settings.Background.R, settings.Background.G, settings.Background.B };
        var linearBackground = new double[3];
        for (int c = 0; c < 3; c++)
        {
            linearBackground[c] = ColorSpaces.ToLinear(background[c]);
        }

        var paper = image.Encode(linearBackground[0], linearBackground[1], linearBackground[2]);
        var colour = new double[3];
        var pixel = 1 / half;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double cx = (x + 0.5 - width / 2.0) / half, cy = (y + 0.5 - height / 2.0) / half;
                var centre = Math.Sqrt(cx * cx + cy * cy);
                if (centre > 1 + pixel || centre < Hole - pixel)
                {
                    image.Set(x, y, paper);
                    continue;
                }

                // Only pixels on an edge of the ring, or near the centre where spokes are thin, need sub samples.
                var sub = centre > 1 - pixel || centre < Hole + pixel || 2 * Math.PI * centre * half < spokes * 1.5 ? Sub : 1;
                Array.Clear(colour, 0, 3);
                for (int s = 0; s < sub * sub; s++)
                {
                    var dx = (x + (s % sub + 0.5) / sub - width / 2.0) / half;
                    var dy = (y + (s / sub + 0.5) / sub - height / 2.0) / half;
                    var radius = Math.Sqrt(dx * dx + dy * dy);
                    if (radius > 1 || radius < Hole)
                    {
                        for (int c = 0; c < 3; c++)
                            colour[c] += linearBackground[c];
                        continue;
                    }

                    var column = columns[Math.Min(spokes - 1, (int)(Turn(dx, dy) * spokes))];
                    var row = (1 - (radius - Hole) / (1 - Hole)) * (MovieAnalysis.Rows - 1);
                    var above = (int)row;
                    var below = Math.Min(MovieAnalysis.Rows - 1, above + 1);
                    var mix = row - above;
                    for (int c = 0; c < 3; c++)
                        colour[c] += column[above * 3 + c] * (1 - mix) + column[below * 3 + c] * mix;
                }

                var count = sub * sub;
                image.Set(x, y, image.Encode(colour[0] / count, colour[1] / count, colour[2] / count));
            }
        }
        return image;
    }
}
