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
using MovieBarCodeGenerator.Core.Rendering;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace MovieBarCodeGenerator.Tests;

/// <summary>Tests of the analysis and of what is drawn from it. No video needed.</summary>
[TestFixture]
public class AnalysisTests
{
    private const int ThumbnailWidth = 32;
    private const int ThumbnailHeight = 18;

    /// <summary>One sample per second, each a flat grey or colour.</summary>
    private static MovieAnalysis Film(int seconds, Func<int, (byte R, byte G, byte B)> colourAt)
    {
        var analysis = new MovieAnalysis
        {
            Duration = seconds,
            PictureWidth = 320,
            PictureHeight = 180,
            ThumbnailWidth = ThumbnailWidth,
            ThumbnailHeight = ThumbnailHeight,
        };
        for (int s = 0; s < seconds; s++)
        {
            var (r, g, b) = colourAt(s);
            var rgb = new[] { r, g, b };
            analysis.Samples.Add(new AnalysisSample
            {
                Time = s,
                Column = Enumerable.Range(0, MovieAnalysis.Rows * 3)
                    .Select(i => (ushort)Math.Round(ColorSpaces.ToLinear(rgb[i % 3]) * 65535.0)).ToArray(),
                Slit = Enumerable.Range(0, MovieAnalysis.Rows * 3).Select(i => rgb[i % 3]).ToArray(),
                Thumbnail = Enumerable.Range(0, ThumbnailWidth * ThumbnailHeight * 3).Select(i => rgb[i % 3]).ToArray(),
            });
        }
        return analysis;
    }

    private static (byte, byte, byte) Grey(int value) => ((byte)value, (byte)value, (byte)value);

    [Test]
    public void Every_style_draws_the_requested_size()
    {
        var film = Film(60, s => ((byte)(s * 4), 90, 160));
        foreach (var style in StyleCatalog.All)
        {
            var image = style.Render(film, new RenderSettings { Width = 200, Height = 100, BarWidth = 2 });
            Assert.AreEqual(200, image.Width, style.Name);
            Assert.AreEqual(100, image.Height, style.Name);
            Assert.IsTrue(image.Pixels.Any(x => x != 0), style.Name);
        }
    }

