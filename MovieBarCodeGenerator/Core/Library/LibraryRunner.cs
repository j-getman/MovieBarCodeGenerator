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
using MovieBarCodeGenerator.Core.Colour;
using MovieBarCodeGenerator.Core.Export;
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
    /// <summary>Gallery layout: one large disc per episode or film.</summary>
    Singles = 16,
    /// <summary>Gallery layout: a grid of discs per season.</summary>
    Discs = 32,
    // The exports, none of them part of All.
    /// <summary>A print per episode or film.</summary>
    Print = 64,
    /// <summary>Wallpapers per episode or film.</summary>
    Wallpapers = 128,
    /// <summary>A 4K still per episode or film and a video loop per season.</summary>
    Tv = 256,
    All = Strips | Seasons | Shows | Series | Singles | Discs,
}

public enum PictureKind { Item, Season, Show, Series }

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
    /// <summary>Print-like posters instead of the dark sheets.</summary>
    public bool Gallery { get; set; }
    public bool Dark { get; set; }
    public bool Labels { get; set; }
    /// <summary>See <see cref="RenderSettings.KeepShape"/>.</summary>
    public bool KeepShape { get; set; }
    /// <summary>Leave out openings and credits found to recur across the episodes of a season.</summary>
    public bool RemoveRepeats { get; set; }
    /// <summary>Null to leave colours as they are.</summary>
    public ColourSettings Colour { get; set; }
    /// <summary>Exports: leave out logos and end credits.</summary>
    public bool TrimForWall { get; set; }
    /// <summary>See <see cref="RenderSettings.Detail"/>; used by the exports.</summary>
    public double Detail { get; set; } = 1;
    public PrintSpec Print { get; set; } = new();
    public WallpaperSpec Wallpaper { get; set; } = new();
    public TvSpec Tv { get; set; } = new();
    /// <summary>Set for previews: the longest side an export is drawn with.</summary>
    internal int PreviewSide { get; set; } = 1600;
    /// <summary>Source overrides; only its matrix, range and HDR choices are used.</summary>
    public AnalysisSettings Source { get; set; }

    internal LibraryOptions Copy() => (LibraryOptions)MemberwiseClone();
}

public class LibraryItemResult
{
    public LibraryItem Item { get; set; }
    public LibraryGroup Group { get; set; }
    public FilmRange Range { get; set; }
    public bool FromCache { get; set; }
    /// <summary>Null if the file was read.</summary>
    public string Error { get; set; }
    /// <summary>Repeated parts to leave out, in the film's own times like Range.</summary>
    public IReadOnlyList<Cut> Cuts { get; set; } = Array.Empty<Cut>();
    internal Fingerprint Print { get; set; }

    /// <summary>Seconds that are drawn.</summary>
    public double Length => Range == null ? 0 : Math.Max(0, Cut.Map(Cuts, Range.End) - Cut.Map(Cuts, Range.Start));
}

/// <summary>One image the library run would make.</summary>
public class LibraryPicture
{
    /// <summary>Below the output folder.</summary>
    public string Path { get; set; }
    public PictureKind Kind { get; set; }
    public LibraryOutputs Output { get; set; }
    public LibraryGroup Group { get; set; }
    public int? Season { get; set; }
    public IReadOnlyList<LibraryItemResult> Items { get; set; }
    internal string Signature { get; set; }
    internal Func<Func<LibraryItemResult, PosterFilm>, Bitmap> Draw { get; set; }
    /// <summary>Filled by Draw with 16 bit colour.</summary>
    internal List<(Rectangle Area, PixelImage Picture)> Layers { get; } = new();
    /// <summary>Set for exports, which write their own file; <see cref="Draw"/> then only previews.</summary>
    internal Action<Func<LibraryItemResult, PosterFilm>, string, string> Write { get; set; }
    /// <summary>Filled by Draw with something to tell.</summary>
    internal string Note { get; set; }
}

public class LibraryPreview
{
    /// <summary>Null when there is nothing to show; Message then says why.</summary>
    public Bitmap Picture { get; set; }
    public string Message { get; set; }
    /// <summary>What is left out of the selected episode, when repeats are removed.</summary>
    public string Cuts { get; set; }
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
    private const int GalleryWidth = 2400;
    private const int GalleryHeight = 3000;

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
        FindRepeats(plan, options, results, log, cancellationToken);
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

