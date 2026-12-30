//Copyright 2011-2021 Melvyn Laily
//https://zerowidthjoiner.net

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
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace MovieBarCodeGenerator.Core;

public class FfmpegWrapper
{
    public string FfmpegExecutablePath { get; }

    // Note: tone mapping algorithms have been tested (*cough* *cough* on the Interstellar movie only =°)
    // and compared to the SDR reference barcode, hable seems to give the closest result.
    // Warning: this is very slow!
    // https://web.archive.org/web/20190722004804/https://stevens.li/guides/video/converting-hdr-to-sdr-with-ffmpeg/
    internal const string HdrToSdrFilter = "zscale=transfer=linear:npl=100,format=gbrpf32le,zscale=primaries=bt709,tonemap=tonemap=hable,zscale=transfer=bt709:matrix=bt709:range=tv,format=yuv420p";

    /// <summary>Priority of the FFmpeg processes; null leaves it alone.</summary>
    public ProcessPriorityClass? Priority { get; set; }

    /// <summary>
    /// Give up when FFmpeg is silent for this long, as on a network share that stopped answering.
    /// Null (the default) waits for ever.
    /// </summary>
    public TimeSpan? StallTimeout { get; set; }

    public FfmpegWrapper(string ffmpegExecutablePath)
    {
        FfmpegExecutablePath = ffmpegExecutablePath;
    }

    private Process StartFfmpegInstance(string args, bool redirectError = false)
    {
        try
        {
            var process = Process.Start(new ProcessStartInfo
            {
                FileName = FfmpegExecutablePath,
                Arguments = args,
                // Warning: if a standard stread is redirected but is not read,
                // its buffer might fill up and block the whole process.
                // Only redirect a standard stream if you read it!
                RedirectStandardOutput = true,
                RedirectStandardError = redirectError,
                StandardErrorEncoding = redirectError ? Encoding.UTF8 : null, // Setting encoding crashes if not redirected. Default is null.
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (Priority != null)
            {
                try
                {
                    process.PriorityClass = Priority.Value;
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)
                {
                    // It may have finished already. The priority is only a courtesy.
                }
            }
            return process;
        }
        catch (Exception ex)
        {
            throw new Exception("Error while starting FFmpeg", ex);
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill();
        }
        catch
        {
            // The call may fail if the process already exited, and we don't want to crash for that...
        }
    }

    private IOException StallError() => new(
        $"FFmpeg returned nothing for {StallTimeout.Value.TotalMinutes:0.#} minutes: is the drive or network share still answering?");

    /// <summary>
    /// Run FFmpeg and return its standard output cut into frames of <paramref name="frameSize"/> bytes.
    /// The same buffer is returned every time.
    /// </summary>
    public IEnumerable<byte[]> ReadRawFrames(string args, int frameSize, CancellationToken cancellationToken)
    {
        var process = StartFfmpegInstance(args, redirectError: true);
        var lastErrors = new Queue<string>();
        process.ErrorDataReceived += (s, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data))
                return;
            lock (lastErrors)
            {
                lastErrors.Enqueue(e.Data);
                if (lastErrors.Count > 10)
                    lastErrors.Dequeue();
            }
        };
        process.BeginErrorReadLine();

        try
        {
            using var registration = cancellationToken.Register(() => TryKill(process));
            var stalled = false;
            using var watchdog = new System.Threading.Timer(_ => { stalled = true; TryKill(process); });
            void Watch(bool on) => watchdog.Change(on && StallTimeout != null ? StallTimeout.Value : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            var output = process.StandardOutput.BaseStream;
            var frame = new byte[frameSize];
            while (true)
            {
                var filled = 0;
                int read;
                Watch(true);
                while (filled < frameSize && (read = output.Read(frame, filled, frameSize - filled)) > 0)
                {
                    filled += read;
                    Watch(true);
                }
                Watch(false); // the time the caller takes does not count
                cancellationToken.ThrowIfCancellationRequested();
                if (stalled)
                    throw StallError();
                if (filled < frameSize)
                    break;
                yield return frame;
            }

            process.WaitForExit();
            cancellationToken.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                lock (lastErrors)
                {
                    throw new Exception("FFmpeg failed: " + string.Join(Environment.NewLine, lastErrors));
                }
            }
        }
        finally
        {
            // Also reached when the caller stops reading early.
            TryKill(process);
            process.Dispose();
        }
    }

    /// <summary>
    /// The last keyframe can be far from the end of the film: repeat it, so that the fps filter
    /// still returns enough images.
    /// </summary>
    internal static string KeyframePadding(double length) => $"tpad=stop_mode=clone:stop_duration={length.ToInvariantString()}";

    /// <summary>Whether this FFmpeg was built with a filter.</summary>
    public bool HasFilter(string name)
    {
        try
        {
            using var process = StartFfmpegInstance("-hide_banner -filters");
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(10000);
            return output.Contains(" " + name + " ");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException || ex is IOException)
        {
            return false;
        }
    }

