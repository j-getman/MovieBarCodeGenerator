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
using System.Drawing;
using System.Globalization;

namespace MovieBarCodeScreensaver;

public enum SaverMode { Configure, Run, Preview }

/// <summary>Everything about the screensaver that does not need a screen.</summary>
public static class SaverMath
{
    public const double FadeSeconds = 2;

    /// <summary>Windows calls a screensaver with /s, /p WINDOW or /c[:WINDOW].</summary>
    public static (SaverMode Mode, IntPtr Window) Parse(string[] args)
    {
        if (args.Length == 0)
            return (SaverMode.Configure, IntPtr.Zero);
        var first = args[0].Trim().ToLowerInvariant();
        var mode = first.StartsWith("/s") || first.StartsWith("-s") ? SaverMode.Run
            : first.StartsWith("/p") || first.StartsWith("-p") ? SaverMode.Preview : SaverMode.Configure;
        var colon = first.IndexOf(':');
        var number = colon >= 0 ? first.Substring(colon + 1) : args.Length > 1 ? args[1] : "";
        var window = long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? new IntPtr(value) : IntPtr.Zero;
        return (mode, window);
    }

    /// <summary>
    /// Where a picture is drawn at a time. A picture of about the screen's shape fills it, a little oversize;
    /// any other shows whole, a little undersize. Either way it never stops moving, so nothing burns in.
    /// </summary>
    public static RectangleF Place(Size screen, Size picture, double seconds)
    {
        var across = (double)screen.Width / picture.Width;
        var down = (double)screen.Height / picture.Height;
        var fill = Math.Max(across, down) / Math.Min(across, down) < 1.15;
        var scale = fill ? Math.Max(across, down) * 1.03 : Math.Min(across, down) * 0.92;
        var width = picture.Width * scale;
        var height = picture.Height * scale;
        // Room to move: what hangs over the edges, or what is left free.
        var roomX = Math.Abs(screen.Width - width) / 2;
        var roomY = Math.Abs(screen.Height - height) / 2;
        var x = (screen.Width - width) / 2 + roomX * Math.Sin(2 * Math.PI * seconds / 97);
        var y = (screen.Height - height) / 2 + roomY * Math.Sin(2 * Math.PI * seconds / 61 + 1);
        return new RectangleF((float)x, (float)y, (float)width, (float)height);
    }

    /// <summary>How much of the next picture shows, 0 to 1, this long after a picture appeared.</summary>
    public static double NextShare(double shown, double each)
    {
        var t = Math.Max(0, Math.Min(1, (shown - (each - FadeSeconds)) / FadeSeconds));
        return t * t * (3 - 2 * t);
    }
}
