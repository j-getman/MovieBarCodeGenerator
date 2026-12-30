//Copyright 2011-2021 Melvyn Laily
//https://zerowidthjoiner.net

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

using Mono.Options;
using MovieBarCodeGenerator.Core;
using MovieBarCodeGenerator.Core.Analysis;
using MovieBarCodeGenerator.Core.Colour;
using MovieBarCodeGenerator.Core.Library;
using MovieBarCodeGenerator.Core.Export;
using System.Globalization;
using MovieBarCodeGenerator.Core.Rendering;
using PhotoSauce.MagicScaler;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MovieBarCodeGenerator.CLI;

public class CLIBatchProcessor
{
    private readonly BarCodeParametersValidator _barCodeParametersValidator = new();
    private readonly FfmpegWrapper _ffmpegWrapper = new("ffmpeg.exe");
    private readonly ImageStreamProcessor _imageProcessor = new();

    public async Task ProcessAsync(string[] args)
    {
        var arguments = new RawArguments();
        var allRawInputs = new List<string>();

        var options = new OptionSet();

        options.Add("?|help",
            "Show this help message.",
            x => ShowHelp(options));

        options.Add("in=|input=",
            @"Accepted inputs:
- a file path
- a directory path
- a file pattern (simple '?' and '*' wildcards are accepted)
- a directory path followed by a file pattern
- an url
This parameter can be set multiple times.",
            x => allRawInputs.Add(x));

        options.Add("out=|output=",
            "Output file or directory. Default: current directory, same name as the input file.",
            x => arguments.RawOutput = x);

        options.Add("x|overwrite",
            "If set, existing files will be overwritten instead of being ignored.",
            x => arguments.Overwrite = true);

        options.Add("r|recursive",
            "If set, input is browsed recursively.",
            x => arguments.Recursive = true);

        options.Add("w=|width=",
            $"Width of the output image. Default: {RawArguments.DefaultWidth}",
            x => { arguments.RawWidth = x; arguments.WidthSpecified = true; });

        options.Add("h=|H=|height=",
            "Height of the output image. If this argument is not set, the input height will be used.",
            x => arguments.RawHeight = x);

        options.Add("size=",
            "Output size: WIDTHxHEIGHT in pixels, a paper size followed by in, cm or mm (e.g. 12x8in), or one of: "
            + string.Join(", ", OutputSize.PresetNames)
            + ".\n--width and --height take precedence.",
            x => arguments.RawSize = x);

        options.Add("dpi=",
            $"Resolution written in the image file, and used to convert paper sizes. Default for paper sizes: {OutputSize.DefaultPrintDpi}",
            x => arguments.RawDpi = x);

        options.Add("b=|barwidth=|barWidth=",
            $"Width of each bar in the output image. Default: {RawArguments.DefaultBarWidth}",
            x => arguments.RawBarWidth = x);

        options.Add("normal",
            "Generate a normal barcode.\nDefaults to True.\n(Use --normal- to set it to False)",
            x => { arguments.GenerateNormal = x != null; arguments.NormalSpecified = true; });

        options.Add("normal-smoothed",
            "Generate a normal smoothed barcode.\nDefaults to False.",
            x => arguments.GenerateNormalSmoothed = x != null);

        options.Add("legacy",
            "Generate a legacy barcode.\nDefaults to False.",
            x => arguments.GenerateLegacy = x != null);

        options.Add("legacy-smoothed",
            "Generate a legacy smoothed barcode.\nDefaults to False.",
            x => arguments.GenerateLegacySmoothed = x != null);

        options.Add("crop",
            "Detect and remove black bars (letterbox, pillarbox).\nDefaults to False.",
            x => arguments.RemoveBlackBars = x != null);

        options.Add("keep-shape",
            "With --crop, for films that change shape: columns and slit scan leave the bars of those shots empty.",
            x => arguments.KeepShape = x != null);

        options.Add("fast",
            "Only decode keyframes. Much faster, but each bar shows the keyframe nearest to it.\nDefaults to False.",
            x => arguments.Fast = x != null);

        options.Add("trim-start=",
            "Leave out the beginning of the film: seconds, m:ss or h:mm:ss.",
            x => arguments.RawTrimStart = x);

        options.Add("trim-end=",
            "Leave out the end of the film: seconds, m:ss or h:mm:ss.",
            x => arguments.RawTrimEnd = x);

        options.Add("skip-credits",
            "Try to detect and leave out a dark introduction and the end credits.\nDefaults to False.",
            x => arguments.SkipCredits = x != null);

        options.Add("remove-repeats",
            "With --library: find openings and credits that recur across the episodes of a season and leave them out. "
            + "What is cut is listed; add 'cuts = no' for an episode in the corrections file to keep it whole.\nDefaults to False.",
            x => arguments.RemoveRepeats = x != null);

        options.Add("style=|shape=",
            "The shape, with any --color. Also generate these shapes from a cached analysis of the film (comma separated, or 'all'): "
            + string.Join(", ", StyleCatalog.All.Select(x => x.Name))
            + ".\nThe normal barcode is then only generated if --normal is given.",
            x => arguments.RawStyles = arguments.RawStyles == null ? x : arguments.RawStyles + "," + x);

        options.Add("poster",
            "Put all the inputs (a season for instance) on one image, one titled barcode each, in the first --style (columns by default).",
            x => arguments.Poster = x != null);

        options.Add("compare",
            "Put exactly two inputs face to face on one image, in the first --style (columns by default).",
            x => arguments.Compare = x != null);

        options.Add("heading=",
            "Title written at the top of a --poster.",
            x => arguments.Heading = x);

        options.Add("layout=",
            "'plain' (default), 'gallery': a print-like poster on white, 'credits': title, year, art, director and cast with a strip of the film as signature, "
            + "'print' (as --print) or 'wallpaper'. With gallery and --poster, strips of all the inputs "
            + "(a grid with --style=disc); with --library, season, show and series posters and one disc per film; "
            + "otherwise one disc per input. Default size: 2400x3000.",
            x =>
            {
                switch (x.ToLowerInvariant())
                {
                    case "print": arguments.Print = true; break;
                    case "wallpaper": arguments.RawWallpaper ??= "4k"; break;
                    default: arguments.RawLayout = x; break;
                }
            });

        foreach (var (option, help) in new[]
        {
            ("director", "With --layout=credits, as are the options that follow. Words not given come from the .nfo beside the film (title and year else from its name); "
                + "an empty value leaves a line out. --heading gives the title and --year the year."),
            ("writer", "Writer."),
            ("cast", "Cast, names separated by ';'."),
            ("plot", "A short plot."),
            ("quote", "A line at the top."),
            ("rating", "A rating, as plain text."),
            ("art", "A picture file of yours as the art, instead of the film's shape."),
            ("title-image", "A picture file of yours in place of the typed title."),
            ("paper", "Paper: " + string.Join(", ", CreditsInfo.Papers.Select(x => "'" + x.Name + "'")) + ". Defaults to Off-white."),
        })
        {
            var key = option;
            options.Add(key + "=", help, x => arguments.CreditWords[key] = x);
        }

        options.Add("animate=",
            "A loop for each input, as MP4: 'unfold' (a bar of the strip opens into its moment and folds back) or 'compress' "
            + "(moments are squeezed one after another into the picture). Logos and end credits are left out unless --keep-credits is given.",
            x => arguments.Animate = x);

        options.Add("animate-seconds=",
            "Length of the loop, 10 to 120 seconds. Defaults to 30.",
            x => arguments.AnimateSeconds = x);

        options.Add("animate-size=",
            "'1080p' (default) or '4k'.",
            x => arguments.AnimateSize = x);

        options.Add("moments=",
            "For --animate=unfold: the moments, as times such as 0:12:30,0:47:05. Picked if not given.",
            x => arguments.Moments = x);

        options.Add("background=",
            "With --layout=gallery: white (default) or black.",
            x => arguments.RawBackground = x);

        options.Add("labels",
            "With --layout=gallery: write each film's name under its strip.",
            x => arguments.Labels = x != null);

        options.Add("subtitle=",
            "With --layout=gallery: the small line, top right on a --poster (e.g. 'Season 1') or under the name on a single disc.",
            x => arguments.Subtitle = x);

        options.Add("year=",
            "With --layout=gallery: the year to print. Left out if not given.",
            x => arguments.Year = x);

        options.Add("color=|colour=",
            "Color of styles and posters: a preset saved in the window, or settings such as "
            + "exposure=0.5,contrast=10,black=0,white=0,saturation=10,vibrance=20,temperature=-5,tint=0,"
            + "from=vivid (average, vivid, dominant, median; smooth and shots only),mix=srgb (linear, srgb, oklab),"
            + "space=p3 (srgb, p3, adobergb),depth=16. An --out ending in .tif gives a 16 bit TIFF. "
            + "Implies --style=columns if no style is given.",
            x => arguments.RawColour = x);

        options.Add("color-preset=|colour-preset=",
            "A color by name, for any shape: Canvas, Canvas-Vivid or a preset saved in the window. --color settings are applied over it.",
            x => arguments.ColourPreset = x);

        options.Add("canvas-print",
            "A strip for the wall: smooth shape, black bars removed, logos and end credits left out (they are listed), "
            + "the Canvas color, no words, a 40x16in print. --shape, --color-preset and --size override each of these.",
            x => arguments.CanvasPrint = x != null);

        options.Add("print:",
            "Print each input at the true size: --print=SIZE or --size, in inches, cm or mm (default 40x16in), --dpi, --bleed, --wrap. "
            + "The --out extension picks png, tif (16 bit with depth=16) or pdf.",
            x => (arguments.Print, arguments.RawPrintSize) = (true, x));

        options.Add("bleed=",
            "With --print: inches drawn beyond each edge and trimmed off.",
            x => arguments.RawBleed = x);

        options.Add("wallpaper=",
            "Wallpapers of each input, comma separated: WIDTHxHEIGHT, monitors (this PC's, and one spanning them) or "
            + string.Join(", ", WallpaperSpec.Presets.Select(x => x.Name)) + ". --out is a folder.",
            x => arguments.RawWallpaper = x);

        options.Add("quiet=",
            "With --wallpaper: darken a side for desktop icons: left, right, top or bottom, e.g. left:25 (percent).",
            x => arguments.RawQuiet = x);

        options.Add("oled",
            "With --wallpaper or --tv: pure black around discs, rings and spirals.",
            x => arguments.Oled = x != null);

        options.Add("tv",
            "For a television: a 4K still of each input and one seamless MP4 loop of them all. --out is a folder. " + TvSpec.HowToPlay,
            x => arguments.Tv = x != null);

        options.Add("tv-seconds=",
            "With --tv: how long each picture stays. Default: 20.",
            x => arguments.RawTvSeconds = x);

        options.Add("tv-fps=",
            "With --tv: 24 or 30 (default).",
            x => arguments.RawTvFps = x);

        options.Add("hevc",
            "With --tv: HEVC with 10 bits instead of H.264.",
            x => arguments.Hevc = x != null);

        options.Add("keep-credits",
            "With --canvas-print: do not leave out logos and end credits.",
            x => arguments.KeepCredits = x != null);

        options.Add("wrap=",
            "A mirrored margin round the picture for stretched canvas, in inches. Needs a print size or --dpi.",
            x => arguments.RawWrap = x);

        options.Add("bar-detail=",
            "Smooth shape: 100 for bars of --barwidth (default), 0 for one bar per shot, in between for fewer, wider bars.",
            x => arguments.RawDetail = x);

        options.Add("arc=",
            "Disc and rings: how much of the circle, 30 to 360 degrees.",
            x => arguments.Circle["arc"] = x);

        options.Add("start-angle=",
            "Disc and rings: where the circle or its part starts, in degrees clockwise from the top.",
            x => arguments.Circle["start"] = x);

        options.Add("direction=",
            "Disc, rings, spiral: cw or ccw around; out (default) or in for time from the center out or from the outside in.",
            x => arguments.Circle["direction"] = x);

        options.Add("hole=",
            "Disc, rings, spiral: the empty center, 0 to 90 percent of the radius.",
            x => arguments.Circle["hole"] = x);

        options.Add("framing=",
            "Rings and spiral: whole (default), close (center near a corner), sweep (center far outside) or free.",
            x => arguments.Circle["framing"] = x);

        options.Add("center=",
            "With --framing free: the center as x,y in percent of width and height; may lie outside 0 to 100.",
            x => arguments.Circle["center"] = x);

        options.Add("zoom=",
            "With a filling --framing: 1 as framed, more looks closer (0.2 to 8).",
            x => arguments.Circle["zoom"] = x);

        options.Add("palette:",
            "Write the striking colors of the film(s), 4 to 8 (default 6), as png, ase, gpl, css and json next to --out. "
            + "Several inputs give one palette. Logos and end credits are left out unless --keep-credits.",
            x => arguments.Palette = x ?? "6");

        options.Add("palette-striking=",
            "With --palette: 0 for the most common colors to 100 for the most striking (default 80).",
            x => arguments.PaletteStriking = x);

        options.Add("source-matrix=",
            "For wrongly tagged files: bt601, bt709 or bt2020. Needs a new scan.",
            x => arguments.Source.Matrix = x);

        options.Add("source-range=",
            "For wrongly tagged files: limited or full. Needs a new scan.",
            x => arguments.Source.Range = x);

        options.Add("tonemap=",
            "HDR films: mobius (default), hable (the older, darker look), reinhard, or bt2390 (needs FFmpeg with libplacebo). Needs a new scan.",
            x => arguments.Source.ToneMap = x);

        options.Add("peak=",
            "HDR films: peak brightness in nits, if the file is wrong or silent. Not used by bt2390. Needs a new scan.",
            x => arguments.RawPeak = x);

        options.Add("hdr-white=",
            "HDR films: the level shown as white, in nits, 100 to 400 (default 203); lower is brighter. Needs a new scan.",
            x => arguments.RawWhite = x);

        options.Add("library=",
            "Make images for a whole folder of TV shows and films (Plex or Jellyfin style). "
            + "Uses --style, --size, --crop, --skip-credits, --trim-start/--trim-end (credits of every episode), --out (a folder). "
            + "Nothing is ever written in the library.",
            x => arguments.Library = x);

        options.Add("plan",
            "With --library: only show what was found and what would be made, and write a corrections file to edit.",
            x => arguments.PlanOnly = x != null);

        options.Add("make=",
            "With --library: which images, comma separated: strips, seasons, shows, series, singles and discs (gallery only), all (default), and print, wallpapers, tv (exports, set by --print, --wallpaper, --tv).",
            x => arguments.RawMake = x);

        options.Add("widths=",
            "With --library: 'equal' (default) or 'runtime' for strips as long as their film on sheets and posters.",
            x => arguments.RawWidths = x);

        options.Add("prefer=",
            "With --library: which of two copies to keep: largest (default), smallest, or a word in the name such as 1080p.",
            x => arguments.Prefer = x);

        options.Add("jobs=",
            "With --library: how many files are read at once. Default: 2 (1 is kinder to a slow network share).",
            x => arguments.RawJobs = x);

        options.Add("low-priority",
            "With --library: run FFmpeg at low priority, for runs that should not get in the way.",
            x => arguments.LowPriority = x != null);

        options.Add("samples=",
            $"Number of frames sampled for --style. Default: {AnalysisSettings.DefaultSampleCount}",
            x => arguments.RawSamples = x);

        options.Add("cache-dir=",
            "Where analyses are cached. Default: a folder in the local application data.",
            x => arguments.CacheDirectory = x);

        options.Add("no-cache",
            "Do not read or write the analysis cache.",
            x => arguments.NoCache = true);

        try
        {
            options.Parse(args);
        }
        catch (OptionException ex)
        {
            Console.WriteLine($"Error: {ex.Message}\n");
            ShowHelp(options);
            return;
        }

        try
        {
            ApplyCanvas(arguments);
        }
        catch (ParameterValidationException ex)
        {
            Fail($"Error: {ex.Message}\n");
            return;
        }
        try
        {
            arguments.Styles = CircleOptions.Apply(StyleCatalog.Parse(arguments.RawStyles ?? ""), arguments.Circle);
        }
        catch (Exception ex) when (ex is ArgumentException || ex is ParameterValidationException)
        {
            Fail($"Error: {ex.Message}\n");
            return;
        }
        try
        {
            ApplyColour(arguments);
        }
        catch (Exception ex) when (ex is ParameterValidationException || ex is IOException || ex is UnauthorizedAccessException)
        {
            Fail($"Error: {ex.Message}\n");
            return;
        }
        if (arguments.Styles.Any() && !arguments.NormalSpecified)
        {
            arguments.GenerateNormal = false;
        }

        try
        {
            ApplySize(arguments);
        }
        catch (ParameterValidationException ex)
        {
            Fail($"Error: {ex.Message}\n");
            return;
        }

        try
        {
            ApplyLayout(arguments);
        }
        catch (ParameterValidationException ex)
        {
            Fail($"Error: {ex.Message}\n");
            return;
        }

        if (arguments.Library != null)
        {
            try
            {
                await Task.Run(() => ProcessLibrary(arguments));
            }
            catch (Exception ex) when (ex is ParameterValidationException || ex is IOException || ex is UnauthorizedAccessException
                || ex is ArgumentException || ex is NotSupportedException)
            {
                Fail($"Error: {ex.Message}");
            }
            return;
        }

        if (arguments.RawHeight == null)
        {
            arguments.UseInputHeight = true;
        }

        var fileSystemService = new FileSystemService();
        var expandedInputFileList = CLIUtils.GetExpandedAndValidatedFilePaths(fileSystemService, allRawInputs, arguments.Recursive).ToList();

        if (expandedInputFileList.Any() && arguments.Palette != null)
        {
            try
            {
                await Task.Run(() => CreatePalette(arguments, expandedInputFileList));
            }
            catch (Exception ex) when (ex is ParameterValidationException || ex is IOException || ex is UnauthorizedAccessException
                || ex is ArgumentException || ex is InvalidDataException || ex is FormatException)
            {
                Fail($"Error: {ex.Message}");
            }
            return;
        }

        if (expandedInputFileList.Any() && (arguments.Print || arguments.Wallpaper != null || arguments.Tv))
        {
            try
            {
                await Task.Run(() => Export(arguments, expandedInputFileList));
            }
            catch (Exception ex)
            {
                Fail($"Error: {ex.Message}");
            }
        }
        else if (expandedInputFileList.Any() && arguments.Animate != null)
        {
            foreach (var file in expandedInputFileList)
            {
                try
                {
                    await Task.Run(() => CreateAnimation(arguments, file));
                }
                catch (Exception ex)
                {
                    Fail($"Error processing file '{file}': {ex.Message}\nSkipping file...");
                }
            }
        }
        else if (expandedInputFileList.Any() && arguments.CreditsLayout)
        {
            foreach (var file in expandedInputFileList)
            {
                try
                {
                    await Task.Run(() => CreateCredits(arguments, file));
                }
                catch (Exception ex)
                {
                    Fail($"Error processing file '{file}': {ex.Message}\nSkipping file...");
                }
            }
        }
        else if (expandedInputFileList.Any() && arguments.Gallery && !arguments.Poster && !arguments.Compare)
        {
            foreach (var file in expandedInputFileList)
            {
                try
                {
                    await Task.Run(() => CreateSingle(arguments, file));
                }
                catch (Exception ex)
                {
                    Fail($"Error processing file '{file}': {ex.Message}\nSkipping file...");
                }
            }
        }
        else if (expandedInputFileList.Any() && (arguments.Poster || arguments.Compare))
        {
            try
            {
                await Task.Run(() => CreatePoster(arguments, expandedInputFileList));
            }
            catch (Exception ex)
            {
                Fail($"Error: {ex.Message}");
            }
        }
        else if (expandedInputFileList.Any())
        {
            foreach (var file in expandedInputFileList)
            {
                arguments.RawInput = file; // FIXME: copy instead of changing in place...
                try
                {
                    await DealWithOneInputFileAsync(arguments);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error processing file '{file}': {ex}\nSkipping file...");
                    if (arguments.Styles.Any())
                        Environment.ExitCode = 1;
                }
            }
        }
        else
        {
            Console.WriteLine("No input.");
        }

        Console.WriteLine($"Exiting...");
    }