    public MediaInfo GetMediaInfo(string inputPath, CancellationToken cancellationToken, Action<string> log = null)
    {
        log?.Invoke("Getting input duration from FFmpeg...");

        var args = $"-i {ProcessArguments.Quote(inputPath)}";

        var process = StartFfmpegInstance(args, redirectError: true);

        using (cancellationToken.Register(() => TryKill(process)))
        {
            var stalled = false;
            using var watchdog = StallTimeout == null ? null
                : new System.Threading.Timer(_ => { stalled = true; TryKill(process); }, null, StallTimeout.Value, Timeout.InfiniteTimeSpan);
            var output = process.StandardError.ReadToEnd();
            if (stalled)
                throw StallError();

            foreach (var item in output.Split(new[] { '\n' }))
            {
                // mimic the behaviour of ErrorDataReceived and BeginErrorReadLine:
                log?.Invoke(item);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var result = new MediaInfo();

            {
                var match = Regex.Match(output, @"Duration: (.*?),");
                if (match.Success && TryParseHourBasedTimeSpan(match.Groups[1].Value, out var parsedDuration))
                {
                    TryParseHourBasedTimeSpan("30:22:07.51", out var result2);
                    result.Duration = parsedDuration;
                }
                else
                {
                    var reason = output.Split('\n').Select(x => x.Trim()).LastOrDefault(x => x.Length > 0 && !x.StartsWith("At least one output"));
                    throw new FormatException($"Could not parse media duration. FFmpeg says: {reason}");
                }
            }
            {
                // The first real video stream (cover pictures are streams too).
                var line = output.Split('\n').FirstOrDefault(x => x.Contains("Video: ") && !x.Contains("(attached pic)"));
                var size = line == null ? Match.Empty : Regex.Match(line, @", (\d{2,})x(\d{2,})[ ,\[]");
                if (line != null && !size.Success)
                {
                    size = Regex.Match(line, @", (\d+)x(\d+)(?:[ ,\[]|\s*$)");
                }
                if (size.Success)
                {
                    result.Width = int.Parse(size.Groups[1].Value);
                    result.Height = int.Parse(size.Groups[2].Value);
                    var sar = Regex.Match(line, @"SAR (\d+):(\d+)");
                    if (sar.Success && int.Parse(sar.Groups[1].Value) > 0 && int.Parse(sar.Groups[2].Value) > 0)
                    {
                        result.SampleAspectRatio = double.Parse(sar.Groups[1].Value) / double.Parse(sar.Groups[2].Value);
                    }

                    // FFmpeg rotates the picture by itself, so report the size as displayed.
                    var rotation = Regex.Match(output, @"rotation of (-?\d+)(?:\.\d+)? degrees|rotate\s*:\s*(\d+)");
                    if (rotation.Success)
                    {
                        var degrees = int.Parse(rotation.Groups[1].Success ? rotation.Groups[1].Value : rotation.Groups[2].Value);
                        if (Math.Abs(degrees) % 180 == 90)
                        {
                            (result.Width, result.Height) = (result.Height, result.Width);
                            result.SampleAspectRatio = 1 / result.SampleAspectRatio;
                        }
                    }
                }
            }

            {
                // bt2020 seems to be the color primary used by all HDR formats...
                // (We used to just detect 10bits videos here, but it's not enough. A video can be 10bits and still be bt709 and thus SDR)
                // TODO: maybe add bt2100 if/when ffmpeg supports it?
                var match = Regex.Match(output, @"Video: .*?bt2020");
                // The PQ and HLG transfer functions are HDR whatever the primaries are (P3 for instance).
                var line = output.Split('\n').FirstOrDefault(x => x.Contains("Video: ") && !x.Contains("(attached pic)")) ?? "";
                var transfer = Regex.Match(line, @"\b(smpte2084|arib-std-b67)\b");
                result.IsHDR = match.Success || transfer.Success;
                result.HdrTransfer = transfer.Success ? transfer.Value : null;
                result.Tags = Analysis.ColorTags.Parse(line);
                var dolby = Regex.Match(output, @"DOVI configuration record:[^\n]*?profile: (\d+)");
                if (dolby.Success)
                    result.DolbyVisionProfile = int.Parse(dolby.Groups[1].Value);
            }

            return result;
        }
    }

    /// <summary>
    /// The peak brightness an HDR10 file states, from the data of its first frame: MaxCLL, else the mastering
    /// display's peak. Null if it says neither, or something no film has.
    /// </summary>
    public (int Nits, string Source)? ReadHdrPeak(string inputPath, CancellationToken cancellationToken)
    {
        var args = $"-nostdin -hide_banner -nostats -i {ProcessArguments.Quote(inputPath)} -map 0:V:0 -frames:v 1 -vf showinfo -f null -";
        var process = StartFfmpegInstance(args, redirectError: true);
        using (cancellationToken.Register(() => TryKill(process)))
        {
            var stalled = false;
            using var watchdog = StallTimeout == null ? null
                : new System.Threading.Timer(_ => { stalled = true; TryKill(process); }, null, StallTimeout.Value, Timeout.InfiniteTimeSpan);
            // Nothing comes on standard output with "-f null".
            var output = process.StandardError.ReadToEnd();
            if (stalled)
                throw StallError();
            cancellationToken.ThrowIfCancellationRequested();
            return ParseHdrPeak(output);
        }
    }

    public static (int Nits, string Source)? ParseHdrPeak(string output)
    {
        (int, string)? Stated(string pattern, string source)
        {
            var match = Regex.Match(output ?? "", pattern);
            return match.Success
                && double.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var nits)
                && nits >= Analysis.AnalysisSettings.LowestPeak && nits < Analysis.AnalysisSettings.HighestPeak
                    ? ((int)Math.Round(nits), source)
                    : ((int, string)?)null;
        }
        return Stated(@"MaxCLL=(\d+)", "MaxCLL") ?? Stated(@"max_luminance=([\d.]+)", "mastering display");
    }

