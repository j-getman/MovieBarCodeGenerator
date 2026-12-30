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
using System.Globalization;
using System.Drawing.Text;
using System.Threading;

namespace MovieBarCodeGenerator.Core.Rendering;

public class GalleryLook
{
    public int Width { get; set; } = 2400;
    public int Height { get; set; } = 3000;
    public bool Dark { get; set; }
    /// <summary>With <see cref="Dark"/>: pure black paper, which an OLED screen leaves unlit.</summary>
    public bool Black { get; set; }
    /// <summary>Write each row's title under it.</summary>
    public bool Labels { get; set; }
    /// <summary>See <see cref="RenderSettings.KeepShape"/>.</summary>
    public bool KeepShape { get; set; }

    /// <summary>Applied to the films and swatches; paper and ink only move to the output space.</summary>
    public ColourSettings Colour { get; set; }
    /// <summary>Filled while drawing with 16 bit colour: what to save at full precision.</summary>
    public List<(Rectangle Area, PixelImage Picture)> Layers { get; } = new();

    public Color Paper => Stored(PaperSource);
    public Color Ink => Stored(Dark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(17, 17, 17));
    public Color Grey => Stored(Dark ? Color.FromArgb(150, 150, 150) : Color.FromArgb(120, 120, 120));
    /// <summary>The paper as the renderers take it, in sRGB.</summary>
    internal Color PaperSource => !Dark ? Color.White : Black ? Color.Black : Color.FromArgb(12, 12, 12);

    private Color Stored(Color srgb)
    {
        if (Colour == null || Colour.Space == OutputSpace.Srgb)
            return srgb;
        var c = new PixelImage(1, 1, Colour).Encode(
            ColorSpaces.ToLinear(srgb.R), ColorSpaces.ToLinear(srgb.G), ColorSpaces.ToLinear(srgb.B));
        return Color.FromArgb(c.R, c.G, c.B);
    }
}

/// <summary>The words around the pictures. Empty ones are left out.</summary>
public class GalleryText
{
    public string Title { get; set; }
    /// <summary>Top right: the season.</summary>
    public string Side { get; set; }
    public string Year { get; set; }
    /// <summary>"10 EPISODES", "3 FILMS".</summary>
    public string Count { get; set; }
    public string Aspect { get; set; }

    public string FooterWith(string aspect) => string.Join("  /  ", new[] { Year, Count, aspect }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public static string AspectOf(MovieAnalysis analysis)
    {
        if (analysis == null || analysis.PictureHeight <= 0)
            return null;
        var ratio = (double)analysis.PictureWidth / analysis.PictureHeight;
        foreach (var (value, name) in new[]
        {
            (4 / 3.0, "4:3"), (1.66, "1.66:1"), (16 / 9.0, "16:9"), (1.85, "1.85:1"), (2.0, "2:1"), (2.35, "2.35:1"), (2.39, "2.39:1"),
        })
        {
            if (Math.Abs(ratio / value - 1) < 0.012)
                return name;
        }
        return ratio.ToString("0.00", CultureInfo.InvariantCulture) + ":1";
    }
}

/// <summary>
/// The gallery layout: a bold title, pictures edge to edge, a few colour swatches and one line of facts.
/// Measures are in units of a 2400 x 3000 sheet and scale with the poster.
/// </summary>
public static class GalleryComposer
{
    private const float Margin = 170;

    /// <summary>One strip per film, one under the other.</summary>
    public static Bitmap Strips(
        IReadOnlyList<SheetRow> rows, IAnalysisRenderer style, int barWidth, GalleryText text, GalleryLook look, CancellationToken cancellationToken = default)
    {
        if (rows.Count == 0)
            throw new ArgumentException("No film.");

        var unit = Unit(look);
        var bitmap = New(look, out var graphics);
        using (graphics)
        {
            var area = Area(look, unit);
            var facts = new Facts();
            var pitch = area.Height / (double)rows.Count;
            var gap = Math.Max(1, Math.Min(22 * unit, pitch * 0.12));
            pitch = (area.Height + gap) / rows.Count;
            var label = look.Labels ? Math.Min(34 * unit, (float)pitch * 0.2f) : 0;
            var height = pitch - gap - label * 1.3;
            if (height < 2)
                throw new ArgumentException("The poster is too small for this many strips.");

            for (int i = 0; i < rows.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var top = (int)Math.Round(area.Top + i * pitch);
                var bottom = (int)Math.Round(area.Top + i * pitch + height);
                var strip = new Rectangle(area.Left, top, area.Width, bottom - top);
                Draw(graphics, rows[i], style, strip, barWidth, look, facts);
                if (label > 0)
                    Write(graphics, rows[i].Title, GalleryFonts.Medium, label * 0.8f, look.Grey, area.Left, bottom + label * 1.05f, area.Width);
            }
            Frame(graphics, look, unit, text, facts);
        }
        return bitmap;
    }