    private static void ApplySize(RawArguments arguments)
    {
        int? dpi = null;
        if (arguments.RawDpi != null)
        {
            if (!int.TryParse(arguments.RawDpi, out var value))
            {
                throw new ParameterValidationException("Invalid resolution.");
            }
            dpi = value;
        }

        if (arguments.RawSize == null)
        {
            // Nothing to convert, only check the range and remember it.
            arguments.Dpi = dpi == null ? null : OutputSize.Parse("1x1", dpi).Dpi;
            return;
        }

        var size = OutputSize.Typed(arguments.RawSize, dpi);
        arguments.Dpi = size.Dpi;
        if (!arguments.WidthSpecified)
        {
            arguments.RawWidth = size.Width.ToString();
        }
        arguments.RawHeight ??= size.Height.ToString();
    }

    /// <summary>
    /// For the modes added since the original tool: the message, and an exit code scripts can see.
    /// </summary>
    private static void Fail(string message)
    {
        Console.WriteLine(message);
        Environment.ExitCode = 1;
    }

    private static void ApplyLayout(RawArguments arguments)
    {
        switch ((arguments.RawLayout ?? "classic").ToLowerInvariant())
        {
            case "classic":
            case "plain": break;
            case "gallery": arguments.Gallery = true; break;
            case "credits": break;
            default: throw new ParameterValidationException("--layout is 'plain', 'gallery', 'credits', 'print' or 'wallpaper'.");
        }
        if (arguments.CreditsLayout && (arguments.Poster || arguments.Compare || arguments.Library != null))
            throw new ParameterValidationException("--layout=credits makes one poster per film: not with --poster, --compare or --library.");
        if (!arguments.CreditsLayout && arguments.CreditWords.Count > 0)
            throw new ParameterValidationException($"--{arguments.CreditWords.Keys.First()} goes with --layout=credits.");
        switch ((arguments.RawBackground ?? "white").ToLowerInvariant())
        {
            case "white": break;
            case "black": arguments.Dark = true; break;
            default: throw new ParameterValidationException("--background is 'white' or 'black'.");
        }
    }

