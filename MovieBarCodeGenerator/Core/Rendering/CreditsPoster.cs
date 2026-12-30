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
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>The words and pictures of a credits poster. What is empty takes no room.</summary>
public class CreditsInfo
{
    public const int MostCast = 5;

    public string Quote { get; set; } = "";
    public string Title { get; set; } = "";
    public string Year { get; set; } = "";
    public string Director { get; set; } = "";
    public string Writer { get; set; } = "";
    /// <summary>One name per line.</summary>
    public string Cast { get; set; } = "";
    public string Plot { get; set; } = "";
    /// <summary>Plain text.</summary>
    public string Rating { get; set; } = "";
    /// <summary>A picture file of the user's for the art, instead of the film's shape.</summary>
    public string Art { get; set; } = "";
    /// <summary>A picture file of the user's in place of the typed title.</summary>
    public string TitleImage { get; set; } = "";
    public string Paper { get; set; } = "Off-white";

    public static readonly (string Name, Color Color)[] Papers =
    {
        ("White", Color.White),
        ("Off-white", Color.FromArgb(250, 249, 246)),
        ("Warm cream", Color.FromArgb(244, 236, 218)),
        ("Aged paper", Color.FromArgb(232, 219, 193)),
        ("Black", Color.FromArgb(12, 12, 12)),
    };

    public CreditsInfo Copy() => (CreditsInfo)MemberwiseClone();
}

/// <summary>
/// Title and year, the film's picture as the art, then the people, with a thin strip of the whole film as
/// its signature. Measures are in units of a 2400 x 3200 sheet and scale with the poster.
/// </summary>
public static class CreditsPoster
{
    private const float Margin = 200;

    public static Bitmap Draw(
        CreditsInfo info, MovieAnalysis analysis, FilmRange range, IAnalysisRenderer style, int width, int height,
        ColourSettings colour, int barWidth = 1, bool keepShape = false)
    {
        if (width < 200 || height < 200)
            throw new ParameterValidationException("A credits poster is at least 200 x 200 pixels.");
        var unit = Math.Min(width / 2400f, height / 3200f);
        var paper = CreditsInfo.Papers.FirstOrDefault(x => string.Equals(x.Name, info.Paper, StringComparison.OrdinalIgnoreCase)).Color;
        if (paper.IsEmpty)
            throw new ParameterValidationException("The paper is one of: " + string.Join(", ", CreditsInfo.Papers.Select(x => x.Name)) + ".");
        var dark = paper.GetBrightness() < 0.5f;
        var ink = dark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(18, 18, 18);
        var grey = dark ? Color.FromArgb(160, 160, 160) : Color.FromArgb(100, 96, 90);

        var bitmap = new Bitmap(width, height);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(paper);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var margin = Margin * unit;
        var wide = width - 2 * margin;
        Font Face(FontFamily family, float size) => new(family,
            size * unit, family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel);
        using var line = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisWord };
        line.FormatFlags = StringFormatFlags.LineLimit;

        float Measure(string text, Font font, float room) => graphics.MeasureString(text, font, (int)Math.Max(1, room), line).Height;
        void Write(string text, Font font, Color color, float x, float y, float room, float tall)
        {
            using var brush = new SolidBrush(color);
            graphics.DrawString(text, font, brush, new RectangleF(x, y, room, tall), line);
        }

        // From the top: quote, title and year.
        var top = margin;
        if (info.Quote.Trim().Length > 0)
        {
            using var font = Face(GalleryFonts.Medium, 46);
            var tall = Math.Min(Measure(info.Quote.Trim(), font, wide), 3.2f * font.GetHeight(graphics));
            Write(info.Quote.Trim(), font, grey, margin, top, wide, tall);
            top += tall + 60 * unit;
        }
        using (var yearFont = Face(GalleryFonts.Medium, 64))
        {
            var year = info.Year.Trim();
            var yearWidth = year.Length == 0 ? 0 : graphics.MeasureString(year, yearFont, PointF.Empty, line).Width;
            var room = wide - (yearWidth > 0 ? yearWidth + 60 * unit : 0);
            var tall = 0f;
            if (info.TitleImage.Trim().Length > 0)
            {
                using var image = Open(info.TitleImage.Trim());
                var scale = Math.Min(room / image.Width, 240 * unit / image.Height);
                tall = image.Height * scale;
                graphics.DrawImage(image, new RectangleF(margin, top, image.Width * scale, tall));
            }
            else if (info.Title.Trim().Length > 0)
            {
                // A long title shrinks to stay on one line.
                var size = 160f;
                using (var probe = Face(GalleryFonts.Bold, size))
                    size *= Math.Min(1, room / (graphics.MeasureString(info.Title.Trim(), probe, PointF.Empty, line).Width + 2));
                using var font = Face(GalleryFonts.Bold, size);
                tall = font.GetHeight(graphics) * 1.02f;
                Write(info.Title.Trim(), font, ink, margin, top, room + 4, tall);
            }
            if (yearWidth > 0)
            {
                var high = yearFont.GetHeight(graphics);
                tall = Math.Max(tall, high);
                Write(year, yearFont, grey, width - margin - yearWidth, top + tall - high * 1.1f, yearWidth + 4, high * 1.1f);
            }
            if (tall > 0)
                top += tall + 70 * unit;
        }

