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
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MovieBarCodeGenerator.Core.Export;

/// <summary>4K stills for a television's photo player, and a seamless video loop of them.</summary>
public class TvSpec
{
    public int Width { get; set; } = 3840;
    public int Height { get; set; } = 2160;
    /// <summary>How long each still stays in the loop.</summary>
    public double Seconds { get; set; } = 20;
    public int Fps { get; set; } = 30;
    /// <summary>HEVC with 10 bits, which shows less banding; H.264 plays on more televisions.</summary>
    public bool Hevc { get; set; }
    public bool Black { get; set; }

    /// <summary>How far the picture drifts to each side.</summary>
    public int Drift => Math.Max(2, Width / 40) / 2 * 2;

    public const string HowToPlay =
        "USB: copy the MP4 (or the stills folder) to a FAT32 or exFAT stick, open the TV's media player and set repeat to one. "
        + "Plex: put the MP4 in a folder of an 'Other videos' library, play it and turn repeat on.";

    public void Check()
    {
        if (Fps != 24 && Fps != 30)
            throw new ParameterValidationException("The frame rate is 24 or 30.");
        if (!(Seconds >= 4 && Seconds <= 600))
            throw new ParameterValidationException("Each picture stays 4 to 600 seconds.");
    }

    public string ExportStill(PictureSource source, string folder, string name)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name + ".png");
        source.Render(Width, Height, Black).Save(path, Colour.OutputSpace.Srgb);
        return path;
    }

    public int FrameCount(int stills) => stills * (int)Math.Round(Seconds * Fps);

    /// <summary>
    /// Frame n of the loop, 16 bit RGB: each picture drifts slowly sideways and fades into the next, the last
    /// into the first. Frame <see cref="FrameCount"/> is frame 0 again.
    /// </summary>
    /// <param name="still">Picture i, <see cref="Width"/> + 2 x <see cref="Drift"/> wide.</param>
    public void Frame(int n, int stills, Func<int, Raster> still, ushort[] into)
    {
        var each = (int)Math.Round(Seconds * Fps);
        n %= stills * each;
        int index = n / each, local = n % each;
        var fade = Math.Min(2 * Fps, each / 3);
        // One gentle sweep there and back per picture: it starts and ends in the middle.
        var offset = Drift * (1 + Math.Sin(2 * Math.PI * local / each));
        Shift(still(index), offset, into, 1);
        if (stills > 1 && local >= each - fade)
        {
            var t = (local - (each - fade) + 1) / (double)(fade + 1);
            // The next picture is already where it will be when its own time starts.
            Shift(still((index + 1) % stills), Drift * (1 + Math.Sin(2 * Math.PI * (local - each) / each)), into, t * t * (3 - 2 * t));
        }
    }

    /// <summary>Blend the window starting <paramref name="offset"/> pixels in over <paramref name="into"/>.</summary>
    private void Shift(Raster still, double offset, ushort[] into, double amount)
    {
        var whole = (int)offset;
        var part = (int)((offset - whole) * 256);
        var mix = (int)(amount * 256);
        var rows = still.Width * 3;
        Parallel.For(0, Height, () => new ushort[rows], (y, state, row) =>
        {
            still.Row16(y, row);
            for (int x = 0, at = y * Width * 3; x < Width * 3; x++, at++)
            {
                var left = x + whole * 3;
                var right = Math.Min(left + 3, row.Length - 3 + x % 3);
                var value = (row[left] * (256 - part) + row[right] * part) >> 8;
                into[at] = mix >= 256 ? (ushort)value : (ushort)((into[at] * (256 - mix) + value * mix) >> 8);
            }
            return row;
        }, row => { });
    }

    public string Arguments(string output)
    {
        var codec = Hevc
            ? "-c:v libx265 -preset medium -crf 20 -tag:v hvc1"
            : "-c:v libx264 -preset medium -crf 18 -profile:v high";
        return $"-y -nostdin -loglevel error -f rawvideo -pix_fmt {(Hevc ? "rgb48le" : "rgb24")} -s {Width}x{Height} -r {Fps} -i pipe:0 "
            + $"-vf scale=out_color_matrix=bt709:out_range=tv,format={(Hevc ? "yuv420p10le" : "yuv420p")} {codec} "
            + "-colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv -movflags +faststart -f mp4 "
            + ProcessArguments.Quote(output);
    }

    /// <param name="render">Picture i at the given width and height.</param>
    public void ExportLoop(
        string ffmpeg, int stills, Func<int, int, int, Raster> render, string path,
        CancellationToken cancellationToken = default, IProgress<double> progress = null)
    {
        Check();
        if (stills < 1)
            throw new ParameterValidationException("There is nothing to make a video of.");

        // Only two pictures are ever needed at once.
        // The one used longest ago goes first.
        var cache = new List<(int Index, Raster Picture)>();
        Raster Still(int i)
        {
            var at = cache.FindIndex(x => x.Index == i);
            var entry = at >= 0 ? cache[at] : (i, render(i, Width + 2 * Drift, Height));
            if (at >= 0)
                cache.RemoveAt(at);
            else if (cache.Count > 1)
                cache.RemoveAt(0);
            cache.Add(entry);
            return entry.Item2;
        }

        WriteVideo(ffmpeg, path, FrameCount(stills), (n, frame) => Frame(n, stills, Still, frame), cancellationToken, progress);
    }

    /// <summary>Give FFmpeg the frames one by one, as 16 bit RGB; the file appears only when it is whole.</summary>
    public void WriteVideo(
        string ffmpeg, string path, int frames, Action<int, ushort[]> draw,
        CancellationToken cancellationToken = default, IProgress<double> progress = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        // FFmpeg reads "-i pipe:0"; its messages are kept for the report.
        var temporary = path + ".part";
        var errors = new StringBuilder();
        var frame = new ushort[Width * Height * 3];
        var bytes = new byte[frame.Length * (Hevc ? 2 : 1)];
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(ffmpeg, Arguments(temporary))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true,
            },
        };
        process.ErrorDataReceived += (s, e) => { if (e.Data != null) errors.AppendLine(e.Data); };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new ParameterValidationException($"FFmpeg could not be started: {ex.Message}");
        }
        try
        {
            process.BeginErrorReadLine();
            var input = process.StandardInput.BaseStream;
            for (int n = 0; n < frames; n++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                draw(n, frame);
                if (Hevc)
                {
                    Buffer.BlockCopy(frame, 0, bytes, 0, bytes.Length);
                }
                else
                {
                    for (int i = 0; i < frame.Length; i++)
                        bytes[i] = (byte)((frame[i] + 128) / 257);
                }
                input.Write(bytes, 0, bytes.Length);
                progress?.Report((n + 1.0) / frames);
            }
            input.Close();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new IOException($"FFmpeg failed: {errors.ToString().Trim()}");
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temporary, path);
        }
        catch (IOException ex) when (!ex.Message.StartsWith("FFmpeg failed"))
        {
            // The pipe breaks when FFmpeg gives up: its own words say why.
            process.WaitForExit(2000);
            throw new IOException($"FFmpeg failed: {(errors.Length > 0 ? errors.ToString().Trim() : ex.Message)}");
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception)
            {
            }
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