    private static AnalysisSettings Settings(LibraryOptions options)
    {
        var result = new AnalysisSettings
        {
            SampleCount = options.SampleCount,
            RemoveBlackBars = options.RemoveBlackBars,
            KeyframesOnly = options.KeyframesOnly,
        };
        result.UseSource(options.Source);
        return result;
    }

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
                    if (options.RemoveRepeats && result.Group.Kind == GroupKind.Show)
                        result.Print = Fingerprint.Of(analysis);
                    lock (sync)
                    {
                        if (warning != null)
                            summary.Warnings.Add($"{name}: {warning}");
                        log?.Invoke($"{(cached ? "Cached" : "Analysed")}: {name}");
                        if (Shapes.Note(analysis) is { } note)
                            log?.Invoke($"{name}: {note}");
                        if (analysis.Warning != null)
                            log?.Invoke($"{name}: Warning: {analysis.Warning}");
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

    /// <summary>Openings and credits are looked for among the episodes of one season.</summary>
    private static void FindRepeats(
        LibraryPlan plan, LibraryOptions options, Dictionary<LibraryItem, LibraryItemResult> results,
        Action<string> log, CancellationToken cancellationToken)
    {
        if (!options.RemoveRepeats)
            return;

        foreach (var group in plan.Groups.Where(x => x.Kind == GroupKind.Show))
        {
            var episodes = group.Included.Where(results.ContainsKey).Select(x => results[x]).Where(x => x.Print != null);
            foreach (var season in episodes.GroupBy(x => x.Item.Season))
            {
                var list = season.ToList();
                var found = RepeatFinder.Find(list.Select(x => x.Print).ToList(), cancellationToken);
                for (int i = 0; i < list.Count; i++)
                {
                    // An episode switched off still helps to find the parts in the others.
                    if (!list[i].Item.KeepRepeats && found[i].Count > 0)
                        list[i].Cuts = found[i];
                    var name = list[i].Item.File.RelativePath;
                    log?.Invoke(list[i].Item.KeepRepeats ? $"Cuts in {name}: kept, as asked."
                        : $"Cuts in {name}: {Describe(found[i])}.");
                }
            }
        }
    }

    /// <summary>
    /// What a palette of these items is taken from: their scans, without what the ticks leave out.
    /// Films are not read; items not scanned yet are left out.
    /// </summary>
    public IReadOnlyList<PaletteFilm> PaletteFilms(
        LibraryOptions options, LibraryGroup group, IReadOnlyList<LibraryItem> items, bool trimCredits,
        CancellationToken cancellationToken = default)
    {
        var provider = new AnalysisProvider(_ffmpeg, _cache);
        var results = new Dictionary<LibraryItem, LibraryItemResult>();
        var films = new Dictionary<LibraryItem, PaletteFilm>();
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var analysis = provider.TryGetCached(item.File.FullPath, Settings(options));
            if (analysis == null)
                continue;
            var result = results[item] = new LibraryItemResult { Group = group, Item = item, Range = RangeOf(analysis, group, options, out _) };
            if (options.RemoveRepeats && group.Kind == GroupKind.Show)
                result.Print = Fingerprint.Of(analysis);
            films[item] = new PaletteFilm { Analysis = analysis, Range = result.Range, Name = item.Title };
        }

        var plan = new LibraryPlan { Root = "" };
        plan.Groups.Add(group);
        FindRepeats(plan, options, results, null, cancellationToken);
        foreach (var pair in films)
        {
            var cuts = results[pair.Key].Cuts.ToList();
            if (trimCredits)
                cuts.AddRange(CanvasTrim.Detect(pair.Value.Analysis));
            pair.Value.Cuts = cuts;
        }
        return films.Values.ToList();
    }

