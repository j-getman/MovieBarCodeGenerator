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


using MovieBarCodeGenerator.Core.Analysis;
using MovieBarCodeGenerator.Core.Rendering;
using System.Collections.Generic;
using System.Drawing;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MovieBarCodeGenerator.Core.Library;

[Flags]
public enum LibraryOutputs
{
    None = 0,
    /// <summary>One strip per episode or film.</summary>
    Strips = 1,
    /// <summary>One sheet per season.</summary>
    Seasons = 2,
    /// <summary>One poster per show, grouped by season.</summary>
    Shows = 4,
    /// <summary>One poster per film series.</summary>
    Series = 8,
    All = Strips | Seasons | Shows | Series,
}

public class LibraryOptions
{
    public IReadOnlyList<IAnalysisRenderer> Styles { get; set; } = new[] { StyleCatalog.All[0] };
    public LibraryOutputs Outputs { get; set; } = LibraryOutputs.All;
    public bool ProportionalWidth { get; set; }
    /// <summary>Null for 1920x400 strips and 2000 pixel wide posters.</summary>
    public int? Width { get; set; }
    public int? Height { get; set; }
    public int BarWidth { get; set; } = 1;
    public int? Dpi { get; set; }
    public int SampleCount { get; set; } = AnalysisSettings.DefaultSampleCount;
    public bool RemoveBlackBars { get; set; }
    public bool KeyframesOnly { get; set; }
    public bool SkipCredits { get; set; }
    /// <summary>Seconds left out at both ends of every film; a group of the plan may have its own.</summary>
    public double SkipStart { get; set; }
    public double SkipEnd { get; set; }
    public int Jobs { get; set; } = 2;
    public bool Overwrite { get; set; }
    public string OutputFolder { get; set; }
}

public class LibraryItemResult
{
    public LibraryItem Item { get; set; }
    public LibraryGroup Group { get; set; }
    public FilmRange Range { get; set; }
    public bool FromCache { get; set; }
    /// <summary>Null if the file was read.</summary>
    public string Error { get; set; }
}

public class LibrarySummary
{
    public int Analysed { get; set; }
    public int FromCache { get; set; }
    public int Written { get; set; }
    public int Unchanged { get; set; }
    public List<string> Failures { get; } = new();
    public List<string> Warnings { get; } = new();
    public List<string> Files { get; } = new();

    public override string ToString()
    {
        var text = new StringBuilder();
        text.AppendLine($"Analysed {Analysed} file(s), {FromCache} from the cache, {Failures.Count} failure(s).");
        text.AppendLine($"Images written: {Written}, already up to date: {Unchanged}.");
        foreach (var warning in Warnings)
            text.AppendLine("Warning: " + warning);
        foreach (var failure in Failures)
            text.AppendLine("Failed: " + failure);
        return text.ToString().TrimEnd();
    }
}

/// <summary>Scans the films of a plan and draws its images. Never writes into the library.</summary>
public class LibraryRunner
{
    private const int StripWidth = 1920;
    private const int StripHeight = 400;
    private const int PosterWidth = 2000;

    private readonly FfmpegWrapper _ffmpeg;
    private readonly AnalysisCache _cache;

    public LibraryRunner(FfmpegWrapper ffmpeg, AnalysisCache cache)
    {
        _ffmpeg = ffmpeg;
        _cache = cache ?? throw new ArgumentNullException(nameof(cache), "Library mode needs the cache.");
    }

    public LibrarySummary Run(
        LibraryPlan plan,
        LibraryOptions options,
        CancellationToken cancellationToken,
        IProgress<double> progress = null,
        Action<string> log = null)
    {
        CheckLocation(plan.Root, options.OutputFolder, "output");
        CheckLocation(plan.Root, _cache.Directory, "cache");

        var summary = new LibrarySummary();
        summary.Warnings.AddRange(plan.Problems);
        var results = Analyse(plan, options, summary, cancellationToken, progress, log);
        Draw(plan, options, results, summary, cancellationToken, log);
        return summary;
    }

