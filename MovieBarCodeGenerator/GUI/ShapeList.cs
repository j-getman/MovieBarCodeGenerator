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

namespace MovieBarCodeGenerator.GUI;

/// <summary>A list of shapes with a small picture of each and a line on which way time runs.</summary>
public static class ShapeList
{
    private const int Picture = 30;
    private static readonly Dictionary<string, Bitmap> _pictures = new();
    private static MovieAnalysis _sample;

    public static void Fill(ComboBox box)
    {
        box.Items.AddRange(StyleCatalog.All.Select(x => (object)x.DisplayName).ToArray());
        box.DrawMode = DrawMode.OwnerDrawFixed;
        box.ItemHeight = Picture + 4;
        box.Width = 150;
        box.DropDownWidth = 380;
        box.MaxDropDownItems = 10;
        box.DrawItem += (s, e) =>
        {
            e.DrawBackground();
            if (e.Index < 0)
                return;
            var style = StyleCatalog.All[e.Index];
            var picture = Of(style);
            // The closed box can be lower than a line of the list.
            var side = Math.Min(Picture, e.Bounds.Height - 2);
            if (picture != null)
                e.Graphics.DrawImage(picture, e.Bounds.X + 2, e.Bounds.Y + (e.Bounds.Height - side) / 2, side, side);
            using var ink = new SolidBrush(e.ForeColor);
            var open = (e.State & DrawItemState.ComboBoxEdit) == 0;
            e.Graphics.DrawString(style.DisplayName, e.Font, ink, e.Bounds.X + side + 8, e.Bounds.Y + (open ? 2 : Math.Max(0, (e.Bounds.Height - e.Font.Height) / 2)));
            if (open)
                e.Graphics.DrawString(StyleCatalog.Hint(style), e.Font, (e.State & DrawItemState.Selected) != 0 ? ink : SystemBrushes.GrayText,
                    e.Bounds.X + Picture + 8, e.Bounds.Y + 17);
        };
    }

    /// <summary>Drawn from a made up film that goes from blue to orange, so that the way time runs shows.</summary>
    private static Bitmap Of(IAnalysisRenderer style)
    {
        if (_pictures.TryGetValue(style.Name, out var known))
            return known;
        Bitmap result = null;
        try
        {
            using var large = style.Render(Sample(), new RenderSettings { Width = 120, Height = 120 }).ToBitmap();
            result = new Bitmap(large, Picture * 2, Picture * 2);
        }
        catch (ArgumentException)
        {
        }
        return _pictures[style.Name] = result;
    }

    private static MovieAnalysis Sample()
    {
        if (_sample != null)
            return _sample;
        var film = new MovieAnalysis { Duration = 120, PictureWidth = 160, PictureHeight = 90, ThumbnailWidth = 16, ThumbnailHeight = 9 };
        for (int s = 0; s < 120; s++)
        {
            var at = s / 119.0;
            var band = s % 7 < 3 ? 0.75 : 1;
            byte red = (byte)((30 + 215 * at) * band), green = (byte)((60 + 90 * at) * band), blue = (byte)((190 - 150 * at) * band);
            var column = new ushort[MovieAnalysis.Rows * 3];
            var slit = new byte[MovieAnalysis.Rows * 3];
            var thumbnail = new byte[16 * 9 * 3];
            foreach (var (pixels, length) in new[] { (slit, slit.Length), (thumbnail, thumbnail.Length) })
            {
                for (int i = 0; i < length; i += 3)
                    (pixels[i], pixels[i + 1], pixels[i + 2]) = (red, green, blue);
            }
            for (int i = 0; i < column.Length; i += 3)
            {
                column[i] = (ushort)(ColorSpaces.ToLinear(red) * 65535);
                column[i + 1] = (ushort)(ColorSpaces.ToLinear(green) * 65535);
                column[i + 2] = (ushort)(ColorSpaces.ToLinear(blue) * 65535);
            }
            film.Samples.Add(new AnalysisSample { Time = s, Column = column, Slit = slit, Thumbnail = thumbnail });
        }
        return _sample = film;
    }
}