        // From the bottom: rating, people, the strip and the plot.
        var bottom = height - margin;
        var columns = new[] { ("Director", info.Director), ("Writer", info.Writer), ("Cast", info.Cast) }
            .Select(x => (Head: x.Item1, Body: x.Item2.Trim())).Where(x => x.Body.Length > 0).ToList();
        using var head = Face(GalleryFonts.Bold, 42);
        using var body = Face(GalleryFonts.Medium, 38);
        var stripWidth = 640 * unit;
        var column = (wide - stripWidth - 60 * unit) / Math.Max(1, columns.Count);
        var people = 100 * unit;
        foreach (var x in columns)
            people = Math.Max(people, head.GetHeight(graphics) + 16 * unit
                + Math.Min(Measure(x.Body, body, column - 30 * unit), CreditsInfo.MostCast * 1.02f * body.GetHeight(graphics)));
        if (info.Rating.Trim().Length > 0)
        {
            using var small = Face(GalleryFonts.Medium, 30);
            var high = small.GetHeight(graphics) * 1.1f;
            Write(info.Rating.Trim(), small, grey, margin, bottom - high, wide, high);
            bottom -= high + 30 * unit;
        }
        var peopleTop = bottom - people;
        for (int i = 0; i < columns.Count; i++)
        {
            var x = margin + i * column;
            Write(columns[i].Head, head, ink, x, peopleTop, column - 30 * unit, head.GetHeight(graphics) * 1.1f);
            var under = peopleTop + head.GetHeight(graphics) + 16 * unit;
            Write(columns[i].Body, body, grey, x, under, column - 30 * unit, bottom - under + 2);
        }
        var strip = new Rectangle((int)(width - margin - stripWidth), (int)peopleTop, (int)stripWidth, (int)(92 * unit));
        Picture(graphics, StyleCatalog.All[0], analysis, range, strip, paper, colour, 1, false);
        bottom = peopleTop - 60 * unit;
        if (info.Plot.Trim().Length > 0)
        {
            using var font = Face(GalleryFonts.Medium, 40);
            var tall = Math.Min(Measure(info.Plot.Trim(), font, wide), 4.2f * font.GetHeight(graphics));
            Write(info.Plot.Trim(), font, ink, margin, bottom - tall, wide, tall);
            bottom -= tall + 60 * unit;
        }

        // What is left is the art's.
        var art = new Rectangle((int)margin, (int)top, (int)wide, (int)(bottom - top));
        if (art.Height < 8)
            throw new ParameterValidationException("There is no room left for the picture: shorten the words.");
        if (info.Art.Trim().Length > 0)
        {
            using var image = Open(info.Art.Trim());
            // Fills the art area; what hangs over is cut off.
            var scale = Math.Max((double)art.Width / image.Width, (double)art.Height / image.Height);
            float w = (float)(art.Width / scale), h = (float)(art.Height / scale);
            graphics.DrawImage(image, art, new RectangleF((image.Width - w) / 2, (image.Height - h) / 2, w, h), GraphicsUnit.Pixel);
        }
        else
        {
            // Half circles stand on the lower edge of the art area.
            if (style is ICircular { Shape: { Framing: CircleFraming.Whole, Arc: <= 180 } })
            {
                var tall = Math.Min(art.Height, art.Width / 2);
                art = new Rectangle(art.X, art.Bottom - tall, art.Width, tall);
            }
            Picture(graphics, style, analysis, range, art, paper, colour, barWidth, keepShape);
        }
        return bitmap;
    }

    private static void Picture(
        Graphics graphics, IAnalysisRenderer style, MovieAnalysis analysis, FilmRange range, Rectangle area, Color paper,
        ColourSettings colour, int barWidth, bool keepShape)
    {
        if (area.Width < 8 || area.Height < 2)
            return;
        using var picture = style.Render(analysis, new RenderSettings
        {
            Width = area.Width, Height = area.Height, BarWidth = barWidth, Start = range?.Start ?? 0, End = range?.End,
            Colour = colour, KeepShape = keepShape, Background = paper, OnPaper = true,
        }).ToBitmap();
        graphics.DrawImage(picture, area, 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel);
    }

    private static Image Open(string path)
    {
        try
        {
            // Read whole, so that the file is not kept open.
            return Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
            || ex is NotSupportedException || ex is OutOfMemoryException)
        {
            throw new ParameterValidationException($"The picture '{Path.GetFileName(path)}' could not be read.");
        }
    }
}
