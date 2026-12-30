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
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace MovieBarCodeGenerator.Core.Colour;

/// <summary>A picture in the file's own values: 8 or 16 bits, RGB, rows from the top.</summary>
public class DeepImage
{
    public int Width { get; }
    public int Height { get; }
    public ushort[] Pixels { get; }

    public DeepImage(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new ushort[checked(width * height * 3)];
    }

    /// <summary>A bitmap widened to 16 bits.</summary>
    public static DeepImage From(Bitmap bitmap)
    {
        var result = new DeepImage(bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[bitmap.Width * 3];
            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                for (int x = 0; x < row.Length; x += 3)
                {
                    var at = y * row.Length + x;
                    result.Pixels[at] = (ushort)(row[x + 2] * 257);
                    result.Pixels[at + 1] = (ushort)(row[x + 1] * 257);
                    result.Pixels[at + 2] = (ushort)(row[x] * 257);
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return result;
    }

    /// <summary>Put the full precision of a picture drawn on the bitmap back where it was drawn.</summary>
    public void Overlay(PixelImage picture, Rectangle at)
    {
        if (picture.Deep == null || picture.Width != at.Width || picture.Height != at.Height)
            return;
        for (int y = Math.Max(0, -at.Y); y < picture.Height && at.Y + y < Height; y++)
        {
            var x = Math.Max(0, -at.X);
            var count = Math.Min(picture.Width, Width - at.X) - x;
            if (count > 0)
                Array.Copy(picture.Deep, (y * picture.Width + x) * 3, Pixels, ((at.Y + y) * Width + at.X + x) * 3, count * 3);
        }
    }
}

/// <summary>
/// Saves pictures. Without colour settings this is the plain bitmap save; with them the file is a PNG or TIFF
/// with the profile of its colour space embedded.
/// </summary>
public static class ImageWriter
{
    /// <param name="layers">Full precision pictures that were drawn on the bitmap, for 16 bit files.</param>
    public static void Save(
        Bitmap bitmap, string path, ColourSettings colour, int? dpi,
        IEnumerable<(Rectangle Area, PixelImage Picture)> layers = null, int wrap = 0)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var tiff = extension == ".tif" || extension == ".tiff";
        var png = extension == ".png" || extension == "";
        // Plain 8 bit files get the margin on the bitmap, deep ones after their full precision is back.
        if (wrap > 0 && !tiff && (colour == null || !png))
        {
            using var wrapped = WrapMargin.Mirror(bitmap, wrap);
            Save(wrapped, path, colour, dpi);
            return;
        }

        if (dpi != null)
            bitmap.SetResolution(dpi.Value, dpi.Value);

        if (colour == null && !tiff)
        {
            var format = extension == ".jpg" || extension == ".jpeg" ? ImageFormat.Jpeg
                : extension == ".bmp" ? ImageFormat.Bmp : ImageFormat.Png;
            bitmap.Save(path, format);
            return;
        }
        if (!png && !tiff)
        {
            if (colour.Space == OutputSpace.Srgb && colour.Depth == 8)
            {
                bitmap.Save(path, extension == ".bmp" ? ImageFormat.Bmp : ImageFormat.Jpeg);
                return;
            }
            throw new ParameterValidationException($"{colour} needs a .png or .tif file.");
        }

        var image = DeepImage.From(bitmap);
        if (layers != null)
        {
            foreach (var (area, picture) in layers)
                image.Overlay(picture, area);
        }
        if (wrap > 0)
            image = WrapMargin.Mirror(image, wrap);
        var profile = IccProfile.For(colour?.Space ?? OutputSpace.Srgb);
        using var file = File.Create(path);
        if (tiff)
            WriteTiff(file, image, profile, dpi);
        else
            WritePng(file, image, colour.Depth, profile, dpi);
    }

    public static void WritePng(Stream stream, DeepImage image, int depth, byte[] profile, int? dpi)
    {
        stream.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
        Chunk(stream, "IHDR", Big(image.Width).Concat(Big(image.Height)).Concat(new byte[] { (byte)depth, 2, 0, 0, 0 }).ToArray());
        if (profile != null)
            Chunk(stream, "iCCP", Encoding.ASCII.GetBytes("ICC Profile\0\0").Concat(Zlib(s => s.Write(profile, 0, profile.Length))).ToArray());
        if (dpi != null)
        {
            var perMetre = (int)Math.Round(dpi.Value / 0.0254);
            Chunk(stream, "pHYs", Big(perMetre).Concat(Big(perMetre)).Concat(new byte[] { 1 }).ToArray());
        }
        Chunk(stream, "IDAT", Zlib(output =>
        {
            var bytes = depth / 8;
            var row = new byte[1 + image.Width * 3 * bytes];
            for (int y = 0; y < image.Height; y++)
            {
                for (int x = 0; x < image.Width * 3; x++)
                {
                    var value = image.Pixels[y * image.Width * 3 + x];
                    if (depth == 16)
                    {
                        row[1 + x * 2] = (byte)(value >> 8);
                        row[2 + x * 2] = (byte)value;
                    }
                    else
                    {
                        row[1 + x] = (byte)((value + 128) / 257);
                    }
                }
                output.Write(row, 0, row.Length);
            }
        }));
        Chunk(stream, "IEND", new byte[0]);
    }

    /// <summary>An uncompressed 16 bit RGB TIFF in one strip.</summary>
    public static void WriteTiff(Stream stream, DeepImage image, byte[] profile, int? dpi)
    {
        const int Entries = 13;
        var extra = 8 + 2 + Entries * 12 + 4;
        int bitsAt = extra, resolutionAt = extra + 6, profileAt = extra + 14;
        var dataAt = profileAt + profile.Length + profile.Length % 2;
        var dataLength = checked(image.Pixels.Length * 2);

        var writer = new BinaryWriter(stream);
        writer.Write(new[] { (byte)'I', (byte)'I' });
        writer.Write((ushort)42);
        writer.Write(8);
        writer.Write((ushort)Entries);
        void Entry(int tag, int type, int count, int value)
        {
            writer.Write((ushort)tag);
            writer.Write((ushort)type);
            writer.Write(count);
            writer.Write(value);
        }
        Entry(256, 4, 1, image.Width);
        Entry(257, 4, 1, image.Height);
        Entry(258, 3, 3, bitsAt);
        Entry(259, 3, 1, 1); // not compressed
        Entry(262, 3, 1, 2); // RGB
        Entry(273, 4, 1, dataAt);
        Entry(277, 3, 1, 3);
        Entry(278, 4, 1, image.Height);
        Entry(279, 4, 1, dataLength);
        Entry(282, 5, 1, resolutionAt);
        Entry(283, 5, 1, resolutionAt);
        Entry(296, 3, 1, 2); // inches
        Entry(34675, 7, profile.Length, profileAt);
        writer.Write(0);
        for (int i = 0; i < 3; i++)
            writer.Write((ushort)16);
        writer.Write(dpi ?? 72);
        writer.Write(1);
        writer.Write(profile);
        if (profile.Length % 2 != 0)
            writer.Write((byte)0);
        var row = new byte[image.Width * 6];
        for (int y = 0; y < image.Height; y++)
        {
            Buffer.BlockCopy(image.Pixels, y * row.Length, row, 0, row.Length);
            writer.Write(row);
        }
        writer.Flush();
    }

    internal static byte[] Big(int value) => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };

