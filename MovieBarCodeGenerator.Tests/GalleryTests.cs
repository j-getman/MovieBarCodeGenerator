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
using MovieBarCodeGenerator.Core.Library;
using MovieBarCodeGenerator.Core.Rendering;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MovieBarCodeGenerator.Tests;

/// <summary>Made up films: every content number is its own picture, so shared numbers are shared scenes.</summary>
internal static class Made
{
    /// <summary>Content numbers below zero are lettering on black; at or below this, a dim tint.</summary>
    public const int Dim = -1000000;

    public static MovieAnalysis Film(IReadOnlyList<int> seconds)
    {
        var analysis = new MovieAnalysis
        {
            Duration = seconds.Count,
            PictureWidth = 320,
            PictureHeight = 180,
            ThumbnailWidth = 32,
            ThumbnailHeight = 18,
        };
        for (int s = 0; s < seconds.Count; s++)
        {
            var random = new Random(seconds[s]);
            var blocks = new byte[16 * 3];
            random.NextBytes(blocks);
            var thumbnail = new byte[32 * 18 * 3];
            for (int y = 0; y < 18; y++)
                for (int x = 0; x < 32; x++)
                    Array.Copy(blocks, (y * 4 / 18 * 4 + x * 4 / 32) * 3, thumbnail, (y * 32 + x) * 3, 3);
            if (seconds[s] <= Dim)
            {
                for (int i = 0; i < thumbnail.Length; i += 3)
                    (thumbnail[i], thumbnail[i + 1], thumbnail[i + 2]) = ((byte)(34 + blocks[i % 7] % 8), (byte)10, (byte)10);
            }
            else if (seconds[s] < 0)
            {
                // Lettering: black, with a few lit points that differ from second to second.
                Array.Clear(thumbnail, 0, thumbnail.Length);
                for (int i = 0; i < 12; i++)
                    for (int c = 0; c < 3; c++)
                        thumbnail[random.Next(32 * 18) * 3 + c] = 90;
            }
            analysis.Samples.Add(new AnalysisSample
            {
                Time = s,
                Column = Enumerable.Range(0, MovieAnalysis.Rows * 3).Select(i => (ushort)Math.Round(ColorSpaces.ToLinear(blocks[i % 3]) * 65535.0)).ToArray(),
                Slit = Enumerable.Range(0, MovieAnalysis.Rows * 3).Select(i => blocks[i % 3]).ToArray(),
                Thumbnail = thumbnail,
            });
        }
        return analysis;
    }

    public static IEnumerable<int> Run(int first, int length) => Enumerable.Range(first, length);
}

[TestFixture]
public class RepeatTests
{
    private const int Opening = 1000, Credits = 2000;

    /// <summary>An episode with its own scenes, the shared parts inserted at the given seconds.</summary>
    private static List<int> Episode(int number, int body, params (int At, int First, int Length)[] parts)
    {
        var film = Made.Run(100000 * number, body).ToList();
        foreach (var (at, first, length) in parts.OrderBy(x => x.At))
            film.InsertRange(at, Made.Run(first, length));
        return film;
    }

    private static IReadOnlyList<IReadOnlyList<Cut>> Find(params List<int>[] season) =>
        RepeatFinder.Find(season.Select(x => Fingerprint.Of(Made.Film(x))).ToList());

    private static void Has(IReadOnlyList<Cut> cuts, int start, int length) =>
        Assert.IsTrue(cuts.Any(c => Math.Abs(c.Start - start) <= 3 && Math.Abs(c.End - start - length) <= 3),
            $"{start}+{length} not in: " + string.Join(", ", cuts.Select(c => $"{c.Start}-{c.End}")));

    [Test]
    public void An_opening_is_found_wherever_it_falls()
    {
        // The first episode has other credits; the opening follows a cold open in some.
        var cuts = Find(
            Episode(1, 700, (0, Opening, 90), (790, 3000, 90)),
            Episode(2, 700, (120, Opening, 90), (790, Credits, 90)),
            Episode(3, 700, (0, Opening, 90), (790, Credits, 90)),
            Episode(4, 700, (47, Opening, 90), (790, Credits, 90)));

        Has(cuts[0], 0, 90);
        Has(cuts[1], 120, 90);
        Has(cuts[2], 0, 90);
        Has(cuts[3], 47, 90);
        Assert.AreEqual(1, cuts[0].Count, "credits no other episode has stay");
        Assert.IsTrue(cuts.Skip(1).All(x => x.Count == 2));
        Has(cuts[2], 790, 90);
    }

