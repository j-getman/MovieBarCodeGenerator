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

/// <summary>Time runs downwards; each line is the frame squeezed vertically.</summary>
public class StrataRenderer : IAnalysisRenderer
{
    public string Name => "strata";
    public string DisplayName => "Strata";
    public string FileNameSuffix => "_" + Name;

    public double? TimeAt(double x, double y, int width, int height) =>
        x >= 0 && x < width && y >= 0 && y < height ? y / height : null;

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        var image = new PixelImage(settings.Width, settings.Height);
        var timeline = new Timeline(analysis, settings);
        int width = analysis.ThumbnailWidth, height = analysis.ThumbnailHeight;
        var line = new double[width * 3];
        var bytes = new byte[width * 3];

        for (int y = 0; y < settings.Height; y++)
        {
            timeline.GetSlice(y, settings.Height, out var first, out var last);
            Array.Clear(line, 0, line.Length);
            for (int s = first; s < last; s++)
            {
                var thumbnail = analysis.Samples[s].Thumbnail;
                for (int k = 0; k < thumbnail.Length; k++)
                {
                    line[k % line.Length] += ColorSpaces.ToLinear(thumbnail[k]);
                }
            }
            for (int k = 0; k < line.Length; k++)
            {
                bytes[k] = ColorSpaces.ToSrgb(line[k] / (height * (last - first)));
            }
            for (int x = 0; x < settings.Width; x++)
            {
                var source = (int)((long)x * width / settings.Width) * 3;
                image.Set(x, y, bytes[source], bytes[source + 1], bytes[source + 2]);
            }
        }
        return image;
    }
}
