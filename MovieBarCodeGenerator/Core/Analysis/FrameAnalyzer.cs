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

public class FrameAnalyzer
{
    private const int SqueezedWidth = MovieAnalysis.Columns;
    private const int SlitWidth = 2;
    private const int FrameWidth = SqueezedWidth + SlitWidth;
    private const int ThumbnailLongSide = 192;

    private readonly FfmpegWrapper _ffmpeg;

    public FrameAnalyzer(FfmpegWrapper ffmpeg) => _ffmpeg = ffmpeg;

    public MovieAnalysis Analyze(
        string inputPath,
        AnalysisSettings settings,
        CancellationToken cancellationToken,
        IProgress<double> progress = null,
        Action<string> log = null)
    {
        var mediaInfo = _ffmpeg.GetMediaInfo(inputPath, cancellationToken, log);
        if (mediaInfo.Width <= 0 || mediaInfo.Height <= 0)
        {
            throw new FormatException("Could not parse the video size.");
        }

        // Cut to the largest shape the film takes; smaller ones are found sample by sample below.
        var widened = false;
        var crop = settings.RemoveBlackBars
            ? new CropDetector(_ffmpeg).DetectLargest(inputPath, mediaInfo, cancellationToken, log, out widened)
            : null;

        var duration = mediaInfo.Duration.TotalSeconds;
        var count = settings.SampleCount;
        var step = duration / count;

        var analysis = new MovieAnalysis
        {
            Duration = duration,
            PictureWidth = crop?.Width ?? mediaInfo.Width,
            PictureHeight = crop?.Height ?? mediaInfo.Height,
        };
        var aspect = (double)analysis.PictureWidth / analysis.PictureHeight * mediaInfo.SampleAspectRatio;
        analysis.ThumbnailWidth = aspect >= 1 ? ThumbnailLongSide : Math.Max(2, (int)Math.Round(ThumbnailLongSide * aspect));
        analysis.ThumbnailHeight = Math.Max(2, (int)Math.Round(analysis.ThumbnailWidth / aspect));

        var args = BuildArguments(inputPath, count / duration, duration, crop, settings, mediaInfo.IsHDR);
        log?.Invoke($"FFmpeg arguments: {args}");

        byte[] previousFrame = null;
        AnalysisSample previous = null;
        var rowLines = new List<Lines>();
        var columnLines = new List<Lines>();
        foreach (var frame in _ffmpeg.ReadRawFrames(args, FrameWidth * MovieAnalysis.Rows * 3, cancellationToken))
        {
            if (analysis.Samples.Count >= count)
            {
                continue; // drain the pipe so FFmpeg can exit normally
            }

            // Repeated frames (short films, keyframes only) are reduced once.
            var repeated = previous != null && SameBytes(frame, previousFrame);
            var sample = repeated
                ? new AnalysisSample { Column = previous.Column, Slit = previous.Slit, Thumbnail = previous.Thumbnail }
                : Reduce(frame, analysis.ThumbnailWidth, analysis.ThumbnailHeight);
            previous = sample;
            if (!repeated)
            {
                previousFrame = (byte[])frame.Clone();
            }
            sample.Time = analysis.Samples.Count * step;
            analysis.Samples.Add(sample);
            if (settings.RemoveBlackBars)
            {
                rowLines.Add(repeated ? rowLines[rowLines.Count - 1] : Measure(frame, MovieAnalysis.Rows, SqueezedWidth, FrameWidth, 1));
                columnLines.Add(repeated ? columnLines[columnLines.Count - 1] : Measure(frame, SqueezedWidth, MovieAnalysis.Rows, 1, FrameWidth));
            }
            progress?.Report((double)analysis.Samples.Count / count);
        }

        if (analysis.Samples.Count == 0)
        {
            throw new InvalidDataException("FFmpeg did not return any frame.");
        }

        if (settings.RemoveBlackBars)
            ApplyShapes(analysis, rowLines, columnLines, widened);

        return analysis;
    }

    private static void ApplyShapes(MovieAnalysis analysis, List<Lines> rows, List<Lines> columns, bool widened)
    {
        var times = CutDetector.Detect(analysis);
        var shots = new List<int> { 0 };
        var next = 0;
        for (int i = 1; i < analysis.Samples.Count && next < times.Count; i++)
        {
            if (analysis.Samples[i].Time >= times[next] - 1e-9)
            {
                shots.Add(i);
                next++;
            }
        }

        var barY = Shapes.Find(rows, shots, widened);
        var barX = Shapes.Find(columns, shots, widened);
        if (barY == null && barX == null)
            return;
        for (int i = 0; i < analysis.Samples.Count; i++)
        {
            analysis.Samples[i] = Shapes.Stretch(
                analysis.Samples[i], analysis.ThumbnailWidth, analysis.ThumbnailHeight, barY?[i] ?? 0, barX?[i] ?? 0);
        }
    }

    /// <summary>The brightness of each line of a frame, whose pixels are "along" apart and lines "across" apart.</summary>
    private static Lines Measure(byte[] frame, int lines, int pixels, int across, int along)
    {
        var result = new Lines { Level = new byte[lines], Covered = new byte[lines] };
        var histogram = new int[256];
        for (int line = 0; line < lines; line++)
        {
            Array.Clear(histogram, 0, histogram.Length);
            for (int pixel = 0; pixel < pixels; pixel++)
            {
                var at = (line * across + pixel * along) * 3;
                histogram[(frame[at] * 54 + frame[at + 1] * 183 + frame[at + 2] * 19) >> 8]++;
            }
            var black = 0;
            for (int level = 0; level <= 12; level++)
                black += histogram[level];
            result.Covered[line] = (byte)((pixels - black) * 255 / pixels);
            int top = 0, below = histogram[0];
            while (top < 255 && below < pixels * 0.98)
                below += histogram[++top];
            result.Level[line] = (byte)top;
        }
        return result;
    }

