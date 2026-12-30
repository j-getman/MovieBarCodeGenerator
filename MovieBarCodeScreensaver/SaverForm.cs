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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
        if (_clock.Elapsed.TotalSeconds - _since >= _settings.Seconds)
        {
            _since += _settings.Seconds;
            _current?.Dispose();
            _current = _next;
            _next = Next();
        }
        Invalidate();
    }

    /// <summary>The next readable picture, no larger than it is shown.</summary>
    private Bitmap Next()
    {
        for (int tries = 0; tries < _files.Count; tries++)
        {
            var path = _files[_index++ % _files.Count];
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
        if (_current == null)
        {
            using var note = new Font("Segoe UI", 14);
            var x = (float)(40 + 40 * Math.Sin(time / 13));
            graphics.DrawString($"No pictures in {_settings.Folder}", note, Brushes.Gray, x, ClientSize.Height / 2f);
            return;
        }
        var share = _next == null ? 0 : SaverMath.NextShare(time - _since, _settings.Seconds);
        Draw(graphics, _current, time, 1 - share);
        if (share > 0)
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
}
