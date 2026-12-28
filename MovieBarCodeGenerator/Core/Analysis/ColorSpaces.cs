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

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>
/// Colour values are averaged in linear light: averaging sRGB values directly darkens mixtures.
/// </summary>
public static class ColorSpaces
{
    private static readonly float[] _linear = CreateLinearTable();

    private static float[] CreateLinearTable()
    {
        var table = new float[256];
        for (int i = 0; i < 256; i++)
        {
            var x = i / 255.0;
            table[i] = (float)(x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4));
        }
        return table;
    }

    public static float ToLinear(byte srgb) => _linear[srgb];

    /// <summary>Linear RGB to OKLab (matrices published by Björn Ottosson).</summary>
    public static void ToOklab(double r, double g, double b, out double lightness, out double a, out double bb)
    {
        var l = CubeRoot(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = CubeRoot(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = CubeRoot(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        lightness = 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s;
        a = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s;
        bb = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
    }

    public static void FromOklab(double lightness, double a, double b, out double red, out double green, out double blue)
    {
        var l = Cube(lightness + 0.3963377774 * a + 0.2158037573 * b);
        var m = Cube(lightness - 0.1055613458 * a - 0.0638541728 * b);
        var s = Cube(lightness - 0.0894841775 * a - 1.2914855480 * b);
        red = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
        green = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
        blue = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
    }

    private static double Cube(double x) => x * x * x;
    private static double CubeRoot(double x) => x <= 0 ? 0 : Math.Pow(x, 1.0 / 3);

    public static byte ToSrgb(double linear)
    {
        var x = Math.Min(1, Math.Max(0, linear));
        var y = x <= 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;
        return (byte)(y * 255 + 0.5);
    }
}
