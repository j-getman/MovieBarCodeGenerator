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
using MovieBarCodeGenerator.Core.Analysis;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>One block per shot, as wide as the shot is long, with a hairline between them.</summary>
public class ShotsRenderer : IAnalysisRenderer
{
    public string Name => "shots";
    public string DisplayName => "Shots";
    public string FileNameSuffix => "_" + Name;

    public double? TimeAt(double x, double y, int width, int height) =>
        x >= 0 && x < width && y >= 0 && y < height ? x / width : null;

    public PixelImage Render(MovieAnalysis analysis, RenderSettings settings)
    {
        settings = settings.For(analysis);
        var image = new PixelImage(settings.Width, settings.Height, settings.Colour);
        var timeline = new Timeline(analysis, settings);
        var bounds = new List<double> { timeline.Start };
        bounds.AddRange(CutDetector.Detect(analysis).Where(x => x > timeline.Start + 0.05 && x < timeline.End - 0.05));
        bounds.Add(timeline.End);

        var gap = Math.Max(1, settings.Width / 1600);
        var meanWidth = (double)settings.Width / (bounds.Count - 1);
        int PixelAt(double time) => (int)Math.Round((time - timeline.Start) / (timeline.End - timeline.Start) * settings.Width);

        for (int shot = 0; shot + 1 < bounds.Count; shot++)
        {
            int x0 = PixelAt(bounds[shot]), x1 = PixelAt(bounds[shot + 1]);
            if (x1 <= x0)
                continue;

            var inShot = new RenderSettings { Start = bounds[shot], End = bounds[shot + 1], Colour = settings.Colour };
            var part = new Timeline(analysis, inShot);
            var one = part.PicksColours ? part.OneColour(0, 1) : null;
            var column = one == null ? part.AverageColumns(1)[0] : null;
            if (x1 - x0 > gap + 1 && meanWidth > 4)
                x1 -= gap;

            for (int y = 0; y < settings.Height; y++)
            {
                var colour = one != null ? image.Encode(one[0], one[1], one[2]) : image.Encode(
                    ColumnsRenderer.Sample(column, 0, y, settings.Height),
                    ColumnsRenderer.Sample(column, 1, y, settings.Height),
                    ColumnsRenderer.Sample(column, 2, y, settings.Height));
                for (int x = x0; x < x1; x++)
                {
                    image.Set(x, y, colour);
                }
            }
        }
        return image;
    }
}