    /// <summary>Fill in what --canvas-print stands for, and read the margin and bar detail.</summary>
    private static void ApplyCanvas(RawArguments arguments)
    {
        double Number(string value, double most, string error) =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number >= 0 && number <= most
                ? number : throw new ParameterValidationException(error);

        if (arguments.RawWrap != null)
            arguments.Wrap = Number(arguments.RawWrap, WrapMargin.MostInches, $"--wrap is from 0 to {WrapMargin.MostInches} inches.");
        if (arguments.RawDetail != null)
        {
            arguments.Detail = Number(arguments.RawDetail, 100, "--bar-detail is from 0 to 100.") / 100;
            arguments.RawStyles ??= CanvasPrint.Shape;
        }
        if (arguments.RawBleed != null)
            arguments.Bleed = Number(arguments.RawBleed, PrintSpec.MostBleed, $"--bleed is from 0 to {PrintSpec.MostBleed} inch.");

        if (arguments.RawWallpaper != null)
        {
            var spec = new WallpaperSpec { Black = arguments.Oled };
            spec.Add(arguments.RawWallpaper, WallpaperSpec.ReadMonitors);
            if (arguments.RawQuiet != null)
                spec.SetQuiet(arguments.RawQuiet);
            arguments.Wallpaper = spec;
        }
        if (arguments.Tv)
        {
            arguments.TvSpec = new TvSpec { Hevc = arguments.Hevc, Black = arguments.Oled };
            if (arguments.RawTvSeconds != null)
                arguments.TvSpec.Seconds = Number(arguments.RawTvSeconds, 600, "--tv-seconds is from 4 to 600.");
            if (arguments.RawTvFps != null)
                arguments.TvSpec.Fps = (int)Number(arguments.RawTvFps, 30, "--tv-fps is 24 or 30.");
            arguments.TvSpec.Check();
        }

        if (arguments.RawPrintSize != null)
        {
            if (arguments.RawSize != null && !string.Equals(arguments.RawSize, arguments.RawPrintSize, StringComparison.OrdinalIgnoreCase))
                throw new ParameterValidationException("Give the print size once: --print=SIZE or --size.");
            // Refuses what is not a size.
            OutputSize.Typed(arguments.RawPrintSize);
            arguments.RawSize = arguments.RawPrintSize;
        }
        if (arguments.CanvasPrint)
        {
            arguments.Print = true;
            arguments.RawStyles ??= CanvasPrint.Shape;
            arguments.RemoveBlackBars = true;
            arguments.ColourPreset ??= CanvasPrint.Color;
        }
        if (arguments.Animate != null)
        {
            arguments.RawStyles ??= "columns";
            arguments.Motion = new MotionSpec
            {
                Kind = arguments.Animate.ToLowerInvariant(),
                Moments = MotionSpec.ReadMoments(arguments.Moments),
                FourK = (arguments.AnimateSize ?? "1080p").ToLowerInvariant() switch
                {
                    "1080p" => false,
                    "4k" => true,
                    _ => throw new ParameterValidationException("--animate-size is '1080p' or '4k'."),
                },
            };
            if (arguments.AnimateSeconds != null)
                arguments.Motion.Seconds = Number(arguments.AnimateSeconds, MotionSpec.Longest, "--animate-seconds is from 10 to 120.");
            arguments.Motion.Check();
            if (arguments.Print || arguments.Wallpaper != null || arguments.Tv || arguments.CreditsLayout
                || arguments.Poster || arguments.Compare || arguments.Library != null)
                throw new ParameterValidationException("--animate is not for --print, --wallpaper, --tv, --poster, --compare, --library or --layout=credits.");
        }
        else if (arguments.AnimateSeconds != null || arguments.AnimateSize != null || arguments.Moments != null)
        {
            throw new ParameterValidationException("--animate-seconds, --animate-size and --moments go with --animate.");
        }
        if (arguments.CreditsLayout)
        {
            arguments.RawStyles ??= "smooth";
            arguments.RawSize ??= arguments.Print ? "18x24in" : "2400x3200";
        }
        if (arguments.Print || arguments.Wallpaper != null || arguments.Tv)
            arguments.RawStyles ??= "columns";
        if (arguments.Print)
            arguments.RawSize ??= CanvasPrint.Size;
    }