    private static string Clock(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    /// <summary>The times left out of one film, for the log and the window.</summary>
    private static string Describe(IReadOnlyList<Cut> cuts) =>
        cuts == null || cuts.Count == 0 ? "none" : string.Join(", ", cuts.Select(c => $"{Clock(c.Start)}-{Clock(c.End)}"));

    /// <summary>Every image of a plan, in the order they are made. Nothing is read or written here.</summary>
    public static IReadOnlyList<LibraryPicture> Pictures(
        LibraryPlan plan, LibraryOptions options, IReadOnlyDictionary<LibraryItem, LibraryItemResult> results,
        CancellationToken cancellationToken = default)
    {
        var pictures = new List<LibraryPicture>();
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in plan.Groups)
        {
            var items = group.Included.Where(results.ContainsKey).Select(x => results[x]).ToList();
            if (items.All(x => x.Error != null))
                continue;

            var folder = group.Kind == GroupKind.Film ? "Films" : Unique(folders, SafeName(group.DisplayName));
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string Base(LibraryItemResult result)
            {
                var target = group.Kind == GroupKind.Show ? Path.Combine(folder, SeasonName(result.Item.Season)) : folder;
                return Unique(names, Path.Combine(target, SafeName(result.Item.DisplayName)));
            }
            var bases = items.Where(x => x.Error == null).ToDictionary(x => x, Base);
            var seasons = items.GroupBy(x => x.Item.Season).ToList();
            var manySeasons = seasons.Count(x => x.Key != 0) > 1;

            void Add(LibraryPicture picture)
            {
                picture.Group = group;
                pictures.Add(picture);
            }

            foreach (var pair in bases)
            {
                foreach (var picture in Exports(group, pair.Key, pair.Value, manySeasons, options))
                    Add(picture);
            }

            if (options.Outputs.HasFlag(LibraryOutputs.Tv))
            {
                var parts = group.Kind == GroupKind.Show
                    ? seasons.Select(x => (Name: Path.Combine(folder, SeasonName(x.Key)), Items: x.Where(y => y.Error == null).ToList()))
                    : new[] { (Name: Path.Combine(folder, SafeName(group.DisplayName)), Items: items.Where(y => y.Error == null).ToList()) };
                foreach (var part in parts.Where(x => x.Items.Count > 0))
                {
                    foreach (var shape in options.Styles)
                        Add(Loop(group, part.Items, part.Name + shape.FileNameSuffix + "_loop.mp4", shape, manySeasons, options, cancellationToken));
                }
            }

            foreach (var style in options.Styles)
            {
                if (options.Outputs.HasFlag(LibraryOutputs.Strips))
                {
                    foreach (var pair in bases)
                        Add(Strip(pair.Key, pair.Value + style.FileNameSuffix + ".png", style, options));
                }

                var suffix = style.FileNameSuffix + (options.Gallery ? "_gallery.png" : ".png");
                if (group.Kind == GroupKind.Show)
                {
                    var seasonSheets = options.Outputs.HasFlag(LibraryOutputs.Seasons);
                    if (seasonSheets)
                    {
                        foreach (var season in seasons)
                        {
                            var picture = Sheet(group, season.ToList(), new[] { season.ToList() }, style, options, PictureKind.Season, cancellationToken);
                            picture.Path = Path.Combine(folder, SeasonName(season.Key)) + suffix;
                            picture.Season = season.Key;
                            picture.Output = LibraryOutputs.Seasons;
                            Add(picture);
                        }
                    }
                    // With one season the poster of the show would be that season's sheet over again.
                    if (options.Outputs.HasFlag(LibraryOutputs.Shows) && (manySeasons || !seasonSheets))
                    {
                        var picture = Sheet(group, items, seasons.Select(x => x.ToList()).ToList(), style, options, PictureKind.Show, cancellationToken);
                        picture.Path = Path.Combine(folder, SafeName(group.DisplayName) + " - all seasons") + suffix;
                        picture.Output = LibraryOutputs.Shows;
                        Add(picture);
                    }
                }
                else if (group.Kind == GroupKind.Series && options.Outputs.HasFlag(LibraryOutputs.Series))
                {
                    var picture = Sheet(group, items, new[] { items }, style, options, PictureKind.Series, cancellationToken);
                    picture.Path = Path.Combine(folder, SafeName(group.DisplayName) + " - series") + suffix;
                    picture.Output = LibraryOutputs.Series;
                    Add(picture);
                }
            }

            if (!options.Gallery)
                continue;
            if (options.Outputs.HasFlag(LibraryOutputs.Singles))
            {
                foreach (var pair in bases)
                    Add(Single(group, pair.Key, pair.Value + "_poster.png", manySeasons, options));
            }
            // With the disc style chosen, the season sheets above are these grids already.
            if (group.Kind == GroupKind.Show && options.Outputs.HasFlag(LibraryOutputs.Discs)
                && !(options.Outputs.HasFlag(LibraryOutputs.Seasons) && options.Styles.Any(x => x is DiscRenderer)))
            {
                foreach (var season in seasons)
                {
                    var picture = Sheet(group, season.ToList(), new[] { season.ToList() }, options.Styles.OfType<DiscRenderer>().FirstOrDefault() ?? new DiscRenderer(), options, PictureKind.Season, cancellationToken);
                    picture.Path = Path.Combine(folder, SeasonName(season.Key)) + "_discs.png";
                    picture.Season = season.Key;
                    picture.Output = LibraryOutputs.Discs;
                    Add(picture);
                }
            }
        }
        return pictures;
    }

