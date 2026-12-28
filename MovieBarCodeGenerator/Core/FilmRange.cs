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

using System.Globalization;

namespace MovieBarCodeGenerator.Core;

/// <summary>The part of a film to draw, in seconds.</summary>
public class FilmRange
{
    public double Start { get; }
    public double End { get; }
    public double Length => End - Start;

    public FilmRange(double start, double end)
    {
        Start = start;
        End = end;
    }

    /// <summary>Apply manual trimming to a range.</summary>
    public FilmRange Trim(double duration, double trimStart, double trimEnd)
    {
        var start = Math.Max(Start, trimStart);
        var end = Math.Min(End, duration - trimEnd);
        if (end - start <= 0)
        {
            throw new ParameterValidationException("Trimming leaves nothing of the film.");
        }
        return new FilmRange(start, end);
    }

    /// <summary>Parse "90", "1:30" or "0:01:30" as seconds.</summary>
    public static bool TryParseTime(string text, out double seconds)
    {
        seconds = 0;
        var parts = (text ?? "").Trim().Split(':');
        if (parts.Length > 3)
            return false;

        foreach (var part in parts)
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                return false;
            seconds = seconds * 60 + value;
        }
        return true;
    }
}
