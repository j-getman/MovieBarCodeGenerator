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

public class CropRectangle
{
    public int Width { get; }
    public int Height { get; }
    public int X { get; }
    public int Y { get; }

    public CropRectangle(int width, int height, int x, int y)
    {
        Width = width;
        Height = height;
        X = x;
        Y = y;
    }

    public string ToFilter() => $"crop={Width}:{Height}:{X}:{Y}";
}

/// <summary>
/// Finds letterbox and pillarbox bars by looking at frames spread through the film.
/// </summary>
public class CropDetector
{
    private const int FrameCount = 24;
    private const int TooDarkToJudge = 45;
    private const int BlackLevel = 12; // bars are flat and near zero; dim scenery is not

    private readonly FfmpegWrapper _ffmpeg;

    public CropDetector(FfmpegWrapper ffmpeg) => _ffmpeg = ffmpeg;

    /// <returns>Null if there is nothing to remove.</returns>
    public CropRectangle Detect(string inputPath, MediaInfo mediaInfo, CancellationToken cancellationToken, Action<string> log = null)
    {
        int width = mediaInfo.Width, height = mediaInfo.Height;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        log?.Invoke("Looking for black bars...");
        var rows = new List<byte[]>();
        var columns = new List<byte[]>();
        for (int i = 0; i < FrameCount; i++)
        {
            var time = mediaInfo.Duration.TotalSeconds * (0.04 + 0.9 * i / (FrameCount - 1));
            var args = $"-nostdin -hide_banner -loglevel error -ss {time.ToInvariantString()} -i {ProcessArguments.Quote(inputPath)}"
                + " -map 0:V:0 -frames:v 1 -vf format=gray -f rawvideo -pix_fmt gray -";
            foreach (var frame in _ffmpeg.ReadRawFrames(args, width * height, cancellationToken))
            {
                Measure(frame, width, height, rows, columns);
                break;
            }
        }

        if (rows.Count < 3)
        {
            return null;
        }

        FindPicture(rows, height, out var y, out var pictureHeight);
        FindPicture(columns, width, out var x, out var pictureWidth);
        if (pictureWidth == width && pictureHeight == height)
        {
            return null;
        }

        log?.Invoke($"Black bars found: keeping {pictureWidth}x{pictureHeight} of {width}x{height}.");
        return new CropRectangle(pictureWidth, pictureHeight, x, y);
    }

    /// <summary>For each row and column, the brightness that 98% of its pixels do not exceed.</summary>
    private static void Measure(byte[] frame, int width, int height, List<byte[]> rows, List<byte[]> columns)
    {
        var histogram = new int[256];
        for (int i = 0; i < frame.Length; i++)
        {
            histogram[frame[i]]++;
        }
        if (Percentile(histogram, frame.Length, 0.99) < TooDarkToJudge)
        {
            return;
        }

        var row = new byte[height];
        for (int y = 0; y < height; y++)
        {
            Array.Clear(histogram, 0, histogram.Length);
            for (int x = 0; x < width; x++)
            {
                histogram[frame[y * width + x]]++;
            }
            row[y] = Percentile(histogram, width, 0.98);
        }

        var column = new byte[width];
        for (int x = 0; x < width; x++)
        {
            Array.Clear(histogram, 0, histogram.Length);
            for (int y = 0; y < height; y++)
            {
                histogram[frame[y * width + x]]++;
            }
            column[x] = Percentile(histogram, height, 0.98);
        }

        rows.Add(row);
        columns.Add(column);
    }

    private static byte Percentile(int[] histogram, int count, double fraction)
    {
        var target = (long)Math.Ceiling(count * fraction);
        long sum = 0;
        for (int i = 0; i < 256; i++)
        {
            sum += histogram[i];
            if (sum >= target)
                return (byte)i;
        }
        return 255;
    }

    private static void FindPicture(List<byte[]> profiles, int length, out int start, out int size)
    {
        // The 80th percentile over the frames: an occasional subtitle in a bar does not count.
        var values = new byte[profiles.Count];
        bool Lit(int position)
        {
            for (int i = 0; i < profiles.Count; i++)
            {
                values[i] = profiles[i][position];
            }
            Array.Sort(values);
            return values[(int)(0.8 * (values.Length - 1))] > BlackLevel;
        }

        start = 0;
        size = length;
        int first = 0, last = length - 1;
        while (first < length && !Lit(first))
            first++;
        while (last > first && !Lit(last))
            last--;
        if (first >= length || last - first + 1 < length * 0.4)
            return;

        // Mattes are centred: a lopsided "bar" is just a dark edge of the picture.
        var bar = Math.Min(first, length - 1 - last);
        if (bar < Math.Max(3, length * 0.008))
            return;
        bar += bar & 1;
        start = bar;
        size = length - 2 * bar;
    }
}