    private static string Describe(IAnalysisRenderer style, LibraryOptions options) =>
        $"{style.Name}{(style is ICircular round && !StyleCatalog.All.Contains(style) ? "|" + round.Shape.Describe() : "")}|{options.Width}|{options.Height}|{options.BarWidth}|{options.Dpi}|{options.ProportionalWidth}|"
        + Settings(options).Describe()
        + (options.KeepShape ? "|keepshape" : "")
        + (options.Gallery ? $"|gallery|{options.Dark}|{options.Labels}" : "")
        + (options.Colour == null ? "" : "|colour|" + options.Colour);

    private static LibraryPicture Strip(LibraryItemResult result, string path, IAnalysisRenderer style, LibraryOptions options)
    {
        var picture = new LibraryPicture
        {
        Path = path,
        Kind = PictureKind.Item,
        Output = LibraryOutputs.Strips,
        Season = result.Item.Season,
        Items = new[] { result },
        Signature = Describe(style, options),
        };
        picture.Draw = load =>
        {
            var film = load(result);
            var settings = new RenderSettings
            {
                // In the gallery layout the size asked for is the posters'.
                Width = (options.Gallery ? null : options.Width) ?? StripWidth,
                Height = (options.Gallery ? null : options.Height) ?? StripHeight,
                BarWidth = options.BarWidth,
                Start = film.Range.Start,
                End = film.Range.End,
                Colour = options.Colour,
                KeepShape = options.KeepShape,
            };
            var pixels = style.Render(film.Analysis, settings);
            if (pixels.Deep != null)
                picture.Layers.Add((new Rectangle(0, 0, pixels.Width, pixels.Height), pixels));
            return pixels.ToBitmap();
        };
        return picture;
    }

    /// <summary>The picture of one film for a print, a screen or a television.</summary>
    private static PictureSource SourceFor(
        LibraryGroup group, LibraryItemResult result, PosterFilm film, IAnalysisRenderer shape, bool manySeasons,
        LibraryOptions options, Action<string> note)
    {
        var analysis = film.Analysis;
        var range = film.Range;
        if (options.TrimForWall)
        {
            analysis = CanvasTrim.Apply(analysis, ref range, out var cuts);
            note?.Invoke($"Cut from '{result.Item.File.RelativePath}': {CanvasTrim.Describe(cuts)}.");
        }
        return new PictureSource
        {
            Analysis = analysis,
            Range = range,
            Shape = shape,
            Colour = options.Colour,
            BarWidth = options.BarWidth,
            KeepShape = options.KeepShape,
            Detail = options.Detail,
            Poster = options.Gallery ? WordsFor(group, result.Item, manySeasons, options.Dark) : null,
        };
    }

    private static PosterWords WordsFor(LibraryGroup group, LibraryItem item, bool manySeasons, bool dark)
    {
        var (show, showYear) = PosterText.TitleAndYear(group.Title, group.PosterYear ?? group.Year?.ToString());
        var (title, year) = PosterText.TitleAndYear(item.Title, item.PosterYear ?? item.Year?.ToString() ?? showYear);
        var under = group.Subtitle;
        if (group.Kind == GroupKind.Show)
        {
            under ??= manySeasons && item.Season > 0 ? $"{show}  /  Season {item.Season}" : show;
            title = PosterText.EpisodeName(item) ?? title;
        }
        return new PosterWords { Title = title, Year = year, Under = under, Dark = dark };
    }

