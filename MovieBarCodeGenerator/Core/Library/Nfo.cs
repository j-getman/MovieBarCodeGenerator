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
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace MovieBarCodeGenerator.Core.Library;

/// <summary>Reads the words for a credits poster from the .nfo file that media libraries keep beside a film. Read only.</summary>
public static class Nfo
{
    private const int MostBytes = 2_000_000;

    /// <returns>Null when there is no readable .nfo of this film: the name of the film's file, or movie.nfo.</returns>
    public static CreditsInfo For(string filmPath)
    {
        try
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(filmPath));
            var names = new[] { Path.ChangeExtension(Path.GetFullPath(filmPath), ".nfo"), Path.Combine(folder, "movie.nfo") };
            foreach (var path in names)
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > MostBytes)
                    continue;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                if (Parse(reader.ReadToEnd()) is { } info)
                    return info;
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
        }
        return null;
    }

    public static CreditsInfo Parse(string text)
    {
        // A web address after the XML is common: take only the element itself.
        XElement root = null;
        foreach (var tag in new[] { "movie", "episodedetails" })
        {
            var from = text.IndexOf("<" + tag, StringComparison.Ordinal);
            var to = text.LastIndexOf("</" + tag + ">", StringComparison.Ordinal);
            if (from < 0 || to < from)
                continue;
            try
            {
                // No document type and no outside references: the file is not trusted.
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MostBytes };
                using var reader = XmlReader.Create(new StringReader(text.Substring(from, to + tag.Length + 3 - from)), settings);
                root = XElement.Load(reader);
                break;
            }
            catch (XmlException)
            {
            }
        }
        if (root == null)
            return null;

        string One(string name) => root.Element(name)?.Value.Trim() ?? "";
        List<string> All(string name) => root.Elements(name).Select(x => x.Value.Trim()).Where(x => x.Length > 0).Distinct().ToList();
        var year = One("year");
        if (year.Length == 0 && One("premiered").Length >= 4)
            year = One("premiered").Substring(0, 4);
        var cast = root.Elements("actor").Select(x => x.Element("name")?.Value.Trim()).Where(x => !string.IsNullOrEmpty(x)).Take(CreditsInfo.MostCast);
        return new CreditsInfo
        {
            Title = One("title"),
            Year = year,
            Director = string.Join(", ", All("director").Take(3)),
            Writer = string.Join(", ", All("credits").Take(3)),
            Cast = string.Join("\n", cast),
            Plot = One("outline").Length > 0 ? One("outline") : One("plot"),
            Rating = One("mpaa"),
        };
    }
}
