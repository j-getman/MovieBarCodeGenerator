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

using MovieBarCodeGenerator.Core.Colour;
using MovieBarCodeGenerator.Core.Rendering;
using System.IO.Compression;
using System.Text;

namespace MovieBarCodeGenerator.Core.Export;

/// <summary>
/// A finished picture that is written row by row, so that a very large one is held only once.
/// <see cref="Margin"/> adds the mirrored border of a canvas wrap as the rows are read.
/// </summary>
public class Raster
{
    private readonly byte[] _rgb;
    private readonly ushort[] _deep;
    private readonly int _width, _height;

    public Raster(int width, int height, byte[] rgb, ushort[] deep = null)
    {
        _width = width;
        _height = height;
        _rgb = rgb;
        _deep = deep;
    }

    public int Margin { get; set; }
    public int Width => _width + 2 * Margin;
    public int Height => _height + 2 * Margin;
    public bool IsDeep => _deep != null;

    private int At(int x, int y) =>
        (WrapMargin.Reflect(y - Margin, _height) * _width + WrapMargin.Reflect(x - Margin, _width)) * 3;

    /// <summary>Row y as 8 bit RGB.</summary>
    public void Row(int y, byte[] into, int offset = 0)
    {
        var row = WrapMargin.Reflect(y - Margin, _height) * _width * 3;
        for (int x = 0; x < Margin; x++)
        {
            Buffer.BlockCopy(_rgb, At(x, y), into, offset + x * 3, 3);
            Buffer.BlockCopy(_rgb, At(Width - 1 - x, y), into, offset + (Width - 1 - x) * 3, 3);
        }
        Buffer.BlockCopy(_rgb, row, into, offset + Margin * 3, _width * 3);
    }

    /// <summary>Row y as 16 bit RGB.</summary>
    public void Row16(int y, ushort[] into)
    {
        if (Margin == 0)
        {
            // Without a margin the row is where it lies: the television loop asks for millions.
            var start = y * _width * 3;
            if (_deep != null)
            {
                Buffer.BlockCopy(_deep, start * 2, into, 0, _width * 6);
                return;
            }
            for (int i = 0; i < _width * 3; i++)
                into[i] = (ushort)(_rgb[start + i] * 257);
            return;
        }
        for (int x = 0; x < Width; x++)
        {
            var at = At(x, y);
            for (int c = 0; c < 3; c++)
                into[x * 3 + c] = _deep != null ? _deep[at + c] : (ushort)(_rgb[at + c] * 257);
        }
    }

