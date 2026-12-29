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
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace MovieBarCodeGenerator.Tests;

/// <summary>Grouping of folder trees. No video is read.</summary>
[TestFixture]
public class LibraryScanTests
{
    /// <summary>"path" or "path*size".</summary>
    private static LibraryPlan Scan(string rootName, params string[] paths)
    {
        var files = paths.Select(x => x.Split('*'))
            .Select(x => new MediaFile { RelativePath = x[0], FullPath = x[0], Size = x.Length > 1 ? long.Parse(x[1]) : 100 });
        return new LibraryScanner().Scan(rootName, "", files);
    }

    private static string[] Labels(LibraryGroup group) => group.Included.Select(x => x.DisplayName).ToArray();

    [Test]
    public void A_plex_show_is_grouped_by_season_with_specials_last()
    {
        var plan = Scan("TV",
            "Severance (2022)/Season 02/Severance - S02E01 - Hello Ms Cobel.mkv",
            "Severance (2022)/Season 01/Severance - S01E02 - Half Loop.mkv",
            "Severance (2022)/Season 01/Severance - S01E01 - Good News About Hell.mkv",
            "Severance (2022)/Season 00/Severance - S00E01 - Making Of.mkv");

        var show = plan.Groups.Single();
        Assert.AreEqual(GroupKind.Show, show.Kind);
        Assert.AreEqual("Severance (2022)", show.DisplayName);
        CollectionAssert.AreEqual(new[]
        {
            "S01E01 - Good News About Hell",
            "S01E02 - Half Loop",
            "S02E01 - Hello Ms Cobel",
            "S00E01 - Making Of",
        }, Labels(show));
    }

    [TestCase("Show - S01E01-E02 - Pilot", 1, 2)]
    [TestCase("Show.S01E01E02.1080p.WEB-DL", 1, 2)]
    [TestCase("Show - s01e01-02", 1, 2)]
    [TestCase("Show - S01E03-E05", 3, 3)]
    [TestCase("Show - 1x07 - Title", 7, 1)]
    [TestCase("Show - S01E04 - 100 Days", 4, 1)]
    [TestCase("Show - S01E04-1080p", 4, 1)]
    public void Episode_codes_are_read(string name, int first, int count)
    {
        var episode = MediaNames.ParseEpisode(name);

        Assert.AreEqual(1, episode.Season);
        Assert.AreEqual(first, episode.Episodes[0]);
        Assert.AreEqual(count, episode.Episodes.Count);
        Assert.AreEqual("Show", episode.Prefix);
    }

    [TestCase("Film 1920x1080")]
    [TestCase("Se7en (1995)")]
    [TestCase("Apollo 13 (1995)")]
    public void Film_names_are_not_episodes(string name)
    {
        Assert.IsNull(MediaNames.ParseEpisode(name));
    }

    [TestCase("2001 A Space Odyssey (1968)", "2001 A Space Odyssey", 1968)]
    [TestCase("Blade.Runner.2049.2017.2160p.UHD", "Blade Runner 2049", 2017)]
    [TestCase("Alien (1979) {tmdb-348} - 1080p", "Alien", 1979)]
    public void Titles_and_years_are_read(string name, string title, int year)
    {
        MediaNames.ParseTitle(name, out var actualTitle, out var actualYear);

        Assert.AreEqual(title, actualTitle);
        Assert.AreEqual(year, actualYear);
    }

    [TestCase("Show")]
    [TestCase("Season 01")]
    public void The_show_is_named_when_the_library_is_the_show_or_one_season(string rootName)
    {
        var path = rootName == "Show" ? "Season 01/Show - S01E01.mkv" : "Show - S01E01.mkv";
        var files = new[] { new MediaFile { RelativePath = path, FullPath = path, Size = 1 } };

        var plan = new LibraryScanner().Scan(rootName, "Show", files);

        Assert.AreEqual("Show", plan.Groups.Single().Title);
    }

    [Test]
    public void Loose_episodes_of_two_shows_are_told_apart()
    {
        var plan = Scan("Downloads", "Alpha.S01E01.mkv", "Beta.S01E01.mkv", "Alpha.S01E02.mkv");

        CollectionAssert.AreEqual(new[] { "Alpha", "Beta" }, plan.Groups.Select(x => x.Title).ToArray());
        Assert.AreEqual(2, plan.Groups[0].Items.Count);
    }

    [Test]
    public void Numbered_files_in_a_season_folder_are_episodes()
    {
        var plan = Scan("TV", "Show/Season 1/10 - Ten.mkv", "Show/Season 1/2 - Two.mkv");

        CollectionAssert.AreEqual(new[] { "S01E02 - Two", "S01E10 - Ten" }, Labels(plan.Groups.Single()));
    }

