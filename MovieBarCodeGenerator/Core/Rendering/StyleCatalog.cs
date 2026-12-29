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
