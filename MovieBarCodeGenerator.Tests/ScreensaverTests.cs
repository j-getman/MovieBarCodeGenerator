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

using MovieBarCodeScreensaver;
using NUnit.Framework;
using System;
using System.Drawing;
using System.IO;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class ScreensaverTests
{
    [TestCase("", SaverMode.Configure, 0)]
    [TestCase("/s", SaverMode.Run, 0)]
    [TestCase("/S", SaverMode.Run, 0)]
    [TestCase("/p 1234", SaverMode.Preview, 1234)]
    [TestCase("/c:99", SaverMode.Configure, 99)]
    public void Reads_what_windows_passes(string line, SaverMode mode, int window)
    {
        var result = SaverMath.Parse(line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        Assert.That(result, Is.EqualTo((mode, new IntPtr(window))));
    }

    [TestCase(3840, 2160)]
    [TestCase(12000, 4800)]
    [TestCase(2400, 3000)]
    public void A_picture_always_moves_and_covers_or_stays_whole(int width, int height)
    {
        var screen = new Size(2560, 1440);
        var previous = RectangleF.Empty;
        for (int t = 0; t < 300; t += 5)
        {
            var at = SaverMath.Place(screen, new Size(width, height), t);
            Assert.That(at, Is.Not.EqualTo(previous));
            var covers = at.Left <= 0.5 && at.Top <= 0.5 && at.Right >= 2559.5 && at.Bottom >= 1439.5;
            var whole = at.Left >= -0.5 && at.Top >= -0.5 && at.Right <= 2560.5 && at.Bottom <= 1440.5;
            Assert.That(covers || whole, Is.True);
            previous = at;
        }
        Assert.That(SaverMath.NextShare(0, 30), Is.EqualTo(0));
        Assert.That(SaverMath.NextShare(30, 30), Is.EqualTo(1));
    }

    [Test]
    public void Settings_are_kept_in_a_text_file()
    {
        var path = Path.GetTempFileName();
        new SaverSettings { Folder = @"C:\a b", Seconds = 45, Dim = 40, Title = true }.Save(path);
        var read = SaverSettings.Load(path);
        File.Delete(path);
        Assert.That((read.Folder, read.Seconds, read.Dim, read.Title), Is.EqualTo((@"C:\a b", 45, 40, true)));
    }
}
