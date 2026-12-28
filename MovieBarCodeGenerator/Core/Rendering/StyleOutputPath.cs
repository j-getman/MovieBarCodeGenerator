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

namespace MovieBarCodeGenerator.Core.Rendering;

public static class StyleOutputPath
{
    /// <summary>Same naming rules as for the other barcodes: base name, suffix, extension.</summary>
    public static string Get(string rawBaseOutputPath, string inputPath, string suffix)
    {
        var path = rawBaseOutputPath?.Trim('"');
        if (string.IsNullOrWhiteSpace(path))
        {
            path = SafeName(inputPath) + ".png";
        }
        if (!Path.HasExtension(path))
        {
            path += ".png";
        }
        var name = Path.GetFileNameWithoutExtension(path) + suffix + Path.GetExtension(path);
        return Path.Combine(Path.GetDirectoryName(path) ?? "", name);
    }

    private static string SafeName(string input)
    {
        try
        {
            var name = Path.GetFileNameWithoutExtension(input);
            return string.IsNullOrEmpty(name) ? "output" : name;
        }
        catch (ArgumentException)
        {
            return "output";
        }
    }
}
