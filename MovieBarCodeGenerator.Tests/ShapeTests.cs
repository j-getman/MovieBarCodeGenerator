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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Drawing;
using System.Threading;

namespace MovieBarCodeGenerator.Tests;

/// <summary>Films whose bars come and go, generated with FFmpeg. Skipped without ffmpeg.exe.</summary>
[TestFixture]
public class ShapeTests
{
    private const string Lit = "testsrc2=size={0}:rate=8,lutrgb=r=val*0.6+80:g=val*0.6+80:b=val*0.6+80";
    private string _ffmpeg;
    private string _folder;

    [SetUp]
    public void SetUp()
    {
        _ffmpeg = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../ffmpeg.exe");
        if (!File.Exists(_ffmpeg))
            Assert.Ignore("ffmpeg.exe is missing.");
        _folder = Path.Combine(Path.GetTempPath(), "mbc-shape-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown()
    {
        if (_folder != null && Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static string Wide(string more = "") => string.Format(Lit, "320x132") + ",pad=320:180:0:24" + more;
    private static string Full() => string.Format(Lit, "320x180");
    private static string Narrow() => string.Format(Lit, "240x180") + ",pad=320:180:40:0";
    private static string Night() => "color=0x060606:size=320x180:rate=8";
    private static string Subtitled() => Wide(",drawbox=x=100:y=164:w=120:h=8:color=white:t=fill");

    private MovieAnalysis Analyse(params (string Source, int Seconds)[] parts)
    {
        var graph = string.Join(";", parts.Select((p, i) => $"{p.Source},trim=duration={p.Seconds},setpts=PTS-STARTPTS,format=yuv420p[v{i}]"))
            + ";" + string.Concat(parts.Select((p, i) => $"[v{i}]")) + $"concat=n={parts.Length}:v=1[out]";
        var video = Path.Combine(_folder, "film.mkv");
        using (var process = Process.Start(new ProcessStartInfo
        {
            FileName = _ffmpeg,
            Arguments = $"-nostdin -loglevel error -y -filter_complex \"{graph}\" -map [out] \"{video}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        }))
        {
            Assert.IsTrue(process.WaitForExit(60000));
            Assert.AreEqual(0, process.ExitCode);
        }
        return new AnalysisProvider(new FfmpegWrapper(_ffmpeg), cache: null)
            .GetAnalysis(video, new AnalysisSettings { RemoveBlackBars = true, SampleCount = 240 }, CancellationToken.None);
    }

    private static AnalysisSample At(MovieAnalysis film, double second) => film.Samples.Last(x => x.Time <= second);

    [Test]
    public void A_dark_letterboxed_shot_among_full_ones_loses_its_bars()
    {
        var dim = "color=0x1c1c1c:size=320x132:rate=8,pad=320:180:0:24";
        var film = Analyse((Wide(), 12), (Full(), 10), (dim, 5), (Full(), 10));

        Assert.AreEqual(72, At(film, 24).BarY, 4, "dim shot");
        Assert.AreEqual(0, At(film, 17).BarY);
        Assert.AreEqual(0, At(film, 32).BarY);
    }

    [Test]
    public void Each_shot_gets_its_own_bars_and_dark_frames_and_subtitles_do_not_switch_them()
    {
        var film = Analyse((Wide(), 12), (Full(), 10), (Wide(), 6), (Night(), 5), (Subtitled(), 6), (Full(), 8), (Wide(), 9));

        Assert.IsTrue(film.ChangesShape, "changes " + film.PictureHeight + " " + string.Join(",", film.Samples.Select(x => x.BarY)));
        Assert.AreEqual(180, film.PictureHeight);
        foreach (var second in new[] { 5.0, 25, 30.5, 36, 52 })
            Assert.AreEqual(72, At(film, second).BarY, 4, $"wide at {second}");
        foreach (var second in new[] { 17.0, 43 })
            Assert.AreEqual(0, At(film, second).BarY, $"full at {second}");
        Assert.AreEqual(2, film.Samples.Select(x => x.BarY).Distinct().Count());

        // The picture now reaches the top of the frame.
        Assert.IsTrue(At(film, 5).Column[1] > 3000, "column " + At(film, 5).Column[1]);
        Assert.IsTrue(At(film, 5).Thumbnail[1] > 40);
        var shapes = Shapes.Of(film);
        Assert.AreEqual(2.39, shapes[0].Aspect, 0.08);
        Assert.AreEqual(1.78, shapes[1].Aspect, 0.03);
        StringAssert.StartsWith("This film changes shape: 2.", Shapes.Note(film));
    }

    [Test]
    public void Columns_fill_the_height_unless_the_changing_shape_is_kept()
    {
        var film = Analyse((Wide(), 15), (Full(), 15));
        var settings = new RenderSettings { Width = 30, Height = 180, Background = Color.White };
        foreach (var style in new IAnalysisRenderer[] { new ColumnsRenderer(false), new SlitScanRenderer() })
        {
            settings.KeepShape = false;
            using var stretched = style.Render(film, settings).ToBitmap();
            settings.KeepShape = true;
            using var kept = style.Render(film, settings).ToBitmap();

            Assert.IsTrue(stretched.GetPixel(5, 2).G is > 60 and < 250, style.Name);
            Assert.AreEqual(Color.White.ToArgb(), kept.GetPixel(5, 2).ToArgb(), style.Name);
            Assert.AreNotEqual(Color.White.ToArgb(), kept.GetPixel(5, 30).ToArgb(), style.Name);
            Assert.AreNotEqual(Color.White.ToArgb(), kept.GetPixel(25, 2).ToArgb(), style.Name);
        }
    }

    [Test]
    public void A_film_of_one_shape_is_left_as_before()
    {
        var film = Analyse((Wide(), 20), (Night(), 5), (Subtitled(), 5), (Wide(), 10));

        Assert.IsFalse(film.ChangesShape);
        Assert.IsTrue(film.Samples.All(x => x.BarY == 0 && x.BarX == 0));
        Assert.AreEqual(132, film.PictureHeight, 2);
        Assert.IsNull(Shapes.Note(film));
    }

    [Test]
    public void Side_bars_and_top_bars_are_followed_separately()
    {
        var film = Analyse((Narrow(), 14), (Full(), 12), (Wide(), 14));

        Assert.AreEqual(32, At(film, 6).BarX, 2);
        Assert.AreEqual(0, At(film, 6).BarY);
        Assert.AreEqual(0, At(film, 20).BarX + At(film, 20).BarY);
        Assert.AreEqual(72, At(film, 33).BarY, 4);
        Assert.AreEqual(0, At(film, 33).BarX);
        Assert.AreEqual(3, Shapes.Of(film).Count);
    }

    [Test]
    public void Shapes_survive_the_cache_and_older_scans_are_told_apart()
    {
        var film = Analyse((Wide(), 15), (Full(), 15));
        var cache = new AnalysisCache(Path.Combine(_folder, "cache"));
        var video = Path.Combine(_folder, "film.mkv");
        var settings = new AnalysisSettings { RemoveBlackBars = true };
        var path = cache.GetCachePath(video, settings);
        cache.Save(path, film);

        CollectionAssert.AreEqual(film.Samples.Select(x => x.BarY).ToArray(), cache.TryLoad(path).Samples.Select(x => x.BarY).ToArray());
        Assert.IsFalse(cache.HasEarlier(video, settings));
        Assert.IsFalse(cache.HasEarlier(video, new AnalysisSettings()));
    }
}
