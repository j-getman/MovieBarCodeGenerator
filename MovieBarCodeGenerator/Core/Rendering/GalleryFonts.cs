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


using System.Drawing;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MovieBarCodeGenerator.Core.Rendering;

/// <summary>
/// The fonts built into the program (SIL Open Font License, see the Fonts folder), with installed
/// Windows fonts as a fallback.
/// </summary>
public static class GalleryFonts
{
    private static readonly object Sync = new();
    private static PrivateFontCollection _collection;

    public static FontFamily Bold => Find("MBG Montserrat ExtraBold", "Segoe UI Black", "Arial Black", "Segoe UI");
    public static FontFamily Medium => Find("MBG Montserrat SemiBold", "Segoe UI Semibold", "Segoe UI");
    public static FontFamily Display => Find("Anton", "Impact", "Segoe UI Black", "Arial Black");

    // Some GDI+ implementations list private fonts which they cannot then draw with.
    private static bool Usable(FontFamily family)
    {
        try
        {
            var style = family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
            return family.GetCellAscent(style) > 0;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static FontFamily Find(string name, params string[] fallbacks)
    {
        lock (Sync)
        {
            if (_collection == null)
            {
                _collection = new PrivateFontCollection();
                var assembly = Assembly.GetExecutingAssembly();
                foreach (var resource in assembly.GetManifestResourceNames().Where(x => x.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)))
                {
                    using var stream = assembly.GetManifestResourceStream(resource);
                    var bytes = new byte[stream.Length];
                    for (int read = 0; read < bytes.Length;)
                        read += stream.Read(bytes, read, bytes.Length - read);
                    // GDI+ keeps using this memory, so it lives as long as the program.
                    var memory = Marshal.AllocCoTaskMem(bytes.Length);
                    Marshal.Copy(bytes, 0, memory, bytes.Length);
                    _collection.AddMemoryFont(memory, bytes.Length);
                }
            }

            var own = _collection.Families.FirstOrDefault(x => x.Name == name);
            if (own != null && Usable(own))
                return own;

            using var installed = new InstalledFontCollection();
            foreach (var fallback in new[] { name }.Concat(fallbacks))
            {
                var family = installed.Families.FirstOrDefault(x => x.Name == fallback);
                if (family != null && Usable(family))
                    return new FontFamily(family.Name);
            }
            return FontFamily.GenericSansSerif;
        }
    }
}
