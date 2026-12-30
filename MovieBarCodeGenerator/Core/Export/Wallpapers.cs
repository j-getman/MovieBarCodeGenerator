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
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;

namespace MovieBarCodeGenerator.Core.Export;

public enum QuietSide { None, Left, Right, Top, Bottom }

/// <summary>Desktop and phone backgrounds, each drawn at its own true pixel size.</summary>
public class WallpaperSpec
{
    public static readonly (string Name, int Width, int Height)[] Presets =
    {
        ("1080p", 1920, 1080), ("1440p", 2560, 1440), ("4k", 3840, 2160), ("ultrawide", 3440, 1440),
        ("super-ultrawide", 5120, 1440), ("5k", 5120, 2880), ("vertical-1080", 1080, 1920), ("vertical-1440", 1440, 2560),
        ("vertical-4k", 2160, 3840), ("iphone-13-14", 1170, 2532), ("iphone-15-16", 1179, 2556),
        ("iphone-16-pro", 1206, 2622), ("iphone-plus-max", 1290, 2796), ("iphone-16-pro-max", 1320, 2868),
    };

    public List<(string Name, int Width, int Height)> Sizes { get; } = new();
    /// <summary>One image for each of this PC's monitors and, with more than one, one across all of them.</summary>
    public IReadOnlyList<Rectangle> Monitors { get; set; }
    /// <summary>A darkened edge for desktop icons.</summary>
    public QuietSide Quiet { get; set; }
    /// <summary>Share of the picture that is quiet, in percent.</summary>
    public int QuietShare { get; set; } = 20;
    /// <summary>Pure black around discs, rings and spirals, for OLED screens.</summary>
    public bool Black { get; set; }

    /// <summary>"1080p,iphone-15-16,800x600,monitors".</summary>
    public void Add(string list, Func<IReadOnlyList<Rectangle>> monitors)
    {
        foreach (var part in list.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            if (string.Equals(part, "monitors", StringComparison.OrdinalIgnoreCase))
            {
                Monitors = monitors();
                continue;
            }
            var preset = Presets.FirstOrDefault(x => string.Equals(x.Name, part, StringComparison.OrdinalIgnoreCase));
            if (preset.Name == null)
            {
                var size = OutputSize.Parse(part);
                preset = (part.ToLowerInvariant(), size.Width, size.Height);
            }
            Sizes.Add(preset);
        }
    }

