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

using System;
using System.Globalization;
using System.IO;

namespace MovieBarCodeScreensaver;

/// <summary>The choices, in a small text file of the user. Nothing goes into the registry.</summary>
public class SaverSettings
{
    public string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Barcodes");
    public int Seconds { get; set; } = 30;
    /// <summary>Percent darker, to spare an OLED screen.</summary>
    public int Dim { get; set; }
    public bool Title { get; set; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MovieBarCodeGenerator", "screensaver.txt");

    public static SaverSettings Load(string path = null)
    {
        var result = new SaverSettings();
        try
        {
            foreach (var line in File.ReadAllLines(path ?? DefaultPath))
            {
                var equals = line.IndexOf('=');
                if (equals < 1)
                    continue;
                var value = line.Substring(equals + 1).Trim();
                int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number);
                switch (line.Substring(0, equals).Trim())
                {
                    case "folder": result.Folder = value; break;
                    case "seconds": result.Seconds = Math.Max(5, Math.Min(3600, number)); break;
                    case "dim": result.Dim = Math.Max(0, Math.Min(90, number)); break;
                    case "title": result.Title = value == "on"; break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
        }
        return result;
    }

    public void Save(string path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        File.WriteAllLines(path, new[] { "folder=" + Folder, "seconds=" + Seconds, "dim=" + Dim, "title=" + (Title ? "on" : "off") });
    }
}
