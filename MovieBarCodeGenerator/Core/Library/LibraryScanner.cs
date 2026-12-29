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

namespace MovieBarCodeGenerator.Core.Library;

/// <summary>
/// Turns a list of files into shows, film series and films. Works on names only.
/// </summary>
public class LibraryScanner
{
    private const int LargestSeriesFromRoot = 40;

    /// <summary>"largest" (default), "smallest", or a tag such as "1080p" to look for in names.</summary>
    public string Prefer { get; set; } = "largest";

    private class Candidate
    {
        public LibraryItem Item;
        public GroupKind Kind;
        public string GroupKey;
        public string GroupTitle;
        public int? GroupYear;
        /// <summary>For films: the folder that could be a collection ("" is the library folder).</summary>
        public string Container;
        public List<string> Folders;
        public bool OwnFolder;
        public bool DatedFolder;
    }

    /// <param name="rootName">Name of the library folder itself.</param>
    /// <param name="rootParentName">Name of the folder above it, for when the library folder is one season.</param>
    public LibraryPlan Scan(string rootName, string rootParentName, IEnumerable<MediaFile> files)
    {
        var candidates = files
            .Where(x => MediaNames.IsVideo(x.RelativePath))
            .OrderBy(x => x.RelativePath, NaturalStringComparer.Instance)
            .Select(x => Read(rootName ?? "", rootParentName ?? "", x))
            .ToList();

        GroupFilms(rootName ?? "", candidates);
        AttachExtras(candidates);

        var plan = new LibraryPlan();
        foreach (var group in candidates.GroupBy(x => x.GroupKey).Select(x => x.ToList()))
        {
            var first = group.FirstOrDefault(x => x.Item.SkipReason == null) ?? group[0];
            var result = new LibraryGroup
            {
                Id = first.GroupKey,
                Kind = first.Kind,
                Title = first.GroupTitle,
                Year = group.Select(x => x.GroupYear).FirstOrDefault(x => x != null),
            };
            var items = group.Select(x => x.Item).ToList();
            RemoveDuplicates(result.Kind, items);
            result.Items.AddRange(Sort(result.Kind, items));
            plan.Groups.Add(result);
        }
        plan.Groups.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.DisplayName, b.DisplayName));
        return plan;
    }

    private static Candidate Read(string rootName, string rootParentName, MediaFile file)
    {
        var parts = file.RelativePath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        var stem = MediaNames.Stem(parts[parts.Length - 1]);
        var folders = parts.Take(parts.Length - 1).ToList();

        var reason = MediaNames.ExtraReason(stem);
        var extra = folders.FindIndex(MediaNames.IsExtraFolder);
        if (extra >= 0)
        {
            reason ??= folders[extra].ToLowerInvariant();
            folders.RemoveRange(extra, folders.Count - extra);
        }

        var item = new LibraryItem { File = file, SkipReason = reason, Include = reason == null };
        var parent = folders.Count > 0 ? folders[folders.Count - 1] : rootName;

        var inSeason = MediaNames.TryParseSeasonFolder(parent, out var folderSeason, out var showPrefix);
        var episode = MediaNames.ParseEpisode(stem);
        if (episode != null || inSeason)
        {
            string showFolder;
            if (inSeason)
            {
                showFolder = showPrefix
                    ?? (folders.Count > 1 ? folders[folders.Count - 2]
                        : folders.Count == 1 ? rootName
                        : rootParentName);
                if (showFolder.Length == 0 || MediaNames.IsGenericFolder(showFolder))
                    showFolder = !string.IsNullOrEmpty(episode?.Prefix) ? episode.Prefix : showFolder.Length > 0 ? showFolder : parent;
            }
            else
            {
                showFolder = parent;
                var prefix = MediaNames.Key(episode.Prefix);
                MediaNames.ParseTitle(parent, out var parentTitle, out _);
                var folder = MediaNames.Key(parentTitle);
                if (prefix.Length > 0 && (MediaNames.IsGenericFolder(parent) || !folder.Contains(prefix) && !prefix.Contains(folder)))
                    showFolder = episode.Prefix;
            }

            MediaNames.ParseTitle(showFolder, out var show, out var year);
            item.Season = inSeason ? folderSeason : episode.Season;
            if (episode != null)
            {
                item.Episodes = episode.Episodes;
                item.Title = episode.Title;
                item.Part = episode.Part;
                // The folder and the name can disagree (specials kept in a season folder): the name is more precise.
                item.Season = episode.Season;
            }
            else if (MediaNames.TryParseLeadingNumber(stem, out var number, out var title))
            {
                item.Episodes = new List<int> { number };
                item.Title = title;
            }
            else
            {
                item.Title = MediaNames.Clean(stem);
            }
            return new Candidate
            {
                Item = item,
                Folders = folders,
                Kind = GroupKind.Show,
                GroupKey = $"show|{MediaNames.Key(show)}|{year}",
                GroupTitle = show,
                GroupYear = year,
            };
        }

        MediaNames.ParseTitle(stem, out var name, out var filmYear);
        item.Edition = MediaNames.EditionOf(stem);

        // "Film (Year)/Film (Year).mkv": the folder belongs to the film, so look one level higher.
        var ownFolder = false;
        var datedFolder = false;
        if (folders.Count > 0 || rootName.Length > 0)
        {
            MediaNames.ParseTitle(parent, out var folderTitle, out var folderYear);
            var a = MediaNames.Key(folderTitle);
            var b = MediaNames.Key(name);
            ownFolder = a.Length > 0 && (a == b || folderYear != null && b.StartsWith(a));
            datedFolder = folderYear != null;
            if (ownFolder)
            {
                filmYear ??= folderYear;
            }
        }
        // "Part 2" in the title stays there; a marker after the year or a dash splits one film over files.
        var part = MediaNames.PartOf(stem);
        item.Part = part != null && MediaNames.PartOf(name) == null && !MediaNames.Key(name).EndsWith("part" + part) ? part : null;
        item.Title = name;
        item.Year = filmYear;

        return new Candidate
        {
            Item = item,
            Kind = GroupKind.Film,
            GroupTitle = name,
            GroupYear = filmYear,
            Folders = folders,
            OwnFolder = ownFolder,
            DatedFolder = datedFolder,
        };
    }

    private void GroupFilms(string rootName, List<Candidate> candidates)
    {
        var films = candidates.Where(x => x.Kind == GroupKind.Film).ToList();
        // An undated folder holding several different films is a collection, even if one is named like it.
        foreach (var folder in films.GroupBy(x => string.Join("/", x.Folders), StringComparer.OrdinalIgnoreCase))
        {
            var several = folder.Where(x => x.Item.SkipReason == null).Select(FilmKey).Distinct().Count() > 1;
            foreach (var film in folder)
            {
                if (several && !film.DatedFolder)
                    film.OwnFolder = false;
                var depth = film.Folders.Count - (film.OwnFolder ? 1 : 0);
                // -1: the library folder is the film's own folder.
                film.Container = depth < 0 ? null : string.Join("/", film.Folders.Take(depth));
            }
        }

        var seriesOf = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var container in films.Where(x => x.Container != null).GroupBy(x => x.Container, StringComparer.OrdinalIgnoreCase))
        {
            var name = container.Key.Length == 0 ? rootName : container.Key.Split('/').Last();
            var count = container.Where(x => x.Item.SkipReason == null).Select(FilmKey).Distinct().Count();
            if (count >= 2 && name.Length > 0 && !MediaNames.IsGenericFolder(name)
                && (container.Key.Length > 0 || count <= LargestSeriesFromRoot))
            {
                seriesOf.Add(container.Key);
            }
        }

        foreach (var film in films)
        {
            if (film.Container != null && seriesOf.Contains(film.Container))
            {
                var name = film.Container.Length == 0 ? rootName : film.Container.Split('/').Last();
                film.Kind = GroupKind.Series;
                film.GroupKey = "series|" + MediaNames.Key(film.Container.Length == 0 ? rootName : film.Container);
                MediaNames.ParseTitle(name, out var title, out var year);
                film.GroupTitle = title;
                film.GroupYear = year;
            }
            else
            {
                film.GroupKey = "film|" + FilmKey(film);
            }
        }
    }

    /// <summary>A sample or trailer is listed with what it lies next to, not as a film of its own.</summary>
    private static void AttachExtras(List<Candidate> candidates)
    {
        foreach (var extra in candidates.Where(x => x.Kind == GroupKind.Film && x.Item.SkipReason != null && x.Folders.Count > 0))
        {
            var folder = string.Join("/", extra.Folders) + "/";
            var owner = candidates.FirstOrDefault(x => x.Item.SkipReason == null
                && (string.Join("/", x.Folders) + "/").StartsWith(folder, StringComparison.OrdinalIgnoreCase));
            if (owner != null)
            {
                extra.Kind = owner.Kind;
                extra.GroupKey = owner.GroupKey;
                extra.GroupTitle = owner.GroupTitle;
                extra.GroupYear = owner.GroupYear;
            }
        }
    }

    private static string FilmKey(Candidate film) => $"{MediaNames.Key(film.Item.Title)}|{film.Item.Year}";

    /// <summary>The same episode or film twice: keep the preferred file, mark the others.</summary>
    private void RemoveDuplicates(GroupKind kind, List<LibraryItem> items)
    {
        var taken = new HashSet<string>();
        foreach (var item in Preferred(items.Where(x => x.SkipReason == null)))
        {
            var keys = item.Season != null && item.Episodes.Count > 0
                ? item.Episodes.Select(x => $"{item.Season}|{x}|{item.Part}").ToList()
                : new List<string>
                {
                    // Without a number, only an identical name in another format or quality is a duplicate.
                    $"{item.Season}|{MediaNames.Key(item.Title)}|{item.Year}|{item.Part}|{MediaNames.Key(item.Edition)}",
                };
            if (keys.Any(taken.Contains))
            {
                item.SkipReason = "duplicate";
                item.Include = false;
            }
            else
            {
                taken.UnionWith(keys);
            }
        }
    }

    private IEnumerable<LibraryItem> Preferred(IEnumerable<LibraryItem> items)
    {
        var prefer = (Prefer ?? "").Trim();
        if (string.Equals(prefer, "smallest", StringComparison.OrdinalIgnoreCase))
            return items.OrderBy(x => x.File.Size).ToList();
        var bySize = items.OrderByDescending(x => x.File.Size);
        if (prefer.Length == 0 || string.Equals(prefer, "largest", StringComparison.OrdinalIgnoreCase))
            return bySize.ToList();
        return items
            .OrderByDescending(x => x.File.RelativePath.IndexOf(prefer, StringComparison.OrdinalIgnoreCase) >= 0)
            .ThenByDescending(x => x.File.Size)
            .ToList();
    }

    private static IEnumerable<LibraryItem> Sort(GroupKind kind, List<LibraryItem> items)
    {
        var natural = NaturalStringComparer.Instance;
        if (kind == GroupKind.Show)
        {
            // Specials after the numbered seasons; unnumbered files after the episodes of their season.
            return items
                .OrderBy(x => x.Season == 0 ? int.MaxValue : x.Season ?? 0)
                .ThenBy(x => x.Episodes.Count > 0 ? x.Episodes[0] : int.MaxValue)
                .ThenBy(x => x.Part ?? 0)
                .ThenBy(x => x.File.RelativePath, natural)
                .ToList();
        }

        var byYear = items.Where(x => x.SkipReason == null).All(x => x.Year != null);
        return items
            .OrderBy(x => byYear ? x.Year ?? int.MaxValue : 0)
            .ThenBy(x => x.DisplayName, natural)
            .ThenBy(x => x.File.RelativePath, natural)
            .ToList();
    }
}
