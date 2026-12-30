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

using MovieBarCodeGenerator.Core.Rendering;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MovieBarCodeGenerator.Tests;

[TestFixture]
public class CircleTests
{
    private static IAnalysisRenderer Shape(string name) => StyleCatalog.Parse(name).Single();

    [Test]
    public void AHalfDiscRunsFromLeftToRight()
    {
        var half = Shape("half-disc");
        // 200 x 100: the half disc stands on the lower edge, its centre in the middle.
        var left = half.TimeAt(10, 95, 200, 100);
        var top = half.TimeAt(100, 10, 200, 100);
        var right = half.TimeAt(190, 95, 200, 100);
        Assert.Less(left, 0.1);
        Assert.AreEqual(0.5, top.Value, 0.02);
        Assert.Greater(right, 0.9);
    }

    [Test]
    public void DirectionReversesTime()
    {
        var out_ = (ICircular)Shape("rings");
        var shape = out_.Shape.Copy();
        shape.Inward = true;
        var a = out_.TimeAt(150, 100, 200, 200).Value;
        Assert.AreEqual(1 - a, out_.With(shape).TimeAt(150, 100, 200, 200).Value, 1e-9);
    }

    [TestCase("rings-close")]
    [TestCase("sweep")]
    public void FilledFramingsLeaveNoCornerEmpty(string name)
    {
        var film = CanvasTests.Film(60, s => (200, 120, 60, false));
        var picture = Shape(name).Render(film, new RenderSettings { Width = 160, Height = 90 });
        foreach (var (x, y) in new[] { (1, 1), (158, 1), (1, 88), (158, 88), (80, 45) })
            Assert.Greater(picture.Pixels[(y * 160 + x) * 3], 150, $"{name} at {x},{y}");
    }

    [Test]
    public void TheWholeFilmIsInViewWhenTheCentreIsOutside()
    {
        var sweep = Shape("sweep");
        var seen = new List<double>();
        for (int y = 0; y < 90; y++)
            seen.Add(sweep.TimeAt(99.2, y + 0.5, 160, 90).Value);
        seen.Add(sweep.TimeAt(0.5, 89.5, 160, 90).Value);
        Assert.Less(seen.Min(), 0.05);
        Assert.Greater(sweep.TimeAt(0.5, 0.5, 160, 90).Value, 0.95);
    }

    [Test]
    public void TheCommandLineChangesOnlyRoundShapes()
    {
        var styles = CircleOptions.Apply(StyleCatalog.Parse("columns,disc"),
            new Dictionary<string, string> { ["arc"] = "270", ["hole"] = "0" });
        Assert.AreSame(StyleCatalog.All[0], styles[0]);
        Assert.AreEqual(270, ((ICircular)styles[1]).Shape.Arc);
        Assert.AreEqual(0, ((ICircular)styles[1]).Shape.Hole);
    }
}