    [Test]
    public void Each_film_folder_is_a_film_and_a_parent_folder_of_films_is_a_series()
    {
        var plan = Scan("Movies",
            "Alien Collection/Aliens (1986)/Aliens (1986).mkv",
            "Alien Collection/Alien (1979)/Alien (1979).mkv",
            "Alien Collection/Alien 3 (1992).mkv",
            "Heat (1995)/Heat (1995).mkv",
            "Ran (1985).mkv");

        var series = plan.Groups.Single(x => x.Kind == GroupKind.Series);
        Assert.AreEqual("Alien Collection", series.Title);
        CollectionAssert.AreEqual(new[] { "Alien (1979)", "Aliens (1986)", "Alien 3 (1992)" }, Labels(series));
        CollectionAssert.AreEqual(new[] { "Heat", "Ran" },
            plan.Groups.Where(x => x.Kind == GroupKind.Film).Select(x => x.Title).ToArray());
    }

    [Test]
    public void A_collection_named_like_its_first_film_stays_together()
    {
        var plan = Scan("Movies", "Alien/Alien.mkv", "Alien/Aliens.mkv");

        Assert.AreEqual(GroupKind.Series, plan.Groups.Single().Kind);
    }

    [Test]
    public void Plain_folders_are_sorted_naturally()
    {
        var plan = Scan("Stuff", "Holiday/clip 10.mp4", "Holiday/clip 2.mp4", "Holiday/clip 1.mp4", "Holiday/notes.txt");

        CollectionAssert.AreEqual(new[] { "clip 1", "clip 2", "clip 10" }, Labels(plan.Groups.Single()));
    }

    [Test]
    public void Samples_trailers_and_extras_are_skipped_but_listed()
    {
        var plan = Scan("Movies",
            "Heat (1995)/Heat (1995).mkv",
            "Heat (1995)/sample.mkv",
            "Heat (1995)/Heat (1995)-trailer.mkv",
            "Heat (1995)/Extras/Making of.mkv",
            "Trailer Park Boys (2006)/Trailer Park Boys (2006).mkv");

        CollectionAssert.AreEqual(new[] { "Heat", "Trailer Park Boys" }, plan.Included.Select(x => x.Title).ToArray());
        Assert.AreEqual(2, plan.Groups.Count, "extras are listed with their film");
        Assert.AreEqual(3, plan.Groups.SelectMany(x => x.Items).Count(x => x.SkipReason != null));
    }

    [TestCase("largest", "4k")]
    [TestCase("smallest", "720p")]
    [TestCase("1080p", "1080p")]
    public void One_copy_of_a_film_is_kept(string prefer, string expected)
    {
        var files = new[] { "4k*30", "1080p*20", "720p*10" }.Select(x => x.Split('*')).Select(x => new MediaFile
        {
            RelativePath = $"Heat (1995)/Heat (1995) - {x[0]}.mkv",
            Size = long.Parse(x[1]),
        });

        var plan = new LibraryScanner { Prefer = prefer }.Scan("Movies", "", files);

        var kept = plan.Included.Single();
        StringAssert.Contains(expected, kept.File.RelativePath);
    }

    [Test]
    public void A_double_episode_replaces_its_smaller_single_copies_and_parts_are_all_kept()
    {
        var plan = Scan("TV",
            "Show/Season 01/Show - S01E01-E02.mkv*50",
            "Show/Season 01/Show - S01E01.mkv*20",
            "Show/Season 01/Show - S01E03 - pt1.mkv",
            "Show/Season 01/Show - S01E03 - pt2.mkv");

        Assert.AreEqual(3, plan.Included.Count());
        Assert.AreEqual("duplicate", plan.Groups.Single().Items.Single(x => !x.Include).SkipReason);
    }

    [Test]
    public void Network_paths_group_like_any_other()
    {
        var plan = Scan("tv", @"Show (2001)\Season 01\Show - S01E01.mkv");

        Assert.AreEqual("Show (2001)", plan.Groups.Single().DisplayName);
    }

    [Test]
    public void Corrections_change_titles_order_and_inclusion_and_survive_saving()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mbc-lib-" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new[] { "Trip/a.mp4", "Trip/b.mp4", "Trip/c.mp4" };
            var plan = Scan("Stuff", paths);
            plan.Root = Path.Combine(folder, "Stuff");
            var corrections = Corrections.LoadFor(folder, plan);
            corrections.SetGroup(plan.Groups[0].Id, "title", "Our trip");
            corrections.SetItem("Trip/c.mp4", "order", "1");
            corrections.SetItem("Trip/b.mp4", "include", "no");
            corrections.Save();