    /// <summary>"left:20".</summary>
    public void SetQuiet(string text)
    {
        var parts = (text ?? "").Split(':');
        if (!Enum.TryParse<QuietSide>(parts[0], true, out var side) || !Enum.IsDefined(typeof(QuietSide), side)
            || parts.Length > 2
            || parts.Length == 2 && !(int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            throw new ParameterValidationException("The quiet area is left, right, top or bottom, optionally with a percentage: left:25.");
        }
        Quiet = side;
        if (parts.Length == 2)
            QuietShare = Math.Max(5, Math.Min(60, int.Parse(parts[1], CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// The picture that spans all monitors: its size, and where each monitor lies in it. Windows lays a
    /// "Span" background over the smallest rectangle holding all screens.
    /// </summary>
    public static (Size Size, Rectangle[] Places) Span(IReadOnlyList<Rectangle> monitors)
    {
        var union = monitors.Aggregate(Rectangle.Union);
        return (union.Size, monitors.Select(x => new Rectangle(x.X - union.X, x.Y - union.Y, x.Width, x.Height)).ToArray());
    }

    /// <summary>The images to make, by name; the span is cut from one drawing over all monitors.</summary>
    public IEnumerable<(string Name, int Width, int Height)> All()
    {
        foreach (var size in Sizes)
            yield return size;
        if (Monitors == null)
            yield break;
        for (int i = 0; i < Monitors.Count; i++)
            yield return ($"monitor{i + 1}-{Monitors[i].Width}x{Monitors[i].Height}", Monitors[i].Width, Monitors[i].Height);
        if (Monitors.Count > 1)
        {
            var size = Span(Monitors).Size;
            yield return ($"span-{size.Width}x{size.Height}", size.Width, size.Height);
        }
    }

    /// <summary>Save every image as folder/name_size.png and return the files.</summary>
    public IReadOnlyList<string> Export(PictureSource source, string folder, string name)
    {
        var all = All().ToList();
        if (all.Count == 0)
            throw new ParameterValidationException("Choose at least one wallpaper size.");
        Directory.CreateDirectory(folder);
        var files = new List<string>();
        foreach (var size in all)
        {
            var path = Path.Combine(folder, $"{name}_{size.Name}.png");
            Export(source, path, size);
            files.Add(path);
        }
        return files;
    }

    /// <summary>Save one image of <see cref="All"/> to a file.</summary>
    public void Export(PictureSource source, string path, (string Name, int Width, int Height) size)
    {
        if (size.Width < 16 || size.Height < 16 || (long)size.Width * size.Height > OutputSize.MaxCustomPixels)
            throw new ParameterValidationException($"A wallpaper of {size.Width} x {size.Height} cannot be made.");
        var raster = source.Render(size.Width, size.Height, Black);
        if (Quiet != QuietSide.None)
            raster = Darken(raster, Quiet, QuietShare / 100.0);
        raster.Save(path, source.Space);
    }

    /// <summary>How bright a place stays: <paramref name="at"/> is its distance from the quiet edge, 0 to 1.</summary>
    public static double Light(double at, double share)
    {
        const double Least = 0.3;
        var t = Math.Max(0, Math.Min(1, (at - share * 0.7) / (share * 0.6)));
        return Least + (1 - Least) * t * t * (3 - 2 * t);
    }

    private static Raster Darken(Raster raster, QuietSide side, double share)
    {
        int width = raster.Width, height = raster.Height;
        var rgb = new byte[width * height * 3];
        var deep = raster.IsDeep ? new ushort[rgb.Length] : null;
        var row = raster.IsDeep ? new ushort[width * 3] : null;
        var across = side == QuietSide.Left || side == QuietSide.Right;
        var length = across ? width : height;
        var light = Enumerable.Range(0, length)
            .Select(i => Light((side == QuietSide.Left || side == QuietSide.Top ? i + 0.5 : length - i - 0.5) / length, share))
            .ToArray();
        for (int y = 0; y < height; y++)
        {
            raster.Row(y, rgb, y * width * 3);
            if (deep != null)
                raster.Row16(y, row);
            for (int x = 0; x < width; x++)
            {
                var factor = light[across ? x : y];
                for (int c = 0; c < 3; c++)
                {
                    var i = (y * width + x) * 3 + c;
                    rgb[i] = (byte)(rgb[i] * factor + 0.5);
                    if (deep != null)
                        deep[i] = (ushort)(row[x * 3 + c] * factor + 0.5);
                }
            }
        }
        return new Raster(width, height, rgb, deep);
    }

    /// <summary>This PC's monitors in true pixels, whatever the display scaling. Windows only.</summary>
    public static IReadOnlyList<Rectangle> ReadMonitors()
    {
        var result = new List<Rectangle>();
        try
        {
            var device = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
            for (uint i = 0; EnumDisplayDevices(null, i, ref device, 0); i++)
            {
                const int Attached = 1;
                var mode = new DevMode { Size = (short)Marshal.SizeOf(typeof(DevMode)) };
                const int Current = -1;
                if ((device.StateFlags & Attached) != 0 && EnumDisplaySettings(device.DeviceName, Current, ref mode))
                    result.Add(new Rectangle(mode.PositionX, mode.PositionY, mode.PelsWidth, mode.PelsHeight));
                device.Size = Marshal.SizeOf(typeof(DisplayDevice));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
        {
        }
        if (result.Count == 0)
            throw new ParameterValidationException("The monitors could not be read; choose sizes instead.");
        return result;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    // DEVMODEW, with the display members of its unions.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, PositionX, PositionY, DisplayOrientation, DisplayFixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
        public int ICMMethod, ICMIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice displayDevice, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string deviceName, int mode, ref DevMode devMode);
}
