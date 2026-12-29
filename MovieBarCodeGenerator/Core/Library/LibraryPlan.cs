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

/// <summary>A video file as found in the library folder.</summary>
public class MediaFile
{
    /// <summary>Below the library folder, with '/' between the parts.</summary>
    public string RelativePath { get; set; }
    public string FullPath { get; set; }
    public long Size { get; set; }
}

public enum GroupKind
{
    Show,
    /// <summary>Several films, or a plain folder of videos, in order.</summary>
    Series,
    Film,
}

public class LibraryItem
{
    public MediaFile File { get; set; }
    public string Title { get; set; }
    /// <summary>Null for films.</summary>
    public int? Season { get; set; }
    /// <summary>Empty when the name gives no episode number.</summary>
    public List<int> Episodes { get; set; } = new();
    public int? Year { get; set; }
    /// <summary>Set by the user to override the place in the group.</summary>
    public double? Order { get; set; }
    /// <summary>The year to print, when set by the user or kept from before a title was changed.</summary>
    public string PosterYear { get; set; }
    /// <summary>Set by the user: keep the parts found to repeat.</summary>
    public bool KeepRepeats { get; set; }
    public bool Include { get; set; } = true;
    /// <summary>Why the scanner left it out; null if it did not.</summary>
    public string SkipReason { get; set; }

    internal int? Part { get; set; }
    internal string Edition { get; set; }

    internal LibraryItem Copy() => (LibraryItem)MemberwiseClone();

    public string EpisodeLabel
    {
        get
        {
            if (Season == null || Episodes.Count == 0)
                return null;
            var label = $"S{Season:00}E{Episodes[0]:00}";
            return Episodes.Count == 1 ? label : $"{label}-E{Episodes[Episodes.Count - 1]:00}";
        }
    }

    /// <summary>For labels and file names: "S01E02 - Title" or "Film (1979)".</summary>
    public string DisplayName
    {
        get
        {
            var label = EpisodeLabel;
            if (label != null)
                return string.IsNullOrEmpty(Title) ? label : $"{label} - {Title}";
            var name = Year == null || Season != null ? Title : $"{Title} ({Year})";
            if (Edition != null)
                name += $" - {Edition}";
            return Part == null ? name : $"{name} - part {Part}";
        }
    }
}

public class LibraryGroup
{
    /// <summary>Stable across runs and library moves: used by the corrections file.</summary>
    public string Id { get; set; }
    public GroupKind Kind { get; set; }
    public string Title { get; set; }
    public int? Year { get; set; }
    public List<LibraryItem> Items { get; } = new();
    public string PosterYear { get; set; }
    /// <summary>The user's words for the small line of a poster.</summary>
    public string Subtitle { get; set; }
    public bool Include { get; set; } = true;
    /// <summary>Seconds of opening and closing credits to leave out of every item; null for the run's setting.</summary>
    public double? SkipStart { get; set; }
    public double? SkipEnd { get; set; }

    public string DisplayName => Year == null ? Title : $"{Title} ({Year})";

    /// <summary>A copy that is not changed by later moves and renames.</summary>
    public LibraryGroup Snapshot()
    {
        var copy = new LibraryGroup
        {
            Id = Id, Kind = Kind, Title = Title, Year = Year, PosterYear = PosterYear, Subtitle = Subtitle,
            Include = Include, SkipStart = SkipStart, SkipEnd = SkipEnd,
        };
        copy.Items.AddRange(Items.Select(x => x.Copy()));
        return copy;
    }

    public IEnumerable<LibraryItem> Included => Include ? Items.Where(x => x.Include) : Enumerable.Empty<LibraryItem>();
}

public class LibraryPlan
{
    public string Root { get; set; }
    public List<LibraryGroup> Groups { get; } = new();
    /// <summary>Folders that could not be read, and the like.</summary>
    public List<string> Problems { get; } = new();

    public IEnumerable<LibraryItem> Included => Groups.SelectMany(x => x.Included);
}
