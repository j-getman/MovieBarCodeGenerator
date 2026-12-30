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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace MovieBarCodeScreensaver;

/// <summary>The pictures of the chosen folder on one monitor, or in the little preview of the Windows dialog.</summary>
public class SaverForm : Form
{
    private readonly SaverSettings _settings;
    private readonly List<string> _files;
    private readonly IntPtr _parent;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Timer _timer = new() { Interval = 33 };
    private Bitmap _current, _next;
    private int _index;
    private double _since;
    private Point? _mouse;
    // A loop plays in a window of its own, which takes no input: a key or the mouse still ends the screensaver.
    private readonly Panel _video = new() { Visible = false, Enabled = false, BackColor = Color.Black };
    private string _playing;
    private double _videoTime, _fadeFrom = -10;

    /// <param name="screen">The monitor to cover; ignored for a preview.</param>
    /// <param name="start">Which picture to begin with, so that monitors differ.</param>
    public SaverForm(SaverSettings settings, List<string> files, Rectangle screen, int start, IntPtr parent)
    {
        (_settings, _files, _parent, _index) = (settings, files, parent, start);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        BackColor = Color.Black;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        if (parent == IntPtr.Zero)
        {
            Bounds = screen;
            TopMost = true;
        }
        KeyDown += (s, e) => Quit();
        MouseDown += (s, e) => Quit();
        MouseMove += (s, e) =>
        {
            _mouse ??= e.Location;
            if (Math.Abs(e.X - _mouse.Value.X) + Math.Abs(e.Y - _mouse.Value.Y) > 8)
                Quit();
        };
        _timer.Tick += (s, e) => Step();
        Controls.Add(_video);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_parent != IntPtr.Zero)
        {
            // Live inside the little monitor of the screensaver dialog.
            const int Style = -16, Child = 0x40000000;
            SetParent(Handle, _parent);
            SetWindowLong(Handle, Style, GetWindowLong(Handle, Style) | Child);
            GetClientRect(_parent, out var area);
            Bounds = new Rectangle(0, 0, area.Right, area.Bottom);
        }
        else
        {
            Cursor.Hide();
        }
        _current = Next();
        _next = Next();
        Start();
        _timer.Start();
    }

    private void Quit()
    {
        if (_parent == IntPtr.Zero)
            Application.Exit();
    }

    private void Step()
    {
        if (_parent != IntPtr.Zero && !IsWindow(_parent))
        {
            Application.Exit();
            return;
        }
        var each = _playing == null ? _settings.Seconds : _videoTime;
        if (_clock.Elapsed.TotalSeconds - _since >= each)
        {
            _since += each;
            if (_playing != null)
            {
                Stop();
                _fadeFrom = _clock.Elapsed.TotalSeconds;
            }
            _current?.Dispose();
            _current = _next;
            _next = Next();
            Start();
        }
        if (_playing == null)
            Invalidate();
    }

    private static bool IsVideo(Bitmap item) => item?.Tag is string path && SaverMath.IsVideo(path);

    /// <summary>If the current item is a loop, play it; one that cannot be played is passed over.</summary>
    private void Start()
    {
        for (int tries = 0; IsVideo(_current) && tries <= _files.Count; tries++)
        {
            if (Play((string)_current.Tag))
                return;
            _current.Dispose();
            _current = _next;
            _next = Next();
        }
        if (IsVideo(_current))
        {
            _current.Dispose();
            _current = null;
        }
    }

    private bool Play(string path)
    {
        // Windows names cannot hold a quote; anything that does is not opened.
        if (path.IndexOf('"') >= 0)
            return false;
        var name = "loop" + Handle.ToInt64();
        if (Send($"open \"{path}\" type mpegvideo alias {name} parent {_video.Handle.ToInt64()} style child") != 0)
            return false;
        _playing = name;
        var reply = new StringBuilder(128);
        var size = ClientSize;
        if (Send($"where {name} source", reply) == 0)
        {
            var parts = reply.ToString().Split(' ');
            if (parts.Length == 4 && int.TryParse(parts[2], out var width) && int.TryParse(parts[3], out var height) && width > 0 && height > 0)
                size = new Size(width, height);
        }
        _video.Bounds = SaverMath.FitVideo(ClientSize, size);
        double length = 0;
        if (Send($"set {name} time format milliseconds") == 0 && Send($"status {name} length", reply) == 0)
            double.TryParse(reply.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out length);
        if (length <= 0 || Send($"put {name} window at 0 0 {_video.Width} {_video.Height}") != 0 || Send($"play {name} repeat") != 0)
        {
            Stop();
            return false;
        }
        _videoTime = SaverMath.VideoTime(length / 1000, _settings.Seconds);
        _since = _clock.Elapsed.TotalSeconds;
        BackColor = Color.Black;
        _video.Visible = true;
        Invalidate();
        return true;
    }

    private void Stop()
    {
        if (_playing == null)
            return;
        Send("close " + _playing);
        _playing = null;
        _video.Visible = false;
    }

    private static int Send(string command, StringBuilder reply = null) =>
        mciSendString(command, reply, reply?.Capacity ?? 0, IntPtr.Zero);

    /// <summary>The next readable picture, no larger than it is shown.</summary>
    private Bitmap Next()
    {
        for (int tries = 0; tries < _files.Count; tries++)
        {
            var path = _files[_index++ % _files.Count];
            if (SaverMath.IsVideo(path))
            {
                // Not in the little preview. A stand-in carries the path until its turn.
                if (_parent != IntPtr.Zero)
                    continue;
                return new Bitmap(1, 1) { Tag = path };
            }
            try
            {
                using var full = Image.FromFile(path);
                var factor = Math.Min(1, 1.1 * Math.Max((double)ClientSize.Width / full.Width, (double)ClientSize.Height / full.Height));
                var result = new Bitmap(Math.Max(1, (int)(full.Width * factor)), Math.Max(1, (int)(full.Height * factor)), PixelFormat.Format32bppPArgb);
                using var graphics = Graphics.FromImage(result);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(full, 0, 0, result.Width, result.Height);
                result.Tag = Path.GetFileNameWithoutExtension(path);
                return result;
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is OutOfMemoryException || ex is ExternalException
                || ex is UnauthorizedAccessException)
            {
                // Not a picture, or gone: on to the next.
            }
        }
        return null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.Clear(Color.Black);
        var time = _clock.Elapsed.TotalSeconds;
        if (_playing != null)
            return;
        if (_current == null)
        {
            using var note = new Font("Segoe UI", 14);
            var x = (float)(40 + 40 * Math.Sin(time / 13));
            graphics.DrawString($"No pictures in {_settings.Folder}", note, Brushes.Gray, x, ClientSize.Height / 2f);
            return;
        }
        var share = _next == null ? 0 : SaverMath.NextShare(time - _since, _settings.Seconds);
        // After a loop the picture comes up from black.
        var risen = Math.Max(0, Math.Min(1, (time - _fadeFrom) / SaverMath.FadeSeconds));
        Draw(graphics, _current, time, (1 - share) * risen);
        // Before a loop it goes to black instead.
        if (share > 0 && !IsVideo(_next))
            Draw(graphics, _next, time, share);
        if (_settings.Dim > 0)
        {
            using var shade = new SolidBrush(Color.FromArgb(_settings.Dim * 255 / 100, 0, 0, 0));
            graphics.FillRectangle(shade, ClientRectangle);
        }
        var shown = time - _since;
        if (_settings.Title && shown < 8)
        {
            // For a few seconds only, and drifting.
            var alpha = (int)(150 * Math.Max(0, Math.Min(1, Math.Min(shown, 8 - shown))));
            using var font = new Font("Segoe UI", Math.Max(8, ClientSize.Height / 60f), GraphicsUnit.Pixel);
            using var ink = new SolidBrush(Color.FromArgb(alpha, 200, 200, 200));
            graphics.DrawString((string)_current.Tag, font, ink,
                ClientSize.Width / 30f + (float)shown * 4, ClientSize.Height - ClientSize.Height / 12f);
        }
    }

    private void Draw(Graphics graphics, Bitmap picture, double time, double amount)
    {
        var at = SaverMath.Place(ClientSize, picture.Size, time);
        graphics.InterpolationMode = InterpolationMode.Bilinear;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix { Matrix33 = (float)amount });
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        graphics.DrawImage(picture, new[] { at.Location, new PointF(at.Right, at.Y), new PointF(at.X, at.Bottom) },
            new RectangleF(0, 0, picture.Width, picture.Height), GraphicsUnit.Pixel, attributes);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Dispose();
        Stop();
        _current?.Dispose();
        _next?.Dispose();
        base.OnFormClosed(e);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Area { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Area area);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, StringBuilder reply, int length, IntPtr callback);
}