    [Test]
    public void Columns_follow_the_film_from_left_to_right()
    {
        var film = Film(10, s => s < 5 ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)0, (byte)255));

        var image = StyleCatalog.Parse("columns")[0].Render(film, new RenderSettings { Width = 10, Height = 4 });

        Assert.AreEqual(255, image.Pixels[0]);
        Assert.AreEqual(0, image.Pixels[2]);
        Assert.AreEqual(0, image.Pixels[9 * 3]);
        Assert.AreEqual(255, image.Pixels[9 * 3 + 2]);
    }

    [Test]
    public void Colours_are_averaged_in_linear_light()
    {
        var film = Film(2, s => Grey(s * 255));

        var image = StyleCatalog.Parse("columns")[0].Render(film, new RenderSettings { Width = 1, Height = 1 });

        // Half of the light of white is 188 in sRGB, not 128.
        Assert.That(image.Pixels[0], Is.InRange(187, 189));
    }

    [Test]
    public void Every_style_maps_points_to_times_between_start_and_end()
    {
        foreach (var style in StyleCatalog.All)
        {
            var found = 0;
            for (int y = 0; y < 100; y += 5)
            {
                for (int x = 0; x < 200; x += 5)
                {
                    var time = style.TimeAt(x, y, 200, 100);
                    if (time != null)
                    {
                        Assert.That(time.Value, Is.InRange(0.0, 1.0), style.Name);
                        found++;
                    }
                }
            }
            Assert.Greater(found, 0, style.Name);
        }
    }

    [Test]
    public void Cuts_are_found_where_the_picture_changes()
    {
        var film = Film(30, s => Grey(s < 10 ? 20 : s < 20 ? 200 : 90));

        CollectionAssert.AreEqual(new double[] { 10, 20 }, CutDetector.Detect(film).ToArray());
    }

    [Test]
    public void Dark_introduction_and_end_credits_are_left_out()
    {
        var film = Film(200, s => Grey(s < 8 || s >= 170 ? 0 : 128));

        var range = CreditsDetector.Detect(film);

        Assert.AreEqual(8, range.Start, 0.001);
        Assert.AreEqual(170, range.End, 0.001);
    }

    [Test]
    public void Trimming_keeps_the_middle_and_refuses_to_keep_nothing()
    {
        var range = new FilmRange(0, 100).Trim(100, 10, 20);

        Assert.AreEqual(10, range.Start);
        Assert.AreEqual(80, range.End);
        Assert.Throws<ParameterValidationException>(() => new FilmRange(0, 100).Trim(100, 60, 60));
    }

    [TestCase("90", 90)]
    [TestCase("1:30", 90)]
    [TestCase("1:02:03.5", 3723.5)]
    public void Times_are_parsed(string text, double expected)
    {
        Assert.IsTrue(FilmRange.TryParseTime(text, out var seconds));
        Assert.AreEqual(expected, seconds, 0.001);
    }

    [TestCase("1440p", 2560, 1440, null)]
    [TestCase("1440p-stacked", 2560, 2880, null)]
    [TestCase("4K", 3840, 2160, null)]
    [TestCase("a4", 3508, 2480, 300)]
    [TestCase("12x8in", 3600, 2400, 300)]
    [TestCase("640x360", 640, 360, null)]
    public void Sizes_are_parsed(string text, int width, int height, int? dpi)
    {
        var size = OutputSize.Parse(text);

        Assert.AreEqual(width, size.Width);
        Assert.AreEqual(height, size.Height);
        Assert.AreEqual(dpi, size.Dpi);
    }

    [TestCase("")]
    [TestCase("big")]
    [TestCase("0x10")]
    [TestCase("10.5x10")]
    [TestCase("100000x10")]
    public void Bad_sizes_are_refused(string text)
    {
        Assert.Throws<ParameterValidationException>(() => OutputSize.Parse(text));
    }

    [Test]
    public void Episodes_are_sorted_by_number()
    {
        var sorted = new[] { "E10", "e2", "E1" }.OrderBy(x => x, NaturalStringComparer.Instance).ToArray();

        CollectionAssert.AreEqual(new[] { "E1", "e2", "E10" }, sorted);
    }

    [Test]
    public void Unknown_styles_are_refused()
    {
        Assert.Throws<ArgumentException>(() => StyleCatalog.Parse("columns,nope"));
        Assert.AreEqual(StyleCatalog.All.Count, StyleCatalog.Parse("all").Count);
    }

    [TestCase("plain.mkv")]
    [TestCase("with space.mkv")]
    [TestCase("quote\" -i other.mkv")]
    [TestCase("trailing\\")]
    public void Quoted_arguments_stay_one_argument(string value)
    {
        var quoted = ProcessArguments.Quote(value);

        Assert.IsTrue(quoted.StartsWith("\"") && quoted.EndsWith("\""));
        Assert.AreEqual(value, Unquote(quoted));
    }

    /// <summary>The Windows rules: backslashes only escape when they precede a quote.</summary>
    private static string Unquote(string quoted)
    {
        var result = new System.Text.StringBuilder();
        var backslashes = 0;
        for (int i = 1; i < quoted.Length - 1; i++)
        {
            if (quoted[i] == '\\')
            {
                backslashes++;
                continue;
            }
            if (quoted[i] == '"')
            {
                Assert.AreEqual(1, backslashes % 2, "An unescaped quote would end the argument.");
                result.Append('\\', backslashes / 2);
            }
            else
            {
                result.Append('\\', backslashes);
            }
            backslashes = 0;
            result.Append(quoted[i]);
        }
        Assert.AreEqual(0, backslashes % 2);
        return result.Append('\\', backslashes / 2).ToString();
    }

    [Test]
    public void The_cache_returns_what_was_stored_and_ignores_damaged_files()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mbc-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var cache = new AnalysisCache(folder);
            var path = Path.Combine(folder, "a.mbca");
            var film = Film(5, s => Grey(s * 20));

            cache.Save(path, film);
            var loaded = cache.TryLoad(path);

            Assert.AreEqual(film.Samples.Count, loaded.Samples.Count);
            CollectionAssert.AreEqual(film.Samples[3].Column, loaded.Samples[3].Column);
            CollectionAssert.AreEqual(film.Samples[3].Thumbnail, loaded.Samples[3].Thumbnail);

            File.WriteAllText(path, "not an analysis");
            Assert.IsNull(cache.TryLoad(path));
            Assert.IsNull(cache.GetCachePath("http://example.invalid/film.mkv", new AnalysisSettings()));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void A_letterboxed_video_is_analysed_without_its_bars()
    {
        var ffmpegPath = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../ffmpeg.exe");
        if (!File.Exists(ffmpegPath))
            Assert.Ignore("ffmpeg.exe is missing.");

        var video = Path.Combine(TestContext.CurrentContext.TestDirectory, "letterbox.mkv");
        if (!File.Exists(video))
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = ffmpegPath,
                Arguments = "-nostdin -loglevel error -y -f lavfi -i color=white:size=320x132:rate=24:duration=4 -vf pad=320:180:0:24:black letterbox.mkv",
                WorkingDirectory = TestContext.CurrentContext.TestDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            Assert.IsTrue(process.WaitForExit(30000));
        }

        var settings = new AnalysisSettings { SampleCount = 8, RemoveBlackBars = true };
        var analysis = new AnalysisProvider(new FfmpegWrapper(ffmpegPath), cache: null)
            .GetAnalysis(video, settings, CancellationToken.None);

        Assert.That(analysis.PictureHeight, Is.InRange(128, 132));
        Assert.That(analysis.Samples.Count, Is.InRange(7, 9));
        Assert.That(analysis.Samples[0].Column[0], Is.GreaterThan(60000));
    }
}