    /// <summary>For showing on screen.</summary>
    public System.Drawing.Bitmap ToBitmap()
    {
        var bitmap = new System.Drawing.Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        var data = bitmap.LockBits(new System.Drawing.Rectangle(0, 0, Width, Height),
            System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        var row = new byte[Width * 3];
        for (int y = 0; y < Height; y++)
        {
            Row(y, row);
            for (int x = 0; x < row.Length; x += 3)
                (row[x], row[x + 2]) = (row[x + 2], row[x]);
            System.Runtime.InteropServices.Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
        }
        bitmap.UnlockBits(data);
        return bitmap;
    }

    /// <summary>Save as .png or .tif (8 or 16 bit, as drawn) or .pdf (8 bit) at the true size given by dpi.</summary>
    /// <param name="bleed">For PDF: the width in pixels, on each side, that is trimmed off.</param>
    public void Save(string path, OutputSpace space = OutputSpace.Srgb, int? dpi = null, int bleed = 0)
    {
        var profile = IccProfile.For(space);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var temporary = path + ".part";
        try
        {
            using (var file = File.Create(temporary))
            {
                switch (extension)
                {
                    case ".png": Png(file, profile, dpi); break;
                    case ".tif":
                    case ".tiff": Tiff(file, profile, dpi); break;
                    case ".pdf": Pdf(file, profile, dpi ?? OutputSize.DefaultPrintDpi, bleed); break;
                    default: throw new ParameterValidationException("Use a .png, .tif or .pdf file.");
                }
            }
            if (File.Exists(path))
                File.Delete(path);
            File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private void Png(Stream stream, byte[] profile, int? dpi)
    {
        var depth = IsDeep ? 16 : 8;
        stream.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
        ImageWriter.Chunk(stream, "IHDR",
            ImageWriter.Big(Width).Concat(ImageWriter.Big(Height)).Concat(new byte[] { (byte)depth, 2, 0, 0, 0 }).ToArray());
        var packed = new MemoryStream();
        using (var zlib = new Zlib(packed))
            zlib.Write(profile, 0, profile.Length);
        ImageWriter.Chunk(stream, "iCCP", Encoding.ASCII.GetBytes("ICC Profile\0\0").Concat(packed.ToArray()).ToArray());
        if (dpi != null)
        {
            var perMetre = (int)Math.Round(dpi.Value / 0.0254);
            ImageWriter.Chunk(stream, "pHYs", ImageWriter.Big(perMetre).Concat(ImageWriter.Big(perMetre)).Concat(new byte[] { 1 }).ToArray());
        }
        using (var chunks = new BufferedStream(new IdatStream(stream), 1 << 18))
        using (var zlib = new Zlib(chunks))
        {
            var row = new byte[1 + Width * 3 * depth / 8];
            var wide = IsDeep ? new ushort[Width * 3] : null;
            for (int y = 0; y < Height; y++)
            {
                if (IsDeep)
                {
                    Row16(y, wide);
                    for (int i = 0; i < wide.Length; i++)
                    {
                        row[1 + i * 2] = (byte)(wide[i] >> 8);
                        row[2 + i * 2] = (byte)wide[i];
                    }
                }
                else
                {
                    Row(y, row, 1);
                }
                zlib.Write(row, 0, row.Length);
            }
        }
        ImageWriter.Chunk(stream, "IEND", new byte[0]);
    }

    /// <summary>Uncompressed, in one strip.</summary>
    private void Tiff(Stream stream, byte[] profile, int? dpi)
    {
        const int Entries = 13;
        var depth = IsDeep ? 16 : 8;
        var extra = 8 + 2 + Entries * 12 + 4;
        int bitsAt = extra, resolutionAt = extra + 6, profileAt = extra + 14;
        var dataAt = profileAt + profile.Length + profile.Length % 2;
        var dataLength = checked(Width * Height * 3 * (depth / 8));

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
        Entry(256, 4, 1, Width);
        Entry(257, 4, 1, Height);
        Entry(258, 3, 3, bitsAt);
        Entry(259, 3, 1, 1); // not compressed
        Entry(262, 3, 1, 2); // RGB
        Entry(273, 4, 1, dataAt);
        Entry(277, 3, 1, 3);
        Entry(278, 4, 1, Height);
        Entry(279, 4, 1, dataLength);
        Entry(282, 5, 1, resolutionAt);
        Entry(283, 5, 1, resolutionAt);
        Entry(296, 3, 1, 2); // inches
        Entry(34675, 7, profile.Length, profileAt);
        writer.Write(0);
        for (int i = 0; i < 3; i++)
            writer.Write((ushort)depth);
        writer.Write(dpi ?? 72);
        writer.Write(1);
        writer.Write(profile);
        if (profile.Length % 2 != 0)
            writer.Write((byte)0);
        var row = new byte[Width * 3 * (depth / 8)];
        var wide = IsDeep ? new ushort[Width * 3] : null;
        for (int y = 0; y < Height; y++)
        {
            if (IsDeep)
            {
                Row16(y, wide);
                Buffer.BlockCopy(wide, 0, row, 0, row.Length);
            }
            else
            {
                Row(y, row);
            }
            writer.Write(row);
        }
        writer.Flush();
    }

    /// <summary>One page of the true size holding one losslessly compressed picture and its color profile.</summary>
    private void Pdf(Stream stream, byte[] profile, int dpi, int bleed)
    {
        var offsets = new long[8];
        void Text(string value)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            stream.Write(bytes, 0, bytes.Length);
        }
        void Begin(int number)
        {
            offsets[number] = stream.Position;
            Text($"{number} 0 obj\n");
        }
        string Points(int pixels) => (pixels * 72.0 / dpi).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

        Text("%PDF-1.5\n%");
        stream.Write(new byte[] { 0xE2, 0xE3, 0xCF, 0xD3, 10 }, 0, 5);
        Begin(1);
        Text("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Begin(2);
        Text("<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        Begin(3);
        var box = $"[0 0 {Points(Width)} {Points(Height)}]";
        Text($"<< /Type /Page /Parent 2 0 R /MediaBox {box} /BleedBox {box} "
            + $"/TrimBox [{Points(bleed)} {Points(bleed)} {Points(Width - bleed)} {Points(Height - bleed)}] "
            + "/Resources << /XObject << /P 5 0 R >> >> /Contents 4 0 R >>\nendobj\n");
        var content = $"q {Points(Width)} 0 0 {Points(Height)} 0 0 cm /P Do Q";
        Begin(4);
        Text($"<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n");
        Begin(5);
        Text($"<< /Type /XObject /Subtype /Image /Width {Width} /Height {Height} /BitsPerComponent 8 "
            + "/ColorSpace [/ICCBased 7 0 R] /Filter /FlateDecode /Length 6 0 R >>\nstream\n");
        var start = stream.Position;
        using (var zlib = new Zlib(stream))
        {
            var row = new byte[Width * 3];
            for (int y = 0; y < Height; y++)
            {
                Row(y, row);
                zlib.Write(row, 0, row.Length);
            }
        }
        var length = stream.Position - start;
        Text("\nendstream\nendobj\n");
        Begin(6);
        Text($"{length}\nendobj\n");
        Begin(7);
        Text($"<< /N 3 /Length {profile.Length} >>\nstream\n");
        stream.Write(profile, 0, profile.Length);
        Text("\nendstream\nendobj\n");
        var table = stream.Position;
        Text("xref\n0 8\n0000000000 65535 f \n");
        for (int i = 1; i < 8; i++)
            Text($"{offsets[i]:0000000000} 00000 n \n");
        Text($"trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
    }

    /// <summary>A zlib stream: what PNG and PDF call deflate.</summary>
    private sealed class Zlib : WriteOnlyStream
    {
        private readonly Stream _target;
        private readonly DeflateStream _deflate;
        private uint _a = 1, _b;

        public Zlib(Stream target)
        {
            _target = target;
            target.WriteByte(0x78);
            target.WriteByte(0x9C);
            _deflate = new DeflateStream(target, CompressionLevel.Optimal, leaveOpen: true);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _deflate.Write(buffer, offset, count);
            // 3800 bytes are the most before the sums could overflow.
            for (int i = 0; i < count;)
            {
                var end = Math.Min(count, i + 3800);
                for (; i < end; i++)
                {
                    _a += buffer[offset + i];
                    _b += _a;
                }
                _a %= 65521;
                _b %= 65521;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _deflate.Dispose();
                _target.Write(ImageWriter.Big((int)(_b << 16 | _a)), 0, 4);
                _target.Flush();
            }
        }
    }

    /// <summary>Every write becomes one IDAT chunk.</summary>
    private sealed class IdatStream : WriteOnlyStream
    {
        private readonly Stream _target;
        public IdatStream(Stream target) => _target = target;

        public override void Write(byte[] buffer, int offset, int count)
        {
            var part = new byte[count];
            Buffer.BlockCopy(buffer, offset, part, 0, count);
            if (count > 0)
                ImageWriter.Chunk(_target, "IDAT", part);
        }
    }

    private abstract class WriteOnlyStream : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
