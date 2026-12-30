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

using MovieBarCodeGenerator.Core.Analysis;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace MovieBarCodeGenerator.Core.Export;

/// <summary>
/// Real frames of a film at a modest size, read with the same cut and tone mapping as its scan and kept in
/// the cache. The film is only read.
/// </summary>
public class KeyFrames
{
    private readonly FfmpegWrapper _ffmpeg;
    private readonly string _input;
    private readonly AnalysisSettings _settings;
    private readonly MovieAnalysis _analysis;
    private readonly string _folder;
    private readonly int _longSide;
    private string _filter;
    private int _width, _height;

    public KeyFrames(FfmpegWrapper ffmpeg, AnalysisCache cache, string inputPath, AnalysisSettings settings, MovieAnalysis analysis, int longSide)
    {
        (_ffmpeg, _input, _settings, _analysis, _longSide) = (ffmpeg, inputPath, settings, analysis, longSide);
        cache ??= new AnalysisCache(null);
        var key = Path.GetFileNameWithoutExtension(cache.GetCachePath(inputPath, settings))
            ?? throw new ParameterValidationException("The film could not be found.");
        _folder = Path.Combine(cache.Directory, "keyframes", key + "-" + longSide);
    }

    /// <returns>The image files of the frames at these times, in the same order.</returns>
    public List<string> Read(IReadOnlyList<double> times, CancellationToken cancellationToken = default, Action<string> log = null)
    {
        System.IO.Directory.CreateDirectory(_folder);
        var paths = new List<string>();
        foreach (var time in times)
        {
            var path = Path.Combine(_folder, ((long)Math.Round(time * 1000)).ToString(CultureInfo.InvariantCulture) + ".jpg");
            if (!File.Exists(path))
            {
                log?.Invoke($"Reading the frame at {TimeSpan.FromSeconds(time):h\\:mm\\:ss}...");
                Extract(time, path, cancellationToken);
            }
            paths.Add(path);
        }
        return paths;
    }

    private void Prepare(CancellationToken cancellationToken)
    {
        if (_filter != null)
            return;
        var info = _ffmpeg.GetMediaInfo(_input, cancellationToken);
        var crop = _settings.RemoveBlackBars
            ? new CropDetector(_ffmpeg).DetectLargest(_input, info, cancellationToken, null, out _)
            : null;
        int width = crop?.Width ?? info.Width, height = crop?.Height ?? info.Height;
        if (width <= 0 || height <= 0)
            throw new FormatException("Could not parse the video size.");
        var aspect = (double)width / height * info.SampleAspectRatio;
        _width = (aspect >= 1 ? _longSide : (int)Math.Round(_longSide * aspect)) / 2 * 2;
        _height = (int)Math.Round(_width / aspect) / 2 * 2;
        var tone = ToneMapChain.Choose(info, _settings, () => _ffmpeg.ReadHdrPeak(_input, cancellationToken));
        var parts = new List<string>();
        if (_settings.Matrix != null || _settings.Range != null)
            parts.Add(FrameAnalyzer.Relabel(_settings).TrimEnd(','));
        if (crop != null)
            parts.Add(crop.ToFilter());
        parts.Add($"scale={_width}:{_height}:flags=area");
        if (tone?.Filter != null)
            parts.Add(tone.Filter);
        parts.Add("format=rgb24");
        _filter = string.Join(",", parts);
    }

    private void Extract(double time, string path, CancellationToken cancellationToken)
    {
        Prepare(cancellationToken);
        var args = $"-nostdin -hide_banner -loglevel error -ss {time.ToInvariantString()} -i {ProcessArguments.Quote(_input)}"
            + $" -map 0:V:0 -frames:v 1 -vf {ProcessArguments.Quote(_filter)} -f rawvideo -pix_fmt rgb24 -";
        byte[] frame = null;
        foreach (var bytes in _ffmpeg.ReadRawFrames(args, _width * _height * 3, cancellationToken))
        {
            frame = (byte[])bytes.Clone();
            break;
        }
        if (frame == null)
            throw new InvalidDataException("FFmpeg did not return the frame.");

        // A film that changes shape: this moment may have bars of its own.
        var sample = _analysis.Samples.OrderBy(x => Math.Abs(x.Time - time)).First();
        var x0 = sample.BarX * _width / MovieAnalysis.Columns;
        var y0 = sample.BarY * _height / MovieAnalysis.Rows;
        using var whole = ToBitmap(frame, _width, _height);
        using var cut = whole.Clone(new Rectangle(x0, y0, _width - 2 * x0, _height - 2 * y0), PixelFormat.Format24bppRgb);
        var temporary = path + ".tmp";
        cut.Save(temporary, ImageFormat.Jpeg);
        File.Delete(path);
        File.Move(temporary, path);
    }

    private static Bitmap ToBitmap(byte[] rgb, int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        var row = new byte[width * 3];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var at = (y * width + x) * 3;
                (row[x * 3], row[x * 3 + 1], row[x * 3 + 2]) = (rgb[at + 2], rgb[at + 1], rgb[at]);
            }
            Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
        }
        bitmap.UnlockBits(data);
        return bitmap;
    }
}
