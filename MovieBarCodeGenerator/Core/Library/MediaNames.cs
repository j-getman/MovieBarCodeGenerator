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
using System.Text;
using System.Text.RegularExpressions;

namespace MovieBarCodeGenerator.Core.Library;

/// <summary>
/// Reads the usual Plex and Jellyfin file and folder names. Nothing here touches the disk.
/// </summary>
public static class MediaNames
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".m4v", ".avi", ".mov", ".wmv", ".ts", ".m2ts", ".mts", ".mpg", ".mpeg", ".webm", ".flv", ".ogv",
    };

    private static readonly HashSet<string> ExtraFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "extras", "featurettes", "behind the scenes", "deleted scenes", "interviews", "scenes", "shorts",
        "trailers", "other", "sample", "samples", "theme-music", "backdrops",
    };

    private static readonly HashSet<string> GenericFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "movies", "films", "film", "movie", "videos", "video", "media", "tv", "tv shows", "shows", "series",
        "downloads", "library", "4k", "uhd", "1080p", "720p",
    };

    private static readonly Regex SeasonFolder = new(@"^(?:(?<show>.*?)[ ._-]+)?(?:season|series|staffel|saison)[ ._-]*(?<n>\d{1,3})(?:[ ._]*\(\d{4}\))?$", Options);
    private static readonly Regex ShortSeasonFolder = new(@"^s(?<n>\d{1,2})$", Options);
    // S01E02, S01E01-E02, S01E01E02, S01E01-02
    private static readonly Regex EpisodeCode = new(@"(?<![a-z0-9])s(?<season>\d{1,2})[ ._-]?e(?<first>\d{1,3})(?<more>(?:(?:[ ._]?-[ ._]?|[ ._])?e\d{1,3}|-\d{2,3}(?![0-9pi]))*)", Options);
    private static readonly Regex CrossCode = new(@"(?<![a-z0-9])(?<season>\d{1,2})x(?<first>\d{2,3})(?<more>(?:-(?:\d{1,2}x)?\d{2,3}(?![0-9pi]))*)(?![0-9])", Options);
    private static readonly Regex LeadingNumber = new(@"^(?:episode[ ._]*|ep?[ ._]*)?(?<first>\d{1,3})(?=$|[ ._-])", Options);
    private static readonly Regex Year = new(@"[\(\[](?<year>(?:19|20)\d\d)[\)\]]|(?<=[ ._])(?<year>(?:19|20)\d\d)(?=$|[ ._])", Options);
    private static readonly Regex ProviderTag = new(@"[\[\{](?:tmdb|tvdb|imdb)(?:id)?[-=][^\]\}]*[\]\}]", Options);
    private static readonly Regex Edition = new(@"\{edition-(?<name>[^\}]*)\}", Options);
    private static readonly Regex QualityTag = new(@"(?<![a-z0-9])(?:2160p|1080[pi]|720p|576p|480p|4k|uhd|blu-?ray|bdrip|brrip|web-?dl|webrip|hdtv|dvdrip|remux|[xh][ .]?26[45]|hevc|avc|av1|hdr10\+?|hdr|sdr|10bit|proper|repack)(?![a-z0-9])", Options);
    private static readonly Regex Part = new(@"(?<![a-z0-9])(?:part|pt|cd|disc|disk)[ ._-]?(?<n>\d{1,2})(?![a-z0-9])", Options);
    private static readonly Regex ExtraSuffix = new(@"(?:^(?:sample|trailer|theme)$)|(?:[-._]sample$)|(?:^sample[-._])|(?:[-._]trailer$)|(?:-(?:behindthescenes|deleted|deletedscene|featurette|interview|scene|short|other)$)", Options);

    public static bool IsVideo(string fileName) => VideoExtensions.Contains(Extension(fileName));

    private static string Extension(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot < 0 ? "" : name.Substring(dot);
    }

    public static string Stem(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot <= 0 ? fileName : fileName.Substring(0, dot);
    }

    public static bool IsExtraFolder(string name) => ExtraFolders.Contains(name);

    public static bool IsGenericFolder(string name) => GenericFolders.Contains(name.Trim());

    /// <returns>Null if the file does not look like a sample, trailer or other extra.</returns>
    public static string ExtraReason(string stem)
    {
        var match = ExtraSuffix.Match(stem);
        if (!match.Success)
            return null;
        var word = match.Value.Trim('-', '.', '_').ToLowerInvariant();
        return word == "sample" || word == "trailer" ? word : "extra";
    }

    /// <summary>"Season 01", "Specials" (season 0), "Show - Season 2".</summary>
    public static bool TryParseSeasonFolder(string name, out int season, out string showPrefix)
    {
        showPrefix = null;
        season = 0;
        if (string.Equals(name, "specials", StringComparison.OrdinalIgnoreCase))
            return true;
        var match = SeasonFolder.Match(name);
        if (!match.Success)
            match = ShortSeasonFolder.Match(name);
        if (!match.Success)
            return false;
        season = int.Parse(match.Groups["n"].Value);
        var prefix = match.Groups["show"].Success ? match.Groups["show"].Value.Trim(' ', '.', '_', '-') : "";
        showPrefix = prefix.Length > 0 ? prefix : null;
        return true;
    }

    public class EpisodeName
    {
        public int Season { get; set; }
        public List<int> Episodes { get; set; }
        /// <summary>What comes before the code: usually the show.</summary>
        public string Prefix { get; set; }
        /// <summary>Episode title without quality tags; empty if there is none.</summary>
        public string Title { get; set; }
        public int? Part { get; set; }
    }

    /// <returns>Null if the name holds no episode code.</returns>
    public static EpisodeName ParseEpisode(string stem)
    {
        var match = EpisodeCode.Match(stem);
        if (!match.Success)
            match = CrossCode.Match(stem);
        if (!match.Success)
            return null;

        var first = int.Parse(match.Groups["first"].Value);
        var last = first;
        foreach (Match number in Regex.Matches(match.Groups["more"].Value, @"\d+(?!\d*x)"))
        {
            last = Math.Max(last, int.Parse(number.Value));
        }
        // A range: S01E01-E03 holds three episodes.
        var count = Math.Min(last - first + 1, 50);

        var rest = stem.Substring(match.Index + match.Length);
        var part = Part.Match(rest);
        return new EpisodeName
        {
            Season = int.Parse(match.Groups["season"].Value),
            Episodes = Enumerable.Range(first, count).ToList(),
            Prefix = Clean(stem.Substring(0, match.Index)),
            Title = Clean(rest),
            Part = part.Success ? int.Parse(part.Groups["n"].Value) : null,
        };
    }

    /// <summary>"03 - Title" inside a season folder.</summary>
    public static bool TryParseLeadingNumber(string stem, out int number, out string title)
    {
        var match = LeadingNumber.Match(stem);
        number = match.Success ? int.Parse(match.Groups["first"].Value) : 0;
        title = match.Success ? Clean(stem.Substring(match.Length)) : "";
        return match.Success;
    }

    /// <summary>Split "Film (1979) [1080p]" into its title and year.</summary>
    public static void ParseTitle(string name, out string title, out int? year)
    {
        var text = ProviderTag.Replace(Edition.Replace(name, " "), " ");
        year = null;
        // The last year wins, and never the very start: "2001 A Space Odyssey (1968)", "1917".
        var match = Year.Matches(text).Cast<Match>().LastOrDefault(x => x.Index > 0);
        if (match != null)
        {
            year = int.Parse(match.Groups["year"].Value);
            text = text.Substring(0, match.Index);
        }
        title = Clean(text);
        if (title.Length == 0)
            title = name.Trim();
    }

    public static string EditionOf(string name)
    {
        var match = Edition.Match(name);
        return match.Success ? match.Groups["name"].Value.Trim() : null;
    }

    public static int? PartOf(string name)
    {
        var match = Part.Match(name);
        // "Part 2" right after the title is part of the title; a part of a file follows the year or a dash.
        if (!match.Success || !Regex.IsMatch(name.Substring(0, match.Index), @"(?:[\)\]]|\s-)[ ._-]*$|(?:19|20)\d\d[ ._-]*(?:-[ ._]*)?$"))
            return null;
        return int.Parse(match.Groups["n"].Value);
    }

    /// <summary>Remove quality and provider tags and the punctuation around the words.</summary>
    public static string Clean(string text)
    {
        text = ProviderTag.Replace(Edition.Replace(text, " "), " ");
        var tag = QualityTag.Match(text);
        if (tag.Success)
            text = text.Substring(0, tag.Index);
        // "Some.Show.Name" but not "Dr. Strange".
        if (!text.Contains(' '))
            text = text.Replace('.', ' ').Replace('_', ' ');
        text = Regex.Replace(text, @"\s+", " ").Trim(' ', '-', '_', '.', '[', '(');
        return text;
    }

    /// <summary>For comparing names: letters and digits only, lower case.</summary>
    public static string Key(string text)
    {
        var result = new StringBuilder();
        foreach (var c in text ?? "")
        {
            if (char.IsLetterOrDigit(c))
                result.Append(char.ToLowerInvariant(c));
        }
        return result.ToString();
    }
}