    private static PrintSpec PrintFrom(RawArguments arguments, string format)
    {
        var size = OutputSize.Typed(arguments.RawSize, arguments.Dpi ?? OutputSize.DefaultPrintDpi);
        var dpi = size.Dpi ?? OutputSize.DefaultPrintDpi;
        var spec = new PrintSpec
        {
            Width = (double)size.Width / dpi, Height = (double)size.Height / dpi, Dpi = dpi,
            Bleed = arguments.Bleed, Wrap = arguments.Wrap, Format = format,
        };
        spec.Layout();
        return spec;
    }

    /// <summary>--print, --wallpaper and --tv.</summary>
    private void Export(RawArguments arguments, List<string> inputs)
    {
        var outputName = arguments.RawOutput?.Trim('"') ?? "";
        var folder = Path.HasExtension(outputName) ? Path.GetDirectoryName(Path.GetFullPath(outputName)) : outputName;
        folder = string.IsNullOrEmpty(folder) ? Environment.CurrentDirectory : folder;
        var sources = new List<(PictureSource Source, string Name, string Input)>();
        foreach (var input in inputs.OrderBy(x => x, NaturalStringComparer.Instance))
        {
            Console.WriteLine($"Processing file '{input}':");
            var parameters = new BarCodeParameters
            {
                InputPath = input.Trim('"'), RemoveBlackBars = arguments.RemoveBlackBars, KeyframesOnly = arguments.Fast,
            };
            try
            {
                var range = GetRange(arguments, parameters);
                var analysis = Analyse(arguments, parameters);
                range ??= new FilmRange(0, analysis.Duration);
                if (arguments.CanvasPrint && !arguments.KeepCredits)
                {
                    analysis = CanvasTrim.Apply(analysis, ref range, out var cuts);
                    Console.WriteLine($"Left out (--keep-credits keeps it): {CanvasTrim.Describe(cuts)}");
                }
                var name = Path.GetFileNameWithoutExtension(StyleOutputPath.Get(null, parameters.InputPath, ""));
                PosterWords words = null;
                if (arguments.Gallery)
                {
                    var (title, year) = PosterText.TitleAndYear(name, arguments.Year);
                    words = new PosterWords { Title = arguments.Heading ?? title, Year = year, Under = arguments.Subtitle, Dark = arguments.Dark };
                }
                var credits = arguments.CreditsLayout ? CreditsFrom(arguments, parameters.InputPath) : null;
                foreach (var shape in arguments.Styles)
                sources.Add((new PictureSource
                {
                    Analysis = analysis, Range = range, Shape = shape, Colour = arguments.Colour, KeepShape = arguments.KeepShape,
                    BarWidth = int.TryParse(arguments.RawBarWidth, out var bar) && bar > 0 ? bar : 1,
                    Detail = arguments.Detail, Poster = words, Credits = credits,
                }, name + shape.FileNameSuffix, parameters.InputPath));
            }
            catch (Exception ex)
            {
                Fail($"Error processing file '{input}': {ex.Message}\nSkipping file...");
            }
        }

        bool Free(string path)
        {
            if (!File.Exists(path) || arguments.Overwrite)
                return true;
            Console.WriteLine($"WARNING: skipped output file '{path}' because it already exists.");
            return false;
        }

        foreach (var (source, name, input) in sources)
        {
            try
            {
                if (arguments.Print)
                {
                    var extension = Path.GetExtension(outputName).ToLowerInvariant();
                    var format = extension == ".tif" || extension == ".pdf" ? extension.Substring(1) : "png";
                    var path = Path.HasExtension(outputName) && sources.Count == 1 ? outputName : Path.Combine(folder, $"{name}_print.{format}");
                    var spec = PrintFrom(arguments, format);
                    if (Free(path))
                    {
                        Console.WriteLine(spec.Detail(source.Analysis, source.Range, source.BarWidth).Text);
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                        spec.Export(source, path);
                        Console.WriteLine($"File '{path}' saved successfully!");
                    }
                }
                if (arguments.Wallpaper != null)
                {
                    foreach (var size in arguments.Wallpaper.All())
                    {
                        var path = Path.Combine(folder, $"{name}_{size.Name}.png");
                        if (!Free(path))
                            continue;
                        Directory.CreateDirectory(folder);
                        arguments.Wallpaper.Export(source, path, size);
                        Console.WriteLine($"File '{path}' saved successfully!");
                    }
                }
                if (arguments.Tv && Free(Path.Combine(folder, name + ".png")))
                    Console.WriteLine($"File '{arguments.TvSpec.ExportStill(source, folder, name)}' saved successfully!");
            }
            catch (Exception ex)
            {
                Fail($"Error: {ex.Message}");
            }
        }

        if (arguments.Tv && sources.Count > 0)
        {
            var path = Path.Combine(folder, (sources.Count == 1 ? sources[0].Name : arguments.Styles[0].Name) + "_loop.mp4");
            if (Free(path))
            {
                Console.WriteLine("Writing the video loop...");
                arguments.TvSpec.ExportLoop(_ffmpegWrapper.FfmpegExecutablePath, sources.Count,
                    (i, width, height) => sources[i].Source.Render(width, height, arguments.TvSpec.Black), path);
                Console.WriteLine($"File '{path}' saved successfully!");
                Console.WriteLine(TvSpec.HowToPlay);
            }
        }
    }

    private static void ApplyColour(RawArguments arguments)
    {
        if (arguments.RawPeak != null)
        {
            arguments.Source.PeakNits = int.TryParse(arguments.RawPeak, out var nits) ? nits
                : throw new ParameterValidationException("Invalid peak brightness.");
        }
        if (arguments.RawWhite != null)
        {
            arguments.Source.ReferenceWhite = int.TryParse(arguments.RawWhite, out var white) ? white
                : throw new ParameterValidationException("Invalid HDR brightness.");
        }
        var checkedSource = new AnalysisSettings();
        checkedSource.UseSource(arguments.Source);
        arguments.Source = checkedSource;

        if (arguments.RawColour != null || arguments.ColourPreset != null)
        {
            var presets = new ColourPresets();
            var text = arguments.RawColour;
            if (arguments.ColourPreset != null)
            {
                var preset = presets.Get(arguments.ColourPreset.Trim())
                    ?? throw new ParameterValidationException($"No color preset '{arguments.ColourPreset}'. There are: {string.Join(", ", presets.Names)}.");
                // Later settings win.
                text = preset + (text == null ? "" : "," + (presets.Get(text.Trim())?.ToString() ?? text));
            }
            arguments.Colour = presets.Resolve(text).OrNull();
            if (arguments.Colour is { HdrWhite: > 0 } && arguments.Source.ReferenceWhite == null)
                arguments.Source.ReferenceWhite = arguments.Colour.HdrWhite;
        }

        // Colour and source choices only exist for what is drawn from a scan.
        var sourceChanged = arguments.Source.Describe() != new AnalysisSettings().Describe();
        if ((arguments.Colour != null || sourceChanged) && !arguments.Styles.Any() && !arguments.Gallery
            && !arguments.Poster && !arguments.Compare && arguments.Library == null)
        {
            if (arguments.NormalSpecified || arguments.GenerateNormalSmoothed || arguments.GenerateLegacy || arguments.GenerateLegacySmoothed)
                Console.WriteLine("Note: --color and source overrides do not change the standard and legacy versions.");
            arguments.Styles = StyleCatalog.Parse("columns");
        }
        if (arguments.Colour?.From is { } from && from != ColourFrom.Average
            && !arguments.Styles.Any(x => x.Name == "smooth" || x.Name == "shots"))
        {
            Console.WriteLine("Note: 'from' only changes the smooth and shots styles.");
        }
    }

