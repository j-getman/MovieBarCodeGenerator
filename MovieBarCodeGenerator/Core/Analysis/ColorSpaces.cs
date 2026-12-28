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

    public static byte ToSrgb(double linear)
    {
        var x = Math.Min(1, Math.Max(0, linear));
        var y = x <= 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;
        return (byte)(y * 255 + 0.5);
    }
}
