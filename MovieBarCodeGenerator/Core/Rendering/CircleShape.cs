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
using System.Globalization;

namespace MovieBarCodeGenerator.Core.Rendering;

public enum CircleFraming
{
    /// <summary>The whole circle, or the whole part of it, inside the frame.</summary>
    Whole,
    /// <summary>The centre near a corner, the rings filling the frame.</summary>
    CloseUp,
    /// <summary>The centre well outside the frame: gentle curves.</summary>
    Sweep,
    /// <summary>The centre where it was put, the rings filling the frame.</summary>
    Free,
}

/// <summary>The geometry of disc, rings and spiral.</summary>
public class CircleShape
{
    /// <summary>How much of the circle shows, in degrees; not for spirals or filled frames.</summary>
    public double Arc { get; set; } = 360;
    /// <summary>Where that part starts, in degrees clockwise from twelve o'clock.</summary>
    public double Start { get; set; }
    public bool CounterClockwise { get; set; }
    /// <summary>Time runs from the outside in (rings and spiral).</summary>
    public bool Inward { get; set; }
    /// <summary>Radius of the empty centre as a share of the whole; null for the usual one of the shape.</summary>
    public double? Hole { get; set; }
    public CircleFraming Framing { get; set; }
    /// <summary>For <see cref="CircleFraming.Free"/>: the centre as fractions of width and height.</summary>
    public double CentreX { get; set; } = 0.3;
    public double CentreY { get; set; } = 0.75;
    /// <summary>Filled frames: 1 as framed; more moves the centre further away, as if looking closer.</summary>
    public double Zoom { get; set; } = 1;

    public const double LeastArc = 30, MostHole = 0.9, LeastZoom = 0.2, MostZoom = 8;

    public CircleShape Copy() => (CircleShape)MemberwiseClone();

    public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5},{6},{7},{8}",
        Arc, Start, CounterClockwise, Inward, Hole, Framing, CentreX, CentreY, Zoom);

    /// <summary>The shape placed in a frame of this size.</summary>
    public Placed Place(int width, int height, double hole, double fill)
    {
        hole = Math.Min(MostHole, Math.Max(0, Hole ?? (Framing == CircleFraming.Whole ? hole : 0)));
        var placed = new Placed { CounterClockwise = CounterClockwise, Inward = Inward, Mirrored = false };
        if (Framing == CircleFraming.Whole)
        {
            var span = Math.Min(360, Math.Max(LeastArc, Arc)) / 360;
            var from = Turns(Start / 360);
            var first = CounterClockwise ? Turns(from - span) : from;
            // The box around the part of the ring: its corners, and where it crosses the four directions.
            double left = 0, right = 0, top = 0, bottom = 0;
            var any = false;
            void Add(double turn, double radius)
            {
                double x = Math.Sin(2 * Math.PI * turn) * radius, y = -Math.Cos(2 * Math.PI * turn) * radius;
                if (!any)
                    (left, right, top, bottom, any) = (x, x, y, y, true);
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
            }
            foreach (var radius in new[] { hole, 1 })
            {
                Add(first, radius);
                Add(first + span, radius);
            }
            for (int quarter = 0; quarter < 4; quarter++)
            {
                if (Turns(quarter / 4.0 - first) <= span + 1e-9)
                    Add(quarter / 4.0, 1);
            }
            // As the full circle always was: a little air around it.
            var scale = Math.Min(width / (right - left), height / (bottom - top)) * fill;
            placed.Radius = scale;
            placed.X = width / 2.0 - (left + right) / 2 * scale;
            placed.Y = height / 2.0 - (top + bottom) / 2 * scale;
            placed.From = from;
            placed.Span = span;
            placed.Inner = hole;
            placed.Mirrored = span >= 1 - 1e-9;
            return placed;
        }

        var (cx, cy) = Framing == CircleFraming.CloseUp ? (-0.02, 1.02) : Framing == CircleFraming.Sweep ? (0.62, 1.9) : (CentreX, CentreY);
        var zoom = Math.Min(MostZoom, Math.Max(LeastZoom, Zoom));
        placed.X = (0.5 + (cx - 0.5) * zoom) * width;
        placed.Y = (0.5 + (cy - 0.5) * zoom) * height;
        double near = Hypot(Math.Max(0, Math.Max(-placed.X, placed.X - width)), Math.Max(0, Math.Max(-placed.Y, placed.Y - height)));
        var far = Hypot(Math.Max(Math.Abs(placed.X), Math.Abs(width - placed.X)), Math.Max(Math.Abs(placed.Y), Math.Abs(height - placed.Y)));
        placed.Radius = far;
        placed.Inner = Math.Max(hole, near / far);
        placed.Filled = true;
        if (near <= 0)
        {
            placed.From = Turns(Start / 360);
            placed.Span = 1;
            placed.Mirrored = true;
            return placed;
        }

        // Outside the frame: only the angles the frame is seen under, so that the whole film is in view.
        var middle = TurnOf(width / 2.0 - placed.X, height / 2.0 - placed.Y);
        double least = 0, most = 0;
        foreach (var (x, y) in new[] { (0, 0), (width, 0), (0, height), (width, height) })
        {
            var offset = Turns(TurnOf(x - placed.X, y - placed.Y) - middle + 0.5) - 0.5;
            least = Math.Min(least, offset);
            most = Math.Max(most, offset);
        }
        placed.Span = Math.Max(1e-6, most - least);
        placed.From = Turns(middle + (CounterClockwise ? most : least));
        return placed;
    }

    public static double Turns(double value) => value - Math.Floor(value);

    public static double TurnOf(double dx, double dy) => Turns(Math.Atan2(dx, -dy) / (2 * Math.PI));

    private static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);

    public class Placed
    {
        /// <summary>Centre and outer radius in pixels.</summary>
        public double X, Y, Radius;
        /// <summary>The nearest radius that shows, as a share of <see cref="Radius"/>.</summary>
        public double Inner;
        /// <summary>Where the visible angles start, and how many turns they cover.</summary>
        public double From, Span;
        public bool CounterClockwise, Inward, Filled;
        /// <summary>A whole circle: the frame height runs down both sides, so there is no seam.</summary>
        public bool Mirrored;

        /// <summary>Position in the visible angles, 0 to 1; above 1 outside them.</summary>
        public double Along(double dx, double dy)
        {
            var turn = TurnOf(dx, dy);
            var along = Turns(CounterClockwise ? From - turn : turn - From);
            // Filled frames show nothing else, so the edge cases are rounding.
            return Filled && Span < 1 ? Math.Min(1, along / Span) : along / Span;
        }
    }
}

