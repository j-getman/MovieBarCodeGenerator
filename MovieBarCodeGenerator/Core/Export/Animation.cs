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

using MovieBarCodeGenerator.Core.Rendering;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MovieBarCodeGenerator.Core.Export;

/// <summary>
/// The frames of a loop, drawn one at a time. "Unfold": a bar of the strip opens into its moment, holds, and
/// folds back. "Compress": moments are squeezed one after another into the picture of the film, which builds up.
/// Both end as they began, so that they repeat without a seam, and every change is eased.
/// </summary>
public abstract class Animation : IDisposable
{
    public int Width { get; protected set; }
    public int Height { get; protected set; }
    public int Frames { get; protected set; }

    public abstract void Draw(int n, Graphics graphics);
    public virtual void Dispose() { }

    protected static double Ease(double u)
    {
        u = Math.Max(0, Math.Min(1, u));
        return u * u * (3 - 2 * u);
    }

    protected static RectangleF Between(RectangleF a, RectangleF b, double u) => new(
        (float)(a.X + (b.X - a.X) * u), (float)(a.Y + (b.Y - a.Y) * u),
        (float)(a.Width + (b.Width - a.Width) * u), (float)(a.Height + (b.Height - a.Height) * u));

    protected static RectangleF Fit(Image image, RectangleF room)
    {
        var scale = Math.Min(room.Width / image.Width, room.Height / image.Height);
        float w = image.Width * scale, h = image.Height * scale;
        return new RectangleF(room.X + (room.Width - w) / 2, room.Y + (room.Height - h) / 2, w, h);
    }

    /// <summary>Stretch a part of an image over a rectangle, without its edges bleeding in what is beside it.</summary>
    protected static void Stretch(Graphics graphics, Image image, RectangleF from, RectangleF to, double opacity = 1)
    {
        if (to.Width < 0.5f || to.Height < 0.5f || from.Width <= 0 || opacity <= 0.002)
            return;
        if (opacity >= 1)
        {
            graphics.DrawImage(image, to, from, GraphicsUnit.Pixel);
            return;
        }
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        attributes.SetColorMatrix(new ColorMatrix { Matrix33 = (float)opacity });
        var corners = new[] { new PointF(to.Left, to.Top), new PointF(to.Right, to.Top), new PointF(to.Left, to.Bottom) };
        graphics.DrawImage(image, corners, from, GraphicsUnit.Pixel, attributes);
    }

    protected static void Stretch(Graphics graphics, Image image, RectangleF to, double opacity = 1) =>
        Stretch(graphics, image, new RectangleF(0, 0, image.Width, image.Height), to, opacity);

    public static void Prepare(Graphics graphics)
    {
        graphics.InterpolationMode = InterpolationMode.Bilinear;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.CompositingQuality = CompositingQuality.HighSpeed;
    }

    /// <summary>Two pictures at a time are all that is ever needed; the one used longest ago goes first.</summary>
    protected class Pictures : IDisposable
    {
        private readonly Func<int, Bitmap> _load;
        private readonly List<(int Index, Bitmap Picture)> _held = new();

        public Pictures(Func<int, Bitmap> load) => _load = load;

        public Bitmap this[int index]
        {
            get
            {
                var at = _held.FindIndex(x => x.Index == index);
                var entry = at >= 0 ? _held[at] : (index, _load(index));
                if (at >= 0)
                {
                    _held.RemoveAt(at);
                }
                else if (_held.Count > 1)
                {
                    _held[0].Picture.Dispose();
                    _held.RemoveAt(0);
                }
                _held.Add(entry);
                return entry.Item2;
            }
        }

        public void Dispose()
        {
            _held.ForEach(x => x.Picture.Dispose());
            _held.Clear();
        }
    }
}

public class UnfoldAnimation : Animation
{
    public const double ShortestSlot = 3.5;
    private const double Open = 1.3, Close = 1.1, Rest = 0.4;

    private readonly Bitmap _strip;
    private readonly IReadOnlyList<double> _places;
    private readonly Pictures _frames;
    private readonly int _slot, _fps;