    /// <summary>
    /// <see cref="TimeSpan.Parse(string)"/> throws on values with too many hours like `30:22:07.51`,
    /// so we need to do it ourselves...
    /// </summary>
    private bool TryParseHourBasedTimeSpan(string value, out TimeSpan result)
    {
        var match = Regex.Match(value, @"(?<hours>\d+):(?<minutes>\d+):(?<seconds>\d+)\.(?<centiseconds>\d+)");
        if (match.Success
            && int.TryParse(match.Groups["hours"].Value, out var hours)
            && int.TryParse(match.Groups["minutes"].Value, out var minutes)
            && int.TryParse(match.Groups["seconds"].Value, out var seconds)
            && int.TryParse(match.Groups["centiseconds"].Value, out var centiseconds))
        {
            result = new TimeSpan(days: 0, hours: hours, minutes: minutes, seconds: seconds, milliseconds: centiseconds * 10);
            return true;
        }

        result = default;
        return false;
    }

    public IEnumerable<BitmapStream> GetImagesFromMedia(string inputPath, int frameCount, CancellationToken cancellationToken, Action<string> log = null, bool autoToneMapHDR = true, bool removeBlackBars = false, FilmRange range = null, bool keyframesOnly = false)
    {
        var mediaInfo = GetMediaInfo(inputPath, cancellationToken, log);

        log?.Invoke("Reading images from FFmpeg...");

        var fps = frameCount / (range?.Length ?? mediaInfo.Duration.TotalSeconds);
        var fpsFilter = $"fps={fps.ToInvariantString()}";


        var length = range?.Length ?? mediaInfo.Duration.TotalSeconds;
        var vfilters = new List<string> { fpsFilter };
        if (keyframesOnly)
        {
            vfilters.Insert(0, KeyframePadding(length));
        }

        if (removeBlackBars)
        {
            var crop = new CropDetector(this).Detect(inputPath, mediaInfo, cancellationToken, log);
            if (crop != null)
            {
                vfilters.Add(crop.ToFilter());
            }
        }

        if (mediaInfo.DolbyVisionProfile == 5)
            log?.Invoke("Warning: " + Analysis.MovieAnalysis.DolbyWarning);

        if (mediaInfo.IsHDR && autoToneMapHDR)
        {
            log?.Invoke("HDR video detected. Adding tone mapping filter.");
            vfilters.Add(HdrToSdrFilter);
        }

        // Output a raw stream of bitmap images taken at the specified frequency
        var seek = range == null ? "" : $"-ss {range.Start.ToInvariantString()} -t {range.Length.ToInvariantString()} ";
        var skip = keyframesOnly ? "-skip_frame nokey " : "";
        // The padding filter never ends by itself, so ask for the exact number of images.
        var limit = keyframesOnly ? $"-frames:v {frameCount} " : "";
        var args = $"{skip}{seek}-i {ProcessArguments.Quote(inputPath)} -vf \"{string.Join(",", vfilters)}\" {limit}-c:v bmp -f rawvideo -an -";

        log?.Invoke($"FFmpeg arguments: {args}");

        var process = StartFfmpegInstance(args, redirectError: log != null);

        if (log != null)
        {
            process.ErrorDataReceived += (s, e) => log(e.Data);
            process.BeginErrorReadLine();
        }

        IEnumerable<BitmapStream> GetLazyStream()
        {
            using (cancellationToken.Register(() => TryKill(process)))
            using (var reader = new BinaryReader(process.StandardOutput.BaseStream))
            {
                while (BitmapStream.TryCreate(reader, out var bitmapStream, cancellationToken))
                {
                    yield return bitmapStream;
                }
            }
        }

        return GetLazyStream();
    }
}

public class MediaInfo
{
    public TimeSpan Duration { get; internal set; }
    public bool IsHDR { get; internal set; }
    /// <summary>smpte2084 (PQ), arib-std-b67 (HLG) or null.</summary>
    public string HdrTransfer { get; internal set; }
    /// <summary>Profile of the Dolby Vision data, 0 if there is none.</summary>
    public int DolbyVisionProfile { get; internal set; }
    /// <summary>Matrix, primaries, transfer, range and bit depth as the file says them.</summary>
    public Analysis.ColorTags Tags { get; internal set; } = new();
    /// <summary>Picture size as displayed (after rotation). 0 if unknown.</summary>
    public int Width { get; internal set; }
    public int Height { get; internal set; }
    public double SampleAspectRatio { get; internal set; } = 1;
}
