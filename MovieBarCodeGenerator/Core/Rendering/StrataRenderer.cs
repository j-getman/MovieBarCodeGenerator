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
        settings = settings.For(analysis);
        var image = new PixelImage(settings.Width, settings.Height, settings.Colour);
        var timeline = new Timeline(analysis, settings);
        int width = analysis.ThumbnailWidth, height = analysis.ThumbnailHeight;
        var line = new double[width * 3];
        var colours = new Colored[width];
        var mix = settings.Colour?.Mix ?? MixSpace.Linear;

        for (int y = 0; y < settings.Height; y++)
        {
            timeline.GetSlice(y, settings.Height, out var first, out var last);
            Array.Clear(line, 0, line.Length);
            for (int s = first; s < last; s++)
            {
                var thumbnail = analysis.Samples[s].Thumbnail;
                if (mix == MixSpace.Linear)
                {
                    for (int k = 0; k < thumbnail.Length; k++)
                    {
                        line[k % line.Length] += ColorSpaces.ToLinear(thumbnail[k]);
                    }
                    continue;
                }
                for (int k = 0; k < thumbnail.Length; k += 3)
                {
                    double a = thumbnail[k] / 255.0, b = thumbnail[k + 1] / 255.0, c = thumbnail[k + 2] / 255.0;
                    if (mix == MixSpace.Oklab)
                        ColorSpaces.ToOklab(ColorSpaces.ToLinear(thumbnail[k]), ColorSpaces.ToLinear(thumbnail[k + 1]),
                            ColorSpaces.ToLinear(thumbnail[k + 2]), out a, out b, out c);
                    var at = k % line.Length;
                    line[at] += a;
                    line[at + 1] += b;
                    line[at + 2] += c;
                }
            }
            for (int k = 0; k < width; k++)
            {
                var count = (double)height * (last - first);
                double r = line[k * 3] / count, g = line[k * 3 + 1] / count, b = line[k * 3 + 2] / count;
                if (mix == MixSpace.Srgb)
                {
                    r = RgbSpace.Srgb.Decode(r);
                    g = RgbSpace.Srgb.Decode(g);
                    b = RgbSpace.Srgb.Decode(b);
                }
                else if (mix == MixSpace.Oklab)
                {
                    ColorSpaces.FromOklab(r, g, b, out r, out g, out b);
                }
                if (settings.Colour?.Adjusts == true)
                    Grade.Apply(settings.Colour, ref r, ref g, ref b);
                colours[k] = image.Encode(r, g, b);
            }
            for (int x = 0; x < settings.Width; x++)
            {
                image.Set(x, y, colours[(int)((long)x * width / settings.Width)]);
            }
        }
        return image;
    }
}
