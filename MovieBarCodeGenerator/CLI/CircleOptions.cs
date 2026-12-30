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

using MovieBarCodeGenerator.Core;
using MovieBarCodeGenerator.Core.Rendering;
using System.Collections.Generic;
using System.Globalization;

namespace MovieBarCodeGenerator;

/// <summary>The command line choices that change the geometry of disc, rings and spiral.</summary>
public static class CircleOptions
{
    /// <returns>The styles, the round ones among them changed as asked.</returns>
    public static IReadOnlyList<IAnalysisRenderer> Apply(IReadOnlyList<IAnalysisRenderer> styles, IDictionary<string, string> given)
    {
        if (given.Count == 0)
            return styles;
        if (!styles.Any(x => x is ICircular))
            throw new ParameterValidationException("The circle options need a round --style: disc, rings, spiral or one of their relatives.");
        return styles.Select(x => x is ICircular round ? round.With(Change(round.Shape, given)) : x).ToList();
    }

    private static CircleShape Change(CircleShape from, IDictionary<string, string> given)
    {
        var shape = from.Copy();
        foreach (var pair in given)
        {
            var value = pair.Value.Trim().ToLowerInvariant();
            double Number(string text, double least, double most) =>
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number >= least && number <= most
                    ? number : throw new ParameterValidationException($"'{pair.Value}' is not a number from {least} to {most}.");
            switch (pair.Key)
            {
                case "arc": shape.Arc = Number(value, CircleShape.LeastArc, 360); break;
                case "start": shape.Start = Number(value, -360, 360); break;
                case "hole": shape.Hole = Number(value, 0, CircleShape.MostHole * 100) / 100; break;
                case "zoom": shape.Zoom = Number(value, CircleShape.LeastZoom, CircleShape.MostZoom); break;
                case "direction":
                    if (value == "cw" || value == "ccw")
                        shape.CounterClockwise = value == "ccw";
                    else if (value == "in" || value == "out")
                        shape.Inward = value == "in";
                    else
                        throw new ParameterValidationException("--direction is cw, ccw, in or out.");
                    break;
                case "framing":
                    shape.Framing = value == "whole" ? CircleFraming.Whole : value == "close" ? CircleFraming.CloseUp
                        : value == "sweep" ? CircleFraming.Sweep : value == "free" ? CircleFraming.Free
                        : throw new ParameterValidationException("--framing is whole, close, sweep or free.");
                    break;
                case "center":
                    var parts = value.Split(',');
                    if (parts.Length != 2)
                        throw new ParameterValidationException("--center is two numbers, x,y, in percent.");
                    shape.CentreX = Number(parts[0], -500, 600) / 100;
                    shape.CentreY = Number(parts[1], -500, 600) / 100;
                    break;
            }
        }
        return shape;
    }
}
