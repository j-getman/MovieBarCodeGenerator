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


using System.Text;

namespace MovieBarCodeGenerator.Core.Library;

/// <summary>The detected plan in words.</summary>
public static class LibraryPlanText
{
    public static string Describe(LibraryPlan plan)
    {
        var text = new StringBuilder();
        foreach (var group in plan.Groups)
        {
            var kind = group.Kind == GroupKind.Show ? "Show" : group.Kind == GroupKind.Series ? "Film series" : "Film";
            text.AppendLine($"{kind}: {group.DisplayName}{(group.Include ? "" : "  (left out)")}");
            int? season = null;
            foreach (var item in group.Items)
            {
                if (group.Kind == GroupKind.Show && item.Season != season)
                {
                    season = item.Season;
                    text.AppendLine($"  {LibraryRunner.SeasonName(season)}");
                }
                var mark = item.Include ? "+" : "-";
                var why = item.Include ? "" : $"  (skipped: {item.SkipReason ?? "by you"})";
                text.AppendLine($"    {mark} {item.DisplayName}  [{item.File.RelativePath}, {Size(item.File.Size)}]{why}");
            }
        }
        foreach (var problem in plan.Problems)
            text.AppendLine("Problem: " + problem);
        text.Append($"{plan.Included.Count()} video(s) to read, {plan.Groups.Sum(x => x.Items.Count) - plan.Included.Count()} left out.");
        return text.ToString();
    }

    private static string Size(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1 << 20):0.0} MB";
}