    [Test]
    public void A_season_without_repeats_is_left_alone()
    {
        var cuts = Find(Episode(1, 600), Episode(2, 600), Episode(3, 600));
        Assert.IsTrue(cuts.All(x => x.Count == 0));
    }

    [Test]
    public void Recaps_short_repeats_and_still_cards_stay()
    {
        var recap = new[] { (0, 200000 + 50, 8), (8, 200000 + 300, 8), (16, 200000 + 500, 8), (24, 200000 + 20, 8) };
        var card = Enumerable.Repeat(4000, 30).ToList();
        var third = Episode(3, 600, recap);
        third.InsertRange(300, Made.Run(5000, 10));
        var first = Episode(1, 600);
        first.InsertRange(100, card);
        first.InsertRange(400, Made.Run(5000, 10));
        var second = Episode(2, 600);
        second.InsertRange(200, card);
        second.InsertRange(500, Made.Run(5000, 10));

        Assert.IsTrue(Find(first, second, third).All(x => x.Count == 0));
    }

    [Test]
    public void Two_copies_of_an_episode_are_not_emptied()
    {
        var cuts = Find(Episode(1, 600), Episode(1, 600));
        Assert.IsTrue(cuts.All(x => x.Count == 0));
    }

    /// <summary>
    /// Logo, opening with a changing card in it, story, repeated ending animation, then lettering:
    /// the first episode has no opening and an ending of its own, the last a scene after the credits.
    /// </summary>
    [Test]
    public void A_season_with_lettering_after_the_ending_and_cards_inside_the_opening()
    {
        List<int> Story(int n) => Made.Run(100000 * n, 700).ToList();
        List<int> Lettering(int n) => Made.Run(1, 90).Select(x => -(1000 * n + x)).ToList();
        var logo = Made.Run(1, 11).Select(x => -x).ToList();
        List<int> Opening(int n) => Made.Run(1000, 24).Concat(Made.Run(7000 + 100 * n, 6)).Concat(Made.Run(1030, 60)).ToList();

        var season = new List<List<int>>
        {
            logo.Concat(Story(1)).Concat(Made.Run(1, 90).Select(x => Made.Dim - x)).Concat(Lettering(1)).ToList(),
            logo.Concat(Opening(2)).Concat(Story(2)).Concat(Made.Run(Credits, 93)).Concat(Lettering(2)).ToList(),
            Story(3).Take(80).Concat(Opening(3)).Concat(Story(3).Skip(80)).Concat(Made.Run(Credits, 93)).Concat(Lettering(3)).ToList(),
            logo.Concat(Opening(4)).Concat(Story(4)).Concat(Made.Run(Credits, 93)).Concat(Lettering(4)).Concat(Made.Run(900000, 20)).ToList(),
        };
        var cuts = Find(season.ToArray());
        string Times(int n) => string.Join(", ", cuts[n].Select(c => $"{c.Start}-{c.End}"));

        Assert.AreEqual("711-891", Times(0));
        Assert.AreEqual("0-101, 801-984", Times(1));
        Assert.AreEqual(2, cuts[2].Count, Times(2));
        Has(cuts[2], 80, 90);
        Has(cuts[2], 790, 183);
        Assert.AreEqual("0-101, 801-984", Times(3), "the scene after the credits stays");
    }

    [Test]
    public void A_dark_scene_in_the_story_and_a_cold_open_stay()
    {
        var night = Made.Run(1, 60).Select(x => Made.Dim - x).ToList();
        var first = Episode(1, 700, (30, Opening, 90));
        first.AddRange(night);
        first.AddRange(Made.Run(800000, 200));
        var second = Episode(2, 900, (30, Opening, 90));
        var cuts = Find(first, second);

        Assert.AreEqual(1, cuts[0].Count);
        Has(cuts[0], 30, 90);
        Has(cuts[1], 30, 90);
    }