            var moved = Scan("Stuff", paths);
            moved.Root = Path.Combine(folder, "Elsewhere");
            Corrections.LoadFor(folder, moved).Apply(moved);

            Assert.AreEqual("Our trip", moved.Groups[0].Title);
            CollectionAssert.AreEqual(new[] { "c", "a" }, Labels(moved.Groups[0]));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }
}

/// <summary>A whole run on tiny generated clips. Skipped without ffmpeg.exe.</summary>
[TestFixture]
public class LibraryRunTests
{
    private string _folder;
    private string _ffmpeg;
    private string Media => Path.Combine(_folder, "media");

    [SetUp]
    public void SetUp()
    {
        _ffmpeg = Path.Combine(TestContext.CurrentContext.TestDirectory, "../../ffmpeg.exe");
        if (!File.Exists(_ffmpeg))
            Assert.Ignore("ffmpeg.exe is missing.");
        _folder = Path.Combine(Path.GetTempPath(), "mbc-run-" + Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        if (_folder != null && Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private void Clip(string relativePath, string colour)
    {
        var path = Path.Combine(Media, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = _ffmpeg,
            Arguments = $"-nostdin -loglevel error -y -f lavfi -i color={colour}:size=64x36:rate=8:duration=4 \"{path}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        Assert.IsTrue(process.WaitForExit(30000));
    }

    private LibrarySummary Run(Action<LibraryOptions> change = null)
    {
        var plan = FolderWalker.Scan(Media);
        var options = new LibraryOptions { OutputFolder = Path.Combine(_folder, "out"), SampleCount = 8, Width = 200, Height = null };
        change?.Invoke(options);
        var runner = new LibraryRunner(new FfmpegWrapper(_ffmpeg), new AnalysisCache(Path.Combine(_folder, "cache")));
        return runner.Run(plan, options, CancellationToken.None);
    }

    private string[] Snapshot() => Directory.GetFiles(Media, "*", SearchOption.AllDirectories)
        .Select(x => $"{x}|{new FileInfo(x).Length}|{File.GetLastWriteTimeUtc(x).Ticks}").OrderBy(x => x).ToArray();

    [Test]
    public void New_episodes_are_added_without_reading_the_others_again_and_a_damaged_file_does_not_stop_the_run()
    {
        Clip("Show/Season 01/Show - S01E01.mkv", "red");
        File.WriteAllText(Path.Combine(Media, "Show/Season 01/Show - S01E02.mkv"), "not a video");
        var before = Snapshot();

        var first = Run();

        Assert.AreEqual(1, first.Analysed);
        Assert.AreEqual(1, first.Failures.Count);
        // One strip and the season sheet; one season makes no second, identical show poster.
        Assert.AreEqual(2, first.Written);
        CollectionAssert.AreEqual(before, Snapshot(), "the media folder is never changed");

        Clip("Show/Season 01/Show - S01E03.mkv", "blue");
        var second = Run();

        Assert.AreEqual(1, second.FromCache);
        Assert.AreEqual(1, second.Analysed);
        // The new strip, and the sheet which gained a row. The first strip is left.
        Assert.AreEqual(2, second.Written);
        Assert.AreEqual(1, second.Unchanged);
    }

    [Test]
    public void A_moved_library_is_not_read_again_and_files_of_others_are_kept()
    {
        Clip("Films/One (2001).mkv", "green");
        Run();
        var moved = Path.Combine(_folder, "moved");
        Directory.Move(Media, moved);
        Directory.CreateDirectory(Media);
        Directory.Move(Path.Combine(moved, "Films"), Path.Combine(Media, "Elsewhere"));
        var strip = Directory.GetFiles(Path.Combine(_folder, "out"), "*.png", SearchOption.AllDirectories).Single();
        File.WriteAllText(strip, "my own file");

        var again = Run();

        Assert.AreEqual(1, again.FromCache);
        Assert.AreEqual(0, again.Written);
        Assert.AreEqual(1, again.Warnings.Count);
        Assert.AreEqual("my own file", File.ReadAllText(strip));
    }

    [Test]
    public void Writing_inside_the_library_is_refused()
    {
        Clip("a.mkv", "white");

        Assert.Throws<ParameterValidationException>(() => Run(x => x.OutputFolder = Path.Combine(Media, "barcodes")));
    }
}
