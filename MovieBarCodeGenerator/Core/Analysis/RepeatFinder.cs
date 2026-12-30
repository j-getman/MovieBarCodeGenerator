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
using System.Threading;

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>A small description of every second of a film, to look for parts several films share.</summary>
public class Fingerprint
{
    private const int Side = 4;
    internal const int Values = Side * Side * 3;

    public double Duration { get; private set; }
    internal byte[][] Seconds { get; private set; }
    /// <summary>How different another picture may be and still count as this one; 0 if it shows too little to tell.</summary>
    internal float[] Tolerance { get; private set; }
    public int Length => Seconds.Length;
    /// <summary>Seconds that are nearly black apart from, perhaps, some lettering or a dim tint.</summary>
    internal bool[] Dark { get; private set; }
    /// <summary>Dark seconds whose background is black itself.</summary>
    internal bool[] Black { get; private set; }

    public static Fingerprint Of(MovieAnalysis analysis)
    {
        var count = Math.Max(0, (int)analysis.Duration);
        var result = new Fingerprint { Duration = analysis.Duration, Seconds = new byte[count][], Tolerance = new float[count], Dark = new bool[count], Black = new bool[count] };
        var samples = analysis.Samples;
        var next = 0;
        for (int second = 0; second < count; second++)
        {
            while (next + 1 < samples.Count && Math.Abs(samples[next + 1].Time - second) <= Math.Abs(samples[next].Time - second))
                next++;
            var print = result.Seconds[second] = samples.Count == 0
                ? new byte[Values]
                : Shrink(samples[next].Thumbnail, analysis.ThumbnailWidth, analysis.ThumbnailHeight);
            if (samples.Count > 0)
                (result.Dark[second], result.Black[second]) = Darkness(samples[next].Thumbnail);

            // Black and plain frames are in every film: they prove nothing.
            double spread = 0;
            for (int channel = 0; channel < 3; channel++)
            {
                double sum = 0, squares = 0;
                for (int i = channel; i < Values; i += 3)
                {
                    sum += print[i];
                    squares += print[i] * print[i];
                }
                var mean = sum / (Side * Side);
                spread += Math.Sqrt(Math.Max(0, squares / (Side * Side) - mean * mean)) / 3;
            }
            // Dim or flat pictures differ little from each other, so they are held to less difference.
            result.Tolerance[second] = spread < 8 ? 0 : (float)Math.Min(12, 4 + spread * 0.2);
        }
        return result;
    }

    private static (bool Dark, bool Black) Darkness(byte[] thumbnail)
    {
        var levels = new int[256];
        var count = thumbnail.Length / 3;
        long sum = 0;
        for (int i = 0; i < count; i++)
        {
            var grey = (thumbnail[i * 3] + thumbnail[i * 3 + 1] + thumbnail[i * 3 + 2]) / 3;
            levels[grey]++;
            sum += grey;
        }
        // The level that the given share of the picture does not exceed.
        int Level(double share)
        {
            int level = 0, below = levels[0];
            while (level < 255 && below < count * share)
                below += levels[++level];
            return level;
        }
        var dark = Level(0.85) < 36 && Level(0.98) < 130 && sum < count * 30L;
        return (dark, dark && Level(0.5) < 8);
    }

    private static byte[] Shrink(byte[] thumbnail, int width, int height)
    {
        var sums = new int[Values];
        var counts = new int[Values];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var cell = (y * Side / height * Side + x * Side / width) * 3;
                var at = (y * width + x) * 3;
                for (int channel = 0; channel < 3; channel++)
                {
                    sums[cell + channel] += thumbnail[at + channel];
                    counts[cell + channel]++;
                }
            }
        }
        return sums.Select((sum, i) => (byte)(sum / Math.Max(1, counts[i]))).ToArray();
    }

    internal bool Matches(int second, Fingerprint other, int otherSecond)
    {
        var limit = (int)(Tolerance[second] * Values);
        var a = Seconds[second];
        var b = other.Seconds[otherSecond];
        var total = 0;
        for (int i = 0; i < Values; i++)
        {
            total += Math.Abs(a[i] - b[i]);
            if (total > limit)
                return false;
        }
        return true;
    }
}

/// <summary>A part of a film, in seconds.</summary>
public class Cut
{
    public double Start { get; }
    public double End { get; }
    public double Length => End - Start;

    public Cut(double start, double end)
    {
        Start = start;
        End = end;
    }

    /// <summary>Where a time of the film falls once the cuts are taken out.</summary>
    public static double Map(IReadOnlyList<Cut> cuts, double time) =>
        time - cuts.Sum(c => Math.Max(0, Math.Min(time, c.End) - c.Start));