    /// <summary>A grid of discs, numbered underneath.</summary>
    public static Bitmap Discs(
        IReadOnlyList<SheetRow> rows, GalleryText text, GalleryLook look,
        CancellationToken cancellationToken = default, DiscRenderer disc = null)
    {
        if (rows.Count == 0)
            throw new ArgumentException("No film.");

        var unit = Unit(look);
        var bitmap = New(look, out var graphics);
        using (graphics)
        {
            var area = Area(look, unit);
            var facts = new Facts();
            var gap = 50 * unit;
            var label = 90 * unit;

            // As many columns as give the largest discs.
            int columns = 1;
            double side = 0;
            for (int c = 1; c <= rows.Count; c++)
            {
                var lines = (rows.Count + c - 1) / c;
                var size = Math.Min((area.Width - (c - 1) * gap) / c, (area.Height - (lines - 1) * gap) / lines - label);
                if (size > side)
                {
                    side = size;
                    columns = c;
                }
            }
            if (side < 8)
                throw new ArgumentException("The poster is too small for this many discs.");

            var rowsOfDiscs = (rows.Count + columns - 1) / columns;
            var across = columns == 1 ? 0 : (area.Width - columns * side) / (columns - 1);
            var down = rowsOfDiscs == 1 ? 0 : Math.Min((area.Height - rowsOfDiscs * (side + label)) / (rowsOfDiscs - 1), side * 0.25);
            var blockHeight = rowsOfDiscs * (side + label) + (rowsOfDiscs - 1) * down;
            var startY = area.Top + (area.Height - blockHeight) / 2;
            var style = disc ?? new DiscRenderer();
            for (int i = 0; i < rows.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var x = columns == 1 ? area.Left + (area.Width - side) / 2 : area.Left + i % columns * (side + across);
                var y = startY + i / columns * (side + label + down);
                var square = new Rectangle((int)x, (int)y, (int)side, (int)side);
                Draw(graphics, rows[i], style, Grow(square), 1, look, facts);
                Write(graphics, rows[i].Title, GalleryFonts.Bold, 36 * unit, look.Ink,
                    (float)x, (float)(y + side + label * 0.7), (float)side, StringAlignment.Center);
            }
            Frame(graphics, look, unit, text, facts);
        }
        return bitmap;
    }

