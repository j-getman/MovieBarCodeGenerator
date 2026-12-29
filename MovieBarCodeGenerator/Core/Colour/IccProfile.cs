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
using System.Text;

namespace MovieBarCodeGenerator.Core.Colour;

/// <summary>Matrix and tone curve ICC profiles (version 2.4), built from the published primaries.</summary>
public static class IccProfile
{
    // CIE D50, the connection space of ICC profiles.
    private static readonly double[] D50 = { 0.96420, 1.0, 0.82491 };

    private static readonly Matrix3 Bradford = new(
        0.8951, 0.2664, -0.1614,
        -0.7502, 1.7135, 0.0367,
        0.0389, -0.0685, 1.0296);

    /// <summary>The colorants of a space adapted to D50: the columns are red, green and blue.</summary>
    public static Matrix3 Colorants(RgbSpace space)
    {
        space.ToXyz.Apply(1, 1, 1, out var x, out var y, out var z);
        Bradford.Apply(x, y, z, out var sr, out var sg, out var sb);
        Bradford.Apply(D50[0], D50[1], D50[2], out var dr, out var dg, out var db);
        var adapt = Bradford.Inverse() * new Matrix3(dr / sr, 0, 0, 0, dg / sg, 0, 0, 0, db / sb) * Bradford;
        return adapt * space.ToXyz;
    }

    public static byte[] For(OutputSpace output)
    {
        var space = RgbSpace.Of(output);
        var colorants = Colorants(space);

        var curve = new List<byte>(Ascii("curv"));
        curve.AddRange(Big(0));
        if (space.Gamma != null)
        {
            curve.AddRange(Big(1));
            curve.AddRange(Short((int)Math.Round(space.Gamma.Value * 256)));
        }
        else
        {
            curve.AddRange(Big(1024));
            for (int i = 0; i < 1024; i++)
                curve.AddRange(Short((int)Math.Round(space.Decode(i / 1023.0) * 65535)));
        }

        var tags = new List<(string Name, byte[] Data)>
        {
            ("desc", Description(space.Name)),
            ("cprt", Ascii("text").Concat(Big(0)).Concat(Ascii("No copyright, use freely.\0")).ToArray()),
            ("wtpt", Xyz(D50[0], D50[1], D50[2])),
        };
        for (int c = 0; c < 3; c++)
            tags.Add((new[] { "rXYZ", "gXYZ", "bXYZ" }[c], Xyz(colorants[0, c], colorants[1, c], colorants[2, c])));
        var curveData = curve.ToArray();
        tags.Add(("rTRC", curveData));
        tags.Add(("gTRC", curveData));
        tags.Add(("bTRC", curveData));

        var offset = 128 + 4 + tags.Count * 12;
        var table = new List<byte>(Big(tags.Count));
        var body = new List<byte>();
        var written = new Dictionary<byte[], int>();
        foreach (var (name, data) in tags)
        {
            if (!written.TryGetValue(data, out var at))
            {
                written[data] = at = offset + body.Count;
                body.AddRange(data);
                while (body.Count % 4 != 0)
                    body.Add(0);
            }
            table.AddRange(Ascii(name));
            table.AddRange(Big(at));
            table.AddRange(Big(data.Length));
        }

        var header = new byte[128];
        void Put(int at, byte[] bytes) => Array.Copy(bytes, 0, header, at, bytes.Length);
        Put(0, Big(offset + body.Count));
        Put(8, Big(0x02400000));
        Put(12, Ascii("mntrRGB XYZ "));
        Put(24, Short(2026).Concat(Short(1)).Concat(Short(1)).ToArray());
        Put(36, Ascii("acsp"));
        Put(68, Fixed(D50[0]).Concat(Fixed(D50[1])).Concat(Fixed(D50[2])).ToArray());
        return header.Concat(table).Concat(body).ToArray();
    }

    private static byte[] Description(string text)
    {
        var ascii = Ascii(text + "\0");
        // The unused Unicode and Macintosh parts must still be there.
        return Ascii("desc").Concat(Big(0)).Concat(Big(ascii.Length)).Concat(ascii).Concat(new byte[4 + 4 + 2 + 1 + 67]).ToArray();
    }

    private static byte[] Xyz(double x, double y, double z) =>
        Ascii("XYZ ").Concat(Big(0)).Concat(Fixed(x)).Concat(Fixed(y)).Concat(Fixed(z)).ToArray();

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
    private static byte[] Big(int value) => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
    private static byte[] Short(int value) => new[] { (byte)(value >> 8), (byte)value };
    private static byte[] Fixed(double value) => Big((int)Math.Round(value * 65536));
}
