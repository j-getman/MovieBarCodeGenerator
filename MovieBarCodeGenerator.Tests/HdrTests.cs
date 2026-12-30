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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using MovieBarCodeGenerator.Core;
using MovieBarCodeGenerator.Core.Analysis;
using NUnit.Framework;

namespace MovieBarCodeGenerator.Tests;

/// <summary>PQ and HLG patches of known brightness, encoded with FFmpeg. Skipped without ffmpeg.exe.</summary>
[TestFixture]
public class HdrTests
{
    private static readonly double[] Grey = { 1, 1, 1 };
    private static readonly double[] Blue = { 0.25, 0.6, 1.0 };
    private string _ffmpeg;
    private string _folder;

    [SetUp]
    public void SetUp()
    {
        _ffmpeg = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../ffmpeg.exe");
        if (!File.Exists(_ffmpeg))
            Assert.Ignore("ffmpeg.exe is missing.");
        _folder = Path.Combine(Path.GetTempPath(), "mbc-hdr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown()
    {
        if (_folder != null && Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static double Pq(double nits)
    {
        var y = Math.Pow(nits / 10000, 0.1593017578125);
        return Math.Pow((0.8359375 + 18.8515625 * y) / (1 + 18.6875 * y), 78.84375);
    }

    /// <summary>The HLG signal of a grey of that brightness on a 1000 nit screen.</summary>
    private static double Hlg(double nits)
    {
        var e = Math.Pow(nits / 1000, 1 / 1.2);
        return e <= 1.0 / 12 ? Math.Sqrt(3 * e) : 0.17883277 * Math.Log(12 * e - 0.28466892) + 0.55991073;
    }

    /// <summary>One second for each patch: a BT.709 color at a brightness, in a BT.2020 file.</summary>
    private string Film(bool hlg, string metadata, params (double[] Color, double Nits)[] patches)
    {
        var raw = Path.Combine(_folder, "patches.raw");
        var video = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".mkv");
        using (var writer = new BinaryWriter(File.Create(raw)))
        {
            foreach (var (color, nits) in patches)
            {
                var luminance = 0.2126 * color[0] + 0.7152 * color[1] + 0.0722 * color[2];
                var c = color.Select(x => x / luminance * nits).ToArray();
                var wide = new[]
                {
                    0.6274 * c[0] + 0.3293 * c[1] + 0.0433 * c[2],
                    0.0691 * c[0] + 0.9195 * c[1] + 0.0114 * c[2],
                    0.0164 * c[0] + 0.0880 * c[1] + 0.8956 * c[2],
                };
                // Planes in the order green, blue, red.
                for (int frame = 0; frame < 8; frame++)
                    foreach (var channel in new[] { 1, 2, 0 })
                    {
                        var value = (ushort)Math.Round((hlg ? Hlg(wide[channel]) : Pq(wide[channel])) * 65535);
                        for (int pixel = 0; pixel < 64 * 64; pixel++)
                            writer.Write(value);
                    }
            }
        }
        var transfer = hlg ? "arib-std-b67" : "smpte2084";
        Run($"-f rawvideo -pix_fmt gbrp16le -s 64x64 -r 8 -i \"{raw}\" "
            + $"-vf setparams=colorspace=gbr:color_primaries=bt2020:color_trc={transfer}:range=pc,zscale=matrix=2020_ncl:range=limited,format=yuv420p10le "
            + $"-c:v libx265 -x265-params log-level=error:lossless=1:repeat-headers=1:colorprim=bt2020:transfer={transfer}:colormatrix=bt2020nc{metadata} "
            + $"-color_primaries bt2020 -color_trc {transfer} -colorspace bt2020nc \"{video}\"");
        return video;
    }

    private void Run(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = _ffmpeg,
            Arguments = "-nostdin -loglevel error -y " + arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        Assert.IsTrue(process.WaitForExit(60000));
        Assert.AreEqual(0, process.ExitCode, arguments);
    }

    private MovieAnalysis Analyse(string video, AnalysisSettings settings = null)
    {
        settings ??= new AnalysisSettings();
        var seconds = (int)Math.Round(new FfmpegWrapper(_ffmpeg).GetMediaInfo(video, CancellationToken.None).Duration.TotalSeconds);
        settings.SampleCount = seconds * 4;
        return new AnalysisProvider(new FfmpegWrapper(_ffmpeg), cache: null).GetAnalysis(video, settings, CancellationToken.None);
    }

    /// <summary>The linear values in the middle of a patch.</summary>
    private static double[] Patch(MovieAnalysis film, int patch) =>
        Enumerable.Range(0, 3).Select(c => film.Samples[patch * 4 + 1].Column[270 * 3 + c] / 65535.0).ToArray();

    /// <summary>What an SDR picture of this share of white reads as: written with gamma 2.4, read as sRGB.</summary>
    private static double Shown(double share)
    {
        var v = Math.Pow(share, 1 / 2.4);
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static double Saturation(double[] linear)
    {
        ColorSpaces.ToOklab(linear[0], linear[1], linear[2], out var l, out var a, out var b);
        return Math.Sqrt(a * a + b * b) / l;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Below_the_knee_brightness_is_one_to_one_with_white_at_203(bool hlg)
    {
        var nits = new[] { 10.0, 50, 80, 100, 400, 1000 };
        var film = Analyse(Film(hlg, "", nits.Select(x => (Grey, x)).ToArray()));

        for (int i = 0; i < 4; i++)
            Assert.AreEqual(Shown(nits[i] / 203), Patch(film, i)[1], 0.012 + 0.02 * Shown(nits[i] / 203), nits[i] + " nits");
        Assert.IsTrue(Patch(film, 4)[1] > 0.75 && Patch(film, 4)[1] < 0.97, "highlights keep their order: " + Patch(film, 4)[1]);
        Assert.IsTrue(Patch(film, 5)[1] > 0.97, "the peak is white: " + Patch(film, 5)[1]);
        StringAssert.Contains("Mobius, reference white 203 nits, peak 1000 nits", film.ToneMapping);
    }

    [Test]
    public void Highlights_keep_their_color_and_the_old_look_is_still_there()
    {
        var video = Film(false, "", (Blue, 50), (Blue, 150), (Blue, 400));
        var now = Analyse(video);
        var old = Analyse(video, new AnalysisSettings { ToneMap = "hable" });

        var told = string.Join("; ", new[] { now, old }.SelectMany(f => Enumerable.Range(0, 3)
            .Select(i => string.Join(" ", Patch(f, i).Select(v => v.ToString("0.000"))) + " s=" + Saturation(Patch(f, i)).ToString("0.000"))));
        Assert.IsTrue(Saturation(Patch(now, 1)) > 0.85 * Saturation(Patch(now, 0)), told);
        Assert.IsTrue(Saturation(Patch(now, 2)) > 0.85 * Saturation(Patch(now, 0)), told);
        Assert.IsTrue(Saturation(Patch(old, 2)) < 0.7 * Saturation(Patch(now, 2)), "the old look greys bright color: " + told);
        Assert.IsTrue(Patch(old, 0)[2] < Patch(now, 0)[2], told);
        StringAssert.Contains("Hable (older, darker)", old.ToneMapping);
    }

    [TestCase("", "peak 1000 nits (assumed")]
    [TestCase(":hdr10=1:max-cll=4000,400", "peak 4000 nits (MaxCLL)")]
    [TestCase(":hdr10=1:max-cll=0,0:master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(6000000,1)", "peak 600 nits (mastering display)")]
    [TestCase(":hdr10=1:max-cll=10000,400", "peak 1000 nits (assumed")]
    public void The_peak_comes_from_the_file_when_it_says_something_sensible(string metadata, string expected)
    {
        var film = Analyse(Film(false, metadata, (Grey, 100)));

        StringAssert.Contains(expected, film.ToneMapping);
        Assert.AreEqual(Shown(100.0 / 203), Patch(film, 0)[1], 0.03);
    }

    [Test]
    public void Brightness_can_be_set_and_is_part_of_the_cache_key()
    {
        var video = Film(false, "", (Grey, 50));
        var brighter = Analyse(video, new AnalysisSettings { ReferenceWhite = 100 });

        Assert.AreEqual(Shown(0.5), Patch(brighter, 0)[1], 0.02);
        StringAssert.EndsWith("|white=100", new AnalysisSettings { ReferenceWhite = 100 }.Describe());
    }

    [Test]
    public void An_old_scan_of_an_HDR_film_is_made_again()
    {
        var video = Film(false, "", (Grey, 50));
        var cache = new AnalysisCache(Path.Combine(_folder, "cache"));
        var provider = new AnalysisProvider(new FfmpegWrapper(_ffmpeg), cache);
        var settings = new AnalysisSettings { SampleCount = 4 };
        var film = provider.GetAnalysis(video, settings, CancellationToken.None);
        Assert.AreEqual(film.ToneMapping, provider.TryGetCached(video, settings).ToneMapping);

        film.ToneMapping = null;
        cache.Save(cache.GetCachePath(video, settings), film);
        Assert.IsNull(provider.TryGetCached(video, settings));

        var sdr = Path.Combine(_folder, "sdr.mkv");
        Run($"-f lavfi -i testsrc=size=64x64:rate=8:duration=1 -pix_fmt yuv420p \"{sdr}\"");
        var old = provider.GetAnalysis(sdr, settings, CancellationToken.None);
        old.ToneMapping = null;
        cache.Save(cache.GetCachePath(sdr, settings), old);
        Assert.AreEqual("", provider.TryGetCached(sdr, settings).ToneMapping, "SDR scans are kept");
    }

    [Test]
    public void Dolby_Vision_profile_5_is_noticed()
    {
        var film = new MovieAnalysis { ToneMapping = MovieAnalysis.DolbyWarning };
        Assert.IsNotNull(film.Warning);
        Assert.IsNull(new MovieAnalysis { ToneMapping = "" }.Warning);
        Assert.AreEqual((600, "mastering display"), FfmpegWrapper.ParseHdrPeak("max_luminance=600.000000"));
        Assert.IsNull(FfmpegWrapper.ParseHdrPeak("MaxCLL=0, MaxFALL=0"));
    }
}