    /// <summary>The analysis without the samples inside the cuts, its times closed up.</summary>
    public static MovieAnalysis Apply(MovieAnalysis analysis, IReadOnlyList<Cut> cuts)
    {
        if (cuts == null || cuts.Count == 0)
            return analysis;
        return new MovieAnalysis
        {
            Duration = Map(cuts, analysis.Duration),
            PictureWidth = analysis.PictureWidth,
            PictureHeight = analysis.PictureHeight,
            ThumbnailWidth = analysis.ThumbnailWidth,
            ThumbnailHeight = analysis.ThumbnailHeight,
            ToneMapping = analysis.ToneMapping,
            Samples = analysis.Samples
                .Where(s => !cuts.Any(c => s.Time >= c.Start && s.Time < c.End))
                .Select(s => new AnalysisSample { Time = Map(cuts, s.Time), Column = s.Column, Slit = s.Slit, Thumbnail = s.Thumbnail, BarY = s.BarY, BarX = s.BarX })
                .ToList(),
        };
    }
}

/// <summary>
/// Finds openings and end credits: stretches that return in other episodes of a season, wherever they fall.
/// Only long, unbroken matches count, so recaps (short clips) and repeated shots are left alone.
/// Around what is found, the black lettering that closes an episode and a logo before an opening go too.
/// </summary>
public static class RepeatFinder
{
    /// <summary>Shortest and longest stretch that is taken for an opening or credits, in seconds.</summary>
    public const int Shortest = 20, Longest = 200;
    /// <summary>With only one other episode to agree, more is asked.</summary>
    private const int ShortestForTwo = 40;
    /// <summary>No single match shorter than this is used.</summary>
    private const int ShortestMatch = 15;
    private const int GapBridged = 4;
    /// <summary>More than this share of an episode is never repeated material: probably two copies.</summary>
    private const double MostOfAnEpisode = 0.35;
    private const int Neighbours = 8;
    /// <summary>Longest break inside one opening or credits that the other episodes run straight through.</summary>
    private const int LongestJoined = 10;
    /// <summary>Credits in lettering: at least so long, so much of it on plain black.</summary>
    private const int ShortestLettering = 20, BlackInLettering = 15;
    /// <summary>Most that may follow the credits, as a scene after them does.</summary>
    private const int LongestAfterCredits = 150;
    /// <summary>A lit stretch of this many seconds is a picture, not a flicker in the credits.</summary>
    private const int Pictorial = 4;
    /// <summary>A logo ends this soon after the start of the file.</summary>
    private const int LongestLogo = 15;

    private struct Match
    {
        public int Start, End, Offset;
    }