    /// <summary>Prints, wallpapers and 4K stills of one film.</summary>
    private static IEnumerable<LibraryPicture> Exports(
        LibraryGroup group, LibraryItemResult result, string name, bool manySeasons, LibraryOptions options)
    {
        LibraryPicture Picture(string path, LibraryOutputs output, string what, int width, int height, IAnalysisRenderer shape,
            Action<PictureSource, string> write)
        {
            var picture = new LibraryPicture
            {
                Path = path,
                Kind = PictureKind.Item,
                Output = output,
                Season = result.Item.Season,
                Items = new[] { result },
            };
            var words = options.Gallery ? WordsFor(group, result.Item, manySeasons, options.Dark) : null;
            picture.Signature = $"{what}|{width}|{height}|{Describe(shape, options)}|{options.TrimForWall}|{options.Detail}"
                + $"|{words?.Title}|{words?.Year}|{words?.Under}";
            picture.Write = (load, target, ffmpeg) =>
                write(SourceFor(group, result, load(result), shape, manySeasons, options, x => picture.Note = x), target);
            // For the preview: the same proportions, small.
            picture.Draw = load =>
            {
                var scale = Math.Min(1, (double)options.PreviewSide / Math.Max(width, height));
                var source = SourceFor(group, result, load(result), shape, manySeasons, options, null);
                return source.Render(Math.Max(16, (int)(width * scale)), Math.Max(16, (int)(height * scale))).ToBitmap();
            };
            return picture;
        }

        foreach (var shape in options.Styles)
        {
            if (options.Outputs.HasFlag(LibraryOutputs.Print))
            {
                var spec = options.Print;
                var layout = spec.Layout();
                yield return Picture($"{name}{shape.FileNameSuffix}_print.{spec.Format}", LibraryOutputs.Print,
                    $"print|{spec.Dpi}|{spec.Bleed}|{spec.Wrap}", layout.DrawWidth, layout.DrawHeight, shape,
                    (source, target) => spec.Export(source, target));
            }
            if (options.Outputs.HasFlag(LibraryOutputs.Wallpapers))
            {
                var spec = options.Wallpaper;
                foreach (var size in spec.All())
                {
                    var one = new WallpaperSpec { Quiet = spec.Quiet, QuietShare = spec.QuietShare, Black = spec.Black };
                    one.Sizes.Add(size);
                    yield return Picture($"{name}{shape.FileNameSuffix}_{size.Name}.png", LibraryOutputs.Wallpapers,
                        $"wallpaper|{spec.Quiet}|{spec.QuietShare}|{spec.Black}", size.Width, size.Height, shape,
                        (source, target) => one.Export(source, target, size));
                }
            }
            if (options.Outputs.HasFlag(LibraryOutputs.Tv))
            {
                var spec = options.Tv;
                yield return Picture($"{name}{shape.FileNameSuffix}_4k.png", LibraryOutputs.Tv, $"tv|{spec.Black}", spec.Width, spec.Height, shape,
                    (source, target) => source.Render(spec.Width, spec.Height, spec.Black).Save(target, OutputSpace.Srgb));
            }
        }
    }

    /// <summary>A loop for the television of all the films of one season (or folder).</summary>
    private static LibraryPicture Loop(
        LibraryGroup group, IReadOnlyList<LibraryItemResult> items, string path, IAnalysisRenderer shape, bool manySeasons,
        LibraryOptions options, CancellationToken cancellationToken)
    {
        var spec = options.Tv;
        var picture = new LibraryPicture { Path = path, Kind = PictureKind.Season, Output = LibraryOutputs.Tv, Season = items[0].Item.Season, Items = items };
        picture.Signature = $"loop|{spec.Width}|{spec.Height}|{spec.Seconds}|{spec.Fps}|{spec.Hevc}|{spec.Black}|{Describe(shape, options)}|{options.TrimForWall}|{options.Detail}";
        picture.Write = (load, target, ffmpeg) => spec.ExportLoop(ffmpeg, items.Count,
            (i, width, height) => SourceFor(group, items[i], load(items[i]), shape, manySeasons, options, null).Render(width, height, spec.Black),
            target, cancellationToken);
        return picture;
    }

