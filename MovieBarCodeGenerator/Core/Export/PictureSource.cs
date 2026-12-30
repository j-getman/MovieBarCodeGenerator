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
using MovieBarCodeGenerator.Core.Rendering;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MovieBarCodeGenerator.Core.Export;

/// <summary>
/// One film's picture, ready to be drawn at any size: a shape, a color and, for posters, the words.
/// Every size is drawn afresh from the scan; nothing is enlarged.
/// </summary>
public class PictureSource
{
    public MovieAnalysis Analysis { get; set; }
    public FilmRange Range { get; set; }
    public IAnalysisRenderer Shape { get; set; }
    /// <summary>Null for the colors as filmed.</summary>
    public ColourSettings Colour { get; set; }
    public int BarWidth { get; set; } = 1;
    public double Detail { get; set; } = 1;
    public bool KeepShape { get; set; }
    /// <summary>Null for the plain picture, edge to edge; otherwise a gallery poster.</summary>
    public PosterWords Poster { get; set; }
    /// <summary>Set for a credits poster; it takes the place of <see cref="Poster"/>.</summary>
    public CreditsInfo Credits { get; set; }
    /// <summary>Set to draw something else: given width, height and whether the paper is black.</summary>
    public Func<int, int, bool, Raster> Custom { get; set; }

    public PictureSource WithDepth(int depth)
    {
        var result = (PictureSource)MemberwiseClone();
        result.Colour = Colour?.Copy() ?? new ColourSettings();
        result.Colour.Depth = depth;
        return result;
    }

    public OutputSpace Space => Colour?.Space ?? OutputSpace.Srgb;

    public Raster Render(int width, int height, bool black = false)
    {
        if (Custom != null)
            return Custom(width, height, black);
        if (Credits != null)
        {
            using var sheet = CreditsPoster.Draw(Credits, Analysis, Range, Shape, width, height, Colour, BarWidth, KeepShape);
            return From(sheet, Colour);
        }
        if (Poster == null)
        {
            var settings = new RenderSettings
            {
                Width = width,
                Height = height,
                BarWidth = BarWidth,
                Detail = Detail,
                Start = Range.Start,
                End = Range.End,
                Colour = Colour,
                KeepShape = KeepShape,
            };
            if (black)
                settings.Background = Color.Black;
            var picture = Shape.Render(Analysis, settings);
            return new Raster(width, height, picture.Pixels, picture.Deep);
        }

        var look = new GalleryLook
        {
            Width = width, Height = height, Dark = Poster.Dark || black, Black = black, Colour = Colour, KeepShape = KeepShape,
        };
        var film = new PosterFilm { Title = Poster.Title, Analysis = Analysis, Range = Range };
        using var bitmap = Shape is DiscRenderer
            ? GalleryComposer.Single(film, Poster.Title, Poster.Year, Poster.Under, look, (DiscRenderer)Shape)
            : GalleryComposer.Strips(new[] { new SheetRow { Load = () => film } }, Shape, BarWidth,
                new GalleryText { Title = Poster.Title, Year = Poster.Year, Side = Poster.Under }, look);
        return From(bitmap, Colour, look.Layers);
    }

    /// <summary>The pixels of a bitmap, with the full precision of what was drawn on it for 16 bit color.</summary>
    public static Raster From(Bitmap bitmap, ColourSettings colour = null, IEnumerable<(Rectangle Area, PixelImage Picture)> layers = null)
    {
        int width = bitmap.Width, height = bitmap.Height;
        var rgb = new byte[checked(width * height * 3)];
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[width * 3];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                for (int x = 0; x < row.Length; x += 3)
                {
                    var at = y * row.Length + x;
                    rgb[at] = row[x + 2];
                    rgb[at + 1] = row[x + 1];
                    rgb[at + 2] = row[x];
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        if (colour?.Depth != 16)
            return new Raster(width, height, rgb);
        var deep = DeepImage.From(bitmap);
        foreach (var (area, picture) in layers ?? Enumerable.Empty<(Rectangle, PixelImage)>())
            deep.Overlay(picture, area);
        return new Raster(width, height, rgb, deep.Pixels);
    }
}

/// <summary>The words of a gallery poster.</summary>
public class PosterWords
{
    public string Title { get; set; }
    public string Year { get; set; }
    public string Under { get; set; }
    public bool Dark { get; set; }
}
