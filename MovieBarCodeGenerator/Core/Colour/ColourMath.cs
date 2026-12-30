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

namespace MovieBarCodeGenerator.Core.Colour;

/// <summary>A 3 x 3 matrix, rows first.</summary>
public class Matrix3
{
    private readonly double[] _m;

    public Matrix3(params double[] values) => _m = values;

    public double this[int row, int column] => _m[row * 3 + column];

    public void Apply(double x, double y, double z, out double a, out double b, out double c)
    {
        a = _m[0] * x + _m[1] * y + _m[2] * z;
        b = _m[3] * x + _m[4] * y + _m[5] * z;
        c = _m[6] * x + _m[7] * y + _m[8] * z;
    }

    public static Matrix3 operator *(Matrix3 p, Matrix3 q) => new(
        Enumerable.Range(0, 9).Select(i => Enumerable.Range(0, 3).Sum(k => p[i / 3, k] * q[k, i % 3])).ToArray());

    public Matrix3 Inverse()
    {
        double a = _m[0], b = _m[1], c = _m[2], d = _m[3], e = _m[4], f = _m[5], g = _m[6], h = _m[7], i = _m[8];
        var determinant = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        return new Matrix3(
            (e * i - f * h) / determinant, (c * h - b * i) / determinant, (b * f - c * e) / determinant,
            (f * g - d * i) / determinant, (a * i - c * g) / determinant, (c * d - a * f) / determinant,
            (d * h - e * g) / determinant, (b * g - a * h) / determinant, (a * e - b * d) / determinant);
    }
}

/// <summary>An RGB colour space: its primaries with a D65 white, and its tone curve.</summary>
public class RgbSpace
{
    private static readonly (double X, double Y) D65 = (0.3127, 0.3290);

    public string Name { get; }
    /// <summary>Linear RGB of this space to CIE XYZ (D65).</summary>
    public Matrix3 ToXyz { get; }
    /// <summary>Null for the sRGB curve, otherwise a plain power.</summary>
    public double? Gamma { get; }
    /// <summary>Linear sRGB to linear RGB of this space.</summary>
    public Matrix3 FromSrgb { get; private set; }

    private RgbSpace(string name, (double, double) red, (double, double) green, (double, double) blue, double? gamma)
    {
        Name = name;
        Gamma = gamma;
        var primaries = new[] { red, green, blue };
        var columns = new Matrix3(
            primaries[0].Item1 / primaries[0].Item2, primaries[1].Item1 / primaries[1].Item2, primaries[2].Item1 / primaries[2].Item2,
            1, 1, 1,
            (1 - primaries[0].Item1 - primaries[0].Item2) / primaries[0].Item2,
            (1 - primaries[1].Item1 - primaries[1].Item2) / primaries[1].Item2,
            (1 - primaries[2].Item1 - primaries[2].Item2) / primaries[2].Item2);
        columns.Inverse().Apply(D65.X / D65.Y, 1, (1 - D65.X - D65.Y) / D65.Y, out var r, out var g, out var b);
        ToXyz = columns * new Matrix3(r, 0, 0, 0, g, 0, 0, 0, b);
    }

    public static readonly RgbSpace Srgb = Create("sRGB", (0.64, 0.33), (0.30, 0.60), (0.15, 0.06), null);
    public static readonly RgbSpace DisplayP3 = Create("Display P3", (0.680, 0.320), (0.265, 0.690), (0.150, 0.060), null);
    public static readonly RgbSpace AdobeRgb = Create("Adobe RGB (1998) compatible", (0.64, 0.33), (0.21, 0.71), (0.15, 0.06), 563 / 256.0);

    private static RgbSpace Create(string name, (double, double) red, (double, double) green, (double, double) blue, double? gamma)
    {
        var space = new RgbSpace(name, red, green, blue, gamma);
        var srgb = name == "sRGB" ? space : Srgb;
        space.FromSrgb = space.ToXyz.Inverse() * srgb.ToXyz;
        return space;
    }

    public static RgbSpace Of(OutputSpace space) =>
        space == OutputSpace.DisplayP3 ? DisplayP3 : space == OutputSpace.AdobeRgb ? AdobeRgb : Srgb;

    /// <summary>Linear 0..1 to the stored value 0..1.</summary>
    public double Encode(double linear)
    {
        var x = Math.Min(1, Math.Max(0, linear));
        if (Gamma != null)
            return Math.Pow(x, 1 / Gamma.Value);
        return x <= 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;
    }