    /// <summary>What to cut from each episode; an empty list where nothing is certain.</summary>
    public static IReadOnlyList<IReadOnlyList<Cut>> Find(IReadOnlyList<Fingerprint> season, CancellationToken cancellationToken = default)
    {
        var result = new List<IReadOnlyList<Cut>>();
        for (int a = 0; a < season.Count; a++)
        {
            var episode = season[a];
            var others = Enumerable.Range(0, season.Count)
                .Where(b => b != a)
                .OrderBy(b => Math.Abs(b - a)).ThenBy(b => b)
                .Take(Neighbours)
                .ToList();
            var agreeing = new int[episode.Length];
            var matches = new List<List<Match>>();
            foreach (var b in others)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var found = new List<Match>();
                var shared = Shared(episode, season[b], found);
                matches.Add(found);
                for (int t = 0; t < shared.Length; t++)
                {
                    if (shared[t])
                        agreeing[t]++;
                }
            }

            var needed = Math.Min(2, others.Count);
            var shortest = needed < 2 ? ShortestForTwo : Shortest;
            var parts = new List<(int Start, int End)>();
            foreach (var run in Runs(t => needed > 0 && agreeing[t] >= needed, episode.Length, GapBridged))
            {
                if (parts.Count > 0 && run.Start - parts[parts.Count - 1].End <= LongestJoined
                    && matches.Count(x => RunsThrough(x, parts[parts.Count - 1], run)) >= needed)
                    parts[parts.Count - 1] = (parts[parts.Count - 1].Start, run.End);
                else
                    parts.Add(run);
            }
            parts.RemoveAll(x => x.End - x.Start < shortest || x.End - x.Start > Longest);
            if (parts.Sum(x => x.End - x.Start) > episode.Duration * MostOfAnEpisode)
                parts.Clear();
            result.Add(others.Count == 0 ? new List<Cut>() : Complete(episode, parts));
        }
        return result;
    }

    /// <summary>Whether another episode has both parts, as far apart as this one has them.</summary>
    private static bool RunsThrough(List<Match> matches, (int Start, int End) first, (int Start, int End) second)
    {
        const int Enough = 5;
        bool Covers(Match m, (int Start, int End) part) => Math.Min(m.End, part.End) - Math.Max(m.Start, part.Start) >= Enough;
        return matches.Any(x => Covers(x, first) && matches.Any(y => Covers(y, second) && Math.Abs(x.Offset - y.Offset) <= 2));
    }

    /// <summary>
    /// The shared parts, with the lettering of the ending and the logo before an opening added.
    /// A picture after the credits is never taken.
    /// </summary>
    private static List<Cut> Complete(Fingerprint episode, List<(int Start, int End)> parts)
    {
        var length = episode.Length;
        var all = new List<(int Start, int End)>(parts);
        foreach (var run in Runs(t => episode.Dark[t], length, Pictorial - 1))
        {
            var black = Enumerable.Range(run.Start, run.End - run.Start).Count(t => episode.Black[t]);
            if (run.End - run.Start >= ShortestLettering && black >= BlackInLettering
                && run.Start >= length * 3 / 4 && length - run.End <= LongestAfterCredits)
                all.Add(run);
        }

        var joined = new List<(int Start, int End)>();
        foreach (var part in all.OrderBy(x => x.Start))
        {
            if (joined.Count > 0 && part.Start - joined[joined.Count - 1].End < Pictorial)
                joined[joined.Count - 1] = (joined[joined.Count - 1].Start, Math.Max(joined[joined.Count - 1].End, part.End));
            else
                joined.Add(part);
        }

        var cuts = new List<Cut>();
        foreach (var (start, end) in joined)
        {
            var from = start;
            var to = (double)Math.Min(end, episode.Duration);
            if (from > 0 && from <= LongestLogo
                && Enumerable.Range(0, from).Count(t => episode.Dark[t]) >= from * 0.6)
                from = 0;
            // A few seconds left over at the end of the file are part of the credits.
            if (end >= length * 3 / 4 && episode.Duration - to <= LongestLogo
                && Enumerable.Range(end, Math.Max(0, length - end)).Count(t => !episode.Dark[t]) < Pictorial)
                to = episode.Duration;
            cuts.Add(new Cut(from, to));
        }
        return cuts;
    }

    /// <summary>The seconds of "a" that are part of a long stretch also found, in one piece, in "b".</summary>
    private static bool[] Shared(Fingerprint a, Fingerprint b, List<Match> stretches)
    {
        var shared = new bool[a.Length];
        var state = new sbyte[a.Length]; // 1 found, -1 not found, 0 tells nothing
        for (int offset = ShortestMatch - a.Length; offset <= b.Length - ShortestMatch; offset++)
        {
            var from = Math.Max(0, -offset);
            var to = Math.Min(a.Length, b.Length - offset);
            var found = 0;
            for (int t = from; t < to; t++)
            {
                if (a.Tolerance[t] == 0)
                {
                    state[t] = 0;
                    continue;
                }
                // Frames are not sampled at the same instants: allow a second either way.
                var other = t + offset;
                var match = a.Matches(t, b, other)
                    || other > 0 && a.Matches(t, b, other - 1)
                    || other + 1 < b.Length && a.Matches(t, b, other + 1);
                state[t] = (sbyte)(match ? 1 : -1);
                if (match)
                    found++;
            }
            if (found < ShortestMatch / 2)
                continue;

            var offsetFrom = from;
            foreach (var (start, end) in Runs(t => t >= offsetFrom && state[t] == 1, to, GapBridged))
            {
                if (end - start < ShortestMatch)
                    continue;
                int matches = 0, misses = 0, changes = 0;
                for (int t = start; t < end; t++)
                {
                    if (state[t] == 1)
                        matches++;
                    else if (state[t] == -1)
                        misses++;
                    if (t > start && state[t] == 1 && !a.Matches(t, a, t - 1))
                        changes++;
                }
                // A held shot or title card matches itself at any offset; a sequence has to move.
                if (matches >= (matches + misses) * 0.65 && matches >= (end - start) / 2 && changes >= 5)
                {
                    stretches.Add(new Match { Start = start, End = end, Offset = offset });
                    for (int t = start; t < end; t++)
                        shared[t] = true;
                }
            }
        }
        return shared;
    }

    /// <summary>Stretches where the test holds, bridging short gaps.</summary>
    private static IEnumerable<(int Start, int End)> Runs(Func<int, bool> test, int length, int gap)
    {
        int start = -1, last = -1;
        for (int t = 0; t < length; t++)
        {
            if (!test(t))
                continue;
            if (start >= 0 && t - last > gap + 1)
            {
                yield return (start, last + 1);
                start = -1;
            }
            if (start < 0)
                start = t;
            last = t;
        }
        if (start >= 0)
            yield return (start, last + 1);
    }
}