    private static GalleryLook LookFrom(RawArguments arguments)
    {
        int Side(string value, int fallback) =>
            value == null ? fallback : int.TryParse(value, out var result) && result > 0 ? result
            : throw new ParameterValidationException("Invalid output size.");

        var width = Side(arguments.WidthSpecified || arguments.RawSize != null ? arguments.RawWidth : null, 0);
        var height = Side(arguments.RawHeight, 0);
        // One side given: keep the 4:5 shape.
        if (width == 0)
            width = height == 0 ? 2400 : OutputSize.Paired(height, 0.8, sideIsWidth: false);
        if (height == 0)
            height = OutputSize.Paired(width, 0.8, sideIsWidth: true);
        OutputSize.Custom(width.ToString(), height.ToString());
        return new GalleryLook
        {
            Width = width, Height = height, Dark = arguments.Dark, Labels = arguments.Labels, KeepShape = arguments.KeepShape, Colour = arguments.Colour,
        };
    }

    private PosterFilm ReadFilm(RawArguments arguments, string input)
    {
        Console.WriteLine($"Processing file '{input}':");
        var parameters = new BarCodeParameters
        {
            InputPath = input.Trim('"'),
            RemoveBlackBars = arguments.RemoveBlackBars,
            KeyframesOnly = arguments.Fast,
        };
        var range = GetRange(arguments, parameters);
        return new PosterFilm
        {
            Title = Path.GetFileNameWithoutExtension(StyleOutputPath.Get(null, parameters.InputPath, "")),
            Analysis = Analyse(arguments, parameters),
            Range = range,
        };
    }

    /// <summary>--animate.</summary>
    private void CreateAnimation(RawArguments arguments, string input)
    {
        var outputPath = StyleOutputPath.Get(arguments.RawOutput, input.Trim('"'), "_" + arguments.Motion.Kind);
        outputPath = Path.ChangeExtension(outputPath, ".mp4");
        if (File.Exists(outputPath) && !arguments.Overwrite)
        {
            Console.WriteLine($"WARNING: skipped output file '{outputPath}' because it already exists.");
            return;
        }

        Console.WriteLine($"Processing file '{input}':");
        var parameters = new BarCodeParameters
        {
            InputPath = input.Trim('"'), RemoveBlackBars = arguments.RemoveBlackBars, KeyframesOnly = arguments.Fast,
        };
        var range = GetRange(arguments, parameters);
        var analysis = Analyse(arguments, parameters);
        var source = new PictureSource
        {
            Analysis = analysis, Range = range ?? new FilmRange(0, analysis.Duration), Shape = arguments.Styles[0], Colour = arguments.Colour,
            KeepShape = arguments.KeepShape, Detail = arguments.Detail, BarWidth = LookBarWidth(arguments),
        };

        // Without a cache, the frames go to a folder of their own that is removed afterwards.
        var temporary = arguments.NoCache ? Path.Combine(Path.GetTempPath(), "barcode-frames-" + Guid.NewGuid().ToString("N")) : null;
        try
        {
            var keyFrames = new KeyFrames(
                _ffmpegWrapper, new AnalysisCache(temporary ?? arguments.CacheDirectory), parameters.InputPath,
                SettingsFrom(arguments, parameters), analysis, arguments.Motion.KeyFrameSide);
            using var animation = arguments.Motion.Prepare(source, !arguments.KeepCredits, keyFrames, default, Console.WriteLine);
            Console.WriteLine($"Writing {animation.Frames / 30.0:0} seconds of {animation.Width}x{animation.Height} video...");
            var last = -10;
            var progress = new SynchronousProgress(x =>
            {
                var percent = (int)(x * 100);
                if (percent >= last + 10)
                {
                    last = percent;
                    Console.WriteLine($"Writing: {percent}%");
                }
            });
            MotionSpec.Write(_ffmpegWrapper.FfmpegExecutablePath, animation, outputPath, default, progress);
            Console.WriteLine($"File '{outputPath}' saved successfully!");
        }
        finally
        {
            if (temporary != null && Directory.Exists(temporary))
                Directory.Delete(temporary, true);
        }
    }

    /// <summary>The words of a credits poster: what was typed, over what the .nfo beside the film says.</summary>
    private static CreditsInfo CreditsFrom(RawArguments arguments, string input)
    {
        var path = input.Trim('"');
        var info = Nfo.For(path) ?? new CreditsInfo();
        var (title, year) = PosterText.TitleAndYear(Path.GetFileNameWithoutExtension(path), null);
        if (info.Title.Length == 0)
            info.Title = title;
        if (info.Year.Length == 0)
            info.Year = year ?? "";
        info.Title = arguments.Heading ?? info.Title;
        info.Year = arguments.Year ?? info.Year;
        string Typed(string name, string otherwise) => arguments.CreditWords.TryGetValue(name, out var value) ? value.Trim('"') : otherwise;
        info.Director = Typed("director", info.Director);
        info.Writer = Typed("writer", info.Writer);
        info.Cast = arguments.CreditWords.ContainsKey("cast")
            ? string.Join("\n", Typed("cast", "").Split(';').Select(x => x.Trim()).Where(x => x.Length > 0))
            : info.Cast;
        info.Plot = Typed("plot", info.Plot);
        info.Quote = Typed("quote", info.Quote);
        info.Rating = Typed("rating", info.Rating);
        info.Art = Typed("art", info.Art);
        info.TitleImage = Typed("title-image", info.TitleImage);
        info.Paper = Typed("paper", info.Paper);
        return info;
    }

    private void CreateCredits(RawArguments arguments, string input)
    {
        var outputPath = StyleOutputPath.Get(arguments.RawOutput, input.Trim('"'), "_poster");
        if (File.Exists(outputPath) && !arguments.Overwrite)
        {
            Console.WriteLine($"WARNING: skipped output file '{outputPath}' because it already exists.");
            return;
        }

        var look = LookFrom(arguments);
        var film = ReadFilm(arguments, input);
        using var bitmap = CreditsPoster.Draw(
            CreditsFrom(arguments, input.Trim('"')), film.Analysis, film.Range, arguments.Styles[0], look.Width, look.Height,
            arguments.Colour, LookBarWidth(arguments), arguments.KeepShape);
        Save(bitmap, outputPath, arguments);
        Console.WriteLine($"File '{outputPath}' saved successfully!");
    }

    /// <summary>The gallery layout of one film: a large disc, or strips in the style asked for.</summary>
    private void CreateSingle(RawArguments arguments, string input)
    {
        var outputPath = StyleOutputPath.Get(arguments.RawOutput, input.Trim('"'), "_poster");
        if (File.Exists(outputPath) && !arguments.Overwrite)
        {
            Console.WriteLine($"WARNING: skipped output file '{outputPath}' because it already exists.");
            return;
        }

        var look = LookFrom(arguments);
        var style = arguments.Styles.FirstOrDefault();
        var film = ReadFilm(arguments, input);
        var name = arguments.Heading ?? film.Title;
        using var bitmap = style == null || style is DiscRenderer
            ? GalleryComposer.Single(film, name, arguments.Year, arguments.Subtitle, look, (DiscRenderer)style)
            : GalleryComposer.Strips(
                new[] { new SheetRow { Title = film.Title, Load = () => film } }, style, LookBarWidth(arguments),
                new GalleryText { Title = name, Side = arguments.Subtitle, Year = arguments.Year }, look);
        Save(bitmap, outputPath, arguments, look.Layers);
        Console.WriteLine($"File '{outputPath}' saved successfully!");
    }

