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
using System.Globalization;
using System.Text.RegularExpressions;

namespace MovieBarCodeGenerator.Core;

/// <summary>An output size in pixels, with the resolution to write in the file for prints.</summary>
public class OutputSize
{
    public const int DefaultPrintDpi = 300;
    private const int MaxSide = 30000;

    public OutputSize(int width, int height, int? dpi = null)
    {
        Width = width;
        Height = height;
        Dpi = dpi;
    }

    public int Width { get; }
    public int Height { get; }
    /// <summary>Null for screen sizes, unless asked for.</summary>
    public int? Dpi { get; }

    // Screen sizes are in pixels. Paper sizes are in inches or millimetres, landscape.
    private static readonly (string Name, string Size)[] Presets =
    {
        ("1080p", "1920x1080"),
        ("1440p", "2560x1440"),
        ("1440p-stacked", "2560x2880"),
        ("4k", "3840x2160"),
        ("ultrawide", "3440x1440"),
        ("a4", "297x210mm"),
        ("a3", "420x297mm"),
        ("a2", "594x420mm"),
        ("a1", "841x594mm"),
        ("12x18in", "18x12in"),
        ("18x24in", "24x18in"),
        ("24x36in", "36x24in"),
        // Panoramic canvas, 5:2.
        ("30x12in", "30x12in"),
        ("40x16in", "40x16in"),
        ("50x20in", "50x20in"),
        ("60x24in", "60x24in"),
        // Portrait sheets for gallery posters.
        ("4x5", "2400x3000"),
        ("2x3", "2400x3600"),
        ("a4-portrait", "210x297mm"),
        ("a3-portrait", "297x420mm"),
        ("a2-portrait", "420x594mm"),
        ("a1-portrait", "594x841mm"),
    };

    public const int MinCustomSide = 16;
    /// <summary>60 x 24 inches at 300 dpi is 130 million; a 16 bit file of the most needs about 2 GB of memory.</summary>
    public const long MaxCustomPixels = 200_000_000;

    /// <summary>A width and height typed by the user.</summary>
    public static OutputSize Custom(string width, string height)
    {
        int Side(string text, string name)
        {
            if (!int.TryParse((text ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                || value < MinCustomSide || value > MaxSide)
            {
                throw new ParameterValidationException($"The {name} must be a whole number of pixels from {MinCustomSide} to {MaxSide}.");
            }
            return value;
        }

        var result = new OutputSize(Side(width, "width"), Side(height, "height"));
        if ((long)result.Width * result.Height > MaxCustomPixels)
        {
            throw new ParameterValidationException(
                $"{result.Width} x {result.Height} is {(long)result.Width * result.Height / 1_000_000} megapixels; the most is {MaxCustomPixels / 1_000_000}.");
        }
        return result;
    }

    /// <summary>The other side that keeps a shape; "ratio" is width over height.</summary>
    public static int Paired(int side, double ratio, bool sideIsWidth) =>
        (int)Math.Max(1, Math.Round(sideIsWidth ? side / ratio : side * ratio));

    public static IEnumerable<string> PresetNames => Presets.Select(x => x.Name);

    /// <summary>
    /// As <see cref="Parse"/>, for sizes typed on the command line: "24x36in" is 24 wide and 36 high, even where
    /// a preset of that name is the landscape sheet in the windows.
    /// </summary>
    public static OutputSize Typed(string text, int? dpi = null)
    {
        return Read(text, dpi, asTyped: true);
    }

    /// <param name="text">A preset name, "WIDTHxHEIGHT" in pixels, or a size followed by in, cm or mm.</param>
    /// <param name="dpi">Resolution for paper sizes (300 if null). Also recorded for pixel sizes if given.</param>
    public static OutputSize Parse(string text, int? dpi = null) => Read(text, dpi, asTyped: false);

    private static OutputSize Read(string text, int? dpi, bool asTyped)
    {
        if (dpi < 1 || dpi > 2400)
            throw new ParameterValidationException("The resolution must be between 1 and 2400 dpi.");

        var name = (text ?? "").Trim().ToLowerInvariant();
        // A size written out with a unit stands for itself when typed, preset of that name or not.
        var written = asTyped && Regex.IsMatch(name, @"^\d+(\.\d+)?x\d+(\.\d+)?(in|cm|mm)$");
        var size = written ? name : Presets.FirstOrDefault(x => x.Name == name).Size ?? name;

        var match = Regex.Match(size, @"^(\d+(?:\.\d+)?)x(\d+(?:\.\d+)?)(in|cm|mm)?$");
        if (match.Success)
        {
            var width = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            var height = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            var unit = match.Groups[3].Value;
            if (unit.Length > 0)
            {
                var perInch = unit == "in" ? 1.0 : unit == "cm" ? 2.54 : 25.4;
                dpi ??= DefaultPrintDpi;
                width = Math.Round(width / perInch * dpi.Value);
                height = Math.Round(height / perInch * dpi.Value);
            }
            if (width >= 1 && height >= 1 && width <= MaxSide && height <= MaxSide
                && width == Math.Floor(width) && height == Math.Floor(height))
            {
                return new OutputSize((int)width, (int)height, dpi);
            }
        }
        throw new ParameterValidationException(
            $"Invalid size '{text}'. Use WIDTHxHEIGHT (pixels, or followed by in, cm or mm) or one of: {string.Join(", ", PresetNames)}.");
    }
}
