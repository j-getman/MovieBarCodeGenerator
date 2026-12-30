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
using MovieBarCodeGenerator.Core.Colour;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>
/// The counterpart of <see cref="IBarGenerator"/> for styles drawn from an analysis:
/// it draws the whole image at once instead of one bar per decoded frame.
/// </summary>
public interface IAnalysisRenderer
{
    string Name { get; }
    string DisplayName { get; }
    string FileNameSuffix { get; }
    PixelImage Render(MovieAnalysis analysis, RenderSettings settings);
    /// <summary>
    /// Which moment the point (x, y) of an image of that size shows, as a fraction of the drawn
    /// part of the film; null where the image shows none.
    /// </summary>
    double? TimeAt(double x, double y, int width, int height);
}

public class RenderSettings
{
    public int Width { get; set; } = 1000;
    public int Height { get; set; } = 500;
    public int BarWidth { get; set; } = 1;
    /// <summary>First second of the film to draw.</summary>
    public double Start { get; set; }
    /// <summary>Last second of the film to draw; null for the whole film.</summary>
    public double? End { get; set; }
    /// <summary>What shows around round pictures that have no dark ground of their own.</summary>
    public System.Drawing.Color Background { get; set; } = System.Drawing.Color.White;
    /// <summary>Columns and slit scan: leave the bars of shots that had them empty instead of stretching.</summary>
    public bool KeepShape { get; set; }
    /// <summary>Rings and spirals: show <see cref="Background"/> where they leave the frame empty, instead of black.</summary>
    public bool OnPaper { get; set; }
    /// <summary>Null to change nothing; see <see cref="ColourSettings.OrNull"/>.</summary>
    public ColourSettings Colour { get; set; }
    /// <summary>
    /// Smooth only: 1 for bars of <see cref="BarWidth"/> as usual, 0 for one bar per shot, in between for fewer, wider bars.
    /// </summary>
    public double Detail { get; set; } = 1;

    /// <summary>These settings with a colour look that adapts fitted to the film.</summary>
    public RenderSettings For(MovieAnalysis analysis)
    {
        if (Colour == null || !Colour.Adapt)
            return this;
        var result = (RenderSettings)MemberwiseClone();
        result.Colour = CanvasLook.Fit(Colour, analysis, Start, End);
        return result;
    }
}
