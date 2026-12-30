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
using System.Threading;

namespace MovieBarCodeGenerator.Core.Rendering;

public class PosterFilm
{
    public string Title { get; set; }
    public MovieAnalysis Analysis { get; set; }
    /// <summary>Null for the whole film.</summary>
    public FilmRange Range { get; set; }
}

public class SheetRow
{
    public string Title { get; set; }
    /// <summary>Length of what is drawn, for strips proportional to it.</summary>
    public double Seconds { get; set; }
    /// <summary>Called when the row is drawn, so that only one analysis is in memory; null for a film that could not be read.</summary>
    public Func<PosterFilm> Load { get; set; }
}

public class SheetSection
{
    public string Heading { get; set; }
    public List<SheetRow> Rows { get; } = new();
}

/// <summary>Several films on one image: a season poster, or two films face to face.</summary>
public static class PosterComposer
{
    private static readonly Color Paper = Color.FromArgb(16, 16, 16);
    private static readonly Color Ink = Color.FromArgb(232, 232, 232);

    /// <summary>One titled barcode per film, stacked; round styles are laid out in a grid.</summary>
    public static Bitmap Poster(IReadOnlyList<PosterFilm> films, IAnalysisRenderer style, int width, int height, int barWidth, string heading,
        ColourSettings colour = null)
    {
        if (films.Count == 0)
            throw new ArgumentException("No film.");

        var columns = IsRound(style) ? (int)Math.Ceiling(Math.Sqrt(films.Count)) : 1;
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
            DrawFilm(graphics, films[i], style, new Rectangle(x, y, cellWidth, pictureHeight), barWidth, colour);
            DrawText(graphics, films[i].Title, new Rectangle(x, y + pictureHeight, cellWidth, titleHeight), StringAlignment.Near);
        }
        return bitmap;
    }

    /// <summary>Two films of equal height with their titles in a band between them.</summary>
    public static Bitmap Compare(PosterFilm first, PosterFilm second, IAnalysisRenderer style, int width, int height, int barWidth,
        ColourSettings colour = null)
    {
        var band = Math.Max(20, height / 10);
        var half = (height - band) / 2;
        CheckRoom(width, half);

        var bitmap = new Bitmap(width, height);
        using var graphics = CreateGraphics(bitmap);
        DrawFilm(graphics, first, style, new Rectangle(0, 0, width, half), barWidth, colour);
        DrawFilm(graphics, second, style, new Rectangle(0, height - half, width, half), barWidth, colour);
        var lineHeight = (height - 2 * half) / 2;
        DrawText(graphics, first.Title, new Rectangle(0, half, width, lineHeight), StringAlignment.Center);
        DrawText(graphics, second.Title, new Rectangle(0, half + lineHeight, width, lineHeight), StringAlignment.Center);
        return bitmap;
    }

    private const int TallestAutomatic = 12000;

    private class Line
    {
        public string Heading;
        public List<SheetRow> Rows;
        /// <summary>Height as a share of a row of pictures.</summary>
        public double Units = 1;
    }

    /// <summary>
    /// Many films in titled sections (the seasons of a show), in as many columns as needed to stay readable.
    /// </summary>
    /// <param name="height">Null to give every row its usual height.</param>
    /// <param name="proportional">Strips as long as their film; otherwise all the same width.</param>
    public static Bitmap Sheet(
        IReadOnlyList<SheetSection> sections, IAnalysisRenderer style, int width, int? height, int barWidth,
        string heading, bool proportional, CancellationToken cancellationToken = default, ColourSettings colour = null)
    {
        var all = sections.SelectMany(x => x.Rows).ToList();
        if (all.Count == 0)
            throw new ArgumentException("No film.");

        var round = IsRound(style);
        // Round pictures sit side by side: at least four to a line when a section has that many.
        var largest = sections.Max(x => x.Rows.Count);
        var perLine = round ? Math.Min(largest, Math.Max(4, (int)Math.Ceiling(Math.Sqrt(largest)))) : 1;
        var lines = new List<Line>();
        foreach (var section in sections)
        {
            if (!string.IsNullOrEmpty(section.Heading))
                lines.Add(new Line { Heading = section.Heading });
            for (int i = 0; i < section.Rows.Count; i += perLine)
                lines.Add(new Line { Rows = section.Rows.Skip(i).Take(perLine).ToList() });
        }

        var margin = Math.Max(4, width / 160);
        var headingHeight = string.IsNullOrEmpty(heading) ? 0 : Math.Max(24, width / 36);
        var usualPitch = round ? Math.Max(64, (width - margin) / perLine - margin + 24) : Math.Max(72, width / 16);

        var tallestHeading = width / 30.0;
        foreach (var line in lines.Where(x => x.Heading != null))
            line.Units = height == null ? Math.Min(0.4, tallestHeading / usualPitch) : 0.4;

        // Flow the lines into columns, keeping a heading with the row after it.
        List<List<Line>> columns = null;
        double tallest = 0;
        for (int count = 1; count <= lines.Count; count++)
        {
            columns = Flow(lines, count);
            tallest = columns.Max(x => x.Sum(line => line.Units));
            var pitch = height == null ? usualPitch : (height.Value - headingHeight - margin) / tallest;
            if (height == null ? tallest * pitch + headingHeight + margin <= TallestAutomatic : pitch >= 40)
                break;
        }

        var columnWidth = (width - margin) / columns.Count - margin;
        var rowPitch = height == null ? usualPitch : (int)((height.Value - headingHeight - margin) / tallest);
        var titleHeight = Math.Max(10, Math.Min(28, rowPitch / 5));
        var pictureHeight = rowPitch - titleHeight - Math.Min(margin, rowPitch / 8);
        var cellWidth = (columnWidth - margin * (perLine - 1)) / perLine;
        CheckRoom(Math.Min(cellWidth, columnWidth - 40), pictureHeight);

        var longest = Math.Max(1e-9, all.Max(x => x.Seconds));
        var bitmap = new Bitmap(width, height ?? (int)Math.Ceiling(headingHeight + margin + tallest * rowPitch));
        using var graphics = CreateGraphics(bitmap);
        if (headingHeight > 0)
            DrawText(graphics, heading, new Rectangle(margin, margin / 2, width - 2 * margin, headingHeight), StringAlignment.Center);

        for (int c = 0; c < columns.Count; c++)
        {
            var left = margin + c * (columnWidth + margin);
            double top = headingHeight + margin;
            foreach (var line in columns[c])
            {
                if (line.Heading != null)
                {
                    DrawText(graphics, line.Heading, new Rectangle(left, (int)top, columnWidth, (int)Math.Min(tallestHeading, rowPitch * line.Units)), StringAlignment.Near);
                }
                else
                {
                    for (int i = 0; i < line.Rows.Count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var row = line.Rows[i];
                        var x = left + i * (cellWidth + margin);
                        var stripWidth = proportional && !round && row.Seconds > 0
                            ? Math.Max(8, (int)Math.Round(cellWidth * row.Seconds / longest))
                            : cellWidth;
                        var area = new Rectangle(x, (int)top, stripWidth, pictureHeight);
                        var film = row.Load?.Invoke();
                        var title = row.Title;
                        if (film == null)
                        {
                            using var missing = new SolidBrush(Color.FromArgb(48, 32, 32));
                            graphics.FillRectangle(missing, area);
                            title += " (could not be read)";
                        }
                        else
                        {
                            DrawFilm(graphics, film, style, area, barWidth, colour);
                        }
                        DrawText(graphics, title, new Rectangle(x, (int)top + pictureHeight, cellWidth, titleHeight), StringAlignment.Near);
                    }
                }
                top += rowPitch * line.Units;
            }
        }
        return bitmap;
    }

    private static List<List<Line>> Flow(List<Line> lines, int count)
    {
        var capacity = lines.Sum(x => x.Units) / count;
        var result = new List<List<Line>> { new() };
        double used = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var needed = lines[i].Units + (lines[i].Heading != null && i + 1 < lines.Count ? lines[i + 1].Units : 0);
            if (result.Count < count && used > 0 && used + needed > capacity + 0.5)
            {
                result.Add(new List<Line>());
                used = 0;
            }
            result[result.Count - 1].Add(lines[i]);
            used += lines[i].Units;
        }
        return result;
    }

    private static bool IsRound(IAnalysisRenderer style) => style is ICircular { Shape: { Framing: CircleFraming.Whole } };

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

    private static void DrawFilm(Graphics graphics, PosterFilm film, IAnalysisRenderer style, Rectangle area, int barWidth, ColourSettings colour)
    {
        var settings = new RenderSettings
        {
            Width = area.Width,
            Height = area.Height,
            BarWidth = barWidth,
            Start = film.Range?.Start ?? 0,
            End = film.Range?.End,
            Background = Paper,
            Colour = colour,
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