    /// <summary>One episode or film: a large disc, its name and year, and the show under it.</summary>
    public static Bitmap Single(PosterFilm film, string name, string year, string show, GalleryLook look, DiscRenderer disc = null)
    {
        var unit = Unit(look);
        var bitmap = New(look, out var graphics);
        using (graphics)
        {
            float width = look.Width, height = look.Height, margin = Margin * unit;
            var textBlock = 800 * unit;
            var side = Math.Min(width - 2 * 180 * unit, height - textBlock - 200 * unit);
            if (side < 16)
                throw new ArgumentException("The poster is too small.");

            // The places of a 4:5 sheet; spare height is shared above and below.
            var spare = Math.Max(0, height - (200 * unit + side + textBlock));
            var top = 200 * unit + spare / 2;
            var square = new Rectangle((int)((width - side) / 2), (int)top, (int)side, (int)side);
            Draw(graphics, new SheetRow { Load = () => film }, disc ?? new DiscRenderer(), Grow(square), 1, look, new Facts());

            var baseline = top + side + 400 * unit;
            var upper = (name ?? "").ToUpperInvariant();
            var nameSize = Fit(graphics, upper, GalleryFonts.Display, 190 * unit, width - 2 * margin - 260 * unit, 0);
            var nameWidth = Measure(graphics, upper, GalleryFonts.Display, nameSize, 0);
            var yearWidth = string.IsNullOrWhiteSpace(year) ? 0 : Measure(graphics, year, GalleryFonts.Display, 84 * unit, 0);
            var space = yearWidth > 0 ? 50 * unit : 0;
            var left = (width - nameWidth - space - yearWidth) / 2;
            Text(graphics, upper, GalleryFonts.Display, nameSize, look.Ink, left, baseline, 0);
            if (yearWidth > 0)
                Text(graphics, year, GalleryFonts.Display, 84 * unit, look.Grey, left + nameWidth + space, baseline, 0);
            if (!string.IsNullOrWhiteSpace(show))
            {
                Write(graphics, show.ToUpperInvariant(), GalleryFonts.Medium, 40 * unit, look.Grey,
                    margin, baseline + 120 * unit, width - 2 * margin, StringAlignment.Center, 8 * unit);
            }
        }
        return bitmap;
    }

    /// <summary>The square whose disc, with the renderer's own margin, fills the given one.</summary>
    private static Rectangle Grow(Rectangle square)
    {
        var extra = (int)Math.Round(square.Width * (1 / DiscRenderer.Fill - 1) / 2);
        square.Inflate(extra, extra);
        return square;
    }

    private static float Unit(GalleryLook look) => Math.Min(look.Width / 2400f, look.Height / 3000f);

    private static Bitmap New(GalleryLook look, out Graphics graphics)
    {
        var bitmap = new Bitmap(look.Width, look.Height);
        graphics = Graphics.FromImage(bitmap);
        graphics.Clear(look.Paper);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        return bitmap;
    }

    /// <summary>What the footer takes from the films themselves, gathered while they are drawn.</summary>
    private class Facts
    {
        public PosterPalette Palette { get; } = new();
        public List<string> Aspects { get; } = new();
    }

    /// <summary>The room between title and footer.</summary>
    private static Rectangle Area(GalleryLook look, float unit)
    {
        var margin = Margin * unit;
        var top = (int)Math.Round(260 * unit);
        return new Rectangle((int)Math.Round(margin), top,
            (int)Math.Round(look.Width - 2 * margin), (int)Math.Round(look.Height - 240 * unit) - top);
    }

    /// <summary>Title, season, swatches and footer.</summary>
    private static void Frame(Graphics graphics, GalleryLook look, float unit, GalleryText text, Facts facts)
    {
        float width = look.Width, height = look.Height, margin = Margin * unit;
        var side = (text.Side ?? "").ToUpperInvariant();
        var sideWidth = 0f;
        if (side.Length > 0)
        {
            var sideSize = Fit(graphics, side, GalleryFonts.Medium, 34 * unit, (width - 2 * margin) * 0.3f, 3 * unit);
            sideWidth = Measure(graphics, side, GalleryFonts.Medium, sideSize, 3 * unit);
            Text(graphics, side, GalleryFonts.Medium, sideSize, look.Ink, width - margin - sideWidth, 190 * unit, 3 * unit);
        }
        var room = width - 2 * margin - (sideWidth > 0 ? sideWidth + 60 * unit : 0);
        Write(graphics, (text.Title ?? "").ToUpperInvariant(), GalleryFonts.Bold, 50 * unit, look.Ink, margin, 190 * unit, room, StringAlignment.Near, 3 * unit);

        var x = margin;
        foreach (var picked in facts.Palette.Pick(6))
        {
            var c = new PixelImage(1, 1, look.Colour).Film(picked.R, picked.G, picked.B);
            var colour = Color.FromArgb(c.R, c.G, c.B);
            using var brush = new SolidBrush(colour);
            graphics.FillRectangle(brush, x, height - 180 * unit, 46 * unit, 45 * unit);
            x += 46 * unit;
        }
        // The shape most of the films have.
        var aspect = text.Aspect ?? facts.Aspects.GroupBy(a => a).OrderByDescending(a => a.Count()).FirstOrDefault()?.Key;
        var footer = text.FooterWith(aspect).ToUpperInvariant();
        if (footer.Length > 0)
        {
            var space = width - margin - x - 40 * unit;
            var size = Fit(graphics, footer, GalleryFonts.Bold, 34 * unit, space, 2 * unit);
            var footerWidth = Measure(graphics, footer, GalleryFonts.Bold, size, 2 * unit);
            Text(graphics, footer, GalleryFonts.Bold, size, look.Ink, width - margin - footerWidth, height - 140 * unit, 2 * unit);
        }
    }

