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
using System.Globalization;

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>
/// What to leave off a strip for the wall: logos and black before the film, and its end credits.
/// A lit scene during or after the credits stays. It reads the picture only and can be wrong,
/// so what it cuts is always listed and can be switched off.
/// </summary>
public static class CanvasTrim
{
    /// <summary>The end credits last at least this long, and so does a later stretch of them.</summary>
    public const double ShortestCredits = 20, ShortestLaterCredits = 12;

    public static IReadOnlyList<Cut> Detect(MovieAnalysis analysis)
    {
        var cuts = new List<Cut>();
        var samples = analysis.Samples;
        var duration = analysis.Duration;
        if (samples.Count < 10 || duration <= 0)
            return cuts;
        var interval = duration / samples.Count;
        var runs = BlackRuns(samples, duration, Math.Max(4, interval * 1.5));

        // Logos and black at the start: the first dark stretch and any that follow closely.
        double intro = 0;
        var introLimit = Math.Min(120, duration * 0.08);
        foreach (var run in runs)
        {
            if (run.Start > intro + Math.Max(6, interval * 1.5) || run.End > introLimit)
                break;
            intro = run.End;
        }
        if (intro >= 3)
            cuts.Add(new Cut(0, intro));

        // The first long stretch of white on black late in the film starts the credits.
        var first = runs.FindIndex(x => x.Length >= ShortestCredits && x.Start >= duration * 0.65 && x.Start > intro);
        if (first >= 0)
        {
            for (int i = first; i < runs.Count; i++)
            {
                var run = runs[i];
                if (i == first || run.Length >= ShortestLaterCredits || run.End >= duration - interval)
                    cuts.Add(run);
            }
        }

        // Never more than a film's credits could be.
        if (cuts.Sum(x => x.Length) > duration * 0.4)
            cuts.RemoveAll(x => x.Start > intro);
        return cuts;
    }

    /// <summary>
    /// The film without what <see cref="Detect"/> finds, and <paramref name="range"/> moved along with it.
    /// </summary>
    public static MovieAnalysis Apply(MovieAnalysis analysis, ref FilmRange range, out IReadOnlyList<Cut> cuts)
    {
        cuts = Detect(analysis);
        var start = Cut.Map(cuts, range.Start);
        var end = Cut.Map(cuts, range.End);
        // Never leave nothing.
        if (end - start <= 1)
        {
            cuts = Array.Empty<Cut>();
            return analysis;
        }
        range = new FilmRange(start, end);
        return Cut.Apply(analysis, cuts);
    }

    /// <summary>Stretches of black ground, bridging lit gaps up to <paramref name="gap"/> seconds.</summary>
    private static List<Cut> BlackRuns(IList<AnalysisSample> samples, double duration, double gap)
    {
        var runs = new List<Cut>();
        double? start = null;
        double end = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            if (!IsBlackGround(samples[i].Thumbnail))
                continue;
            var time = samples[i].Time;
            var next = i + 1 < samples.Count ? samples[i + 1].Time : duration;
            if (start != null && time - end > gap)
            {
                runs.Add(new Cut(start.Value, end));
                start = null;
            }
            start ??= i == 0 ? 0 : time;
            end = next;
        }
        if (start != null)
            runs.Add(new Cut(start.Value, duration - end < gap ? duration : end));
        return runs;
    }

    /// <summary>Half the picture is all but black and three quarters are dark: black, or lettering on black.</summary>
    private static bool IsBlackGround(byte[] thumbnail)
    {
        int count = thumbnail.Length / 3, black = 0, dark = 0;
        for (int i = 0; i < count; i++)
        {
            var grey = (thumbnail[i * 3] + thumbnail[i * 3 + 1] + thumbnail[i * 3 + 2]) / 3;
            if (grey < 8)
                black++;
            if (grey < 24)
                dark++;
        }
        return black * 2 >= count && dark * 4 >= count * 3;
    }

    /// <summary>"0:00-0:12, 1:52:03-2:05:00", or "nothing".</summary>
    public static string Describe(IReadOnlyList<Cut> cuts)
    {
        static string Time(double seconds)
        {
            var time = TimeSpan.FromSeconds(Math.Floor(seconds));
            return time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
        }
        return cuts.Count == 0 ? "nothing" : string.Join(", ", cuts.Select(x => $"{Time(x.Start)}-{Time(x.End)}"));
    }
}
