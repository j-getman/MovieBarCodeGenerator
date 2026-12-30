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

namespace MovieBarCodeGenerator.Core.Colour;

/// <summary>Color settings saved for one film, one "path TAB settings" per line, in a file of the user.</summary>
public class FilmSettings
{
    private readonly SortedDictionary<string, string> _films = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _path;

    public static string DefaultPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MovieBarCodeGenerator", "film-settings.txt");

    public FilmSettings(string path = null)
    {
        _path = path ?? DefaultPath;
        if (!File.Exists(_path))
            return;
        foreach (var line in File.ReadAllLines(_path, Encoding.UTF8))
        {
            var tab = line.LastIndexOf('\t');
            if (tab > 0)
                _films[line.Substring(0, tab)] = line.Substring(tab + 1);
        }
    }

    /// <returns>Null when nothing is saved for the film, or what is saved cannot be read.</returns>
    public ColourSettings Get(string film)
    {
        if (!_films.TryGetValue(System.IO.Path.GetFullPath(film), out var text))
            return null;
        try
        {
            return ColourSettings.Parse(text);
        }
        catch (ParameterValidationException)
        {
            return null;
        }
    }

    public void Save(string film, ColourSettings settings)
    {
        var path = System.IO.Path.GetFullPath(film);
        if (path.IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0)
            throw new ParameterValidationException("This file name has a tab or a line break, so nothing can be saved for it.");
        _films[path] = settings.ToString();
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_path)));
        File.WriteAllLines(_path, _films.Select(x => x.Key + "\t" + x.Value), Encoding.UTF8);
    }
}