    public double Decode(double stored) => Gamma != null
        ? Math.Pow(stored, Gamma.Value)
        : stored <= 0.04045 ? stored / 12.92 : Math.Pow((stored + 0.055) / 1.055, 2.4);
}

/// <summary>
/// The adjustments, on linear sRGB values in floating point. Colours that leave the output space lose
/// chroma at the same OKLab hue and lightness; no channel is clipped on its own.
/// </summary>
public static class Grade
{
    public static void Apply(ColourSettings settings, ref double red, ref double green, ref double blue)
    {
        var exposure = Math.Pow(2, settings.Exposure);
        double r = red * exposure, g = green * exposure, b = blue * exposure;

        if (settings.Temperature != 0 || settings.Tint != 0)
        {
            // Channel gains as for white balance, scaled so that a grey keeps its luminance.
            var gainRed = Math.Pow(2, settings.Temperature / 200);
            var gainGreen = Math.Pow(2, -settings.Tint / 200);
            var gainBlue = Math.Pow(2, -settings.Temperature / 200);
            var keep = 1 / (0.2126 * gainRed + 0.7152 * gainGreen + 0.0722 * gainBlue);
            r *= gainRed * keep;
            g *= gainGreen * keep;
            b *= gainBlue * keep;
        }

        ColorSpaces.ToOklab(r, g, b, out var l, out var a, out var bb);

        var black = settings.BlackPoint / 100 * 0.25;
        var white = 1 - settings.WhitePoint / 100 * 0.25;
        l = (l - black) / (white - black);
        l = 0.5 + (l - 0.5) * (1 + settings.Contrast / 100 * 0.6);
        l = Math.Min(1, Math.Max(0, l));
        l = Curve(settings, l);

        var chroma = Math.Sqrt(a * a + bb * bb);
        var factor = 1 + settings.Saturation / 100;
        // Muted colours gain the most, vivid ones hardly any.
        factor *= 1 + settings.Vibrance / 100 * (1 - Math.Min(1, chroma / 0.25));
        if (factor > 1 && settings.Skin > 0)
            factor = 1 + (factor - 1) * (1 - Math.Min(1, settings.Skin / 100) * SkinShare(a, bb));
        a *= factor;
        bb *= factor;

        Fit(RgbSpace.Of(settings.Space), l, a, bb, out red, out green, out blue);
    }

    /// <summary>Punch, then lift, on an OKLab lightness of 0 to 1. Both keep 0 and 1 and never turn back.</summary>
    public static double Curve(ColourSettings settings, double l)
    {
        if (settings.Punch != 0)
        {
            var pivot = settings.Pivot / 100;
            var power = settings.Punch > 0 ? 1 + settings.Punch / 100 : 1 / (1 - settings.Punch / 100);
            l = l < pivot ? pivot * Math.Pow(l / pivot, power) : 1 - (1 - pivot) * Math.Pow((1 - l) / (1 - pivot), power);
        }
        // At most 0.2, below the 0.25 at which the curve would turn back.
        return l + settings.Lift / 100 * 0.2 * 4 * l * (1 - l);
    }

    /// <summary>How much an OKLab colour looks like skin, 0 to 1: orange hues of middling chroma.</summary>
    internal static double SkinShare(double a, double b)
    {
        var chroma = Math.Sqrt(a * a + b * b);
        if (chroma < 0.02 || chroma > 0.22)
            return 0;
        var hue = Math.Atan2(b, a) * 180 / Math.PI;
        var near = (hue - 52) / 28;
        var edge = Math.Min(1, Math.Min((chroma - 0.02) / 0.02, (0.22 - chroma) / 0.05));
        return Math.Exp(-near * near * near * near) * edge;
    }

    /// <summary>An OKLab colour as linear sRGB, with as much of its chroma as the output space holds.</summary>
    public static void Fit(RgbSpace space, double l, double a, double b, out double red, out double green, out double blue)
    {
        bool Inside(double scale, out double r, out double g, out double bl)
        {
            ColorSpaces.FromOklab(l, a * scale, b * scale, out r, out g, out bl);
            space.FromSrgb.Apply(r, g, bl, out var x, out var y, out var z);
            return x >= -1e-4 && y >= -1e-4 && z >= -1e-4 && x <= 1.0001 && y <= 1.0001 && z <= 1.0001;
        }

        if (Inside(1, out red, out green, out blue))
            return;

        double low = 0, high = 1;
        for (int i = 0; i < 18; i++)
        {
            var middle = (low + high) / 2;
            if (Inside(middle, out _, out _, out _))
                low = middle;
            else
                high = middle;
        }
        Inside(low, out red, out green, out blue);
    }
}
