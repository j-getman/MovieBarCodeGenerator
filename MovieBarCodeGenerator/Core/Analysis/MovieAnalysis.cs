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
}

/// <summary>
/// Everything needed to draw barcodes of a film at any size without decoding it again.
/// </summary>
public class MovieAnalysis
{
    public const int Rows = 540;

    public double Duration { get; set; }
    /// <summary>Size of the analysed picture in the source, after cropping.</summary>
    public int PictureWidth { get; set; }
    public int PictureHeight { get; set; }
    public int ThumbnailWidth { get; set; }
    public int ThumbnailHeight { get; set; }
    public IList<AnalysisSample> Samples { get; set; } = new List<AnalysisSample>();
}

public class AnalysisSettings
{
    public const int DefaultSampleCount = 2000;

    public int SampleCount { get; set; } = DefaultSampleCount;

    public bool RemoveBlackBars { get; set; }

    /// <summary>Only decode keyframes: much faster, each sample shows the keyframe nearest to it.</summary>
    public bool KeyframesOnly { get; set; }

    /// <summary>Part of the cache key: any setting changing the samples must appear here.</summary>
    public virtual string Describe() => $"samples={SampleCount}|crop={RemoveBlackBars}|keyframes={KeyframesOnly}|hdr=1";
}
