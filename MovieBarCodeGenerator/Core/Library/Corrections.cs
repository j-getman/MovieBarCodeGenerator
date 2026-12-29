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
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MovieBarCodeGenerator.Core.Library;

/// <summary>
/// The user's changes to a detected plan: titles, order, exclusions, credit lengths.
/// A small text file kept next to the analysis cache, never in the media folder.
/// </summary>
public class Corrections
{
    private readonly Dictionary<string, Dictionary<string, string>> _sections = new(StringComparer.OrdinalIgnoreCase);

    public string Path { get; private set; }
    public List<string> Warnings { get; } = new();

    public static string PathFor(string cacheDirectory, string libraryRoot)
    {
        var root = libraryRoot.TrimEnd('/', '\\');
        var name = root.Split('/', '\\').Last();
        var safe = new string(name.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-').Take(40).ToArray()).Trim();
        using var sha = SHA256.Create();
        var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(root.ToLowerInvariant())), 0, 6).Replace("-", "").ToLowerInvariant();
        return System.IO.Path.Combine(cacheDirectory, "libraries", $"{(safe.Length == 0 ? "library" : safe)}-{hash}.txt");
    }

    /// <summary>
    /// Load the file of this library. If there is none, a file of the same items is taken over:
    /// the library was probably moved.
    /// </summary>
    public static Corrections LoadFor(string cacheDirectory, LibraryPlan plan)
    {
        var path = PathFor(cacheDirectory, plan.Root);
        var result = Load(path);
        var folder = System.IO.Path.GetDirectoryName(path);
        if (!File.Exists(path) && Directory.Exists(folder))
        {
            var ids = new HashSet<string>(plan.Groups.SelectMany(x => x.Items).Select(x => "item " + x.File.RelativePath), StringComparer.OrdinalIgnoreCase);
            foreach (var other in Directory.GetFiles(folder, "*.txt"))
            {
                var candidate = Load(other);
                var items = candidate._sections.Keys.Where(x => x.StartsWith("item ", StringComparison.OrdinalIgnoreCase)).ToList();
                if (items.Count > 0 && items.Count(ids.Contains) * 2 > items.Count)
                {
                    candidate.Path = path;
                    candidate.Warnings.Add($"Corrections taken over from '{other}'.");
                    return candidate;
                }
            }
        }
        return result;
    }

    public static Corrections Load(string path)
    {
        var result = new Corrections { Path = path };
        if (!File.Exists(path))
            return result;

        Dictionary<string, string> section = null;
        var number = 0;
        foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            number++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#"))
                continue;
            if (line.StartsWith("[") && line.EndsWith("]"))
            {
                section = result.Section(line.Substring(1, line.Length - 2).Trim());
                continue;
            }
            var equals = line.IndexOf('=');
            if (section == null || equals < 1)
            {
                result.Warnings.Add($"Line {number} of the corrections file is not understood: {line}");
                continue;
            }
            section[line.Substring(0, equals).Trim().ToLowerInvariant()] = line.Substring(equals + 1).Trim();
        }
        return result;
    }

    private Dictionary<string, string> Section(string name)
    {
        if (!_sections.TryGetValue(name, out var section))
        {
            _sections[name] = section = new Dictionary<string, string>();
        }
        return section;
    }

    public void SetGroup(string id, string key, string value) => Section("group " + id)[key] = value;

    public void SetItem(string relativePath, string key, string value) => Section("item " + relativePath)[key] = value;

    public void Apply(LibraryPlan plan)
    {
        foreach (var group in plan.Groups)
        {
            if (_sections.TryGetValue("group " + group.Id, out var changes))
            {
                // A new title loses the year of the folder name; posters still print it.
                group.PosterYear = changes.TryGetValue("year", out var year) ? year : group.Year?.ToString();
                if (changes.TryGetValue("subtitle", out var subtitle))
                    group.Subtitle = subtitle.Length > 0 ? subtitle : null;
                if (changes.TryGetValue("title", out var title) && title.Length > 0)
                {
                    group.Title = title;
                    group.Year = null;
                }
                if (changes.TryGetValue("include", out var include))
                    group.Include = IsYes(include);
                group.SkipStart = Seconds(changes, "skip-start") ?? group.SkipStart;
                group.SkipEnd = Seconds(changes, "skip-end") ?? group.SkipEnd;
                if (changes.TryGetValue("cuts", out var cuts))
                {
                    foreach (var item in group.Items)
                        item.KeepRepeats = !IsYes(cuts);
                }
            }

            foreach (var item in group.Items)
            {
                if (!_sections.TryGetValue("item " + item.File.RelativePath, out var itemChanges))
                    continue;
                item.PosterYear = itemChanges.TryGetValue("year", out var itemYear) ? itemYear : item.Year?.ToString();
                if (itemChanges.TryGetValue("cuts", out var cuts))
                    item.KeepRepeats = !IsYes(cuts);
                if (itemChanges.TryGetValue("title", out var title))
                {
                    item.Title = title;
                    // The given title is used as it stands.
                    item.Year = null;
                }
                if (itemChanges.TryGetValue("include", out var include))
                {
                    item.Include = IsYes(include);
                    if (item.Include)
                        item.SkipReason = null;
                }
                if (itemChanges.TryGetValue("order", out var order))
                {
                    if (double.TryParse(order, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                        item.Order = value;
                    else
                        Warnings.Add($"Order '{order}' of '{item.File.RelativePath}' is not a number.");
                }
            }

            // Items given a place go there (1 is first), the others fill the rest in their usual order.
            var placed = group.Items.Where(x => x.Order != null).OrderBy(x => x.Order.Value).ToList();
            if (placed.Count > 0)
            {
                var rest = group.Items.Where(x => x.Order == null).ToList();
                foreach (var item in placed)
                {
                    var index = (int)Math.Max(0, Math.Min(rest.Count, item.Order.Value - 1));
                    rest.Insert(index, item);
                }
                group.Items.Clear();
                group.Items.AddRange(rest);
            }
        }
    }

    private static bool IsYes(string value) =>
        !new[] { "no", "false", "0", "off" }.Contains(value.Trim().ToLowerInvariant());

    private double? Seconds(Dictionary<string, string> changes, string key)
    {
        if (!changes.TryGetValue(key, out var text))
            return null;
        if (FilmRange.TryParseTime(text, out var seconds))
            return seconds;
        Warnings.Add($"'{text}' is not a time.");
        return null;
    }

    /// <summary>Write the file. An existing file is only replaced by what was loaded from it plus the changes.</summary>
    public void Save()
    {
        var text = new StringBuilder("# Corrections to a detected library. Remove the '#' of a line to use it.\n");
        foreach (var section in _sections.Where(x => x.Value.Count > 0))
        {
            text.Append('\n').Append('[').Append(section.Key).Append("]\n");
            foreach (var pair in section.Value)
            {
                text.Append(pair.Key).Append(" = ").Append(pair.Value).Append('\n');
            }
        }
        Write(text.ToString());
    }

    /// <summary>For --plan: a file listing everything, all commented out, unless one exists already.</summary>
    public void SaveTemplate(LibraryPlan plan)
    {
        if (File.Exists(Path) || _sections.Count > 0)
            return;

        var text = new StringBuilder(
            "# Corrections to a detected library. Remove the '#' in front of a section and a setting to use it.\n"
            + "# group: title, include = no, skip-start = 1:30, skip-end = 45 (opening and closing credits)\n"
            + "#        year = 1999, subtitle = Season one (gallery posters), cuts = no (keep repeated openings)\n"
            + "# item:  title, include = no (or yes, for something skipped), order = 1, year, cuts = no\n");
        foreach (var group in plan.Groups)
        {
            text.Append($"\n#[group {group.Id}]\n#title = {group.DisplayName}\n");
            foreach (var item in group.Items)
            {
                text.Append($"#[item {item.File.RelativePath}]\n#title = {item.Title}\n#include = {(item.Include ? "yes" : "no")}\n");
            }
        }
        Write(text.ToString());
    }

    private void Write(string text)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
        File.WriteAllText(Path, text.Replace("\n", Environment.NewLine), new UTF8Encoding(true));
    }
}
