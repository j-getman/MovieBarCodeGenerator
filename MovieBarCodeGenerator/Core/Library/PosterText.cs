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

using MovieBarCodeGenerator.Core.Rendering;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MovieBarCodeGenerator.Core.Library;

/// <summary>The words of a library's gallery posters.</summary>
public static class PosterText
{
    /// <summary>"Alien (1979)" gives the title and, unless one is known already, the year.</summary>
    public static (string Title, string Year) TitleAndYear(string title, string year)
    {
        var match = Regex.Match(title ?? "", @"^(.*\S)\s*\(((?:19|20)\d\d)\)$");
        return match.Success
            ? (match.Groups[1].Value, string.IsNullOrWhiteSpace(year) ? match.Groups[2].Value : year)
            : (title, string.IsNullOrWhiteSpace(year) ? null : year);
    }

    /// <summary>"Episode 09"; null when the file name gave no number.</summary>
    public static string EpisodeName(LibraryItem item)
    {
        if (item.Episodes.Count == 0)
            return null;
        var word = item.Season == 0 ? "Special" : "Episode";
        return item.Episodes.Count == 1
            ? $"{word} {item.Episodes[0]:00}"
            : $"{word}s {item.Episodes[0]:00}-{item.Episodes[item.Episodes.Count - 1]:00}";
    }

    public static GalleryText For(LibraryGroup group, IReadOnlyList<LibraryItem> items, PictureKind kind)
    {
        var (title, year) = TitleAndYear(group.Title, group.PosterYear ?? group.Year?.ToString());
        var text = new GalleryText { Title = title, Year = year };
        if (kind == PictureKind.Series)
        {
            if (text.Year == null)
            {
                var years = items.Select(x => x.PosterYear ?? x.Year?.ToString()).Where(x => x != null).OrderBy(x => x).ToList();
                // Only when every film has one, or the span would be wrong.
                if (years.Count == items.Count && years.Count > 0)
                    text.Year = years[0] == years[years.Count - 1] ? years[0] : $"{years[0]}-{years[years.Count - 1]}";
            }
            text.Side = group.Subtitle;
            text.Count = items.Count == 1 ? "1 Film" : $"{items.Count} Films";
            return text;
        }

        var episodes = items.Sum(x => Math.Max(1, x.Episodes.Count));
        text.Count = episodes == 1 ? "1 Episode" : $"{episodes} Episodes";
        var seasons = items.Select(x => x.Season ?? 1).Distinct().ToList();
        var regular = seasons.Where(x => x != 0).ToList();
        text.Side = group.Subtitle ?? (regular.Count > 1 ? $"{regular.Count} Seasons" : regular.Count == 1 ? $"Season {regular[0]}" : "Specials");
        return text;
    }
}