    private static int LookBarWidth(RawArguments arguments) =>
        int.TryParse(arguments.RawBarWidth, out var result) && result > 0 ? result
        : throw new ParameterValidationException("Invalid bar width.");

    /// <summary>A poster or picture drawn from a scan, with its colour settings.</summary>
    private static void Save(
        Bitmap bitmap, string path, RawArguments arguments, IEnumerable<(Rectangle Area, PixelImage Picture)> layers = null, int wrap = 0)
    {
        if (wrap > 0)
        {
            ImageWriter.Save(bitmap, path, arguments.Colour, arguments.Dpi, layers, wrap);
            return;
        }
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (arguments.Colour == null && extension != ".tif" && extension != ".tiff")
            Save(bitmap, path, arguments.Dpi);
        else
            ImageWriter.Save(bitmap, path, arguments.Colour, arguments.Dpi, layers);
    }

    private static void Save(Bitmap bitmap, string path, int? dpi)
    {
        if (dpi != null)
        {
            bitmap.SetResolution(dpi.Value, dpi.Value);
        }
        bitmap.Save(path);
    }

    private async Task DealWithOneInputFileAsync(RawArguments arguments)
    {
        Console.WriteLine($"Processing file '{arguments.RawInput}':");

        var generators = new List<IBarGenerator>();

        if (arguments.GenerateNormal)
            generators.Add(new MagicScalerBarGenerator("Normal"));

        if (arguments.GenerateNormalSmoothed)
            generators.Add(new MagicScalerBarGenerator("Normal (smoothed)", "_smoothed", average: true, interpolation: InterpolationSettings.CubicSmoother));

        if (arguments.GenerateLegacy)
            generators.Add(GdiBarGenerator.CreateLegacy(average: false));

        if (arguments.GenerateLegacySmoothed)
            generators.Add(GdiBarGenerator.CreateLegacy(average: true));

        if (!generators.Any() && !arguments.Styles.Any())
        {
            Console.WriteLine("No generator.");
            return;
        }

        IReadOnlyCollection<string> existingOutputs = Array.Empty<string>();
        BarCodeParameters parameters;
        try
        {
            parameters = _barCodeParametersValidator.GetValidatedParameters(
                rawInputPath: arguments.RawInput,
                rawBaseOutputPath: arguments.RawOutput,
                rawBarWidth: arguments.RawBarWidth,
                rawImageWidth: arguments.RawWidth,
                rawImageHeight: arguments.RawHeight,
                useInputHeightForOutput: arguments.UseInputHeight,
                // Choosing whether to overwrite or not is done after validating parameters, not here
                shouldOverwriteOutputPaths: x => { existingOutputs = x; return true; },
                generators);
        }
        catch (ParameterValidationException ex)
        {
            Console.Error.WriteLine($"Invalid parameters: {ex.Message}");
            return;
        }

        parameters.RemoveBlackBars = arguments.RemoveBlackBars;
        parameters.KeyframesOnly = arguments.Fast;
        try
        {
            parameters.Range = await Task.Run(() => GetRange(arguments, parameters));
        }
        catch (ParameterValidationException ex)
        {
            Console.Error.WriteLine($"Invalid parameters: {ex.Message}");
            return;
        }

        if (arguments.Styles.Any())
        {
            await Task.Run(() => GenerateStyles(arguments, parameters));
        }

        if (!generators.Any())
        {
            return;
        }

        if (existingOutputs.Any() && arguments.Overwrite == false)
        {
            // Check once before generating the image, and once just before saving.
            Console.WriteLine($"WARNING: skipped file {parameters.InputPath} because the output already exists. ({string.Join(", ", existingOutputs.Select(x => $"'{x}'"))})");
            return;
        }

        IReadOnlyDictionary<IBarGenerator, Bitmap> result = null;
        await Task.Run(() =>
        {
            result = _imageProcessor.CreateBarCodes(
                parameters,
                _ffmpegWrapper,
                CancellationToken.None,
                null,
                x => Console.WriteLine(x));
            return result;
        }); // Image Magic throws if we are on an STA thread, so we have to execute everything on the thread pool and wait...

        foreach (var barcode in result)
        {
            try
            {
                var outputPath = parameters.GeneratorOutputPaths[barcode.Key];
                if (File.Exists(outputPath) && arguments.Overwrite == false)
                {
                    // Check once before generating the image, and once just before saving.
                    Console.WriteLine($"WARNING: skipped saving output file '{outputPath}' because it already exists.");
                }
                else
                {
                    Save(barcode.Value, outputPath, arguments.Dpi);
                    Console.WriteLine($"File '{outputPath}' saved successfully!");
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Unable to save the image: {ex}");
            }
        }
    }

    private void CreatePalette(RawArguments arguments, IReadOnlyList<string> inputs)
    {
        if (!int.TryParse(arguments.Palette, out var count) || count < PaletteFinder.Fewest || count > PaletteFinder.Most)
            throw new ParameterValidationException($"--palette is {PaletteFinder.Fewest} to {PaletteFinder.Most} colors.");
        var striking = 80;
        if (arguments.PaletteStriking != null && (!int.TryParse(arguments.PaletteStriking, out striking) || striking < 0 || striking > 100))
            throw new ParameterValidationException("--palette-striking is 0 to 100.");

        var films = new List<PaletteFilm>();
        foreach (var input in inputs.OrderBy(x => x, NaturalStringComparer.Instance))
        {
            Console.WriteLine($"Processing file '{input}':");
            var parameters = new BarCodeParameters
            {
                InputPath = input.Trim('"'),
                RemoveBlackBars = arguments.RemoveBlackBars,
                KeyframesOnly = arguments.Fast,
            };
            var range = GetRange(arguments, parameters);
            var analysis = Analyse(arguments, parameters);
            films.Add(new PaletteFilm
            {
                Analysis = analysis,
                Range = range,
                Cuts = arguments.KeepCredits ? null : CanvasTrim.Detect(analysis),
                Name = Path.GetFileNameWithoutExtension(parameters.InputPath),
            });
        }

        var palette = new PaletteFinder(films).Find(count, striking / 100.0);
        var (title, year) = PosterText.TitleAndYear(films[0].Name, null);
        palette.Name = title;
        palette.Year = int.TryParse(year, out var number) ? number : null;
        var target = arguments.RawOutput?.Trim('"');
        var stem = string.IsNullOrWhiteSpace(target)
            ? Path.GetFullPath(string.Concat(title.Split(Path.GetInvalidFileNameChars())) + "_palette")
            : Path.ChangeExtension(Path.GetFullPath(target), null);
        if (File.Exists(stem + ".json") && !arguments.Overwrite)
        {
            Console.WriteLine($"WARNING: skipped '{stem}.json' because it already exists.");
            return;
        }
        foreach (var file in PaletteFiles.Save(palette, stem))
            Console.WriteLine($"File '{file}' saved successfully!");
    }

    private static AnalysisSettings SettingsFrom(RawArguments arguments, BarCodeParameters parameters)
    {
        var settings = new AnalysisSettings
        {
            RemoveBlackBars = parameters.RemoveBlackBars,
            KeyframesOnly = parameters.KeyframesOnly,
        };
        settings.UseSource(arguments.Source);
        if (arguments.RawSamples != null)
        {
            if (!int.TryParse(arguments.RawSamples, out var samples) || samples < 1 || samples > 100000)
            {
                throw new ParameterValidationException("Invalid sample count.");
            }
            settings.SampleCount = samples;
        }
        return settings;
    }

    private MovieAnalysis Analyse(RawArguments arguments, BarCodeParameters parameters)
    {
        var settings = SettingsFrom(arguments, parameters);
        var cache = arguments.NoCache ? null : new AnalysisCache(arguments.CacheDirectory);
        var lastPercent = -10;
        var progress = new SynchronousProgress(x =>
        {
            var percent = (int)(x * 100);
            if (percent >= lastPercent + 10)
            {
                lastPercent = percent;
                Console.WriteLine($"Analysing: {percent}%");
            }
        });
        var analysis = new AnalysisProvider(_ffmpegWrapper, cache)
            .GetAnalysis(parameters.InputPath, settings, CancellationToken.None, progress, x => Console.WriteLine(x));
        if (Shapes.Note(analysis) is { } note)
            Console.WriteLine(note);
        if (analysis.Warning != null)
            Console.WriteLine("Warning: " + analysis.Warning);
        return analysis;
    }

    private FilmRange GetRange(RawArguments arguments, BarCodeParameters parameters)
    {
        double trimStart = 0, trimEnd = 0;
        if (arguments.RawTrimStart != null && !FilmRange.TryParseTime(arguments.RawTrimStart, out trimStart)
            || arguments.RawTrimEnd != null && !FilmRange.TryParseTime(arguments.RawTrimEnd, out trimEnd))
        {
            throw new ParameterValidationException("Invalid trim time.");
        }
        if (trimStart == 0 && trimEnd == 0 && !arguments.SkipCredits)
        {
            return null;
        }

        double duration;
        FilmRange range;
        if (arguments.SkipCredits)
        {
            var analysis = Analyse(arguments, parameters);
            duration = analysis.Duration;
            range = CreditsDetector.Detect(analysis);
            Console.WriteLine($"Without credits: from {range.Start:0} s to {range.End:0} s of {duration:0} s.");
        }
        else
        {
            duration = _ffmpegWrapper.GetMediaInfo(parameters.InputPath, CancellationToken.None).Duration.TotalSeconds;
            range = new FilmRange(0, duration);
        }
        return range.Trim(duration, trimStart, trimEnd);
    }

    private void ProcessLibrary(RawArguments arguments)
    {
        if (arguments.NoCache)
            throw new ParameterValidationException("--library needs the cache: it cannot be used with --no-cache.");

        var options = LibraryOptionsFrom(arguments);
        var cache = new AnalysisCache(arguments.CacheDirectory);

        Console.WriteLine($"Looking through '{arguments.Library}'...");
        var plan = FolderWalker.Scan(arguments.Library, new LibraryScanner { Prefer = arguments.Prefer });
        var corrections = Corrections.LoadFor(cache.Directory, plan);
        corrections.Apply(plan);
        options.OutputFolder = arguments.RawOutput?.Trim('"') is { Length: > 0 } x ? x
            : LibraryRunner.SafeName(Path.GetFileName(plan.Root.TrimEnd('/', '\\'))) + " barcodes";
        LibraryRunner.CheckLocation(plan.Root, options.OutputFolder, "output");
        LibraryRunner.CheckLocation(plan.Root, cache.Directory, "cache");

        Console.WriteLine(LibraryPlanText.Describe(plan));
        foreach (var warning in corrections.Warnings)
            Console.WriteLine("Warning: " + warning);

        if (!plan.Included.Any())
        {
            Console.WriteLine("No video to read.");
            return;
        }

        if (arguments.PlanOnly)
        {
            corrections.SaveTemplate(plan);
            Console.WriteLine($"Output folder: {Path.GetFullPath(options.OutputFolder)}");
            Console.WriteLine($"To correct titles, order or what is left out, edit: {corrections.Path}");
            return;
        }

        var ffmpeg = new FfmpegWrapper("ffmpeg.exe")
        {
            Priority = arguments.LowPriority ? System.Diagnostics.ProcessPriorityClass.BelowNormal : null,
            StallTimeout = TimeSpan.FromMinutes(10),
        };
        var lastPercent = -1;
        var progress = new SynchronousProgress(value =>
        {
            var percent = (int)(value * 100);
            if (percent >= lastPercent + 5)
            {
                lastPercent = percent;
                Console.WriteLine($"Reading: {percent}%");
            }
        });
        var summary = new LibraryRunner(ffmpeg, cache).Run(plan, options, CancellationToken.None, progress, line => Console.WriteLine(line));
        Console.WriteLine();
        Console.WriteLine(summary);
        if (summary.Failures.Count > 0)
            Environment.ExitCode = 1;
    }

    private static LibraryOptions LibraryOptionsFrom(RawArguments arguments)
    {
        int Positive(string value, string error) =>
            int.TryParse(value, out var result) && result > 0 ? result : throw new ParameterValidationException(error);

        double Seconds(string value)
        {
            if (value == null)
                return 0;
            return FilmRange.TryParseTime(value, out var seconds) ? seconds : throw new ParameterValidationException("Invalid trim time.");
        }

        var options = new LibraryOptions
        {
            RemoveBlackBars = arguments.RemoveBlackBars,
            KeyframesOnly = arguments.Fast,
            SkipCredits = arguments.SkipCredits,
            RemoveRepeats = arguments.RemoveRepeats,
            KeepShape = arguments.KeepShape,
            Colour = arguments.Colour,
            Source = arguments.Source,
            TrimForWall = arguments.CanvasPrint && !arguments.KeepCredits,
            Detail = arguments.Detail,
            Gallery = arguments.Gallery,
            Dark = arguments.Dark,
            Labels = arguments.Labels,
            SkipStart = Seconds(arguments.RawTrimStart),
            SkipEnd = Seconds(arguments.RawTrimEnd),
            Overwrite = arguments.Overwrite,
            Dpi = arguments.Dpi,
            BarWidth = Positive(arguments.RawBarWidth, "Invalid bar width."),
            Width = arguments.WidthSpecified || arguments.RawSize != null ? Positive(arguments.RawWidth, "Invalid output width.") : null,
            Height = arguments.RawHeight != null ? Positive(arguments.RawHeight, "Invalid output height.") : null,
        };
        if (arguments.Styles.Any())
            options.Styles = arguments.Styles;
        if (arguments.RawSamples != null)
            options.SampleCount = Math.Min(100000, Positive(arguments.RawSamples, "Invalid sample count."));
        if (arguments.RawJobs != null)
            options.Jobs = Positive(arguments.RawJobs, "Invalid number of jobs.");

        switch ((arguments.RawWidths ?? "equal").ToLowerInvariant())
        {
            case "equal": break;
            case "runtime": options.ProportionalWidth = true; break;
            default: throw new ParameterValidationException("--widths is 'equal' or 'runtime'.");
        }

        var exports = (arguments.Print ? LibraryOutputs.Print : 0) | (arguments.Wallpaper != null ? LibraryOutputs.Wallpapers : 0)
            | (arguments.Tv ? LibraryOutputs.Tv : 0);
        if (arguments.Print)
        {
            options.Print = PrintFrom(arguments, "png");
            options.Width = options.Height = null;
        }
        if (arguments.Wallpaper != null)
            options.Wallpaper = arguments.Wallpaper;
        if (arguments.Tv)
            options.Tv = arguments.TvSpec;
        if (exports != 0 && arguments.RawMake == null)
            options.Outputs = exports;
        if (arguments.RawMake != null)
        {
            options.Outputs = LibraryOutputs.None;
            foreach (var part in arguments.RawMake.Split(','))
            {
                if (!Enum.TryParse<LibraryOutputs>(part.Trim(), ignoreCase: true, out var output) || part.Trim().Any(char.IsDigit))
                    throw new ParameterValidationException("--make takes strips, seasons, shows, series, singles, discs, print, wallpapers, tv or all.");
                options.Outputs |= output;
            }
        }
        return options;
    }

    private void CreatePoster(RawArguments arguments, List<string> inputs)
    {
        if (arguments.Poster && arguments.Compare)
        {
            throw new ParameterValidationException("Use either --poster or --compare.");
        }
        if (arguments.Compare && inputs.Count != 2)
        {
            throw new ParameterValidationException($"--compare needs exactly two inputs, got {inputs.Count}.");
        }
        if (arguments.Poster)
        {
            inputs = inputs.OrderBy(x => x, NaturalStringComparer.Instance).ToList();
        }

        var mode = arguments.Compare ? "compare" : "poster";
        var style = arguments.Styles.FirstOrDefault() ?? StyleCatalog.All[0];
        // Named after the mode, never after an input: the default is the current directory.
        var outputPath = StyleOutputPath.Get(arguments.RawOutput?.Trim('"') is { Length: > 0 } x ? x : mode + ".png", "", "");
        if (File.Exists(outputPath) && !arguments.Overwrite)
        {
            Console.WriteLine($"WARNING: skipped output file '{outputPath}' because it already exists.");
            return;
        }

        int ParsePositive(string value, string error) =>
            int.TryParse(value, out var result) && result > 0 ? result : throw new ParameterValidationException(error);

        var width = ParsePositive(arguments.RawWidth, "Invalid output width.");
        var barWidth = ParsePositive(arguments.RawBarWidth, "Invalid bar width.");
        var height = arguments.RawHeight != null
            ? ParsePositive(arguments.RawHeight, "Invalid output height.")
            : arguments.Compare ? 600 : 80 + 160 * inputs.Count;

        var films = new List<PosterFilm>();
        foreach (var input in inputs)
        {
            Console.WriteLine($"Processing file '{input}':");
            var parameters = new BarCodeParameters
            {
                InputPath = input.Trim('"'),
                RemoveBlackBars = arguments.RemoveBlackBars,
                KeyframesOnly = arguments.Fast,
            };
            try
            {
                var range = GetRange(arguments, parameters);
                films.Add(new PosterFilm
                {
                    Title = Path.GetFileNameWithoutExtension(StyleOutputPath.Get(null, parameters.InputPath, "")),
                    Analysis = Analyse(arguments, parameters),
                    Range = range,
                });
            }
            catch (Exception ex) when (!arguments.Compare)
            {
                Fail($"Error processing file '{input}': {ex.Message}\nSkipping file...");
            }
        }

        var look = arguments.Gallery ? LookFrom(arguments) : null;
        using var bitmap = arguments.Gallery
            ? GalleryPoster(arguments, films, style, look)
            : arguments.Compare
            ? PosterComposer.Compare(films[0], films[1], style, width, height, barWidth, arguments.Colour)
            : PosterComposer.Poster(films, style, width, height, barWidth, arguments.Heading, arguments.Colour);
        Save(bitmap, outputPath, arguments, look?.Layers, WrapMargin.Pixels(arguments.Wrap, arguments.Dpi));
        Console.WriteLine($"File '{outputPath}' saved successfully!");
    }

    private static Bitmap GalleryPoster(RawArguments arguments, List<PosterFilm> films, IAnalysisRenderer style, GalleryLook look)
    {
        var episodes = films.All(x => Regex.IsMatch(x.Title, @"(?i)\bs\d{1,2}[ ._-]?e\d{1,3}"));
        var text = new GalleryText
        {
            Title = arguments.Heading,
            Side = arguments.Subtitle,
            Year = arguments.Year,
            Count = films.Count == 1 ? null : $"{films.Count} {(episodes ? "EPISODES" : "FILMS")}",
        };
        var rows = films.Select((film, i) => new SheetRow
        {
            Title = style is DiscRenderer ? (i + 1).ToString("00") : film.Title,
            Load = () => film,
        }).ToList();
        look.Labels |= arguments.Compare;
        return style is DiscRenderer
            ? GalleryComposer.Discs(rows, text, look, disc: (DiscRenderer)style)
            : GalleryComposer.Strips(rows, style, LookBarWidth(arguments), text, look);
    }

    private void GenerateStyles(RawArguments arguments, BarCodeParameters parameters)
    {
        var outputs = new List<(IAnalysisRenderer Style, string Path)>();
        foreach (var style in arguments.Styles)
        {
            var path = StyleOutputPath.Get(arguments.RawOutput, parameters.InputPath, style.FileNameSuffix);
            if (File.Exists(path) && !arguments.Overwrite)
            {
                Console.WriteLine($"WARNING: skipped output file '{path}' because it already exists.");
            }
            else
            {
                outputs.Add((style, path));
            }
        }
        if (!outputs.Any())
        {
            return;
        }

        var analysis = Analyse(arguments, parameters);

        var renderSettings = new RenderSettings
        {
            Width = parameters.Width,
            Height = parameters.Height ?? analysis.PictureHeight,
            BarWidth = parameters.BarWidth,
            Start = parameters.Range?.Start ?? 0,
            End = parameters.Range?.End,
            Colour = arguments.Colour,
            KeepShape = arguments.KeepShape,
            Detail = arguments.Detail,
        };

        var wrap = WrapMargin.Pixels(arguments.Wrap, arguments.Dpi);

        foreach (var (style, path) in outputs)
        {
            try
            {
                var picture = style.Render(analysis, renderSettings);
                using var bitmap = picture.ToBitmap();
                Save(bitmap, path, arguments, new[] { (new Rectangle(0, 0, picture.Width, picture.Height), picture) }, wrap);
                Console.WriteLine($"File '{path}' saved successfully!");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Unable to save the image: {ex}");
            }
        }
    }

    private class SynchronousProgress : IProgress<double>
    {
        private readonly Action<double> _handler;
        public SynchronousProgress(Action<double> handler) => _handler = handler;
        public void Report(double value) => _handler(value);
    }

    private static void ShowHelp(OptionSet options)
    {
        var executingAssembly = Assembly.GetExecutingAssembly();

        Console.WriteLine($@"Movie BarCode Generator {executingAssembly.GetName().Version}

Generate bar codes from movies. (concatenated movie frames in one image)

You can provide one input file, or a full directory,
along with an output file or directory.
");

        options.WriteOptionDescriptions(Console.Out);
    }
}

class RawArguments
{
    public const string DefaultWidth = "1000";
    public const string DefaultBarWidth = "1";
    public string RawInput { get; set; } = null;
    public string RawOutput { get; set; } = null;
    public bool Overwrite { get; set; } = false;
    public bool Recursive { get; set; } = false;
    public string RawWidth { get; set; } = DefaultWidth;
    public string RawHeight { get; set; } = null;
    public bool UseInputHeight { get; set; } = false;
    public string RawBarWidth { get; set; } = DefaultBarWidth;

    public string RawColour { get; set; }
    public string ColourPreset { get; set; }
    public bool CanvasPrint { get; set; }
    public bool Print { get; set; }
    public string RawBleed { get; set; }
    public double Bleed { get; set; }
    public string RawWallpaper { get; set; }
    public WallpaperSpec Wallpaper { get; set; }
    public string RawQuiet { get; set; }
    public bool Oled { get; set; }
    public bool Tv { get; set; }
    public TvSpec TvSpec { get; set; }
    public string RawTvSeconds { get; set; }
    public string RawTvFps { get; set; }
    public bool Hevc { get; set; }
    public bool KeepCredits { get; set; }
    public string RawWrap { get; set; }
    public double Wrap { get; set; }
    public string RawDetail { get; set; }
    public double Detail { get; set; } = 1;
    public ColourSettings Colour { get; set; }
    public AnalysisSettings Source { get; set; } = new();
    public string RawPeak { get; set; }
    public string RawLayout { get; set; }
    public string RawBackground { get; set; }
    public bool Gallery { get; set; }
    public string Animate { get; set; }
    public string AnimateSeconds { get; set; }
    public string AnimateSize { get; set; }
    public string Moments { get; set; }
    public MotionSpec Motion { get; set; }
    public bool CreditsLayout => string.Equals(RawLayout, "credits", StringComparison.OrdinalIgnoreCase);
    public Dictionary<string, string> CreditWords { get; } = new();
    public bool Dark { get; set; }
    public bool Labels { get; set; }
    public string Subtitle { get; set; }
    public string Year { get; set; }
    public string Library { get; set; }
    public bool PlanOnly { get; set; }
    public string RawMake { get; set; }
    public string RawWidths { get; set; }
    public string Prefer { get; set; } = "largest";
    public string RawJobs { get; set; }
    public bool LowPriority { get; set; }
    public bool Poster { get; set; }
    public bool Compare { get; set; }
    public string Heading { get; set; }
    public bool WidthSpecified { get; set; }
    public string RawSize { get; set; }
    public string RawPrintSize { get; set; }
    public string RawDpi { get; set; }
    public int? Dpi { get; set; }
    public bool RemoveBlackBars { get; set; }
    public bool KeepShape { get; set; }
    public string RawWhite { get; set; }
    public string Palette { get; set; }
    public string PaletteStriking { get; set; }
    public Dictionary<string, string> Circle { get; } = new();
    public bool Fast { get; set; }
    public string RawTrimStart { get; set; }
    public string RawTrimEnd { get; set; }
    public bool SkipCredits { get; set; }
    public bool RemoveRepeats { get; set; }
    public string RawStyles { get; set; }
    public IReadOnlyList<IAnalysisRenderer> Styles { get; set; }
    public string RawSamples { get; set; }
    public string CacheDirectory { get; set; }
    public bool NoCache { get; set; }
    public bool NormalSpecified { get; set; }

    public bool GenerateNormal { get; set; } = true;
    public bool GenerateNormalSmoothed { get; set; }
    public bool GenerateLegacy { get; set; }
    public bool GenerateLegacySmoothed { get; set; }
}