    /// <param name="strip">The whole film at the size of the video.</param>
    /// <param name="places">Where each moment is on the strip, 0 to 1.</param>
    /// <param name="frame">Loads the frame of moment i.</param>
    public UnfoldAnimation(Bitmap strip, IReadOnlyList<double> places, Func<int, Bitmap> frame, double seconds, int fps)
    {
        if (places.Count == 0)
            throw new ParameterValidationException("There is no moment to unfold.");
        (_strip, _places, _frames, _fps) = (strip, places, new Pictures(frame), fps);
        (Width, Height) = (strip.Width, strip.Height);
        _slot = (int)Math.Round(Math.Max(ShortestSlot, seconds / places.Count) * fps);
        Frames = _slot * places.Count;
    }

    public override void Draw(int n, Graphics graphics)
    {
        n %= Frames;
        var index = n / _slot;
        var t = (n % _slot) / (double)_fps;
        var length = _slot / (double)_fps;
        // The strip rests at the start of each turn and at the very end of it.
        var u = t < Rest ? 0 : t < Rest + Open ? Ease((t - Rest) / Open) : t < length - Close ? 1 : 1 - Ease((t - (length - Close)) / Close);
        var whole = new RectangleF(0, 0, Width, Height);
        if (u <= 0)
        {
            Stretch(graphics, _strip, whole);
            return;
        }

        var picture = _frames[index];
        var open = Fit(picture, new RectangleF(Width * 0.08f, 0, Width * 0.84f, Height));
        var bar = Math.Max(2, Width / 640);
        var at = (float)Math.Max(0, Math.Min(Width - bar, _places[index] * Width - bar / 2.0));
        var window = Between(new RectangleF(at, 0, bar, Height), open, u);

        graphics.Clear(Color.Black);
        // The rest of the strip makes room on either side.
        Stretch(graphics, _strip, new RectangleF(0, 0, at, Height), new RectangleF(0, 0, window.Left, Height));
        Stretch(graphics, _strip, new RectangleF(at + bar, 0, Width - at - bar, Height),
            new RectangleF(window.Right, 0, Width - window.Right, Height));
        Stretch(graphics, _strip, new RectangleF(at, 0, bar, Height), window);
        Stretch(graphics, picture, window, Math.Pow(u, 0.7));
    }

    public override void Dispose() => _frames.Dispose();
}

public class CompressAnimation : Animation
{
    private const double Appear = 0.45, Stay = 0.3, Squeeze = 0.6;
    private const double Grow = 2, Hold = 3, Fade = 1.5;

    private readonly Bitmap _film;
    private readonly int _count, _fps, _each;
    private readonly Pictures _frames;
    private readonly RectangleF _stage, _band;
    // A circle builds up by time, pixel by pixel.
    private readonly float[] _time;
    private readonly byte[] _pixels, _shown;
    private readonly Bitmap _built;
    private readonly PointF[] _wedges;

    /// <summary>A strip, building from left to right.</summary>
    public CompressAnimation(Bitmap strip, int width, int height, int count, Func<int, Bitmap> frame, double seconds, int fps)
        : this(width, height, count, frame, seconds, fps)
    {
        _film = strip;
        _stage = new RectangleF(width * 0.1f, height * 0.05f, width * 0.8f, height * 0.66f);
        _band = new RectangleF(width * 0.04f, height * 0.76f, width * 0.92f, height * 0.18f);
    }

