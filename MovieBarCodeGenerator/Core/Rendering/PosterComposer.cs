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
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MovieBarCodeGenerator.Core.Rendering;

public class PosterFilm
{
    public string Title { get; set; }
    public MovieAnalysis Analysis { get; set; }
    /// <summary>Null for the whole film.</summary>
    public FilmRange Range { get; set; }
}

/// <summary>Several films on one image: a season poster, or two films face to face.</summary>
public static class PosterComposer
{
    private static readonly Color Paper = Color.FromArgb(16, 16, 16);
    private static readonly Color Ink = Color.FromArgb(232, 232, 232);

    /// <summary>One titled barcode per film, stacked; round styles are laid out in a grid.</summary>
    public static Bitmap Poster(IReadOnlyList<PosterFilm> films, IAnalysisRenderer style, int width, int height, int barWidth, string heading)
    {
        if (films.Count == 0)
            throw new ArgumentException("No film.");

        var columns = style is PolarRenderer ? (int)Math.Ceiling(Math.Sqrt(films.Count)) : 1;
        var rows = (films.Count + columns - 1) / columns;
        var margin = Math.Max(2, Math.Min(width, height) / 40);
        var headingHeight = string.IsNullOrEmpty(heading) ? 0 : Math.Max(12, height / 14);
        var cellWidth = (width - margin * (columns + 1)) / columns;
        var cellHeight = (height - headingHeight - margin * (rows + 1)) / rows;
        var titleHeight = Math.Max(8, Math.Min(cellHeight / 5, height / 40 + 8));
        var pictureHeight = cellHeight - titleHeight;
        CheckRoom(cellWidth, pictureHeight);

        var bitmap = new Bitmap(width, height);
        using var graphics = CreateGraphics(bitmap);
        if (headingHeight > 0)
        {
            DrawText(graphics, heading, new Rectangle(margin, margin / 2, width - 2 * margin, headingHeight), StringAlignment.Center);
        }
        for (int i = 0; i < films.Count; i++)
        {
            var x = margin + (i % columns) * (cellWidth + margin);
            var y = headingHeight + margin + (i / columns) * (cellHeight + margin);
            DrawFilm(graphics, films[i], style, new Rectangle(x, y, cellWidth, pictureHeight), barWidth);
            DrawText(graphics, films[i].Title, new Rectangle(x, y + pictureHeight, cellWidth, titleHeight), StringAlignment.Near);
        }
        return bitmap;
    }

    /// <summary>Two films of equal height with their titles in a band between them.</summary>
    public static Bitmap Compare(PosterFilm first, PosterFilm second, IAnalysisRenderer style, int width, int height, int barWidth)
    {
        var band = Math.Max(20, height / 10);
        var half = (height - band) / 2;
        CheckRoom(width, half);

        var bitmap = new Bitmap(width, height);
        using var graphics = CreateGraphics(bitmap);
        DrawFilm(graphics, first, style, new Rectangle(0, 0, width, half), barWidth);
        DrawFilm(graphics, second, style, new Rectangle(0, height - half, width, half), barWidth);
        var lineHeight = (height - 2 * half) / 2;
        DrawText(graphics, first.Title, new Rectangle(0, half, width, lineHeight), StringAlignment.Center);
        DrawText(graphics, second.Title, new Rectangle(0, half + lineHeight, width, lineHeight), StringAlignment.Center);
        return bitmap;
    }

    private static void CheckRoom(int width, int height)
    {
        if (width < 8 || height < 8)
            throw new ArgumentException("The image is too small for this many films.");
    }

    private static Graphics CreateGraphics(Bitmap bitmap)
    {
        var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Paper);
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        return graphics;
    }

    private static void DrawFilm(Graphics graphics, PosterFilm film, IAnalysisRenderer style, Rectangle area, int barWidth)
    {
        var settings = new RenderSettings
        {
            Width = area.Width,
            Height = area.Height,
            BarWidth = barWidth,
            Start = film.Range?.Start ?? 0,
            End = film.Range?.End,
        };
        using var picture = style.Render(film.Analysis, settings).ToBitmap();
        graphics.DrawImage(picture, area);
    }

    private static void DrawText(Graphics graphics, string text, Rectangle area, StringAlignment alignment)
    {
        using var font = new Font(FontFamily.GenericSansSerif, Math.Max(6, area.Height * 0.55f), GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Ink);
        using var format = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = alignment,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
        };
        graphics.DrawString(text ?? "", font, brush, area, format);
    }
}