    [Test]
    public void Cuts_close_up_the_film()
    {
        var cuts = new[] { new Cut(10, 20), new Cut(50, 60) };
        var film = Cut.Apply(Made.Film(Made.Run(1, 100).ToList()), cuts);

        Assert.AreEqual(80, film.Duration);
        Assert.AreEqual(80, film.Samples.Count);
        Assert.AreEqual(5, Cut.Map(cuts, 5));
        Assert.AreEqual(10, Cut.Map(cuts, 15));
        Assert.AreEqual(45, Cut.Map(cuts, 55) + 5);
        CollectionAssert.IsOrdered(film.Samples.Select(x => x.Time).ToList());
    }
}

[TestFixture]
public class CompareTests
{
    [Test]
    public void Tags_are_read_from_the_stream_line()
    {
        var hdr = ColorTags.Parse("Stream #0:0(eng): Video: hevc (Main 10) (hvc1 / 0x31637668), yuv420p10le(tv, bt2020nc/bt2020/smpte2084, progressive), 3840x2160 [SAR 1:1 DAR 16:9], 24 fps");
        Assert.AreEqual("bt2020nc bt2020 smpte2084 limited 10 True", $"{hdr.Matrix} {hdr.Primaries} {hdr.Transfer} {hdr.Range} {hdr.BitDepth} {hdr.IsHdr}");

        var one = ColorTags.Parse("Stream #0:0: Video: h264 (High), yuv420p(tv, bt709, progressive), 1920x1080, 24 fps");
        Assert.AreEqual("bt709 bt709 bt709 limited 8", $"{one.Matrix} {one.Primaries} {one.Transfer} {one.Range} {one.BitDepth}");

        var part = ColorTags.Parse("Stream #0:0: Video: h264, yuv420p(pc, bt709/unknown/unknown), 1920x1080");
        Assert.AreEqual("bt709", part.Matrix);
        Assert.IsNull(part.Primaries);
        Assert.AreEqual("full", part.Range);

        var none = ColorTags.Parse("Stream #0:0: Video: h264 (Constrained Baseline) (avc1 / 0x31637661), yuv420p(progressive), 160x90");
        Assert.IsNull(none.Matrix);
        Assert.IsNull(none.Range);
        Assert.AreEqual(8, none.BitDepth);
    }

    private static ComparedFile Grey(string name, byte black, ColorTags tags)
    {
        var film = Made.Film(Made.Run(1, 40).ToList());
        foreach (var sample in film.Samples)
            for (int i = 0; i < sample.Thumbnail.Length; i++)
                sample.Thumbnail[i] = i < sample.Thumbnail.Length / 4 ? black : (byte)120;
        return new ComparedFile { Name = name, Analysis = film, Tags = tags };
    }

    [Test]
    public void Lifted_blacks_and_missing_tags_are_flagged()
    {
        var first = Grey("one", 0, new ColorTags { Matrix = "bt709", Range = "limited", BitDepth = 8 });
        var second = Grey("two", 16, new ColorTags { Range = "full", BitDepth = 10 });
        var report = Comparison.Report(first, second);

        Assert.AreEqual(16, PictureStats.Of(second.Analysis).BlackLevel);
        StringAssert.Contains("Matrix: missing in B", report);
        StringAssert.Contains("Range: differs (limited in A, full in B)", report);
        StringAssert.Contains("B is lifted by 16 levels", report);
        StringAssert.Contains("range mix-up", report);
        Assert.IsFalse(Comparison.Report(first, first).Contains("range mix-up"));
    }

    [Test]
    public void Neutral_grey_has_no_color_and_both_strips_are_drawn()
    {
        var first = Grey("one", 120, new ColorTags());
        var stats = PictureStats.Of(first.Analysis);
        Assert.AreEqual(0, stats.Saturation, 0.05);
        Assert.AreEqual(0, stats.Contrast, 0.05);

        var shorter = new ComparedFile { Name = "two", Analysis = Made.Film(Made.Run(1, 20).ToList()) };
        foreach (var byTime in new[] { false, true })
        {
            using var picture = ComparisonRenderer.Draw(first, shorter, StyleCatalog.All[0], 200, 120, byTime);
            var lower = picture.GetPixel(150, picture.Height - 5);
            Assert.AreEqual(byTime, lower.ToArgb() == Color.White.ToArgb());
        }
    }
}

