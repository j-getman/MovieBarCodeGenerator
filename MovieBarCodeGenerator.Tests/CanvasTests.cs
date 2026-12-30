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
using System.Drawing;
using System.IO;
using System.Linq;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class CanvasTests
{
    /// <summary>A film of one sample a second; each second has one grey or colour, lettering as white spots.</summary>
    internal static MovieAnalysis Film(int seconds, Func<int, (byte R, byte G, byte B, bool Text)> at)
    {
        var analysis = new MovieAnalysis
        {
            Duration = seconds, PictureWidth = 160, PictureHeight = 90, ThumbnailWidth = 16, ThumbnailHeight = 9,
        };
        for (int s = 0; s < seconds; s++)
        {
            var (r, g, b, text) = at(s);
            var thumbnail = new byte[16 * 9 * 3];
            for (int i = 0; i < 16 * 9; i++)
            {
                var white = text && i % 9 == 0;
                thumbnail[i * 3] = white ? (byte)230 : r;
                thumbnail[i * 3 + 1] = white ? (byte)230 : g;
                thumbnail[i * 3 + 2] = white ? (byte)230 : b;
            }
            var column = new ushort[MovieAnalysis.Rows * 3];
            for (int k = 0; k < column.Length; k += 3)
            {
                column[k] = (ushort)(ColorSpaces.ToLinear(r) * 65535);
                column[k + 1] = (ushort)(ColorSpaces.ToLinear(g) * 65535);
                column[k + 2] = (ushort)(ColorSpaces.ToLinear(b) * 65535);
            }
            analysis.Samples.Add(new AnalysisSample
            {
                Time = s, Column = column, Thumbnail = thumbnail, Slit = new byte[MovieAnalysis.Rows * 3],
            });
        }
        return analysis;
    }

    private static ColourSettings Look(string name) => new ColourPresets("").Get(name);

    [TestCase("Canvas")]
    [TestCase("Canvas Vivid")]
    [TestCase("canvas-vivid")]
    public void Looks_keep_black_white_and_grey_and_never_turn_back(string name)
    {
        foreach (var level in new byte[] { 20, 90, 200 })
        {
            var look = CanvasLook.Fit(Look(name), Film(20, s => (level, level, level, false)));
            double previous = -1;
            for (int v = 0; v <= 255; v++)
            {
                var pixel = new PixelImage(1, 1, look).Film((byte)v, (byte)v, (byte)v);
                Assert.That(Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) - Math.Min(pixel.R, Math.Min(pixel.G, pixel.B)), Is.LessThanOrEqualTo(1));
                Assert.That(pixel.G, Is.GreaterThanOrEqualTo(previous));
                if (v == 0)
                    Assert.That(pixel.G, Is.EqualTo(0));
                if (v == 255)
                    Assert.That(pixel.G, Is.EqualTo(255));
                if (v < 245)
                    Assert.That(pixel.G, Is.LessThan(255));
                previous = pixel.G;
            }
        }
    }

    [Test]
    public void A_bright_film_is_lifted_less_than_a_dark_one()
    {
        var dark = CanvasLook.Fit(Look("Canvas"), Film(20, s => ((byte)40, (byte)40, (byte)50, false)));
        var bright = CanvasLook.Fit(Look("Canvas"), Film(20, s => ((byte)190, (byte)190, (byte)180, false)));
        Assert.That(dark.Lift, Is.GreaterThan(bright.Lift));
        Assert.That(dark.Lift, Is.LessThanOrEqualTo(Look("Canvas").Lift * CanvasLook.MostLift));
        Assert.That(bright.Adapt, Is.False);
    }

    [Test]
    public void Settings_without_a_look_are_untouched()
    {
        Assert.That(new ColourSettings().IsNeutral, Is.True);
        Assert.That(ColourSettings.Parse(Look("Canvas Vivid").ToString()).ToString(), Is.EqualTo(Look("Canvas Vivid").ToString()));
        var plain = new PixelImage(1, 1, new ColourSettings { Skin = 50 }).Film(180, 130, 100);
        Assert.That(new[] { plain.R, plain.G, plain.B }, Is.EqualTo(new byte[] { 180, 130, 100 }).AsCollection);
    }

    [Test]
    public void Skin_gains_less_color_than_without_sparing_it()
    {
        var settings = Look("Canvas Vivid");
        settings.Adapt = false;
        var spared = new PixelImage(1, 1, settings).Film(190, 140, 115);
        settings.Skin = 0;
        var plain = new PixelImage(1, 1, settings).Film(190, 140, 115);
        Assert.That(spared.R - spared.B, Is.LessThan(plain.R - plain.B));
    }

    [Test]
    public void Trim_takes_logos_and_credits_and_keeps_the_scene_after_them()
    {
        // 0-15 a logo on black, 15-800 film, 800-880 credits, 880-900 a scene, 900-960 more credits.
        var film = Film(960, s => s < 15 ? ((byte)0, (byte)0, (byte)0, true)
            : s >= 800 && s < 880 || s >= 900 ? ((byte)0, (byte)0, (byte)0, true)
            : ((byte)90, (byte)70, (byte)60, false));
        var cuts = CanvasTrim.Detect(film);
        Assert.That(cuts.Select(x => (x.Start, x.End)), Is.EqualTo(new[] { (0.0, 15.0), (800.0, 880.0), (900.0, 960.0) }).AsCollection);

        var range = new FilmRange(0, 960);
        var trimmed = CanvasTrim.Apply(film, ref range, out _);
        Assert.That(trimmed.Samples.Count, Is.EqualTo(960 - 155));
        Assert.That(range.Length, Is.EqualTo(960 - 155));
    }

    [Test]
    public void A_dark_scene_early_on_is_not_taken_for_credits()
    {
        var film = Film(900, s => s >= 300 && s < 400 ? ((byte)2, (byte)2, (byte)2, false) : ((byte)90, (byte)70, (byte)60, false));
        Assert.That(CanvasTrim.Detect(film), Is.Empty);
    }

    [TestCase("30x12in", 200, 6000, 2400)]
    [TestCase("60x24in", 300, 18000, 7200)]
    [TestCase("36x24in", 300, 10800, 7200)]
    public void Canvas_sizes(string size, int dpi, int width, int height)
    {
        var result = OutputSize.Parse(size, dpi);
        Assert.That((result.Width, result.Height, result.Dpi), Is.EqualTo((width, height, (int?)dpi)));
    }

    [Test]
    public void The_margin_mirrors_the_edges()
    {
        Assert.That(Enumerable.Range(-3, 9).Select(x => WrapMargin.Reflect(x, 3)), Is.EqualTo(new[] { 2, 1, 0, 0, 1, 2, 2, 1, 0 }).AsCollection);
        using var picture = new Bitmap(4, 2);
        picture.SetPixel(0, 0, Color.Red);
        using var wrapped = WrapMargin.Mirror(picture, 2);
        Assert.That((wrapped.Width, wrapped.Height), Is.EqualTo((8, 6)));
        Assert.That(wrapped.GetPixel(1, 1).R, Is.EqualTo(255));
        Assert.That(wrapped.GetPixel(2, 2).R, Is.EqualTo(255));
        Assert.That(WrapMargin.Pixels(1.5, 200), Is.EqualTo(300));
        Assert.Throws<ParameterValidationException>(() => WrapMargin.Pixels(1, null));
    }

    [Test]
    public void Bar_detail_goes_down_to_one_bar_a_shot()
    {
        var film = Film(90, s => s < 30 ? ((byte)200, (byte)20, (byte)20, false) : ((byte)20, (byte)20, (byte)200, false));
        int Changes(double detail)
        {
            var noisy = Film(90, s => (byte)(s % 2 * 40 + (s < 30 ? 20 : 180)) is var v ? (v, v, v, false) : default);
            var picture = new ColumnsRenderer(true).Render(noisy, new RenderSettings { Width = 90, Height = 4, Detail = detail });
            return Enumerable.Range(1, 89).Count(x => picture.Pixels[x * 3] != picture.Pixels[(x - 1) * 3]);
        }
        Assert.That(Changes(1), Is.GreaterThan(Changes(0.5)));
        var shots = new ColumnsRenderer(true).Render(film, new RenderSettings { Width = 90, Height = 4, Detail = 0 });
        Assert.That(shots.Pixels[29 * 3], Is.GreaterThan(150));
        Assert.That(shots.Pixels[30 * 3], Is.LessThan(60));
    }
}