    private static byte[] Zlib(Action<Stream> write)
    {
        var result = new MemoryStream();
        result.WriteByte(0x78);
        result.WriteByte(0x9C);
        uint a = 1, b = 0;
        using (var deflate = new DeflateStream(result, CompressionLevel.Optimal, leaveOpen: true))
        {
            write(new Tap(deflate, (buffer, offset, count) =>
            {
                for (int i = 0; i < count; i++)
                {
                    a = (a + buffer[offset + i]) % 65521;
                    b = (b + a) % 65521;
                }
            }));
        }
        var checksum = Big((int)(b << 16 | a));
        result.Write(checksum, 0, 4);
        return result.ToArray();
    }

    /// <summary>Passes writes on and lets them be looked at.</summary>
    private class Tap : Stream
    {
        private readonly Stream _target;
        private readonly Action<byte[], int, int> _look;

        public Tap(Stream target, Action<byte[], int, int> look)
        {
            _target = target;
            _look = look;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _look(buffer, offset, count);
            _target.Write(buffer, offset, count);
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => _target.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (int k = 0; k < 8; k++)
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    internal static void Chunk(Stream stream, string name, byte[] data)
    {
        var type = Encoding.ASCII.GetBytes(name);
        var crc = 0xFFFFFFFF;
        foreach (var part in new[] { type, data })
        {
            foreach (var x in part)
                crc = CrcTable[(crc ^ x) & 0xFF] ^ (crc >> 8);
        }
        stream.Write(Big(data.Length), 0, 4);
        stream.Write(type, 0, 4);
        stream.Write(data, 0, data.Length);
        stream.Write(Big((int)(crc ^ 0xFFFFFFFF)), 0, 4);
    }
}
