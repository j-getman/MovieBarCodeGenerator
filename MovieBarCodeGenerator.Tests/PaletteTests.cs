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

using MovieBarCodeGenerator.Core;
using MovieBarCodeGenerator.Core.Analysis;
using MovieBarCodeGenerator.Core.Export;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class PaletteTests
{
    /// <summary>Mostly grey and skin, with red, teal and blue for a tenth each, black and white now and then.</summary>
    private static FilmPalette Palette(double striking = 0.8, IReadOnlyList<Cut> cuts = null)
    {
        var colors = new (byte, byte, byte)[]
        {
            (120, 120, 120), (120, 120, 120), (200, 150, 125), (200, 150, 125), (200, 20, 30),
            (0, 140, 140), (30, 60, 200), (4, 4, 4), (245, 244, 242), (120, 120, 120),
        };
        var film = CanvasTests.Film(200, s => (colors[s % 10].Item1, colors[s % 10].Item2, colors[s % 10].Item3, false));
        var finder = new PaletteFinder(new[] { new PaletteFilm { Analysis = film, Cuts = cuts } });
        var palette = finder.Find(4, striking);
        palette.Name = "A \"film\"";
        return palette;
    }

    [Test]
    public void Vivid_colors_beat_greys_and_skin()
    {
        var palette = Palette();
        CollectionAssert.IsSubsetOf(new[] { "#c8141e", "#008c8c", "#1e3cc8" }, palette.Colors.Select(x => x.Hex).ToList());
        CollectionAssert.DoesNotContain(palette.Colors.Select(x => x.Hex).ToList(), "#787878");
        Assert.AreEqual(1, palette.Colors.Sum(x => x.Weight), 1e-6);
        Assert.AreEqual("#040404", palette.Ground.Hex);
        Assert.AreEqual("#f5f4f2", palette.Light.Hex);
    }

    [Test]
    public void What_is_cut_gives_no_color()
    {
        var cuts = Enumerable.Range(0, 20).Select(i => new Cut(i * 10 + 4, i * 10 + 5)).ToList();
        CollectionAssert.DoesNotContain(Palette(cuts: cuts).Colors.Select(x => x.Hex).ToList(), "#c8141e");
    }

    [Test]
    public void The_files_have_their_formats()
    {
        var palette = Palette();
        var json = PaletteFiles.Json(palette);
        StringAssert.StartsWith("{\"type\":\"nightroost-palette\",\"version\":1,\"name\":\"A \\\"film\\\"\",\"year\":null,\"ground\":\"#040404\"", json);
        StringAssert.IsMatch("\"colors\":\\[\\{\"hex\":\"#[0-9a-f]{6}\",\"weight\":0\\.\\d+\\}", json);
        var ase = PaletteFiles.Ase(palette);
        Assert.AreEqual("ASEF", System.Text.Encoding.ASCII.GetString(ase, 0, 4));
        Assert.AreEqual(6, ase[11]);
        StringAssert.StartsWith("GIMP Palette\n", PaletteFiles.Gpl(palette));
        StringAssert.Contains("--ground: #040404;", PaletteFiles.Css(palette));
    }
}