[TestFixture]
public class GalleryTests
{
    private static MovieAnalysis Halves() =>
        Made.Film(Enumerable.Repeat(1, 50).Concat(Enumerable.Repeat(2, 50)).ToList());

    private static Color First(MovieAnalysis film) =>
        Color.FromArgb(film.Samples[0].Slit[0], film.Samples[0].Slit[1], film.Samples[0].Slit[2]);

    private static void Near(Color expected, Color actual) =>
        Assert.IsTrue(Math.Abs(expected.R - actual.R) <= 2 && Math.Abs(expected.G - actual.G) <= 2 && Math.Abs(expected.B - actual.B) <= 2,
            $"{expected} / {actual}");

    [Test]
    public void The_disc_runs_clockwise_from_twelve_around_an_empty_centre()
    {
        var film = Halves();
        var last = Color.FromArgb(film.Samples[99].Slit[0], film.Samples[99].Slit[1], film.Samples[99].Slit[2]);
        using var bitmap = new DiscRenderer().Render(film, new RenderSettings { Width = 200, Height = 200, Background = Color.White }).ToBitmap();

        Near(First(film), bitmap.GetPixel(170, 100));
        Near(last, bitmap.GetPixel(30, 100));
        Near(Color.White, bitmap.GetPixel(100, 100));
        Near(Color.White, bitmap.GetPixel(2, 2));
        Assert.AreSame(typeof(DiscRenderer), StyleCatalog.Parse("disc").Single().GetType());
    }

    [Test]
    public void Posters_have_the_size_and_paper_asked_for()
    {
        var rows = new[] { new SheetRow { Title = "a", Load = () => new PosterFilm { Analysis = Halves() } } };
        var text = new GalleryText { Title = new string('W', 200), Side = "Season 1" };
        foreach (var dark in new[] { false, true })
        {
            var look = new GalleryLook { Width = 480, Height = 720, Dark = dark };
            using var strips = GalleryComposer.Strips(rows, StyleCatalog.All[0], 1, text, look);
            using var discs = GalleryComposer.Discs(rows, text, look);
            using var single = GalleryComposer.Single(rows[0].Load(), "Episode 09", null, "Show", look);
            foreach (var bitmap in new[] { strips, discs, single })
            {
                Assert.AreEqual(new Size(480, 720), bitmap.Size);
                Near(look.Paper, bitmap.GetPixel(1, 1));
                Near(look.Paper, bitmap.GetPixel(478, 400));
            }
        }
    }

    [Test]
    public void The_fonts_are_in_the_program()
    {
        var names = typeof(GalleryFonts).Assembly.GetManifestResourceNames();
        foreach (var name in new[] { "Anton-Regular.ttf", "Montserrat-ExtraBold.ttf", "Montserrat-SemiBold.ttf", "OFL-Anton.txt", "OFL-Montserrat.txt" })
            CollectionAssert.Contains(names, "MovieBarCodeGenerator.Fonts." + name);
    }

    [TestCase("1600", "2000", true)]
    [TestCase("15", "2000", false)]
    [TestCase("2000.5", "2000", false)]
    [TestCase("", "2000", false)]
    [TestCase("30001", "100", false)]
    [TestCase("15000", "15000", false)]
    public void Custom_sizes_are_checked(string width, string height, bool good)
    {
        if (good)
            Assert.AreEqual(1600, OutputSize.Custom(width, height).Width);
        else
            Assert.Throws<ParameterValidationException>(() => OutputSize.Custom(width, height));
    }

    [Test]
    public void A_locked_shape_gives_the_other_side()
    {
        Assert.AreEqual(3000, OutputSize.Paired(2400, 0.8, sideIsWidth: true));
        Assert.AreEqual(2400, OutputSize.Paired(3000, 0.8, sideIsWidth: false));
        Assert.AreEqual(3600, OutputSize.Parse("2x3").Height);
        Assert.Greater(OutputSize.Parse("a3-portrait").Height, OutputSize.Parse("a3-portrait").Width);
    }

