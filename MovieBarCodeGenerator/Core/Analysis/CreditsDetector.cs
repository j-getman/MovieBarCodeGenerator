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

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>
/// Finds where the picture starts and where the end credits begin.
/// This is a heuristic: long runs of mostly black frames at both ends of the film.
/// </summary>
public static class CreditsDetector
{
    public static FilmRange Detect(MovieAnalysis analysis)
    {
        var duration = analysis.Duration;
        var samples = analysis.Samples;
        if (samples.Count < 10)
        {
            return new FilmRange(0, duration);
        }

        var dark = samples.Select(IsDark).ToList();

        var end = DarkRun(samples, dark, fromEnd: true, duration);
        if (duration - end < Math.Max(8, duration * 0.015) || duration - end > duration * 0.35)
        {
            end = duration;
        }

        double start = 0;
        var introEnd = DarkRun(samples, dark, fromEnd: false, duration);
        if (introEnd >= 3 && introEnd <= duration * 0.15)
        {
            start = samples.Where(x => x.Time > introEnd + 1e-9).Select(x => x.Time).FirstOrDefault();
        }

        return new FilmRange(start, end);
    }

    private static bool IsDark(AnalysisSample sample)
    {
        int darkPixels = 0;
        long sum = 0;
        var pixels = sample.Thumbnail.Length / 3;
        for (int i = 0; i < pixels; i++)
        {
            var grey = (sample.Thumbnail[i * 3] + sample.Thumbnail[i * 3 + 1] + sample.Thumbnail[i * 3 + 2]) / 3;
            sum += grey;
            if (grey < 36)
                darkPixels++;
        }
        return darkPixels > pixels * 0.82 && sum < pixels * 34L;
    }

    /// <summary>The time reached by the dark run from one end, forgiving lit gaps under 3 seconds.</summary>
    private static double DarkRun(IList<AnalysisSample> samples, IList<bool> dark, bool fromEnd, double duration)
    {
        var edge = fromEnd ? duration : 0;
        var reach = edge;
        double? litSince = null;
        for (int n = 0; n < samples.Count; n++)
        {
            var i = fromEnd ? samples.Count - 1 - n : n;
            var time = samples[i].Time;
            if (dark[i])
            {
                reach = time;
                litSince = null;
                continue;
            }

            litSince ??= time;
            if (Math.Abs(time - litSince.Value) > 3 || Math.Abs(reach - edge) < 1e-9)
                break;
        }
        return reach;
    }
}
