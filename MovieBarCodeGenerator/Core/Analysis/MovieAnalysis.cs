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

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>
/// What is kept of one sampled frame.
/// </summary>
public class AnalysisSample
{
    /// <summary>Position in the film, in seconds.</summary>
    public double Time { get; set; }
    /// <summary>The frame squeezed to one pixel column: Rows * 3 values, linear light, 0..65535.</summary>
    public ushort[] Column { get; set; }
    /// <summary>The centre pixel column of the frame: Rows * 3 sRGB values.</summary>
    public byte[] Slit { get; set; }
    /// <summary>A small copy of the frame: ThumbnailWidth * ThumbnailHeight * 3 sRGB values.</summary>
    public byte[] Thumbnail { get; set; }
    /// <summary>
    /// The bars this frame had, per side, of <see cref="MovieAnalysis.Rows"/> and <see cref="MovieAnalysis.Columns"/>.
    /// The values above are already stretched without them.
    /// </summary>
    public int BarY { get; set; }
    public int BarX { get; set; }
}

/// <summary>
/// Everything needed to draw barcodes of a film at any size without decoding it again.
/// </summary>
public class MovieAnalysis
{
    public const int Rows = 540;
    /// <summary>The width frames are read at.</summary>
    public const int Columns = 256;

    public double Duration { get; set; }
    /// <summary>Size of the analysed picture in the source, after cropping.</summary>
    public int PictureWidth { get; set; }
    public int PictureHeight { get; set; }
    public int ThumbnailWidth { get; set; }
    public int ThumbnailHeight { get; set; }
    public IList<AnalysisSample> Samples { get; set; } = new List<AnalysisSample>();
    public bool ChangesShape => Samples.Any(x => x.BarY != Samples[0].BarY || x.BarX != Samples[0].BarX);
}

public class AnalysisSettings
{
    public const int DefaultSampleCount = 2000;

    public int SampleCount { get; set; } = DefaultSampleCount;

    public bool RemoveBlackBars { get; set; }

    /// <summary>Only decode keyframes: much faster, each sample shows the keyframe nearest to it.</summary>
    public bool KeyframesOnly { get; set; }

    /// <summary>Overrides for wrongly tagged files: "bt601", "bt709" or "bt2020"; null to follow the file.</summary>
    public string Matrix { get; set; }
    /// <summary>"limited" or "full"; null to follow the file.</summary>
    public string Range { get; set; }
    /// <summary>For HDR films: "hable" (default), "mobius", "reinhard" or "bt2390".</summary>
    public string ToneMap { get; set; }
    /// <summary>Peak brightness of HDR films in nits; null to let FFmpeg read or assume it.</summary>
    public int? PeakNits { get; set; }

    public static readonly string[] Matrices = { "bt601", "bt709", "bt2020" };
    public static readonly string[] Ranges = { "limited", "full" };
    public static readonly string[] ToneMaps = { "hable", "mobius", "reinhard", "bt2390" };
    public const int LowestPeak = 100, HighestPeak = 10000;

    /// <summary>Take the source choices of other settings, after checking them.</summary>
    public void UseSource(AnalysisSettings from)
    {
        if (from == null)
            return;
        string One(string value, string[] allowed, string name)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            var result = value.Trim().ToLowerInvariant();
            return allowed.Contains(result) ? result
                : throw new ParameterValidationException($"{name} is one of: {string.Join(", ", allowed)}.");
        }

        Matrix = One(from.Matrix, Matrices, "The source matrix");
        Range = One(from.Range, Ranges, "The source range");
        ToneMap = One(from.ToneMap, ToneMaps, "The tone mapping");
        if (ToneMap == "hable")
            ToneMap = null;
        if (from.PeakNits != null && (from.PeakNits < LowestPeak || from.PeakNits > HighestPeak))
            throw new ParameterValidationException($"The peak brightness is from {LowestPeak} to {HighestPeak} nits.");
        PeakNits = from.PeakNits;
    }

    private string DescribeSource() =>
        (Matrix == null ? "" : "|matrix=" + Matrix) + (Range == null ? "" : "|range=" + Range)
        + (ToneMap == null ? "" : "|tonemap=" + ToneMap) + (PeakNits == null ? "" : "|peak=" + PeakNits);

    /// <summary>Part of the cache key: any setting changing the samples must appear here.</summary>
    public virtual string Describe() => DescribeEarlier() + (RemoveBlackBars ? "|shapes=1" : "");

    /// <summary>The key before shapes were read shot by shot, to tell an old scan from none.</summary>
    internal string DescribeEarlier() => $"samples={SampleCount}|crop={RemoveBlackBars}|keyframes={KeyframesOnly}|hdr=1" + DescribeSource();
}