/// <summary>Columns of a film that can be averaged over any stretch of it, so that fine rings leave no moire.</summary>
internal class ColumnIntegral
{
    private readonly float[][] _columns;
    private readonly double[][] _sums;

    public ColumnIntegral(MovieAnalysis analysis, RenderSettings settings, double pixels)
    {
        var count = (int)Math.Max(360, Math.Min(3000, pixels));
        _columns = new Timeline(analysis, settings).AverageColumns(count);
        _sums = new double[count + 1][];
        _sums[0] = new double[_columns[0].Length];
        for (int i = 0; i < count; i++)
        {
            _sums[i + 1] = new double[_columns[i].Length];
            for (int k = 0; k < _columns[i].Length; k++)
                _sums[i + 1][k] = _sums[i][k] + _columns[i][k];
        }
    }

    /// <summary>Adds the colour of one row, averaged from <paramref name="a"/> to <paramref name="b"/> of the film.</summary>
    public void Add(double[] colour, double a, double b, int row, double weight)
    {
        var count = _columns.Length;
        a = Math.Max(0, a) * count;
        b = Math.Min(1, b) * count;
        if (b - a < 1e-6)
        {
            var at = Math.Max(0, Math.Min(count - 1, (int)a));
            for (int c = 0; c < 3; c++)
                colour[c] += _columns[at][row * 3 + c] * weight;
            return;
        }
        int i = Math.Min(count - 1, (int)a), j = Math.Min(count - 1, (int)b);
        for (int c = 0; c < 3; c++)
        {
            var k = row * 3 + c;
            var sum = _sums[j][k] + (b - j) * _columns[j][k] - _sums[i][k] - (a - i) * _columns[i][k];
            colour[c] += sum / (b - a) * weight;
        }
    }
}

public interface ICircular : IAnalysisRenderer
{
    CircleShape Shape { get; }
    /// <summary>The same style with another geometry.</summary>
    ICircular With(CircleShape shape);
}
