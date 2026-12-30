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

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>
/// One file per analysed film, so new sizes and styles need no decoding.
/// </summary>
public class AnalysisCache
{
    private const int FormatVersion = 1;
    private const string Magic = "MBCA";

    public string Directory { get; }

    public AnalysisCache(string directory = null)
    {
        Directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MovieBarCodeGenerator", "cache");
    }

    /// <summary>
    /// Null when the input is not a local file (an URL for instance): such inputs are not cached.
    /// </summary>
    public string GetCachePath(string inputPath, AnalysisSettings settings) => PathFor(inputPath, settings.Describe());

    /// <summary>Whether something is stored for this file, usable or not.</summary>
    public bool Has(string inputPath, AnalysisSettings settings) => File.Exists(GetCachePath(inputPath, settings) ?? "");

    /// <summary>Whether an earlier version scanned this file, which now has to be scanned again.</summary>
    public bool HasEarlier(string inputPath, AnalysisSettings settings)
    {
        var path = settings.RemoveBlackBars ? PathFor(inputPath, settings.DescribeEarlier()) : null;
        return path != null && File.Exists(path) && !File.Exists(GetCachePath(inputPath, settings));
    }

    private string PathFor(string inputPath, string description)
    {
        if (!File.Exists(inputPath))
        {
            return null;
        }

        var file = new FileInfo(inputPath);
        var key = $"{FormatVersion}|{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{description}";
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
        var name = BitConverter.ToString(hash, 0, 16).Replace("-", "").ToLowerInvariant();
        return Path.Combine(Directory, name + ".mbca");
    }

    // The same name, size and date in another folder is taken to be the same film moved.
    private string IdentityPath(string inputPath, AnalysisSettings settings)
    {
        var file = new FileInfo(inputPath);
        var key = $"{FormatVersion}|{file.Name}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{settings.Describe()}";
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
        return Path.Combine(Directory, BitConverter.ToString(hash, 0, 16).Replace("-", "").ToLowerInvariant() + ".same");
    }

    /// <summary>Note which analysis belongs to this file, wherever it is moved to.</summary>
    public void Remember(string cachePath, string inputPath, AnalysisSettings settings) =>
        File.WriteAllText(IdentityPath(inputPath, settings), Path.GetFileName(cachePath));

    /// <returns>The analysis of the same file under another path, or null.</returns>
    public MovieAnalysis TryLoadMoved(string inputPath, AnalysisSettings settings)
    {
        try
        {
            var identity = IdentityPath(inputPath, settings);
            if (!File.Exists(identity))
                return null;
            return TryLoad(Path.Combine(Directory, Path.GetFileName(File.ReadAllText(identity).Trim())));
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            return null;
        }
    }

    public void Save(string cachePath, MovieAnalysis analysis)
    {
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
        var temporaryPath = cachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        using (var file = File.Create(temporaryPath))
        using (var writer = new BinaryWriter(new DeflateStream(file, CompressionLevel.Fastest)))
        {
            writer.Write(Magic);
            writer.Write(FormatVersion);
            writer.Write(analysis.Duration);
            writer.Write(analysis.PictureWidth);
            writer.Write(analysis.PictureHeight);
            writer.Write(analysis.ThumbnailWidth);
            writer.Write(analysis.ThumbnailHeight);
            writer.Write(analysis.Samples.Count);
            var column = new byte[MovieAnalysis.Rows * 3 * sizeof(ushort)];
            foreach (var sample in analysis.Samples)
            {
                writer.Write(sample.Time);
                Buffer.BlockCopy(sample.Column, 0, column, 0, column.Length);
                writer.Write(column);
                writer.Write(sample.Slit);
                writer.Write(sample.Thumbnail);
            }
            // What follows the samples is marked, and optional.
            if (analysis.ToneMapping != null)
            {
                writer.Write((byte)2);
                writer.Write(analysis.ToneMapping);
            }
            // Only films that change shape carry this.
            if (analysis.ChangesShape || analysis.Samples.Any(x => x.BarY != 0 || x.BarX != 0))
            {
                writer.Write((byte)1);
                foreach (var sample in analysis.Samples)
                {
                    writer.Write((ushort)sample.BarY);
                    writer.Write((ushort)sample.BarX);
                }
            }
        }

        File.Delete(cachePath);
        File.Move(temporaryPath, cachePath);
    }

    /// <returns>Null if there is no usable cache file.</returns>
    public MovieAnalysis TryLoad(string cachePath)
    {
        if (cachePath == null || !File.Exists(cachePath))
        {
            return null;
        }

        try
        {
            using var file = File.OpenRead(cachePath);
            using var reader = new BinaryReader(new DeflateStream(file, CompressionMode.Decompress));
            if (reader.ReadString() != Magic || reader.ReadInt32() != FormatVersion)
            {
                return null;
            }

            var analysis = new MovieAnalysis
            {
                Duration = reader.ReadDouble(),
                PictureWidth = reader.ReadInt32(),
                PictureHeight = reader.ReadInt32(),
                ThumbnailWidth = reader.ReadInt32(),
                ThumbnailHeight = reader.ReadInt32(),
            };
            var count = reader.ReadInt32();
            var thumbnailSize = analysis.ThumbnailWidth * analysis.ThumbnailHeight * 3;
            for (int i = 0; i < count; i++)
            {
                var sample = new AnalysisSample { Time = reader.ReadDouble(), Column = new ushort[MovieAnalysis.Rows * 3] };
                var column = ReadExactly(reader, MovieAnalysis.Rows * 3 * sizeof(ushort));
                Buffer.BlockCopy(column, 0, sample.Column, 0, column.Length);
                sample.Slit = ReadExactly(reader, MovieAnalysis.Rows * 3);
                sample.Thumbnail = ReadExactly(reader, thumbnailSize);
                analysis.Samples.Add(sample);
            }
            for (var mark = reader.ReadBytes(1); mark.Length == 1; mark = reader.ReadBytes(1))
            {
                if (mark[0] == 2)
                {
                    analysis.ToneMapping = reader.ReadString();
                    continue;
                }
                foreach (var sample in analysis.Samples)
                {
                    sample.BarY = reader.ReadUInt16();
                    sample.BarX = reader.ReadUInt16();
                }
            }
            return analysis;
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException
            || ex is ArgumentException || ex is OverflowException)
        {
            return null; // damaged or unreadable: analyse again
        }
    }

    private static byte[] ReadExactly(BinaryReader reader, int count)
    {
        var bytes = reader.ReadBytes(count);
        if (bytes.Length != count)
        {
            throw new InvalidDataException("Truncated cache file.");
        }
        return bytes;
    }
}