    /// <summary>Refuse to write inside the library.</summary>
    public static void CheckLocation(string libraryRoot, string folder, string what)
    {
        if (string.IsNullOrWhiteSpace(folder))
            throw new ParameterValidationException($"No {what} folder.");

        string Full(string path) => Path.GetFullPath(path).TrimEnd('/', '\\') + Path.DirectorySeparatorChar;
        if (Full(folder).StartsWith(Full(libraryRoot), StringComparison.OrdinalIgnoreCase))
        {
            throw new ParameterValidationException(
                $"The {what} folder '{folder}' is inside the media folder, where nothing is ever written. Choose another one.");
        }
    }

    private AnalysisSettings Settings(LibraryOptions options) => new()
    {
        SampleCount = options.SampleCount,
        RemoveBlackBars = options.RemoveBlackBars,
        KeyframesOnly = options.KeyframesOnly,
    };

    private Dictionary<LibraryItem, LibraryItemResult> Analyse(
        LibraryPlan plan, LibraryOptions options, LibrarySummary summary,
        CancellationToken cancellationToken, IProgress<double> progress, Action<string> log)
    {
        var work = plan.Groups.SelectMany(g => g.Included.Select(i => new LibraryItemResult { Group = g, Item = i })).ToList();
        var parts = new double[work.Count];
        var sync = new object();
        var next = -1;

        void Worker()
        {
            var provider = new AnalysisProvider(_ffmpeg, _cache);
            int index;
            while ((index = Interlocked.Increment(ref next)) < work.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = work[index];
                var name = result.Item.File.RelativePath;
                try
                {
                    var cached = false;
                    var analysis = provider.GetAnalysis(result.Item.File.FullPath, Settings(options), cancellationToken,
                        new Report(x =>
                        {
                            lock (sync)
                            {
                                parts[index] = x;
                                progress?.Report(parts.Sum() / parts.Length);
                            }
                        }),
                        x => cached |= x != null && x.StartsWith("Using the "));
                    result.FromCache = cached;
                    result.Range = RangeOf(analysis, result.Group, options, out var warning);
                    lock (sync)
                    {
                        if (warning != null)
                            summary.Warnings.Add($"{name}: {warning}");
                        log?.Invoke($"{(cached ? "Cached" : "Analysed")}: {name}");
                    }
                }
                catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex.InnerException is System.ComponentModel.Win32Exception))
                {
                    // A cancelled run kills FFmpeg, which looks like a damaged file.
                    cancellationToken.ThrowIfCancellationRequested();
                    result.Error = ex is PathTooLongException ? FolderWalker.Explain(ex) : ex.Message.Trim();
                    lock (sync)
                    {
                        log?.Invoke($"FAILED: {name}: {result.Error}");
                    }
                }
                lock (sync)
                {
                    parts[index] = 1;
                    progress?.Report(parts.Sum() / parts.Length);
                }
            }
        }

        var workers = Enumerable.Range(0, Math.Max(1, Math.Min(16, options.Jobs)))
            .Select(_ => Task.Factory.StartNew(Worker, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))
            .ToArray();
        try
        {
            Task.WaitAll(workers);
        }
        catch (AggregateException ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw ex.Flatten().InnerExceptions[0];
        }

        foreach (var result in work)
        {
            if (result.Error != null)
                summary.Failures.Add($"{result.Item.File.RelativePath}: {result.Error}");
            else if (result.FromCache)
                summary.FromCache++;
            else
                summary.Analysed++;
        }
        return work.ToDictionary(x => x.Item);
    }

    private static FilmRange RangeOf(MovieAnalysis analysis, LibraryGroup group, LibraryOptions options, out string warning)
    {
        warning = null;
        var whole = new FilmRange(0, analysis.Duration);
        // A length given for this show replaces the guess.
        var range = options.SkipCredits && group.SkipStart == null && group.SkipEnd == null
            ? CreditsDetector.Detect(analysis)
            : whole;
        try
        {
            return range.Trim(analysis.Duration, group.SkipStart ?? options.SkipStart, group.SkipEnd ?? options.SkipEnd);
        }
        catch (ParameterValidationException)
        {
            warning = "shorter than the credits to skip, so all of it is drawn.";
            return whole;
        }
    }

    private void Draw(
        LibraryPlan plan, LibraryOptions options, Dictionary<LibraryItem, LibraryItemResult> results,
        LibrarySummary summary, CancellationToken cancellationToken, Action<string> log)
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in plan.Groups)
        {
            var items = group.Included.Where(x => results.ContainsKey(x)).Select(x => results[x]).ToList();
            if (items.All(x => x.Error != null))
                continue;

            var folder = group.Kind == GroupKind.Film ? "Films" : Unique(folders, SafeName(group.DisplayName));
            folder = Path.Combine(options.OutputFolder, folder);

            foreach (var style in options.Styles)
            {
                var suffix = style.FileNameSuffix + ".png";
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (options.Outputs.HasFlag(LibraryOutputs.Strips))
                {
                    foreach (var result in items.Where(x => x.Error == null))
                    {
                        var target = group.Kind == GroupKind.Show ? Path.Combine(folder, SeasonName(result.Item.Season)) : folder;
                        var name = Unique(names, Path.Combine(target, SafeName(result.Item.DisplayName))) + suffix;
                        Image(name, style, options, new[] { result }, summary, log, cancellationToken, () =>
                        {
                            var film = Load(result, options, cancellationToken);
                            var settings = new RenderSettings
                            {
                                Width = options.Width ?? StripWidth,
                                Height = options.Height ?? StripHeight,
                                BarWidth = options.BarWidth,
                                Start = result.Range.Start,
                                End = result.Range.End,
                            };
                            return style.Render(film.Analysis, settings).ToBitmap();
                        });
                    }
                }

                if (group.Kind == GroupKind.Show)
                {
                    var seasons = items.GroupBy(x => x.Item.Season).ToList();
                    if (options.Outputs.HasFlag(LibraryOutputs.Seasons))
                    {
                        foreach (var season in seasons)
                        {
                            var title = $"{group.DisplayName} - {SeasonName(season.Key)}";
                            Sheet(Path.Combine(folder, SeasonName(season.Key)) + suffix, title, style, options,
                                new[] { season.ToList() }, headings: false, summary, log, cancellationToken);
                        }
                    }
                    if (options.Outputs.HasFlag(LibraryOutputs.Shows))
                    {
                        Sheet(Path.Combine(folder, SafeName(group.DisplayName) + " - all seasons") + suffix, group.DisplayName, style, options,
                            seasons.Select(x => x.ToList()).ToList(), headings: true, summary, log, cancellationToken);
                    }
                }
                else if (group.Kind == GroupKind.Series && options.Outputs.HasFlag(LibraryOutputs.Series))
                {
                    Sheet(Path.Combine(folder, SafeName(group.DisplayName) + " - series") + suffix, group.DisplayName, style, options,
                        new[] { items }, headings: false, summary, log, cancellationToken);
                }
            }
        }
    }

    private void Sheet(
        string path, string title, IAnalysisRenderer style, LibraryOptions options,
        IReadOnlyList<List<LibraryItemResult>> seasons, bool headings,
        LibrarySummary summary, Action<string> log, CancellationToken cancellationToken)
    {
        var all = seasons.SelectMany(x => x).ToList();
        Image(path, style, options, all, summary, log, cancellationToken, () =>
        {
            var sections = seasons.Select(season =>
            {
                var section = new SheetSection { Heading = headings ? SeasonName(season[0].Item.Season) : null };
                section.Rows.AddRange(season.Select(result => new SheetRow
                {
                    Title = result.Item.DisplayName,
                    Seconds = result.Range?.Length ?? 0,
                    Load = () => result.Error == null ? Load(result, options, cancellationToken) : null,
                }));
                return section;
            }).ToList();
            return PosterComposer.Sheet(sections, style, options.Width ?? PosterWidth, options.Height, options.BarWidth,
                title, options.ProportionalWidth, cancellationToken);
        });
    }

    private PosterFilm Load(LibraryItemResult result, LibraryOptions options, CancellationToken cancellationToken)
    {
        try
        {
            var analysis = new AnalysisProvider(_ffmpeg, _cache)
                .GetAnalysis(result.Item.File.FullPath, Settings(options), cancellationToken);
            return new PosterFilm { Title = result.Item.DisplayName, Analysis = analysis, Range = result.Range };
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException($"'{result.Item.File.RelativePath}' could not be read again: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Draw and save one image, unless it is already what would be drawn. An existing file is only replaced
    /// if it is one this program wrote and nobody changed since, or with Overwrite.
    /// </summary>
    private void Image(
        string path, IAnalysisRenderer style, LibraryOptions options, IReadOnlyList<LibraryItemResult> items,
        LibrarySummary summary, Action<string> log, CancellationToken cancellationToken, Func<Bitmap> draw)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var what = new StringBuilder($"{style.Name}|{options.Width}|{options.Height}|{options.BarWidth}|{options.Dpi}|{options.ProportionalWidth}|{Settings(options).Describe()}");
            foreach (var result in items)
            {
                var file = new FileInfo(result.Item.File.FullPath);
                what.Append($"\n{result.Item.DisplayName}|{result.Item.Season}|{file.Name}|{(file.Exists ? file.Length : 0)}|"
                    + $"{(file.Exists ? file.LastWriteTimeUtc.Ticks : 0)}|{result.Range?.Start:0.###}|{result.Range?.End:0.###}|{result.Error != null}");
            }
            var signature = Hash(what.ToString());
            var record = Path.Combine(_cache.Directory, "outputs", Hash(Path.GetFullPath(path).ToLowerInvariant()) + ".txt");

            if (File.Exists(path) && !options.Overwrite)
            {
                var previous = File.Exists(record) ? File.ReadAllText(record).Split('\n') : Array.Empty<string>();
                if (previous.Length != 2 || previous[1] != Stamp(path))
                {
                    summary.Warnings.Add($"'{path}' exists and was not written by this program (or was changed since): kept. Use --overwrite to replace it.");
                    return;
                }
                if (previous[0] == signature)
                {
                    summary.Unchanged++;
                    return;
                }
            }

            using var bitmap = draw();
            if (options.Dpi != null)
                bitmap.SetResolution(options.Dpi.Value, options.Dpi.Value);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            Directory.CreateDirectory(Path.GetDirectoryName(record));
            File.WriteAllText(record, signature + "\n" + Stamp(path));
            summary.Written++;
            summary.Files.Add(path);
            log?.Invoke($"Saved '{path}'");
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            summary.Failures.Add($"{path}: {(ex is PathTooLongException ? FolderWalker.Explain(ex) : ex.Message)}");
            log?.Invoke($"FAILED: {path}: {ex.Message}");
        }
    }

    private static string Stamp(string path)
    {
        var file = new FileInfo(path);
        return $"{file.Length}|{file.LastWriteTimeUtc.Ticks}";
    }

    private static string Hash(string text)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text)), 0, 16).Replace("-", "");
    }

    public static string SeasonName(int? season) => season == 0 ? "Specials" : $"Season {season ?? 1:00}";

    private static readonly char[] Forbidden = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

    /// <summary>A title as a file name Windows accepts.</summary>
    public static string SafeName(string title)
    {
        var name = new string((title ?? "").Select(x => x < ' ' || Forbidden.Contains(x) ? '-' : x).ToArray()).Trim(' ', '.');
        if (name.Length > 90)
            name = name.Substring(0, 90).Trim(' ', '.');
        var stem = name.Split('.')[0].Trim().ToUpperInvariant();
        var reserved = stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL"
            || stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3]);
        return name.Length == 0 ? "untitled" : reserved ? "_" + name : name;
    }

    private static string Unique(HashSet<string> taken, string name)
    {
        var result = name;
        for (int i = 2; !taken.Add(result); i++)
            result = $"{name} ({i})";
        return result;
    }

    private class Report : IProgress<double>
    {
        private readonly Action<double> _handler;
        public Report(Action<double> handler) => _handler = handler;
        void IProgress<double>.Report(double value) => _handler(value);
    }
}