    /// <summary>The poster size: what was asked for, a missing side following the 4:5 shape.</summary>
    public static GalleryLook LookOf(LibraryOptions options)
    {
        var width = options.Width ?? (options.Height == null ? GalleryWidth : OutputSize.Paired(options.Height.Value, 0.8, sideIsWidth: false));
        var height = options.Height ?? OutputSize.Paired(width, 0.8, sideIsWidth: true);
        return new GalleryLook { Width = width, Height = height, Dark = options.Dark, Labels = options.Labels, KeepShape = options.KeepShape, Colour = options.Colour };
    }

    private static LibraryPicture Single(
        LibraryGroup group, LibraryItemResult result, string path, bool manySeasons, LibraryOptions options)
    {
        var item = result.Item;
        var (show, showYear) = PosterText.TitleAndYear(group.Title, group.PosterYear ?? group.Year?.ToString());
        var (title, year) = PosterText.TitleAndYear(item.Title, item.PosterYear ?? item.Year?.ToString() ?? showYear);
        string under = null;
        if (group.Kind == GroupKind.Show)
        {
            under = group.Subtitle ?? (manySeasons && item.Season > 0 ? $"{show}  /  Season {item.Season}" : show);
            title = PosterText.EpisodeName(item) ?? title;
        }
        else
        {
            under = group.Subtitle;
        }
        var picture = new LibraryPicture
        {
            Path = path,
            Kind = PictureKind.Item,
            Output = LibraryOutputs.Singles,
            Season = item.Season,
            Items = new[] { result },
            Signature = Describe(options.Styles.OfType<DiscRenderer>().FirstOrDefault() ?? new DiscRenderer(), options) + $"|{title}|{year}|{under}",
        };
        picture.Draw = load =>
        {
            var look = LookOf(options);
            var bitmap = GalleryComposer.Single(load(result), title, year, under, look, options.Styles.OfType<DiscRenderer>().FirstOrDefault());
            picture.Layers.AddRange(look.Layers);
            return bitmap;
        };
        return picture;
    }

    private static LibraryPicture Sheet(
        LibraryGroup group, IReadOnlyList<LibraryItemResult> all, IReadOnlyList<List<LibraryItemResult>> seasons,
        IAnalysisRenderer style, LibraryOptions options, PictureKind kind, CancellationToken cancellationToken)
    {
        SheetRow Row(LibraryItemResult result, Func<LibraryItemResult, PosterFilm> load, string label) => new()
        {
            Title = label,
            Seconds = result.Length,
            Load = () => result.Error == null ? load(result) : null,
        };

        var picture = new LibraryPicture { Kind = kind, Items = all };
        if (options.Gallery)
        {
            var text = PosterText.For(group, all.Select(x => x.Item).ToList(), kind);
            picture.Signature = Describe(style, options) + $"|{text.Title}|{text.Side}|{text.Year}|{text.Count}";
            picture.Draw = load =>
            {
                var rows = all.Select((x, i) => Row(x, load,
                    style is DiscRenderer ? (x.Item.Episodes.Count > 0 ? x.Item.Episodes[0] : i + 1).ToString("00") : x.Item.DisplayName)).ToList();
                var look = LookOf(options);
                var bitmap = style is DiscRenderer
                    ? GalleryComposer.Discs(rows, text, look, cancellationToken, (DiscRenderer)style)
                    : GalleryComposer.Strips(rows, style, options.BarWidth, text, look, cancellationToken);
                picture.Layers.AddRange(look.Layers);
                return bitmap;
            };
            return picture;
        }

        var heading = kind == PictureKind.Season ? $"{group.DisplayName} - {SeasonName(all[0].Item.Season)}" : group.DisplayName;
        picture.Signature = Describe(style, options);
        picture.Draw = load =>
        {
            var sections = seasons.Select(season =>
            {
                var section = new SheetSection { Heading = kind == PictureKind.Show ? SeasonName(season[0].Item.Season) : null };
                section.Rows.AddRange(season.Select(x => Row(x, load, x.Item.DisplayName)));
                return section;
            }).ToList();
            return PosterComposer.Sheet(sections, style, options.Width ?? PosterWidth, options.Height, options.BarWidth,
                heading, options.ProportionalWidth, cancellationToken, options.Colour);
        };
        return picture;
    }

