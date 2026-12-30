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
using MovieBarCodeGenerator.Core.Rendering;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text;

namespace MovieBarCodeGenerator.Core.Export;

/// <summary>A palette as a picture, and in the files other programs read.</summary>
public static class PaletteFiles
{
    /// <summary>The palette for the Nightroost studio.</summary>
    public static string Json(FilmPalette palette)
    {
        var colors = string.Join(",", palette.Colors.Select(x =>
            $"{{\"hex\":\"{x.Hex}\",\"weight\":{x.Weight.ToString("0.####", CultureInfo.InvariantCulture)}}}"));
        var year = palette.Year?.ToString(CultureInfo.InvariantCulture) ?? "null";
        return $"{{\"type\":\"nightroost-palette\",\"version\":1,\"name\":{Quote(palette.Name)},\"year\":{year},"
            + $"\"ground\":\"{palette.Ground.Hex}\",\"light\":\"{palette.Light.Hex}\",\"colors\":[{colors}]}}";
    }

    private static string Quote(string text)
    {
        var result = new StringBuilder("\"");
        foreach (var c in text ?? "")
        {
            if (c == '"' || c == '\\')
                result.Append('\\').Append(c);
            else if (c < ' ')
                result.Append("\\u").Append(((int)c).ToString("x4"));
            else
                result.Append(c);
        }
        return result.Append('"').ToString();
    }

    private static IEnumerable<(string Name, PaletteColor Color)> All(FilmPalette palette) =>
        new[] { ("ground", palette.Ground) }
            .Concat(palette.Colors.Select((x, i) => ($"color-{i + 1}", x)))
            .Concat(new[] { ("light", palette.Light) });

    // A line break in a name would start a new line of the file.
    private static string Line(string text) => new((text ?? "").Where(c => c >= ' ').ToArray());

    public static string Gpl(FilmPalette palette) =>
        $"GIMP Palette\nName: {Line(palette.Name)}\nColumns: 0\n#\n"
        + string.Concat(All(palette).Select(x => $"{x.Color.R,3} {x.Color.G,3} {x.Color.B,3}\t{x.Name}\n"));

    public static string Css(FilmPalette palette) =>
        $"/* {Line(palette.Name).Replace("*/", "* /")} */\n:root {{\n"
        + string.Concat(All(palette).Select(x => $"  --{x.Name}: {x.Color.Hex};\n")) + "}\n";

    /// <summary>Adobe swatch exchange: big endian blocks, one per color.</summary>
    public static byte[] Ase(FilmPalette palette)
    {
        var stream = new MemoryStream();
        void Short(int value) => stream.Write(new[] { (byte)(value >> 8), (byte)value }, 0, 2);
        void Int(int value)
        {
            Short(value >> 16);
            Short(value);
        }
        var colors = All(palette).ToList();
        stream.Write(Encoding.ASCII.GetBytes("ASEF"), 0, 4);
        Short(1);
        Short(0);
        Int(colors.Count);
        foreach (var (name, color) in colors)
        {
            var label = Encoding.BigEndianUnicode.GetBytes(name + "\0");
            Short(1);
            Int(2 + label.Length + 4 + 12 + 2);
            Short(label.Length / 2);
            stream.Write(label, 0, label.Length);
            stream.Write(Encoding.ASCII.GetBytes("RGB "), 0, 4);
            foreach (var channel in new[] { color.R, color.G, color.B })
            {
                var bytes = BitConverter.GetBytes(channel / 255f);
                Array.Reverse(bytes);
                stream.Write(bytes, 0, 4);
            }
            Short(2); // a normal, not a spot color
        }
        return stream.ToArray();
    }

    /// <summary>A card with each color as wide as its weight, ground and light at the ends.</summary>
    public static Bitmap Card(FilmPalette palette, int width = 1800)
    {
        var height = width * 9 / 16;
        var unit = width / 1800f;
        var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.FromArgb(palette.Ground.R, palette.Ground.G, palette.Ground.B));
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        using var light = new SolidBrush(Color.FromArgb(palette.Light.R, palette.Light.G, palette.Light.B));
        using var title = new Font(GalleryFonts.Bold, 64 * unit, GraphicsUnit.Pixel);
        using var small = new Font(GalleryFonts.Medium, 30 * unit, GraphicsUnit.Pixel);
        using var line = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
        var margin = 70 * unit;
        graphics.DrawString(palette.Name + (palette.Year == null ? "" : $"  {palette.Year}"), title, light,
            new RectangleF(margin, 50 * unit, width - 2 * margin, 90 * unit), line);

        // Small shares still get room for their code.
        var shares = palette.Colors.Select(x => Math.Max(0.08, x.Weight)).ToList();
        var x0 = margin;
        for (int i = 0; i < palette.Colors.Count; i++)
        {
            var color = palette.Colors[i];
            var wide = (float)(shares[i] / shares.Sum() * (width - 2 * margin));
            using var fill = new SolidBrush(Color.FromArgb(color.R, color.G, color.B));
            graphics.FillRectangle(fill, x0, 180 * unit, wide + 1, height - 320 * unit);
            graphics.DrawString(color.Hex, small, light, x0, height - 120 * unit);
            x0 += wide;
        }
        graphics.DrawString($"ground {palette.Ground.Hex}    light {palette.Light.Hex}", small, light, margin, height - 70 * unit);
        return bitmap;
    }

    /// <summary>Writes name.png, .ase, .gpl, .css and .json.</summary>
    public static IReadOnlyList<string> Save(FilmPalette palette, string pathWithoutExtension)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pathWithoutExtension)));
        var utf8 = new UTF8Encoding(false);
        using (var card = Card(palette))
            card.Save(pathWithoutExtension + ".png", ImageFormat.Png);
        File.WriteAllBytes(pathWithoutExtension + ".ase", Ase(palette));
        File.WriteAllText(pathWithoutExtension + ".gpl", Gpl(palette), utf8);
        File.WriteAllText(pathWithoutExtension + ".css", Css(palette), utf8);
        File.WriteAllText(pathWithoutExtension + ".json", Json(palette), utf8);
        return new[] { ".png", ".ase", ".gpl", ".css", ".json" }.Select(x => pathWithoutExtension + x).ToList();
    }
}