    private static void Draw(
        Graphics graphics, SheetRow row, IAnalysisRenderer style, Rectangle area, int barWidth, GalleryLook look, Facts facts)
    {
        var film = row.Load?.Invoke();
        if (film == null)
        {
            using var missing = new SolidBrush(Color.FromArgb(128, 128, 128));
            graphics.FillRectangle(missing, area);
            return;
        }
        facts.Palette.Add(film.Analysis, film.Range);
        if (GalleryText.AspectOf(film.Analysis) is { } shape)
            facts.Aspects.Add(shape);
        var settings = new RenderSettings
        {
            Width = area.Width,
            Height = area.Height,
            BarWidth = barWidth,
            Start = film.Range?.Start ?? 0,
            End = film.Range?.End,
            Background = look.PaperSource,
            KeepShape = look.KeepShape,
            Colour = look.Colour,
        };
        var pixels = style.Render(film.Analysis, settings);
        using var picture = pixels.ToBitmap();
        graphics.DrawImage(picture, area);
        if (pixels.Deep != null)
            look.Layers.Add((area, pixels));
    }

    // Text is drawn as outlines, letter by letter, for exact spacing at any size.

    private static void Write(Graphics graphics, string text, FontFamily family, float size, Color colour,
        float left, float baseline, float width, StringAlignment alignment = StringAlignment.Near, float tracking = 0)
    {
        if (string.IsNullOrEmpty(text) || width < 4)
            return;
        var fitted = Fit(graphics, text, family, size, width, tracking);
        var used = Measure(graphics, text, family, fitted, tracking * fitted / size);
        var x = alignment == StringAlignment.Center ? left + (width - used) / 2
            : alignment == StringAlignment.Far ? left + width - used : left;
        Text(graphics, text, family, fitted, colour, x, baseline, tracking * fitted / size);
    }

    /// <summary>The size at which the text fits the width: long titles shrink.</summary>
    private static float Fit(Graphics graphics, string text, FontFamily family, float size, float width, float tracking)
    {
        var used = Measure(graphics, text, family, size, tracking);
        return used <= width ? size : Math.Max(1, size * width / used);
    }

    private static float Measure(Graphics graphics, string text, FontFamily family, float size, float tracking)
    {
        if (string.IsNullOrEmpty(text))
            return 0;
        using var font = new Font(family, size, StyleOf(family), GraphicsUnit.Pixel);
        using var format = Format();
        return text.Sum(c => graphics.MeasureString(c.ToString(), font, PointF.Empty, format).Width + tracking) - tracking;
    }

    private static void Text(Graphics graphics, string text, FontFamily family, float size, Color colour, float x, float baseline, float tracking)
    {
        var style = StyleOf(family);
        using var font = new Font(family, size, style, GraphicsUnit.Pixel);
        using var format = Format();
        using var brush = new SolidBrush(colour);
        var ascent = size * family.GetCellAscent(style) / family.GetEmHeight(style);
        using var path = new GraphicsPath(FillMode.Winding); // instanced fonts have overlapping contours
        foreach (var c in text)
        {
            var letter = c.ToString();
            if (!char.IsWhiteSpace(c))
                path.AddString(letter, family, (int)style, size, new PointF(x, baseline - ascent), format);
            x += graphics.MeasureString(letter, font, PointF.Empty, format).Width + tracking;
        }
        var mode = graphics.PixelOffsetMode;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.FillPath(brush, path);
        graphics.PixelOffsetMode = mode;
    }

    private static FontStyle StyleOf(FontFamily family) =>
        family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;

    private static StringFormat Format()
    {
        var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        return format;
    }
}