    private static PosterFilm Film(LibraryItemResult result, MovieAnalysis analysis)
    {
        var start = Cut.Map(result.Cuts, result.Range.Start);
        var end = Cut.Map(result.Cuts, result.Range.End);
        // Never leave nothing: a film made of repeats alone is drawn whole.
        var cut = end - start > 1;
        return new PosterFilm
        {
            Title = result.Item.DisplayName,
            Analysis = cut ? Cut.Apply(analysis, result.Cuts) : analysis,
            Range = cut ? new FilmRange(start, end) : result.Range,
        };
    }

    private void Draw(
        LibraryPlan plan, LibraryOptions options, Dictionary<LibraryItem, LibraryItemResult> results,
        LibrarySummary summary, CancellationToken cancellationToken, Action<string> log)
    {
        foreach (var picture in Pictures(plan, options, results, cancellationToken))
        {
            Image(Path.Combine(options.OutputFolder, picture.Path), picture, options, summary, log, cancellationToken,
                result => Load(result, options, cancellationToken));
        }
    }

    private PosterFilm Load(LibraryItemResult result, LibraryOptions options, CancellationToken cancellationToken)
    {
        try
        {
            var analysis = new AnalysisProvider(_ffmpeg, _cache)
                .GetAnalysis(result.Item.File.FullPath, Settings(options), cancellationToken);
            return Film(result, analysis);
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException($"'{result.Item.File.RelativePath}' could not be read again: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// The picture of one episode or film, one season, or a whole show or series, from cached scans only.
    /// </summary>
    /// <param name="maxSide">The picture is composed no larger than this, with the proportions of the real one.</param>
    public LibraryPreview Preview(
        LibraryPlan plan, LibraryOptions options, LibraryGroup group, int? season, LibraryItem item, int maxSide,
        CancellationToken cancellationToken = default)
    {
        var provider = new AnalysisProvider(_ffmpeg, _cache);
        var single = new LibraryPlan { Root = plan.Root };
        single.Groups.Add(group);
        if (item != null)
            item = group.Items.First(x => x.File == item.File);

        var results = new Dictionary<LibraryItem, LibraryItemResult>();
        var missing = new HashSet<LibraryItem>();
        var stale = false;
        foreach (var x in group.Items.Where(x => x.Include && group.Include || x == item))
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Other seasons are not needed to draw one.
            if (season != null && item == null && x.Season != season)
                continue;
            if (item != null && x != item && (x.Season != item.Season || !options.RemoveRepeats))
                continue;
            var result = results[x] = new LibraryItemResult { Group = group, Item = x };
            try
            {
                var analysis = provider.TryGetCached(x.File.FullPath, Settings(options));
                if (analysis == null)
                {
                    missing.Add(x);
                    result.Error = "not scanned yet";
                    stale |= _cache.HasEarlier(x.File.FullPath, Settings(options)) || _cache.Has(x.File.FullPath, Settings(options));
                    continue;
                }
                result.Range = RangeOf(analysis, group, options, out _);
                if (options.RemoveRepeats && group.Kind == GroupKind.Show)
                    result.Print = Fingerprint.Of(analysis);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            {
                missing.Add(x);
                result.Error = ex.Message;
            }
        }

        var wanted = item != null ? results.Keys.Where(x => x == item).ToList()
            : results.Keys.Where(x => season == null || x.Season == season).ToList();
        if (wanted.Count == 0)
            return new LibraryPreview { Message = "Nothing ticked here." };
        if (wanted.Any(missing.Contains))
        {
            return new LibraryPreview
            {
                Message = stale ? "Scanned by an earlier version: Make images scans it again; HDR films and films that change shape are read differently now."
                    : wanted.Count == 1 ? "Not scanned yet with these settings." : $"Not scanned yet with these settings: {wanted.Count(missing.Contains)} of {wanted.Count} files.",
            };
        }
        FindRepeats(single, options, results, null, cancellationToken);

        var scaled = Scaled(options, maxSide);
        var pictures = Pictures(single, scaled, results, cancellationToken);
        // Pictures made from the ticked outputs come first, then whatever there is.
        var every = scaled.Copy();
        every.Outputs = LibraryOutputs.All;
        var candidates = pictures.Concat(Pictures(single, every, results, cancellationToken)).ToList();

        LibraryPicture chosen;
        if (item != null || group.Kind == GroupKind.Film)
        {
            var target = item ?? wanted[0];
            var own = candidates.Where(x => x.Kind == PictureKind.Item && x.Items[0].Item == target).ToList();
            chosen = own.FirstOrDefault(x => x.Output == LibraryOutputs.Singles) ?? own.FirstOrDefault();
        }
        else if (season != null)
        {
            chosen = candidates.FirstOrDefault(x => x.Kind == PictureKind.Season && x.Season == season);
        }
        else
        {
            chosen = candidates.FirstOrDefault(x => x.Kind == PictureKind.Show || x.Kind == PictureKind.Series)
                ?? candidates.FirstOrDefault(x => x.Kind == PictureKind.Season && x.Season != 0);
        }
        if (chosen == null)
            return new LibraryPreview { Message = "No picture is made of this." };

        return new LibraryPreview
        {
            Cuts = item == null || !options.RemoveRepeats || group.Kind != GroupKind.Show ? null
                : item.KeepRepeats ? "kept" : Describe(results[item].Cuts),
            Picture = chosen.Draw(result => Film(result, provider.TryGetCached(result.Item.File.FullPath, Settings(options))
                ?? throw new IOException("Not scanned yet."))),
        };
    }

    /// <summary>The same options at a smaller size of the same shape.</summary>
    private static LibraryOptions Scaled(LibraryOptions options, int maxSide)
    {
        var result = options.Copy();
        result.PreviewSide = maxSide;
        // Windows do not manage colour: previews are shown in sRGB.
        if (result.Colour != null)
        {
            var shown = result.Colour.Copy();
            shown.Space = OutputSpace.Srgb;
            shown.Depth = 8;
            result.Colour = shown.OrNull();
        }
        if (options.Gallery)
        {
            var look = LookOf(options);
            var factor = Math.Min(1, (double)maxSide / Math.Max(look.Width, look.Height));
            result.Width = Math.Max(1, (int)Math.Round(look.Width * factor));
            result.Height = Math.Max(1, (int)Math.Round(look.Height * factor));
        }
        else
        {
            var width = options.Width ?? PosterWidth;
            var factor = Math.Min(1, (double)maxSide / Math.Max(width, options.Height ?? 0));
            result.Width = Math.Max(1, (int)Math.Round(width * factor));
            result.Height = options.Height == null ? null : Math.Max(1, (int?)Math.Round(options.Height.Value * factor) ?? 1);
        }
        return result;
    }

    /// <summary>
    /// Draw and save one image, unless it is already what would be drawn. An existing file is only replaced
    /// if it is one this program wrote and nobody changed since, or with Overwrite.
    /// </summary>
    private void Image(
        string path, LibraryPicture picture, LibraryOptions options,
        LibrarySummary summary, Action<string> log, CancellationToken cancellationToken,
        Func<LibraryItemResult, PosterFilm> load)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var what = new StringBuilder(picture.Signature);
            foreach (var result in picture.Items)
            {
                var file = new FileInfo(result.Item.File.FullPath);
                what.Append($"\n{result.Item.DisplayName}|{result.Item.Season}|{file.Name}|{(file.Exists ? file.Length : 0)}|"
                    + $"{(file.Exists ? file.LastWriteTimeUtc.Ticks : 0)}|{result.Range?.Start:0.###}|{result.Range?.End:0.###}|{result.Error != null}");
                foreach (var cut in result.Cuts)
                    what.Append($"|cut {cut.Start:0.###}-{cut.End:0.###}");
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

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            if (picture.Write != null)
            {
                picture.Write(load, path, _ffmpeg.FfmpegExecutablePath);
            }
            else
            {
                picture.Layers.Clear();
                using var bitmap = picture.Draw(load);
                ImageWriter.Save(bitmap, path, options.Colour, options.Dpi, picture.Layers);
                picture.Layers.Clear();
            }
            if (picture.Note != null)
                log?.Invoke(picture.Note);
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
