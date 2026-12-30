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

using MovieBarCodeGenerator.Core;
using MovieBarCodeGenerator.Core.Analysis;
using MovieBarCodeGenerator.Core.Colour;
using MovieBarCodeGenerator.Core.Rendering;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class ColourTests
{
    private static MovieAnalysis Film() => Made.Film(Made.Run(1, 60).ToList());

    private static RenderSettings Sized(ColourSettings colour) =>
        new() { Width = 120, Height = 80, Colour = colour };

    [Test]
    public void Neutral_settings_change_no_byte()
    {
        Assert.IsNull(new ColourSettings().OrNull());
        var film = Film();
        foreach (var style in StyleCatalog.All)
        {
            var usual = style.Render(film, Sized(null)).Pixels;
            // Sixteen bit takes the colour path but asks for no change.
            var path = style.Render(film, Sized(new ColourSettings { Depth = 16 }));
            CollectionAssert.AreEqual(usual, path.Pixels, style.Name);
            Assert.IsNotNull(path.Deep, style.Name);
        }
    }

    [TestCase(OutputSpace.DisplayP3, 255, 0, 0, 234, 51, 35)]
    [TestCase(OutputSpace.DisplayP3, 0, 255, 0, 117, 251, 76)]
    [TestCase(OutputSpace.AdobeRgb, 255, 0, 0, 219, 0, 0)]
    [TestCase(OutputSpace.AdobeRgb, 0, 255, 0, 144, 255, 60)]
    [TestCase(OutputSpace.DisplayP3, 255, 255, 255, 255, 255, 255)]
    [TestCase(OutputSpace.AdobeRgb, 0, 0, 0, 0, 0, 0)]
    public void Colours_convert_to_their_published_values(OutputSpace space, int r, int g, int b, int toR, int toG, int toB)
    {
        var c = new PixelImage(1, 1, new ColourSettings { Space = space }).Film((byte)r, (byte)g, (byte)b);
        Assert.LessOrEqual(Math.Abs(c.R - toR), 1, "red " + c.R);
        Assert.LessOrEqual(Math.Abs(c.G - toG), 1, "green " + c.G);
        Assert.LessOrEqual(Math.Abs(c.B - toB), 1, "blue " + c.B);
    }

    // Columns are red, green and blue: X, Y, Z adapted to D50, as in the usual sRGB and Display P3 profiles.
    [TestCase(OutputSpace.Srgb, new[] { 0.4361, 0.2225, 0.0139, 0.3851, 0.7169, 0.0971, 0.1431, 0.0606, 0.7139 })]
    [TestCase(OutputSpace.DisplayP3, new[] { 0.5151, 0.2412, -0.0011, 0.2920, 0.6922, 0.0419, 0.1571, 0.0666, 0.7841 })]
    [TestCase(OutputSpace.AdobeRgb, new[] { 0.6097, 0.3111, 0.0195, 0.2053, 0.6257, 0.0609, 0.1492, 0.0632, 0.7446 })]
    public void Profile_colorants_match_published_ones(OutputSpace space, double[] expected)
    {
        var matrix = IccProfile.Colorants(RgbSpace.Of(space));
        for (int i = 0; i < 9; i++)
            Assert.AreEqual(expected[i], matrix[i % 3, i / 3], 0.0006, "value " + i);
    }

    private static int Big(byte[] data, int at) => data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3];

    [Test]
    public void Profiles_are_well_formed()
    {
        foreach (var space in new[] { OutputSpace.Srgb, OutputSpace.DisplayP3, OutputSpace.AdobeRgb })
        {
            var profile = IccProfile.For(space);
            Assert.AreEqual(profile.Length, Big(profile, 0));
            Assert.AreEqual("acsp", Encoding.ASCII.GetString(profile, 36, 4));
            var tags = Enumerable.Range(0, Big(profile, 128)).ToDictionary(
                i => Encoding.ASCII.GetString(profile, 132 + i * 12, 4),
                i => (At: Big(profile, 136 + i * 12), Length: Big(profile, 140 + i * 12)));
            foreach (var name in new[] { "desc", "cprt", "wtpt", "rXYZ", "gXYZ", "bXYZ", "rTRC", "gTRC", "bTRC" })
            {
                Assert.IsTrue(tags.ContainsKey(name), name);
                Assert.LessOrEqual(tags[name].At + tags[name].Length, profile.Length, name);
            }
        }
    }

    private static Dictionary<string, byte[]> Chunks(byte[] png)
    {
        var result = new Dictionary<string, byte[]>();
        for (int at = 8; at < png.Length; at += 12 + Big(png, at))
            result.Add(Encoding.ASCII.GetString(png, at + 4, 4), png.Skip(at + 8).Take(Big(png, at)).ToArray());
        return result;
    }

    private static byte[] Inflate(byte[] zlib, int from)
    {
        var result = new MemoryStream();
        using (var deflate = new DeflateStream(new MemoryStream(zlib, from + 2, zlib.Length - from - 6), CompressionMode.Decompress))
            deflate.CopyTo(result);
        return result.ToArray();
    }

    [Test]
    public void Png_and_tiff_keep_the_values_and_carry_the_profile()
    {
        var picture = StyleCatalog.All[0].Render(Film(), Sized(new ColourSettings { Depth = 16, Space = OutputSpace.DisplayP3 }));
        var folder = Path.Combine(Path.GetTempPath(), "mbc-colour-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var colour = new ColourSettings { Depth = 16, Space = OutputSpace.DisplayP3 };
            var layers = new[] { (new Rectangle(0, 0, 120, 80), picture) };
            using var bitmap = picture.ToBitmap();
            var png = Path.Combine(folder, "a.png");
            var tif = Path.Combine(folder, "a.tif");
            ImageWriter.Save(bitmap, png, colour, 300, layers);
            ImageWriter.Save(bitmap, tif, colour, 300, layers);

            var chunks = Chunks(File.ReadAllBytes(png));
            Assert.AreEqual(16, chunks["IHDR"][8]);
            var name = Array.IndexOf(chunks["iCCP"], (byte)0);
            CollectionAssert.AreEqual(IccProfile.For(OutputSpace.DisplayP3), Inflate(chunks["iCCP"], name + 2));
            var rows = Inflate(chunks["IDAT"], 0);
            Assert.AreEqual(80 * (1 + 120 * 6), rows.Length);
            for (int x = 0; x < 360; x++)
                Assert.AreEqual(picture.Deep[x], rows[1 + 2 * x] << 8 | rows[2 + 2 * x]);

            var tiff = File.ReadAllBytes(tif);
            Assert.AreEqual(42, tiff[2]);
            Assert.AreEqual(picture.Deep[picture.Deep.Length - 1], BitConverter.ToUInt16(tiff, tiff.Length - 2));
            Assert.Greater(picture.Deep.Count(x => x % 257 != 0), 0, "more than 8 bits");

            Assert.Throws<ParameterValidationException>(() => ImageWriter.Save(bitmap, Path.Combine(folder, "a.jpg"), colour, null));
            // The PNG must also open as a picture.
            using var read = new Bitmap(png);
            Assert.AreEqual(new Size(120, 80), read.Size);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void More_exposure_is_never_darker()
    {
        foreach (var (r, g, b) in new[] { (0.02, 0.02, 0.02), (0.8, 0.05, 0.02), (0.1, 0.5, 0.9), (0.9, 0.9, 0.1) })
        {
            var last = -1.0;
            for (var ev = -5.0; ev <= 5; ev += 0.25)
            {
                double x = r, y = g, z = b;
                Grade.Apply(new ColourSettings { Exposure = ev }, ref x, ref y, ref z);
                ColorSpaces.ToOklab(x, y, z, out var lightness, out _, out _);
                Assert.GreaterOrEqual(lightness, last - 1e-4);
                last = lightness;
            }
        }
    }

    [Test]
    public void Colours_out_of_range_lose_chroma_not_hue_or_lightness()
    {
        double r = 0.6, g = 0.02, b = 0.02;
        ColorSpaces.ToOklab(r, g, b, out var l, out var a, out var bb);
        Grade.Apply(new ColourSettings { Saturation = 100 }, ref r, ref g, ref b);
        ColorSpaces.ToOklab(r, g, b, out var l2, out var a2, out var b2);

        Assert.IsTrue(r <= 1.001 && g >= -0.001 && b >= -0.001, $"{r} {g} {b}");
        Assert.AreEqual(l, l2, 0.002);
        Assert.AreEqual(Math.Atan2(bb, a), Math.Atan2(b2, a2), 0.02);
        Assert.Greater(a2 * a2 + b2 * b2, a * a + bb * bb);

        // Display P3 holds more of it.
        double wideR = 0.6, wideG = 0.02, wideB = 0.02;
        Grade.Apply(new ColourSettings { Saturation = 100, Space = OutputSpace.DisplayP3 }, ref wideR, ref wideG, ref wideB);
        ColorSpaces.ToOklab(wideR, wideG, wideB, out _, out var a3, out var b3);
        Assert.Greater(a3 * a3 + b3 * b3, a2 * a2 + b2 * b2);
    }

    /// <summary>Two seconds: black, then white.</summary>
    private static MovieAnalysis BlackThenWhite()
    {
        var film = Made.Film(new[] { 1, 2 });
        for (int s = 0; s < 2; s++)
        {
            var value = (byte)(s * 255);
            film.Samples[s].Thumbnail = Enumerable.Repeat(value, film.Samples[s].Thumbnail.Length).ToArray();
            film.Samples[s].Column = Enumerable.Repeat((ushort)(s * 65535), film.Samples[s].Column.Length).ToArray();
        }
        return film;
    }

    [TestCase(MixSpace.Linear, 188)]
    [TestCase(MixSpace.Srgb, 128)]
    [TestCase(MixSpace.Oklab, 99)]
    public void Black_and_white_mix_by_the_space(MixSpace mix, int grey)
    {
        var colour = new ColourSettings { Mix = mix }.OrNull();
        foreach (var name in new[] { "columns", "smooth" })
        {
            var picture = StyleCatalog.Parse(name)[0].Render(BlackThenWhite(), new RenderSettings { Width = 1, Height = 4, Colour = colour });
            Assert.AreEqual(grey, picture.Pixels[0], 1, name);
        }
    }

    [Test]
    public void Vivid_dominant_and_median_pick_as_named()
    {
        var film = Made.Film(new[] { 1 });
        var thumbnail = film.Samples[0].Thumbnail;
        for (int i = 0; i < thumbnail.Length / 3; i++)
        {
            var red = i % 5 == 0;
            thumbnail[i * 3] = (byte)(red ? 220 : 110);
            thumbnail[i * 3 + 1] = (byte)(red ? 20 : 110);
            thumbnail[i * 3 + 2] = (byte)(red ? 20 : 110);
        }

        Color Picked(ColourFrom from)
        {
            var p = StyleCatalog.Parse("smooth")[0].Render(film, new RenderSettings { Width = 1, Height = 1, Colour = new ColourSettings { From = from }.OrNull() }).Pixels;
            return Color.FromArgb(p[0], p[1], p[2]);
        }

        // The stored column says grey or red by row; only the thumbnails matter here.
        var vivid = Picked(ColourFrom.Vivid);
        Assert.Greater(vivid.R - vivid.G, 60);
        foreach (var from in new[] { ColourFrom.Dominant, ColourFrom.Median })
        {
            var colour = Picked(from);
            Assert.AreEqual(110, colour.R, 2, from.ToString());
            Assert.AreEqual(110, colour.G, 2, from.ToString());
        }
    }

    [Test]
    public void Settings_and_presets_round_trip()
    {
        var settings = ColourSettings.Parse("exposure=0.5, saturation=-20,from=vivid,mix=oklab,space=adobergb,depth=16");
        Assert.AreEqual(settings.ToString(), ColourSettings.Parse(settings.ToString()).ToString());
        Assert.AreEqual(OutputSpace.AdobeRgb, settings.Space);
        foreach (var bad in new[] { "exposure=9", "saturation=x", "space=cmyk", "nonsense=1", "Missing preset" })
            Assert.Throws<ParameterValidationException>(() => ColourSettings.Parse(bad), bad);

        var path = Path.Combine(Path.GetTempPath(), "mbc-presets-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            new ColourPresets(path).Save("Print look", settings);
            Assert.AreEqual(settings.ToString(), new ColourPresets(path).Resolve("print look").ToString());
            Assert.Throws<ParameterValidationException>(() => new ColourPresets(path).Save("a:b", settings));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void Source_choices_are_part_of_the_scan_only_when_made()
    {
        var settings = new AnalysisSettings();
        var usual = settings.Describe();
        settings.UseSource(new AnalysisSettings { ToneMap = "mobius", ReferenceWhite = 203 });
        Assert.AreEqual(usual, settings.Describe(), "cached scans stay valid");

        settings.UseSource(new AnalysisSettings { Matrix = "BT709", Range = "full", ToneMap = "hable", PeakNits = 1000, ReferenceWhite = 150 });
        Assert.AreEqual(usual + "|matrix=bt709|range=full|tonemap=hable|peak=1000|white=150", settings.Describe());
        Assert.Throws<ParameterValidationException>(() => settings.UseSource(new AnalysisSettings { Matrix = "bt999" }));
        Assert.Throws<ParameterValidationException>(() => settings.UseSource(new AnalysisSettings { PeakNits = 5 }));
        Assert.Throws<ParameterValidationException>(() => settings.UseSource(new AnalysisSettings { ReferenceWhite = 500 }));
    }
}