    internal static string BuildArguments(string inputPath, double fps, double duration, CropRectangle crop, AnalysisSettings settings, bool isHdr)
    {
        var keyframesOnly = settings.KeyframesOnly;
        // One output frame holds the squeezed picture and, glued to its right, the centre slit.
        var cropFilter = crop == null ? "" : crop.ToFilter() + ",";
        var padding = keyframesOnly ? FfmpegWrapper.KeyframePadding(duration) + "," : "";
        var skip = keyframesOnly ? "-skip_frame nokey " : "";
        // Tone mapping comes before the split: hstack loses the colour tags zscale needs.
        // HDR pictures are narrowed first, which makes the slit slightly wider than one source pixel
        // but tone maps far fewer pixels.
        var toneMapping = isHdr ? "scale='min(iw,1024)':ih:flags=area," + ToneMapping(settings) + "," : "";
        // Relabel wrongly tagged files before anything converts them.
        var relabel = Relabel(settings);
        var graph = $"[0:V:0]{relabel}{padding}fps={fps.ToInvariantString()},{cropFilter}{toneMapping}split=2[p][s];"
            + $"[p]scale={SqueezedWidth}:{MovieAnalysis.Rows}:flags=area[p1];"
            + $"[s]crop={SlitWidth}:ih,scale={SlitWidth}:{MovieAnalysis.Rows}:flags=area[s1];"
            + "[p1][s1]hstack,format=rgb24[out]";

        return $"-nostdin -hide_banner -nostats -loglevel error {skip}-i {ProcessArguments.Quote(inputPath)}"
            + $" -filter_complex {ProcessArguments.Quote(graph)} -map [out] -f rawvideo -pix_fmt rgb24 -";
    }

    private static string Relabel(AnalysisSettings settings)
    {
        var parts = new List<string>();
        if (settings.Matrix != null)
            parts.Add("colorspace=" + (settings.Matrix == "bt601" ? "smpte170m" : settings.Matrix == "bt2020" ? "bt2020nc" : "bt709"));
        if (settings.Range != null)
            parts.Add("range=" + (settings.Range == "full" ? "pc" : "tv"));
        return parts.Count == 0 ? "" : "setparams=" + string.Join(":", parts) + ",";
    }

    private static string ToneMapping(AnalysisSettings settings)
    {
        if (settings.ToneMap == "bt2390")
        {
            // Needs an FFmpeg with libplacebo and a graphics device; it reads the peak from the file.
            return "libplacebo=tonemapping=bt.2390:colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv:format=yuv420p";
        }
        var curve = "tonemap=tonemap=" + (settings.ToneMap ?? "hable");
        if (settings.PeakNits != null)
            curve += ":peak=" + (settings.PeakNits.Value / 100.0).ToInvariantString();
        return FfmpegWrapper.HdrToSdrFilter.Replace("tonemap=tonemap=hable", curve);
    }

    private static bool SameBytes(byte[] a, byte[] b)
    {
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
                return false;
        }
        return true;
    }

    private static AnalysisSample Reduce(byte[] frame, int thumbnailWidth, int thumbnailHeight)
    {
        var column = new ushort[MovieAnalysis.Rows * 3];
        var slit = new byte[MovieAnalysis.Rows * 3];

        for (int y = 0; y < MovieAnalysis.Rows; y++)
        {
            var row = y * FrameWidth * 3;
            for (int c = 0; c < 3; c++)
            {
                float sum = 0;
                for (int x = 0; x < SqueezedWidth; x++)
                {
                    sum += ColorSpaces.ToLinear(frame[row + x * 3 + c]);
                }
                column[y * 3 + c] = (ushort)(sum / SqueezedWidth * 65535 + 0.5f);
                slit[y * 3 + c] = frame[row + SqueezedWidth * 3 + c];
            }
        }

        return new AnalysisSample
        {
            Column = column,
            Slit = slit,
            Thumbnail = Shrink(frame, thumbnailWidth, thumbnailHeight),
        };
    }

    private static byte[] Shrink(byte[] frame, int width, int height)
    {
        var result = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
        {
            int y0 = y * MovieAnalysis.Rows / height;
            int y1 = Math.Max(y0 + 1, (y + 1) * MovieAnalysis.Rows / height);
            for (int x = 0; x < width; x++)
            {
                int x0 = x * SqueezedWidth / width;
                int x1 = Math.Max(x0 + 1, (x + 1) * SqueezedWidth / width);
                for (int c = 0; c < 3; c++)
                {
                    int sum = 0;
                    for (int sy = y0; sy < y1; sy++)
                    {
                        for (int sx = x0; sx < x1; sx++)
                        {
                            sum += frame[(sy * FrameWidth + sx) * 3 + c];
                        }
                    }
                    result[(y * width + x) * 3 + c] = (byte)(sum / ((y1 - y0) * (x1 - x0)));
                }
            }
        }
        return result;
    }
}
