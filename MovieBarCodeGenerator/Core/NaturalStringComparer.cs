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

namespace MovieBarCodeGenerator.Core;

/// <summary>Case insensitive, with runs of digits compared as numbers: "E2" comes before "E10".</summary>
public class NaturalStringComparer : IComparer<string>
{
    public static NaturalStringComparer Instance { get; } = new();

    public int Compare(string x, string y)
    {
        x ??= "";
        y ??= "";
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                var a = ReadNumber(x, ref i);
                var b = ReadNumber(y, ref j);
                var byValue = a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
                if (byValue != 0)
                    return byValue;
            }
            else
            {
                var byCharacter = char.ToUpperInvariant(x[i++]).CompareTo(char.ToUpperInvariant(y[j++]));
                if (byCharacter != 0)
                    return byCharacter;
            }
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }

    private static string ReadNumber(string text, ref int index)
    {
        var start = index;
        while (index < text.Length && char.IsDigit(text[index]))
            index++;
        return text.Substring(start, index - start).TrimStart('0');
    }
}
