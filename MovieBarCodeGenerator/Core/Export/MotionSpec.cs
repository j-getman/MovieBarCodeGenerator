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
using MovieBarCodeGenerator.Core.Rendering;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace MovieBarCodeGenerator.Core.Export;

/// <summary>An animated version of a film's picture, written as a loop for a screen or the screensaver.</summary>
public class MotionSpec
{
    public const string Unfold = "unfold", Compress = "compress";
    public const double Shortest = 10, Longest = 120;
    public const int UnfoldMoments = 6;

    public string Kind { get; set; } = Unfold;
    public double Seconds { get; set; } = 30;
    public bool FourK { get; set; }
    /// <summary>For unfold: the times of the moments, in seconds of the film. Null to have them picked.</summary>
    public IReadOnlyList<double> Moments { get; set; }

    public int Width => FourK ? 3840 : 1920;
    public int Height => FourK ? 2160 : 1080;
    public int KeyFrameSide => FourK ? 1920 : 1280;

    public void Check()
    {
        if (Kind != Unfold && Kind != Compress)
            throw new ParameterValidationException("The animation is 'unfold' or 'compress'.");
        if (!(Seconds >= Shortest && Seconds <= Longest))
            throw new ParameterValidationException($"The animation lasts {Shortest} to {Longest} seconds.");
        if (Moments != null && Moments.Count * UnfoldAnimation.ShortestSlot > Longest)
            throw new ParameterValidationException($"At most {(int)(Longest / UnfoldAnimation.ShortestSlot)} moments fit.");
    }

    /// <summary>"0:12:30, 0:47:05" as seconds; null for nothing typed.</summary>
    public static IReadOnlyList<double> ReadMoments(string text)
    {
        var result = new List<double>();
        foreach (var part in (text ?? "").Split(new[] { ',', ';', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!FilmRange.TryParseTime(part, out var seconds))
                throw new ParameterValidationException($"'{part}' is not a time such as 0:12:30.");
            result.Add(seconds);
        }
        return result.Count == 0 ? null : result;
    }

    /// <summary>The unfold moments picked for a film, for the person to edit.</summary>
    public static List<double> Suggest(MovieAnalysis analysis, FilmRange range, double seconds) =>
        Analysis.Moments.Pick(analysis, range, (int)Math.Max(2, Math.Min(UnfoldMoments, seconds / UnfoldAnimation.ShortestSlot)));

    /// <param name="source">What is on screen, with the scan as made: nothing left out of it yet.</param>
    /// <param name="trim">Leave logos and end credits out of the picture.</param>
    public Animation Prepare(PictureSource source, bool trim, KeyFrames keyFrames, CancellationToken cancellationToken = default, Action<string> log = null)
    {
        Check();
        var analysis = source.Analysis;
        var range = source.Range ?? new FilmRange(0, analysis.Duration);
        var (shownAnalysis, shownRange) = (analysis, range);
        IReadOnlyList<Cut> cuts = Array.Empty<Cut>();
        if (trim)
            shownAnalysis = CanvasTrim.Apply(analysis, ref shownRange, out cuts);
        // Only the film itself moves: no words around it.
        var picture = new PictureSource
        {
            Analysis = shownAnalysis, Range = shownRange, Shape = source.Shape, Colour = source.Colour, BarWidth = source.BarWidth,
            Detail = source.Detail, KeepShape = source.KeepShape,
        };
        double Place(double time) => (Cut.Map(cuts, time) - shownRange.Start) / shownRange.Length;

        if (Kind == Unfold)
        {
            if (picture.Shape is ICircular)
                picture.Shape = StyleCatalog.All[0];
            var times = (Moments ?? Suggest(analysis, range, Seconds)).Where(x => Place(x) >= 0 && Place(x) <= 1).OrderBy(x => x).ToList();
            if (times.Count == 0)
                throw new ParameterValidationException(Moments == null
                    ? "No frame of this film is fit to show: all are dark or blurred. Name the moments yourself."
                    : "None of the moments is inside the part of the film shown.");
            var files = keyFrames.Read(times, cancellationToken, log);
            var strip = Render(picture, Width, Height);
            return new UnfoldAnimation(strip, times.Select(Place).ToList(), i => Load(files[i]), Seconds, 30);
        }

        var count = CompressAnimation.CountFor(Seconds);
        var moments = OnePerPart(analysis, shownRange, Place, count);
        var frames = keyFrames.Read(moments, cancellationToken, log);
        if (picture.Shape is ICircular circle)
        {
            var side = (int)(Height * 0.9) / 2 * 2;
            var disc = Render(picture, side, side);
            return new CompressAnimation(disc, (x, y) => circle.TimeAt(x, y, side, side), Width, Height, count, i => Load(frames[i]), Seconds, 30);
        }
        return new CompressAnimation(Render(picture, Width, Height), Width, Height, count, i => Load(frames[i]), Seconds, 30);
    }

    /// <summary>A moment for every part of the picture: a fit one if the part has one, else its middle.</summary>
    private static List<double> OnePerPart(MovieAnalysis analysis, FilmRange shown, Func<double, double> place, int count)
    {
        var inside = analysis.Samples.Select(x => x.Time).Where(x => place(x) >= 0 && place(x) < 1).ToList();
        if (inside.Count == 0)
            throw new ParameterValidationException("The part of the film shown is empty.");
        var good = Analysis.Moments.Pick(analysis, new FilmRange(inside[0], inside[inside.Count - 1] + 1e-3), count * 4);
        return Enumerable.Range(0, count).Select(part =>
        {
            var middle = (part + 0.5) / count;
            var fit = good.Where(x => (int)(place(x) * count) == part).OrderBy(x => Math.Abs(place(x) - middle)).ToList();
            return fit.Count > 0 ? fit[0] : inside.OrderBy(x => Math.Abs(place(x) - middle)).First();
        }).ToList();
    }

    private static Bitmap Render(PictureSource picture, int width, int height) => picture.Render(width, height, true).ToBitmap();

    private static Bitmap Load(string path)
    {
        using var image = Image.FromFile(path);
        return new Bitmap(image);
    }

    /// <summary>Draw every frame and give it to FFmpeg.</summary>
    public static void Write(
        string ffmpeg, Animation animation, string path, CancellationToken cancellationToken = default, IProgress<double> progress = null)
    {
        var video = new TvSpec { Width = animation.Width, Height = animation.Height, Fps = 30 };
        using var canvas = new Bitmap(animation.Width, animation.Height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(canvas);
        Animation.Prepare(graphics);
        var row = new byte[animation.Width * 3];
        video.WriteVideo(ffmpeg, path, animation.Frames, (n, into) =>
        {
            animation.Draw(n, graphics);
            graphics.Flush();
            var data = canvas.LockBits(new Rectangle(0, 0, canvas.Width, canvas.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            for (int y = 0, at = 0; y < canvas.Height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 0; x < row.Length; x += 3, at += 3)
                    (into[at], into[at + 1], into[at + 2]) = ((ushort)(row[x + 2] * 257), (ushort)(row[x + 1] * 257), (ushort)(row[x] * 257));
            }
            canvas.UnlockBits(data);
        }, cancellationToken, progress);
    }
}
