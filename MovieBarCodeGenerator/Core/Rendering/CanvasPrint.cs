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

/// <summary>
/// The choices behind "Canvas print": a strip for the wall, edge to edge, without words. The button only
/// sets a shape, a color and a layout; black bars are removed and logos and end credits left out.
/// </summary>
public static class CanvasPrint
{
    public const string Size = "40x16in";
    public const string Shape = "smooth";
    public const string Color = "Canvas";
}
