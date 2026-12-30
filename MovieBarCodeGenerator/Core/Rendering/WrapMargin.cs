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

using MovieBarCodeGenerator.Core.Colour;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>
/// A border for canvas that is stretched round a frame: the picture continued as its own mirror image,
/// so that the whole of it stays on the front.
/// </summary>
public static class WrapMargin
{
    public const double MostInches = 6;

    public static int Pixels(double inches, int? dpi)
    {
        if (!(inches >= 0 && inches <= MostInches))
            throw new ParameterValidationException($"The margin is from 0 to {MostInches} inches.");
        if (inches > 0 && dpi == null)
            throw new ParameterValidationException("A margin in inches needs a print size or a resolution (dpi).");
        return (int)Math.Round(inches * (dpi ?? 0));
    }

    /// <summary>Which pixel of a picture <paramref name="length"/> wide is seen at a place that may be outside it.</summary>
    public static int Reflect(int at, int length)
    {
        var period = 2 * length;
        var x = (at % period + period) % period;
        return x < length ? x : period - 1 - x;
    }

    public static Bitmap Mirror(Bitmap picture, int margin)
    {
        int width = picture.Width, height = picture.Height;
        var result = new Bitmap(width + 2 * margin, height + 2 * margin, PixelFormat.Format24bppRgb);
        var from = picture.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var to = result.LockBits(new Rectangle(0, 0, result.Width, result.Height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        try
        {
            var source = new byte[width * 3];
            var row = new byte[result.Width * 3];
            for (int y = 0; y < result.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(from.Scan0, Reflect(y - margin, height) * from.Stride), source, 0, source.Length);
                for (int x = 0; x < result.Width; x++)
                    Buffer.BlockCopy(source, Reflect(x - margin, width) * 3, row, x * 3, 3);
                Marshal.Copy(row, 0, IntPtr.Add(to.Scan0, y * to.Stride), row.Length);
            }
        }
        finally
        {
            picture.UnlockBits(from);
            result.UnlockBits(to);
        }
        return result;
    }

    public static DeepImage Mirror(DeepImage picture, int margin)
    {
        var result = new DeepImage(picture.Width + 2 * margin, picture.Height + 2 * margin);
        for (int y = 0; y < result.Height; y++)
        {
            var sourceRow = Reflect(y - margin, picture.Height) * picture.Width;
            for (int x = 0; x < result.Width; x++)
                Array.Copy(picture.Pixels, (sourceRow + Reflect(x - margin, picture.Width)) * 3, result.Pixels, (y * result.Width + x) * 3, 3);
        }
        return result;
    }
}
