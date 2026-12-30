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

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>
/// The FFmpeg filters that bring an HDR picture to SDR, and the same in words.
/// </summary>
public class ToneMapChain
{
    public string Filter { get; private set; }
    public string Words { get; private set; }

    /// <param name="statedPeak">Reads the peak the file states; only asked for PQ films.</param>
    /// <returns>Null for an SDR film.</returns>
    public static ToneMapChain Choose(MediaInfo info, AnalysisSettings settings, Func<(int Nits, string Source)?> statedPeak)
    {
        if (!info.IsHDR)
            return null;

        if (settings.ToneMap == "bt2390")
        {
            // Needs an FFmpeg with libplacebo and a graphics device; it reads the peak from the file.
            return new ToneMapChain
            {
                Filter = "libplacebo=tonemapping=bt.2390:colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv:format=yuv420p",
                Words = "BT.2390 (libplacebo), peak from the file",
            };
        }

        // The older chain: what was asked for, and for files that only have BT.2020 colors, as before.
        if (settings.ToneMap == "hable" || info.HdrTransfer == null)
        {
            var old = "tonemap=tonemap=" + (settings.ToneMap ?? "hable");
            if (settings.PeakNits != null)
                old += ":peak=" + (settings.PeakNits.Value / 100.0).ToInvariantString();
            var name = settings.ToneMap == null ? "Hable" : char.ToUpperInvariant(settings.ToneMap[0]) + settings.ToneMap.Substring(1);
            return new ToneMapChain
            {
                Filter = FfmpegWrapper.HdrToSdrFilter.Replace("tonemap=tonemap=hable", old),
                Words = $"{name} (older, darker), reference white 100 nits"
                    + (settings.PeakNits != null ? $", peak {settings.PeakNits} nits" : ""),
            };
        }

        var white = settings.ReferenceWhite ?? AnalysisSettings.DefaultWhite;
        int peak;
        string source;
        if (settings.PeakNits != null)
            (peak, source) = (settings.PeakNits.Value, "as set");
        else if (info.HdrTransfer == "arib-std-b67")
            (peak, source) = (1000, "HLG");
        else if (statedPeak() is { } stated)
            (peak, source) = stated;
        else
            (peak, source) = (1000, "assumed: the file does not say");

        var reinhard = settings.ToneMap == "reinhard";
        // Mobius leaves everything under half of white as it is.
        var curve = reinhard ? "reinhard" : "mobius:param=0.5";
        // FFmpeg counts the peak in reference whites, and would take the file's own figure as hundreds of nits.
        var ratio = Math.Max(1, (double)peak / white);
        return new ToneMapChain
        {
            Filter = FfmpegWrapper.HdrToSdrFilter
                .Replace("npl=100", "npl=" + white)
                .Replace("tonemap=tonemap=hable", $"tonemap=tonemap={curve}:desat=0:peak={ratio.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}"),
            Words = $"{(reinhard ? "Reinhard" : "Mobius")}, reference white {white} nits, peak {peak} nits ({source})",
        };
    }
}
