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
using System.Globalization;

namespace MovieBarCodeGenerator.Core.Export;

/// <summary>A sheet or canvas to print, in inches.</summary>
public class PrintSpec
{
    public const double MostBleed = 1;

    /// <summary>The finished size.</summary>
    public double Width { get; set; } = 40;
    public double Height { get; set; } = 16;
    public int Dpi { get; set; } = OutputSize.DefaultPrintDpi;
    /// <summary>Drawn beyond each edge and trimmed off.</summary>
    public double Bleed { get; set; }
    /// <summary>Mirrored beyond each edge, for stretched canvas.</summary>
    public double Wrap { get; set; }
    /// <summary>"png", "tif" or "pdf".</summary>
    public string Format { get; set; } = "png";

    /// <summary>Common sizes, shorter side first: photo and poster inches, A sheets, panoramic canvas.</summary>
    public static readonly (string Name, double Short, double Long)[] Sizes =
    {
        ("4 x 6 in", 4, 6), ("5 x 7 in", 5, 7), ("8 x 10 in", 8, 10), ("11 x 14 in", 11, 14), ("12 x 18 in", 12, 18),
        ("16 x 20 in", 16, 20), ("18 x 24 in", 18, 24), ("24 x 36 in", 24, 36),
        ("A4 (21 x 29.7 cm)", 210 / 25.4, 297 / 25.4), ("A3 (29.7 x 42 cm)", 297 / 25.4, 420 / 25.4),
        ("A2 (42 x 59.4 cm)", 420 / 25.4, 594 / 25.4), ("A1 (59.4 x 84.1 cm)", 594 / 25.4, 841 / 25.4),
        ("Canvas 30 x 12 in", 12, 30), ("Canvas 40 x 16 in", 16, 40), ("Canvas 50 x 20 in", 20, 50),
        ("Canvas 60 x 24 in", 24, 60), ("Canvas 36 x 24 in", 24, 36),
    };

    private int Pixels(double inches) => (int)Math.Round(inches * Dpi);

    /// <summary>The size that is drawn (with bleed), the mirrored margin, and the size of the file, in pixels.</summary>
    public (int DrawWidth, int DrawHeight, int Margin, int FileWidth, int FileHeight) Layout()
    {
        if (!(Width >= 1 && Height >= 1 && Width <= 200 && Height <= 200))
            throw new ParameterValidationException("A print is from 1 to 200 inches on each side.");
        if (Dpi < 72 || Dpi > 600)
            throw new ParameterValidationException("Print resolution is from 72 to 600 dpi.");
        if (!(Bleed >= 0 && Bleed <= MostBleed))
            throw new ParameterValidationException($"Bleed is from 0 to {MostBleed} inch.");
        var margin = Rendering.WrapMargin.Pixels(Wrap, Dpi);
        int bleed = Pixels(Bleed), width = Pixels(Width) + 2 * bleed, height = Pixels(Height) + 2 * bleed;
        int fileWidth = width + 2 * margin, fileHeight = height + 2 * margin;
        var megapixels = (long)fileWidth * fileHeight;
        if (megapixels > OutputSize.MaxCustomPixels || fileWidth > 30000 || fileHeight > 30000)
        {
            throw new ParameterValidationException(
                $"This print is {fileWidth} x {fileHeight} pixels ({megapixels / 1_000_000} megapixels); the most is "
                + $"{OutputSize.MaxCustomPixels / 1_000_000} megapixels and 30000 on a side. Choose a lower resolution or a smaller size.");
        }
        return (width, height, margin, fileWidth, fileHeight);
    }

    public void Export(PictureSource source, string path)
    {
        var layout = Layout();
        if (IntPtr.Size < 8 && (long)layout.FileWidth * layout.FileHeight > 40_000_000)
            throw new ParameterValidationException("A print this large needs the 64 bit program (64 bit Windows).");
        var extension = Path.GetExtension(path).ToLowerInvariant();
        // TIFF files for print are 16 bit.
        if ((extension == ".tif" || extension == ".tiff") && source.Colour?.Depth != 16)
            source = source.WithDepth(16);
        var raster = source.Render(layout.DrawWidth, layout.DrawHeight);
        raster.Margin = layout.Margin;
        raster.Save(path, source.Space, Dpi, Pixels(Bleed));
    }

    /// <summary>
    /// How many moments of the film the print can show, and whether a finer scan would add real ones.
    /// </summary>
    /// <returns>A sentence, and the number of samples to scan with, or null when the scan is enough.</returns>
    public (string Text, int? FinerScan) Detail(MovieAnalysis analysis, FilmRange range, int barWidth)
    {
        var samples = analysis.Samples.Count(x => x.Time >= range.Start - 1e-6 && x.Time < range.End);
        var bars = Math.Max(1, Pixels(Width) / Math.Max(1, barWidth));
        // Finer than half a millimetre cannot be told apart.
        var useful = (int)Math.Min(bars, Width * 25.4 / 0.5);
        var each = Width * 25.4 / Math.Max(1, Math.Min(samples, bars));
        var text = string.Format(CultureInfo.InvariantCulture,
            "The scan holds {0} moments of the film: across {1:0.#} in, one every {2:0.##} mm.", samples, Width, each);
        if (samples >= useful * 0.9)
            return (text, null);
        // The whole film is scanned, of which only the range is drawn.
        var wanted = (int)Math.Ceiling(useful * analysis.Duration / Math.Max(1, range.Length) / 500) * 500;
        wanted = Math.Min(wanted, 20000);
        if (wanted <= analysis.Samples.Count)
            return (text, null);
        return (text + $" A finer scan ({wanted} samples) would show more; without it, bars repeat and no detail is added.", wanted);
    }
}
