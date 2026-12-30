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
using System.Drawing;
using System.Drawing.Text;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>Two films in one style, one above the other, each with its label.</summary>
public static class ComparisonRenderer
{
    /// <param name="byTime">One time scale for both, so the shorter film ends early; otherwise both fill the width.</param>
    public static Bitmap Draw(ComparedFile first, ComparedFile second, IAnalysisRenderer style, int width, int height, bool byTime)
    {
        var label = Math.Max(14, height / 24);
        var strip = Math.Max(8, height / 2 - label);
        var longest = Math.Max(first.Analysis.Duration, second.Analysis.Duration);
        var result = new Bitmap(width, 2 * (strip + label));
        using var graphics = Graphics.FromImage(result);
        graphics.Clear(Color.White);
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        using var font = new Font(GalleryFonts.Medium, label * 0.6f, GraphicsUnit.Pixel);
        using var format = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };

        var top = 0;
        foreach (var (letter, file) in new[] { ("A", first), ("B", second) })
        {
            graphics.DrawString($"{letter}  {file.Name}", font, Brushes.Black, new RectangleF(2, top, width - 4, label), format);
            var share = byTime && longest > 0 ? file.Analysis.Duration / longest : 1;
            var settings = new RenderSettings
            {
                Width = Math.Max(8, (int)Math.Round(width * share)),
                Height = strip,
                BarWidth = 1,
                Start = 0,
                End = file.Analysis.Duration,
                Colour = file.Colour,
            };
            using var picture = style.Render(file.Analysis, settings).ToBitmap();
            graphics.DrawImage(picture, new Rectangle(0, top + label, picture.Width, picture.Height));
            top += strip + label;
        }
        return result;
    }
}
