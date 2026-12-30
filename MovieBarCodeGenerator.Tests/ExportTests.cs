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
using MovieBarCodeGenerator.Core.Colour;
using MovieBarCodeGenerator.Core.Export;
using MovieBarCodeGenerator.Core.Rendering;
using NUnit.Framework;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class ExportTests
{
    private static PictureSource Source(string shape = "smooth", string color = null) => new()
    {
        Analysis = CanvasTests.Film(60, s => ((byte)(40 + s * 3), (byte)90, (byte)(220 - s * 3), false)),
        Range = new FilmRange(0, 60),
        Shape = StyleCatalog.Parse(shape)[0],
        Colour = color == null ? null : new ColourPresets("").Get(color),
    };

    private string _folder;

    [SetUp]
    public void Make() => Directory.CreateDirectory(_folder = Path.Combine(Path.GetTempPath(), "mbg-export-" + Guid.NewGuid().ToString("N")));

    [TearDown]
    public void Remove() => Directory.Delete(_folder, true);

    [Test]
    public void Every_shape_takes_every_built_in_color()
    {
        foreach (var shape in StyleCatalog.All)
        {
            foreach (var color in new[] { null, "Canvas", "Canvas Vivid" })
            {
                var raster = Source(shape.Name, color).Render(320, 180);
                Assert.That((raster.Width, raster.Height), Is.EqualTo((320, 180)), shape.Name + " " + color);
            }
        }
    }

    [TestCase("png")]
    [TestCase("tif")]
    public void A_print_has_the_true_pixels_and_resolution(string format)
    {
        var path = Path.Combine(_folder, "p." + format);
        new PrintSpec { Width = 6, Height = 4, Dpi = 200, Bleed = 0.125, Wrap = 0.5 }.Export(Source(), path);
        using var picture = new Bitmap(path);
        Assert.That((picture.Width, picture.Height), Is.EqualTo((1200 + 50 + 200, 800 + 50 + 200)));
        Assert.That(picture.HorizontalResolution, Is.EqualTo(200).Within(0.5));
        // The margin mirrors the picture.
        Assert.That(picture.GetPixel(0, 500), Is.EqualTo(picture.GetPixel(199, 500)));
    }

    [TestCase("24x36in", 1728, 2592)]
    [TestCase("4x6in", 288, 432)]
    public void A_typed_size_is_the_page_as_typed(string typed, int wide, int high)
    {
        var size = OutputSize.Typed(typed, 72);
        var path = Path.Combine(_folder, "p.pdf");
        new PrintSpec { Width = size.Width / 72.0, Height = size.Height / 72.0, Dpi = 72 }.Export(Source(), path);
        StringAssert.Contains($"/MediaBox [0 0 {wide} {high}]", File.ReadAllText(path, System.Text.Encoding.GetEncoding(28591)));
        Assert.Throws<ParameterValidationException>(() => OutputSize.Typed("24x36furlongs"));
    }

    [Test]
    public void A_pdf_page_is_the_true_size()
    {
        var path = Path.Combine(_folder, "p.pdf");
        new PrintSpec { Width = 6, Height = 4, Dpi = 100, Bleed = 0.25 }.Export(Source(), path);
        var text = File.ReadAllText(path, System.Text.Encoding.GetEncoding(28591));
        StringAssert.Contains("/MediaBox [0 0 468 324]", text);
        StringAssert.Contains("/TrimBox [18 18 450 306]", text);
        StringAssert.Contains("/Width 650 /Height 450", text);
        var table = int.Parse(Regex.Match(text, @"startxref\n(\d+)").Groups[1].Value);
        Assert.That(text.Substring(table, 4), Is.EqualTo("xref"));
        foreach (Match entry in Regex.Matches(text.Substring(table), @"(\d{10}) 00000 n"))
            StringAssert.IsMatch(@"^\d 0 obj", text.Substring(int.Parse(entry.Groups[1].Value), 10));
    }

    [Test]
    public void The_largest_canvas_is_allowed_and_more_is_refused()
    {
        var layout = new PrintSpec { Width = 60, Height = 24, Dpi = 300 }.Layout();
        Assert.That((layout.FileWidth, layout.FileHeight), Is.EqualTo((18000, 7200)));
        var error = Assert.Throws<ParameterValidationException>(() => new PrintSpec { Width = 80, Height = 40, Dpi = 300 }.Layout());
        StringAssert.Contains("megapixels", error.Message);
    }

    [Test]
    public void A_finer_scan_is_offered_only_when_it_would_show_more()
    {
        var source = Source();
        Assert.That(new PrintSpec { Width = 40, Height = 16 }.Detail(source.Analysis, source.Range, 1).FinerScan, Is.GreaterThan(1000));
        Assert.That(new PrintSpec { Width = 1, Height = 1 }.Detail(source.Analysis, source.Range, 1).FinerScan, Is.Null);
    }

    [Test]
    public void Monitors_are_placed_in_the_span()
    {
        var monitors = new[] { new Rectangle(0, 0, 2560, 1440), new Rectangle(-1080, -200, 1080, 1920), new Rectangle(2560, 0, 1920, 1080) };
        var (size, places) = WallpaperSpec.Span(monitors);
        Assert.That(size, Is.EqualTo(new Size(5560, 1920)));
        Assert.That(places, Is.EqualTo(new[] { new Rectangle(1080, 200, 2560, 1440), new Rectangle(0, 0, 1080, 1920), new Rectangle(3640, 200, 1920, 1080) }).AsCollection);
        var spec = new WallpaperSpec { Monitors = monitors };
        Assert.That(spec.All().Select(x => x.Name).Last(), Is.EqualTo("span-5560x1920"));
    }

    [Test]
    public void Wallpapers_have_their_sizes_and_a_quiet_side()
    {
        var spec = new WallpaperSpec { Black = true };
        spec.Add("iphone-15-16,300x200", () => null);
        spec.SetQuiet("left:30");
        var files = spec.Export(Source("disc", "Canvas"), _folder, "a");
        using var phone = new Bitmap(files[0]);
        using var small = new Bitmap(files[1]);
        Assert.That((phone.Width, phone.Height, small.Width, small.Height), Is.EqualTo((1179, 2556, 300, 200)));
        Assert.That(small.GetPixel(0, 0).ToArgb(), Is.EqualTo(Color.Black.ToArgb()));
        Assert.That(WallpaperSpec.Light(0, 0.3), Is.LessThan(0.35));
        Assert.That(WallpaperSpec.Light(1, 0.3), Is.EqualTo(1));
    }

    [TestCase(1)]
    [TestCase(3)]
    public void The_loop_ends_where_it_begins(int stills)
    {
        var spec = new TvSpec { Width = 160, Height = 90, Seconds = 4, Fps = 24 };
        var pictures = Enumerable.Range(0, stills)
            .Select(i => Source(i == 1 ? "rings" : "smooth").Render(160 + 2 * spec.Drift, 90)).ToArray();
        ushort[] Frame(int n)
        {
            var frame = new ushort[160 * 90 * 3];
            spec.Frame(n, stills, i => pictures[i], frame);
            return frame;
        }
        var count = spec.FrameCount(stills);
        Assert.That(count, Is.EqualTo(stills * 96));
        CollectionAssert.AreEqual(Frame(0), Frame(count));
        double Difference(int a, int b) => Frame(a).Zip(Frame(b), (x, y) => Math.Abs(x - y)).Average() / 257;
        // The step over the join is no bigger than the steps within the loop.
        var within = Enumerable.Range(0, count - 1).Max(n => Difference(n, n + 1));
        Assert.That(Difference(count - 1, 0), Is.LessThanOrEqualTo(within));
    }

    [Test]
    public void The_loop_is_a_video_of_the_right_length()
    {
        var spec = new TvSpec { Width = 160, Height = 90, Seconds = 4, Fps = 24, Hevc = false };
        var path = Path.Combine(_folder, "loop.mp4");
        var ffmpeg = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../ffmpeg.exe");
        if (!File.Exists(ffmpeg))
            Assert.Ignore("ffmpeg.exe is missing.");
        spec.ExportLoop(ffmpeg, 5, (i, width, height) => Source().Render(width, height), path);
        Assert.That(new FileInfo(path).Length, Is.GreaterThan(1000));
        Assert.That(File.Exists(path + ".part"), Is.False);
    }
}
