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

/// <summary>The centre pixel column of real frames, never an average.</summary>
public class SlitScanRenderer : IAnalysisRenderer
{
    public string Name => "slitscan";
    public string DisplayName => "Slit scan";
    public string FileNameSuffix => "_" + Name;

    public double? TimeAt(double x, double y, int width, int height) =>
        x >= 0 && x < width && y >= 0 && y < height ? x / width : null;

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        var image = new PixelImage(settings.Width, settings.Height, settings.Colour);
        var timeline = new Timeline(analysis, settings);
        for (int x = 0; x < settings.Width; x++)
        {
            timeline.GetSlice(x, settings.Width, out var first, out var last);
            var slit = analysis.Samples[(first + last - 1) / 2].Slit;
            var empty = timeline.BarPixels(x, settings.Width, settings.Height, settings.KeepShape);
            var inside = settings.Height - 2 * empty;
            var background = settings.Background;
            for (int y = 0; y < settings.Height; y++)
            {
                if (y < empty || y >= settings.Height - empty)
                {
                    image.Set(x, y, image.Film(background.R, background.G, background.B));
                    continue;
                }
                var row = (int)((long)(y - empty) * MovieAnalysis.Rows / inside) * 3;
                image.Set(x, y, image.Film(slit[row], slit[row + 1], slit[row + 2]));
            }
        }
        return image;
    }
}