    private static (LibraryPlan, Dictionary<LibraryItem, LibraryItemResult>) Library(params string[] paths)
    {
        var plan = new LibraryScanner().Scan("Media", "Disk", paths.Select(x => new MediaFile { RelativePath = x, FullPath = x, Size = 1 }));
        var results = plan.Groups.SelectMany(g => g.Included.Select(i => new LibraryItemResult { Group = g, Item = i, Range = new FilmRange(0, 100) }))
            .ToDictionary(x => x.Item);
        return (plan, results);
    }

    private static string[] Paths(LibraryOptions options, params string[] files)
    {
        var (plan, results) = Library(files);
        return LibraryRunner.Pictures(plan, options, results).Select(x => x.Path.Replace('\\', '/')).ToArray();
    }

    [Test]
    public void One_season_makes_one_sheet()
    {
        var one = new[] { "Show/Season 01/Show S01E01.mkv", "Show/Season 01/Show S01E02.mkv" };
        var two = one.Concat(new[] { "Show/Season 02/Show S02E01.mkv" }).ToArray();
        var sheets = new LibraryOptions { Outputs = LibraryOutputs.Seasons | LibraryOutputs.Shows };

        Assert.AreEqual(1, Paths(sheets, one).Length);
        Assert.AreEqual(3, Paths(sheets, two).Length);
        Assert.AreEqual(1, Paths(new LibraryOptions { Outputs = LibraryOutputs.Shows }, one).Length, "asked for alone, it is made");
    }

    [Test]
    public void The_gallery_layout_adds_discs_and_keeps_its_own_names()
    {
        var files = new[] { "Show (2022)/Season 01/Show S01E09.mkv" };

        CollectionAssert.AreEquivalent(
            new[]
            {
                "Show (2022)/Season 01/S01E09_columns.png", "Show (2022)/Season 01_columns_gallery.png",
                "Show (2022)/Season 01/S01E09_poster.png", "Show (2022)/Season 01_discs.png",
            },
            Paths(new LibraryOptions { Gallery = true }, files));
        CollectionAssert.AreEquivalent(
            new[] { "Show (2022)/Season 01/S01E09_columns.png", "Show (2022)/Season 01_columns.png" },
            Paths(new LibraryOptions(), files));
    }

    [Test]
    public void Poster_words_come_from_the_plan_and_the_corrections()
    {
        var (plan, _) = Library("Show (2022)/Season 01/Show S01E09.mkv");
        var group = plan.Groups.Single();
        var text = PosterText.For(group, group.Items, PictureKind.Season);

        Assert.AreEqual("Show", text.Title);
        Assert.AreEqual("2022", text.Year);
        Assert.AreEqual("Season 1", text.Side);
        Assert.AreEqual("1 Episode", text.Count);
        Assert.AreEqual("Episode 09", PosterText.EpisodeName(group.Items[0]));

        var folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mbc-words-" + Guid.NewGuid().ToString("N"));
        plan.Root = folder;
        var corrections = Corrections.LoadFor(folder, plan);
        corrections.SetGroup(group.Id, "title", "New name");
        corrections.SetGroup(group.Id, "subtitle", "Part one");
        corrections.SetGroup(group.Id, "cuts", "no");
        corrections.Apply(plan);
        text = PosterText.For(group, group.Items, PictureKind.Season);

        Assert.AreEqual("New name", text.Title);
        Assert.AreEqual("2022", text.Year, "a new title keeps the year");
        Assert.AreEqual("Part one", text.Side);
        Assert.IsTrue(group.Items[0].KeepRepeats);
    }

    [Test]
    public void The_year_is_left_out_when_unknown()
    {
        var (plan, _) = Library("Show/Season 01/Show S01E01.mkv");
        var group = plan.Groups.Single();
        var text = PosterText.For(group, group.Items, PictureKind.Season);

        Assert.IsNull(text.Year);
        Assert.AreEqual("1 Episode  /  16:9", text.FooterWith("16:9"));
    }
}
