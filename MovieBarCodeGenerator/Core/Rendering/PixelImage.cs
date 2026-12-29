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

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>One colour as it goes into the file.</summary>
public readonly struct Colored
{
    public readonly byte R, G, B;
    public readonly ushort R16, G16, B16;

    public Colored(byte r, byte g, byte b) : this(r, g, b, (ushort)(r * 257), (ushort)(g * 257), (ushort)(b * 257)) { }

    public Colored(byte r, byte g, byte b, ushort r16, ushort g16, ushort b16)
    {
        R = r;
        G = g;
        B = b;
        R16 = r16;
        G16 = g16;
        B16 = b16;
    }
}

/// <summary>
/// A plain 24 bits RGB image, so that renderers do not depend on any imaging library.
/// </summary>
public class PixelImage
{
    public int Width { get; }
    public int Height { get; }
    /// <summary>Rows from top to bottom, 3 bytes per pixel in R, G, B order.</summary>
    public byte[] Pixels { get; }

    /// <summary>The same picture with 16 bits, when the colour settings ask for them.</summary>
    public ushort[] Deep { get; }

    private readonly ColourSettings _colour;
    private readonly RgbSpace _space;

    public PixelImage(int width, int height, ColourSettings colour = null)
    {
        Width = width;
        Height = height;
        Pixels = new byte[checked(width * height * 3)];
        _colour = colour;
        _space = colour == null ? null : RgbSpace.Of(colour.Space);
        if (colour?.Depth == 16)
            Deep = new ushort[Pixels.Length];
    }

    /// <summary>A linear sRGB colour in the values of the output file.</summary>
    public Colored Encode(double red, double green, double blue)
    {
        if (_colour == null)
            return new Colored(ColorSpaces.ToSrgb(red), ColorSpaces.ToSrgb(green), ColorSpaces.ToSrgb(blue));
        if (_colour.Space != OutputSpace.Srgb)
            _space.FromSrgb.Apply(red, green, blue, out red, out green, out blue);
        double r = _space.Encode(red), g = _space.Encode(green), b = _space.Encode(blue);
        return new Colored((byte)(r * 255 + 0.5), (byte)(g * 255 + 0.5), (byte)(b * 255 + 0.5),
            (ushort)(r * 65535 + 0.5), (ushort)(g * 65535 + 0.5), (ushort)(b * 65535 + 0.5));
    }

    /// <summary>A stored sRGB colour of the film, with the adjustments.</summary>
    public Colored Film(byte red, byte green, byte blue)
    {
        if (_colour == null)
            return new Colored(red, green, blue);
        double r = ColorSpaces.ToLinear(red), g = ColorSpaces.ToLinear(green), b = ColorSpaces.ToLinear(blue);
        if (_colour.Adjusts)
            Grade.Apply(_colour, ref r, ref g, ref b);
        return Encode(r, g, b);
    }

    public void Set(int x, int y, Colored colour)
    {
        Set(x, y, colour.R, colour.G, colour.B);
        if (Deep != null)
        {
            var i = (y * Width + x) * 3;
            Deep[i] = colour.R16;
            Deep[i + 1] = colour.G16;
            Deep[i + 2] = colour.B16;
        }
    }

    public void Set(int x, int y, byte r, byte g, byte b)
    {
        var i = (y * Width + x) * 3;
        Pixels[i] = r;
        Pixels[i + 1] = g;
        Pixels[i + 2] = b;
    }
}
