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

using System.Threading;

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>
/// Returns the cached analysis of a film, or creates and stores it.
/// </summary>
public class AnalysisProvider
{
    private readonly FfmpegWrapper _ffmpeg;
    private readonly AnalysisCache _cache;

    /// <param name="cache">May be null to disable caching.</param>
    public AnalysisProvider(FfmpegWrapper ffmpeg, AnalysisCache cache)
    {
        _ffmpeg = ffmpeg;
        _cache = cache;
    }

    /// <summary>The analysis if this file was analysed before; nothing is read from the film. Null otherwise.</summary>
    public MovieAnalysis TryGetCached(string inputPath, AnalysisSettings settings)
    {
        if (_cache == null)
            return null;
        var path = _cache.GetCachePath(inputPath, settings);
        var analysis = _cache.TryLoad(path);
        if (analysis != null)
            return Usable(analysis, inputPath, path);
        analysis = _cache.TryLoadMoved(inputPath, settings);
        return analysis == null ? null : Usable(analysis, inputPath, null);
    }

    /// <summary>
    /// Scans of earlier versions do not say how they were made. Those of SDR films are still right; HDR films
    /// are mapped differently now. The file's header tells which it is, once.
    /// </summary>
    private MovieAnalysis Usable(MovieAnalysis analysis, string inputPath, string cachePath)
    {
        if (analysis.ToneMapping != null)
            return analysis;
        try
        {
            var info = _ffmpeg.GetMediaInfo(inputPath, CancellationToken.None);
            if (info.HdrTransfer != null || info.DolbyVisionProfile == 5)
                return null;
            analysis.ToneMapping = "";
            if (cachePath != null)
                _cache.Save(cachePath, analysis);
        }
        catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException
            || ex is System.ComponentModel.Win32Exception)
        {
            // It cannot be told: the scan is all there is.
        }
        return analysis;
    }

    public MovieAnalysis GetAnalysis(
        string inputPath,
        AnalysisSettings settings,
        CancellationToken cancellationToken,
        IProgress<double> progress = null,
        Action<string> log = null)
    {
        var cachePath = _cache?.GetCachePath(inputPath, settings);
        var analysis = _cache?.TryLoad(cachePath);
        if (analysis != null)
            analysis = Usable(analysis, inputPath, cachePath);
        if (analysis != null)
        {
            log?.Invoke("Using the cached analysis.");
            progress?.Report(1);
            return analysis;
        }

        if (cachePath != null)
        {
            analysis = _cache.TryLoadMoved(inputPath, settings);
            if (analysis != null)
                analysis = Usable(analysis, inputPath, null);
            if (analysis != null)
            {
                log?.Invoke("Using the analysis of this file made before it was moved.");
                progress?.Report(1);
            }
        }

                analysis ??= new FrameAnalyzer(_ffmpeg).Analyze(inputPath, settings, cancellationToken, progress, log);

        if (cachePath != null)
        {
            try
            {
                _cache.Save(cachePath, analysis);
                _cache.Remember(cachePath, inputPath, settings);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                log?.Invoke($"Could not write the cache: {ex.Message}");
            }
        }

        return analysis;
    }
}
