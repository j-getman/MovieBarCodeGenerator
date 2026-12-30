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
using MovieBarCodeGenerator.Core.Library;
using MovieBarCodeGenerator.Core.Rendering;
using NUnit.Framework;
using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class CreditsTests
{
    private const string Xml = "<?xml version=\"1.0\"?>\n<movie><title>Night</title><premiered>2019-03-01</premiered>"
        + "<director>A B</director><credits>C D</credits><credits>E F</credits><mpaa>R</mpaa><plot>Long.</plot><outline>Short.</outline>"
        + "<actor><name>1</name></actor><actor><name>2</name></actor><actor><name>3</name></actor>"
        + "<actor><name>4</name></actor><actor><name>5</name></actor><actor><name>6</name></actor></movie>";

    private string _folder;

    [SetUp]
    public void Make()
    {
        _folder = Path.Combine(Path.GetTempPath(), "credits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void Remove() => Directory.Delete(_folder, true);

    [Test]
    public void The_nfo_gives_the_words()
    {
        var info = Nfo.Parse(Xml + "\nhttps://example.invalid/1");
        Assert.AreEqual("Night", info.Title);
        Assert.AreEqual("2019", info.Year);
        Assert.AreEqual("A B", info.Director);
        Assert.AreEqual("C D, E F", info.Writer);
        Assert.AreEqual("1\n2\n3\n4\n5", info.Cast);
        Assert.AreEqual("Short.", info.Plot);
        Assert.AreEqual("R", info.Rating);
    }

    [Test]
    public void An_nfo_that_is_not_plain_xml_gives_nothing()
    {
        Assert.IsNull(Nfo.Parse("https://example.invalid/1"));
        Assert.IsNull(Nfo.Parse("<movie><title>broken</movie>"));
        var info = Nfo.Parse("<!DOCTYPE movie [<!ENTITY x SYSTEM \"file:///etc/hostname\">]><movie><title>&x;</title></movie>");
        Assert.IsNull(info);
    }

    [Test]
    public void The_nfo_is_the_one_named_for_the_film()
    {
        var film = Path.Combine(_folder, "Night.mkv");
        File.WriteAllText(Path.Combine(_folder, "Other.nfo"), Xml);
        Assert.IsNull(Nfo.For(film));
        File.WriteAllText(Path.Combine(_folder, "Night.nfo"), Xml);
        Assert.AreEqual("Night", Nfo.For(film).Title);
    }

    private static Bitmap Poster(CreditsInfo info, IAnalysisRenderer style = null)
    {
        var film = CanvasTests.Film(120, s => ((byte)200, (byte)20, (byte)30, false));
        return CreditsPoster.Draw(info, film, null, style ?? StyleCatalog.All[0], 600, 800, null);
    }

    private static bool Red(Color c) => c.R > 150 && c.G < 80;

    [Test]
    public void Empty_fields_leave_their_room_to_the_art()
    {
        using var bare = Poster(new CreditsInfo());
        using var full = Poster(new CreditsInfo { Title = "Night", Quote = "Words.", Plot = "Short." });
        Assert.AreEqual(Color.FromArgb(250, 249, 246).ToArgb(), bare.GetPixel(2, 2).ToArgb());
        Assert.IsTrue(Red(bare.GetPixel(300, 60)));
        Assert.IsFalse(Red(full.GetPixel(300, 60)));
        Assert.IsTrue(Red(full.GetPixel(300, 400)));
    }

    [Test]
    public void A_half_disc_stands_on_the_lower_edge()
    {
        var half = StyleCatalog.All.Single(x => x.Name == "half-disc");
        using var poster = Poster(new CreditsInfo(), half);
        var rows = Enumerable.Range(0, 640).Where(y => Red(poster.GetPixel(100, y))).ToList();
        Assert.Greater(rows.Min(), 400);
        Assert.Greater(rows.Max(), 640 - 40);
    }

    [Test]
    public void A_picture_of_your_own_is_the_art_and_stays_free()
    {
        var path = Path.Combine(_folder, "art.png");
        using (var art = new Bitmap(40, 30))
        {
            using (var graphics = Graphics.FromImage(art))
                graphics.Clear(Color.Blue);
            art.Save(path);
        }
        using var poster = Poster(new CreditsInfo { Art = path });
        Assert.AreEqual(Color.Blue.ToArgb(), poster.GetPixel(300, 400).ToArgb());
        File.Delete(path);
        Assert.Throws<ParameterValidationException>(() => Poster(new CreditsInfo { Art = path }).Dispose());
    }

    [Test]
    public void An_unknown_paper_is_refused() =>
        Assert.Throws<ParameterValidationException>(() => Poster(new CreditsInfo { Paper = "Pink" }).Dispose());
}
