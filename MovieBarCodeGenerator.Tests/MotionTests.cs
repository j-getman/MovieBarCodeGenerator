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
using MovieBarCodeGenerator.Core.Export;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class MotionTests
{
    private static Bitmap Plain(int width, int height, Color color)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        return bitmap;
    }

    /// <summary>The mean brightness of every frame, 0 to 1, and the first and last frame.</summary>
    private static (List<double> Light, Color[] First, Color[] Last) Play(Animation animation)
    {
        var light = new List<double>();
        Color[] first = null, last = null;
        using var canvas = new Bitmap(animation.Width, animation.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(canvas);
        Animation.Prepare(graphics);
        for (int n = 0; n < animation.Frames; n++)
        {
            animation.Draw(n, graphics);
            var pixels = (from y in Enumerable.Range(0, 9) from x in Enumerable.Range(0, 16)
                          select canvas.GetPixel((2 * x + 1) * canvas.Width / 32, (2 * y + 1) * canvas.Height / 18)).ToArray();
            light.Add(pixels.Average(c => (c.R + c.G + c.B) / 765.0));
            first ??= pixels;
            last = pixels;
        }
        return (light, first, last);
    }

    /// <summary>Runs of brightening or darkening by more than a tenth, at most this many in any second.</summary>
    private static int LargeChanges(List<double> light, int fps)
    {
        var at = new List<int>();
        double low = light[0], high = light[0];
        var direction = 0;
        for (int i = 1; i < light.Count; i++)
        {
            low = Math.Min(low, light[i]);
            high = Math.Max(high, light[i]);
            if (direction >= 0 && light[i] < high - 0.1)
                (direction, low, high) = (-1, light[i], light[i]);
            else if (direction <= 0 && light[i] > low + 0.1)
                (direction, low, high) = (1, light[i], light[i]);
            else
                continue;
            at.Add(i);
        }
        return at.Count == 0 ? 0 : at.Max(x => at.Count(y => y >= x && y < x + fps));
    }

    [Test]
    public void Unfold_loops_without_a_seam_and_does_not_flash()
    {
        using var strip = Plain(160, 90, Color.FromArgb(40, 60, 90));
        using var animation = new UnfoldAnimation(strip, new[] { 0.0, 0.5, 1.0 }, i => Plain(64, 27, Color.White), 10, 30);
        Assert.AreEqual(3 * 105, animation.Frames);
        var (light, first, last) = Play(animation);
        CollectionAssert.AreEqual(first, last);
        Assert.Greater(light.Max(), light[0] + 0.2);
        Assert.LessOrEqual(LargeChanges(light, 30), 3);
    }

    [Test]
    public void Compress_builds_the_strip_and_ends_as_it_began()
    {
        using var strip = Plain(160, 90, Color.FromArgb(200, 100, 50));
        var count = CompressAnimation.CountFor(120);
        Assert.AreEqual(84, count);
        using var animation = new CompressAnimation(strip, 160, 90, 8, i => Plain(64, 27, Color.White), 10, 30);
        var (light, first, last) = Play(animation);
        CollectionAssert.AreEqual(first, last);
        Assert.AreEqual(0, light[0], 0.001);
        Assert.LessOrEqual(LargeChanges(light, 30), 3);
    }

    [Test]
    public void A_circle_builds_by_time()
    {
        using var circle = Plain(80, 80, Color.White);
        using var animation = new CompressAnimation(
            circle, (x, y) => x / 80, 160, 90, 4, i => Plain(64, 27, Color.Red), 10, 30);
        using var canvas = new Bitmap(160, 90, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(canvas);
        Animation.Prepare(graphics);
        // At the start of the third part, half the time has been shown.
        animation.Draw((animation.Frames - 195) / 4 * 2, graphics);
        var left = 120 - 40;
        Assert.Greater(canvas.GetPixel(left + 20, 45).G, 200);
        Assert.Less(canvas.GetPixel(left + 60, 45).G, 50);
    }

    [Test]
    public void Dark_and_flat_frames_are_not_moments()
    {
        // 0: black; 1: flat grey; 2: detail.
        var film = CanvasTests.Film(300, s => ((byte)(s / 100 * 90), (byte)(s / 100 * 60), (byte)30, false));
        foreach (var sample in film.Samples.Skip(200))
        {
            for (int i = 0; i < sample.Thumbnail.Length; i += 6)
                sample.Thumbnail[i] = sample.Thumbnail[i + 1] = 255;
        }
        var times = Moments.Pick(film, new FilmRange(0, film.Duration), 3);
        Assert.AreEqual(1, times.Count);
        Assert.GreaterOrEqual(times[0], film.Samples[200].Time);
    }

    [Test]
    public void The_screensaver_keeps_a_loop_whole()
    {
        Assert.IsTrue(MovieBarCodeScreensaver.SaverMath.IsVideo("a.MP4"));
        Assert.AreEqual(48, MovieBarCodeScreensaver.SaverMath.VideoTime(24, 30), 1e-9);
        Assert.AreEqual(90, MovieBarCodeScreensaver.SaverMath.VideoTime(90, 30), 1e-9);
        Assert.AreEqual(new Rectangle(0, 100, 1600, 900), MovieBarCodeScreensaver.SaverMath.FitVideo(new Size(1600, 1100), new Size(1920, 1080)));
    }

    [Test]
    public void Settings_out_of_range_are_refused()
    {
        Assert.Throws<ParameterValidationException>(() => new MotionSpec { Seconds = 5 }.Check());
        Assert.Throws<ParameterValidationException>(() => new MotionSpec { Kind = "spin" }.Check());
        Assert.Throws<ParameterValidationException>(() => MotionSpec.ReadMoments("0:10, soon"));
        CollectionAssert.AreEqual(new[] { 10.0, 90.0 }, MotionSpec.ReadMoments("0:10, 1:30"));
        Assert.IsNull(MotionSpec.ReadMoments("  "));
        Assert.AreEqual(3840, new MotionSpec { FourK = true }.Width);
    }
}
