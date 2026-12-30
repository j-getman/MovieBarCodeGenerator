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
using MovieBarCodeGenerator.Core.Colour;
using NUnit.Framework;
using System;
using System.IO;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class MatchTests
{
    /// <summary>A scene of its own for every second, shown at a share of its light and colour.</summary>
    private static MovieAnalysis Film(double light, int seed = 0)
    {
        var film = CanvasTests.Film(200, s => (0, 0, 0, false));
        for (int s = 0; s < film.Samples.Count; s++)
        {
            var random = new Random(seed + s);
            var pixels = film.Samples[s].Thumbnail;
            for (int i = 0; i < pixels.Length; i += 3)
            {
                var grey = 0.05 + 0.4 * random.NextDouble();
                pixels[i] = ColorSpaces.ToSrgb(grey * 1.3 * light);
                pixels[i + 1] = ColorSpaces.ToSrgb(grey * light);
                pixels[i + 2] = ColorSpaces.ToSrgb(grey * 0.8 * light);
            }
        }
        return film;
    }

    [Test]
    public void FindsTheWhiteThatEvensOutTheLight()
    {
        // The HDR copy shows 0.8 of the light at 203 nits, so 162 nits would show all of it.
        var fit = HdrMatch.Fit(Film(0.8), Film(1), 203);
        Assert.AreEqual(162, fit.White, 6);
        Assert.AreEqual(0, fit.Saturation, 4);
        Assert.IsFalse(fit.Limited);
    }

    [Test]
    public void StaysWithinSensibleLimits()
    {
        var fit = HdrMatch.Fit(Film(0.3), Film(1), 203);
        Assert.AreEqual(AnalysisSettings.LowestWhite, fit.White);
        Assert.IsTrue(fit.Limited);
    }

    [Test]
    public void DifferentFilmsAreNotMatched()
    {
        Assert.IsNull(HdrMatch.Fit(Film(1), Film(1, seed: 5000), 203));
    }

    [Test]
    public void SettingsAreSavedPerFilm()
    {
        var store = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
        try
        {
            new FilmSettings(store).Save("film.mkv", new ColourSettings { Saturation = 12, HdrWhite = 160 });
            var back = new FilmSettings(store).Get("film.mkv");
            Assert.AreEqual(12, back.Saturation);
            Assert.AreEqual(160, back.HdrWhite);
            Assert.IsNull(new FilmSettings(store).Get("other.mkv"));
        }
        finally
        {
            File.Delete(store);
        }
    }
}