    /// <summary>A circle, building around or outwards as its time runs.</summary>
    /// <param name="circle">The square picture of the shape.</param>
    /// <param name="timeAt">The time, 0 to 1, shown at a point of it; null outside.</param>
    public CompressAnimation(
        Bitmap circle, Func<double, double, double?> timeAt, int width, int height, int count, Func<int, Bitmap> frame, double seconds, int fps)
        : this(width, height, count, frame, seconds, fps)
    {
        _film = circle;
        var side = circle.Width;
        _stage = new RectangleF(width * 0.03f, height * 0.1f, width * 0.44f, height * 0.8f);
        _band = new RectangleF(width * 0.75f - side / 2f, (height - side) / 2f, side, side);
        _time = new float[side * side];
        var sums = new double[count * 3];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                var time = timeAt(x + 0.5, y + 0.5);
                _time[y * side + x] = (float)(time ?? -1);
                if (time == null)
                    continue;
                var i = Math.Min(count - 1, (int)(time.Value * count));
                sums[i * 3] += x;
                sums[i * 3 + 1] += y;
                sums[i * 3 + 2]++;
            }
        }
        _wedges = new PointF[count];
        for (int i = 0; i < count; i++)
        {
            var total = Math.Max(1, sums[i * 3 + 2]);
            _wedges[i] = new PointF(_band.X + (float)(sums[i * 3] / total), _band.Y + (float)(sums[i * 3 + 1] / total));
        }
        _pixels = new byte[side * side * 4];
        _shown = new byte[_pixels.Length];
        _built = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        var data = circle.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(data.Scan0, _pixels, 0, _pixels.Length);
        circle.UnlockBits(data);
    }

    private CompressAnimation(int width, int height, int count, Func<int, Bitmap> frame, double seconds, int fps)
    {
        if (count < 1)
            throw new ParameterValidationException("There is no moment to show.");
        (Width, Height, _count, _fps, _frames) = (width, height, count, fps, new Pictures(frame));
        _each = (int)Math.Round(Math.Max(Appear + Stay + Squeeze, (seconds - Grow - Hold - Fade) / count) * fps);
        Frames = _each * count + (int)Math.Round((Grow + Hold + Fade) * fps);
    }

    /// <summary>How many moments fit in a loop of this length.</summary>
    public static int CountFor(double seconds) => (int)Math.Max(4, Math.Min(96, (seconds - Grow - Hold - Fade) / 1.35));

    public override void Draw(int n, Graphics graphics)
    {
        n %= Frames;
        graphics.Clear(Color.Black);
        var index = n / _each;
        if (index < _count)
        {
            var t = (n % _each) / (double)_fps;
            var length = _each / (double)_fps;
            var u = Ease((t - (length - Squeeze)) / Squeeze);
            Built(graphics, (index + u) / _count);
            var picture = _frames[index];
            var large = Fit(picture, _stage);
            RectangleF into;
            if (_time == null)
            {
                into = new RectangleF(_band.X + _band.Width * index / _count, _band.Y, _band.Width / _count, _band.Height);
            }
            else
            {
                into = new RectangleF(_wedges[index].X - 2, _wedges[index].Y - 2, 4, 4);
            }
            // It goes into its place and becomes it.
            Stretch(graphics, picture, Between(large, into, u), Ease(t / Appear) * (1 - u * u));
            return;
        }

        var after = (n - _each * _count) / (double)_fps;
        var opacity = 1 - Ease((after - Grow - Hold) / Fade);
        if (_time == null)
        {
            // The finished strip rises to fill the screen.
            Stretch(graphics, _film, Between(_band, new RectangleF(0, 0, Width, Height), Ease(after / Grow)), opacity);
        }
        else
        {
            var middle = new RectangleF((Width - _band.Width) / 2, _band.Y, _band.Width, _band.Height);
            Stretch(graphics, _film, Between(_band, middle, Ease(after / Grow)), opacity);
        }
        // The last frame is black, like the first.
        if (n == Frames - 1)
            graphics.Clear(Color.Black);
    }

    private void Built(Graphics graphics, double done)
    {
        if (done <= 0)
            return;
        if (_time == null)
        {
            var share = (float)Math.Min(1, done);
            Stretch(graphics, _film, new RectangleF(0, 0, _film.Width * share, _film.Height),
                new RectangleF(_band.X, _band.Y, _band.Width * share, _band.Height));
            return;
        }

        for (int i = 0; i < _time.Length; i++)
        {
            var here = _time[i] >= 0 && _time[i] <= done;
            _shown[i * 4] = here ? _pixels[i * 4] : (byte)0;
            _shown[i * 4 + 1] = here ? _pixels[i * 4 + 1] : (byte)0;
            _shown[i * 4 + 2] = here ? _pixels[i * 4 + 2] : (byte)0;
            _shown[i * 4 + 3] = 255;
        }
        var data = _built.LockBits(new Rectangle(0, 0, _built.Width, _built.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(_shown, 0, data.Scan0, _shown.Length);
        _built.UnlockBits(data);
        Stretch(graphics, _built, _band);
    }

    public override void Dispose()
    {
        _frames.Dispose();
        _built?.Dispose();
    }
}
