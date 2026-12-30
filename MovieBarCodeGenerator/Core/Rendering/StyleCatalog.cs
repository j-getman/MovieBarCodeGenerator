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

using System.Collections.Generic;

namespace MovieBarCodeGenerator.Core.Rendering;

public static class StyleCatalog
{
    public static IReadOnlyList<IAnalysisRenderer> All { get; } = new IAnalysisRenderer[]
    {
        new ColumnsRenderer(smoothed: false),
        new ColumnsRenderer(smoothed: true),
        new PolarRenderer(spiral: false),
        new PolarRenderer(spiral: true),
        new PaletteRenderer(),
        new RidgelineRenderer(),
        new StrataRenderer(),
        new ShotsRenderer(),
        new SlitScanRenderer(),
        new DiscRenderer(),
        new DiscRenderer(new CircleShape { Start = 270, Arc = 180 }, "half-disc", "Half disc"),
        new PolarRenderer(spiral: false, new CircleShape { Start = 270, Arc = 180, Hole = 0.24 }, "half-rings", "Half rings"),
        new PolarRenderer(spiral: false, new CircleShape { Framing = CircleFraming.CloseUp }, "rings-close", "Rings close up"),
        new PolarRenderer(spiral: false, new CircleShape { Framing = CircleFraming.Sweep }, "sweep", "Sweep"),
    };

    /// <summary>One line on what a shape looks like and which way time runs in it.</summary>
    public static string Hint(IAnalysisRenderer style) => style.Name switch
    {
        "columns" => "Time runs left to right, one bar per moment",
        "smooth" => "Time runs left to right, soft colors",
        "palette" => "The film's main colors, by how much time they have",
        "ridgeline" => "Time runs top to bottom, as ridges of brightness",
        "strata" => "Time runs left to right, colors stacked by share",
        "shots" => "Time runs left to right, one block per shot",
        "slitscan" => "Time runs left to right, the middle of each frame",
        "rings" => "Time runs from the center out",
        "spiral" => "Time winds from the center out",
        "disc" => "Time runs around, like a clock",
        "half-disc" => "Time runs left to right, over the top",
        "half-rings" => "A rainbow: time runs from the inside out",
        "rings-close" => "Fills the frame, time starts in the corner",
        "sweep" => "Gentle curves: time runs upwards",
        _ => "",
    };

    /// <param name="names">Comma separated style names, or "all".</param>
    public static IReadOnlyList<IAnalysisRenderer> Parse(string names)
    {
        var result = new List<IAnalysisRenderer>();
        foreach (var raw in names.Split(','))
        {
            var name = raw.Trim().ToLowerInvariant();
            if (name.Length == 0)
                continue;

            if (name == "all")
            {
                result.AddRange(All.Where(x => !result.Contains(x)));
                continue;
            }

            var style = All.FirstOrDefault(x => x.Name == name)
                ?? throw new ArgumentException($"Unknown style '{raw.Trim()}'. Available: {string.Join(", ", All.Select(x => x.Name))}, all.");
            if (!result.Contains(style))
                result.Add(style);
        }
        return result;
    }
}
