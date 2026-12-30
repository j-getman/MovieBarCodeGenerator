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

using MovieBarCodeGenerator.Core.Colour;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MovieBarCodeGenerator.Core.Analysis;

/// <summary>How a file says its picture is to be read. Null where it does not say.</summary>
public class ColorTags
{
    public string Matrix { get; set; }
    public string Primaries { get; set; }
    public string Transfer { get; set; }
    /// <summary>"limited" or "full".</summary>
    public string Range { get; set; }
    public int BitDepth { get; set; }
    public bool IsHdr => Transfer == "smpte2084" || Transfer == "arib-std-b67";

    private static readonly string[] Known =
    {
        "bt709", "bt470m", "bt470bg", "smpte170m", "smpte240m", "bt2020nc", "bt2020c", "bt2020", "gbr", "ycgco", "fcc", "ictcp",
    };

    /// <summary>Read the video stream line of "ffmpeg -i", such as "... yuv420p10le(tv, bt2020nc/bt2020/smpte2084), 3840x2160".</summary>
    public static ColorTags Parse(string streamLine)
    {
        var tags = new ColorTags();
        var format = Regex.Match(streamLine ?? "", @"\b((?:yuva?|yuvj|gbra?|rgb|bgr|gray|nv|p[024])[0-9a-z]*)(?:\(([^()]*)\))?(?=,|$|\s)");
        if (!format.Success)
            return tags;

        var name = format.Groups[1].Value;
        var depth = Regex.Match(name, @"(?:p|gray)(9|10|12|14|16)(?:le|be)$");
        tags.BitDepth = depth.Success ? int.Parse(depth.Groups[1].Value, CultureInfo.InvariantCulture) : 8;
        if (name.StartsWith("yuvj"))
            tags.Range = "full";

        foreach (var part in format.Groups[2].Value.Split(',').Select(x => x.Trim()))
        {
            if (part == "tv")
                tags.Range = "limited";
            else if (part == "pc")
                tags.Range = "full";
            else if (part.Count(c => c == '/') == 2)
            {
                var three = part.Split('/').Select(x => x == "unknown" || x == "reserved" ? null : x).ToArray();
                (tags.Matrix, tags.Primaries, tags.Transfer) = (three[0], three[1], three[2]);
            }
            else if (Known.Contains(part))
                tags.Matrix = tags.Primaries = tags.Transfer = part;
        }
        return tags;
    }
}

/// <summary>One side of a comparison.</summary>
public class ComparedFile
{
    public string Name { get; set; }
    public string Path { get; set; }
    /// <summary>Color settings this copy is shown with; null for as filmed.</summary>
    public ColourSettings Colour { get; set; }
    public MovieAnalysis Analysis { get; set; }
    public ColorTags Tags { get; set; } = new ColorTags();
}

/// <summary>Averages over the sampled frames of a film, as shown in sRGB.</summary>
public class PictureStats
{
    /// <summary>Mean and spread of OKLab lightness, 0 to 100.</summary>
    public double Lightness { get; private set; }
    public double Contrast { get; private set; }
    /// <summary>Mean OKLab chroma, times 100.</summary>
    public double Saturation { get; private set; }
    /// <summary>Mean OKLab b, times 100: above zero leans yellow, below blue.</summary>
    public double Warmth { get; private set; }
    /// <summary>The level (0 to 255) that only one pixel in two hundred is darker than.</summary>
    public int BlackLevel { get; private set; }

    public static PictureStats Of(MovieAnalysis analysis, ColourSettings colour = null)
    {
        double lightness = 0, squares = 0, chroma = 0, warmth = 0;
        var levels = new long[256];
        long count = 0;
        foreach (var sample in analysis.Samples)
        {
            var pixels = sample.Thumbnail;
            for (int i = 0; i + 2 < pixels.Length; i += 3)
            {
                double red = ColorSpaces.ToLinear(pixels[i]), green = ColorSpaces.ToLinear(pixels[i + 1]), blue = ColorSpaces.ToLinear(pixels[i + 2]);
                if (colour != null)
                    Grade.Apply(colour, ref red, ref green, ref blue);
                ColorSpaces.ToOklab(red, green, blue, out var l, out var a, out var b);
                lightness += l;
                squares += l * l;
                chroma += Math.Sqrt(a * a + b * b);
                warmth += b;
                levels[(int)(0.2126 * pixels[i] + 0.7152 * pixels[i + 1] + 0.0722 * pixels[i + 2] + 0.5)]++;
                count++;
            }
        }
        if (count == 0)
            return new PictureStats();

        var black = 0;
        for (long below = levels[0]; black < 255 && below < count / 200.0; )
            below += levels[++black];
        var mean = lightness / count;
        return new PictureStats
        {
            Lightness = mean * 100,
            Contrast = Math.Sqrt(Math.Max(0, squares / count - mean * mean)) * 100,
            Saturation = chroma / count * 100,
            Warmth = warmth / count * 100,
            BlackLevel = black,
        };
    }
}

/// <summary>What two copies of a film differ in: numbers, tags and likely causes, as text to copy.</summary>
public static class Comparison
{
    public static IReadOnlyList<string> Findings(ComparedFile first, ComparedFile second, PictureStats a, PictureStats b)
    {
        var findings = new List<string>();
        void Tag(string name, string x, string y)
        {
            if (x == null && y == null)
                findings.Add($"{name}: not tagged in either file; FFmpeg assumes one.");
            else if (x == null || y == null)
                findings.Add($"{name}: missing in {(x == null ? "A" : "B")}, {x ?? y} in {(x == null ? "B" : "A")}. Players may guess differently.");
            else if (x != y)
                findings.Add($"{name}: differs ({x} in A, {y} in B).");
        }
        Tag("Matrix", first.Tags.Matrix, second.Tags.Matrix);
        Tag("Primaries", first.Tags.Primaries, second.Tags.Primaries);
        Tag("Transfer", first.Tags.Transfer, second.Tags.Transfer);
        Tag("Range", first.Tags.Range, second.Tags.Range);
        if (first.Tags.BitDepth != second.Tags.BitDepth)
            findings.Add($"Bit depth: differs ({first.Tags.BitDepth} in A, {second.Tags.BitDepth} in B).");
        if (first.Tags.IsHdr != second.Tags.IsHdr)
        {
            findings.Add($"{(first.Tags.IsHdr ? "A" : "B")} is HDR: it was tone mapped to SDR here, so its numbers show the tone mapping as much as the film.");
        }

        var offset = b.BlackLevel - a.BlackLevel;
        var lifted = offset > 0 ? "B" : "A";
        if (Math.Abs(offset) >= 10 && Math.Abs(offset) <= 22 && Math.Min(a.BlackLevel, b.BlackLevel) <= 6)
            findings.Add($"Black level: {lifted} is lifted by {Math.Abs(offset)} levels, close to 16. This suggests a range mix-up (limited range read as full).");
        else if (Math.Abs(offset) >= 6)
            findings.Add($"Black level: {lifted} has lighter blacks, by {Math.Abs(offset)} levels.");

        foreach (var (letter, file) in new[] { ("A", first), ("B", second) })
        {
            if (file.Analysis.Warning != null)
                findings.Add($"{letter}: {file.Analysis.Warning}");
        }

        var (x, y) = (Shapes.Of(first.Analysis), Shapes.Of(second.Analysis));
        // Shapes under a twentieth of the film apart, or hardly seen, are the same framing.
        bool Has(IReadOnlyList<ShapeShare> shapes, ShapeShare wanted) =>
            wanted.Share < 0.02 || Math.Abs(shapes.Where(s => Math.Abs(s.Aspect / wanted.Aspect - 1) < 0.04).Sum(s => s.Share) - wanted.Share) < 0.1;
        if (!x.All(s => Has(y, s)) || !y.All(s => Has(x, s)))
            findings.Add($"Framing: the copies differ (A {Shapes.List(x)}; B {Shapes.List(y)}). Each is measured on its own picture.");
        var framingDiffers = !x.All(s => Has(y, s)) || !y.All(s => Has(x, s));
        if (first.Tags.IsHdr != second.Tags.IsHdr)
            findings.Add("Trust: tags and black level. Lightness and color of the HDR copy depend on the tone map, reference white and peak above; small gaps mean little.");
        else if (framingDiffers)
            findings.Add("Trust: tags and black level. Averages cover different picture where the framing differs; compare a stretch both show alike.");

        if (Math.Abs(first.Analysis.Duration - second.Analysis.Duration) > 2)
            findings.Add("The lengths differ, so 'by proportion' may not put the same scenes under each other.");
        return findings;
    }

    public static string Report(ComparedFile first, ComparedFile second)
    {
        var a = PictureStats.Of(first.Analysis, first.Colour);
        var b = PictureStats.Of(second.Analysis, second.Colour);
        var text = new StringBuilder();
        text.AppendLine("A: " + first.Name);
        text.AppendLine("B: " + second.Name);
        text.AppendLine("Picture shapes A: " + Shapes.List(Shapes.Of(first.Analysis)));
        text.AppendLine("Picture shapes B: " + Shapes.List(Shapes.Of(second.Analysis)));
        foreach (var (letter, file) in new[] { ("A", first), ("B", second) })
        {
            if (file.Tags.IsHdr)
                text.AppendLine($"Tone map {letter}: {(string.IsNullOrEmpty(file.Analysis.ToneMapping) ? "not recorded" : file.Analysis.ToneMapping)}");
        }
        text.AppendLine();
        void Row(string name, string x, string y) => text.AppendLine($"{name,-16}{x,-22}{y}".TrimEnd());
        string N(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
        Row("", "A", "B");
        Row("Lightness", N(a.Lightness), N(b.Lightness));
        Row("Contrast", N(a.Contrast), N(b.Contrast));
        Row("Saturation", N(a.Saturation), N(b.Saturation));
        Row("Warmth", N(a.Warmth), N(b.Warmth));
        Row("Black level", a.BlackLevel.ToString(CultureInfo.InvariantCulture), b.BlackLevel.ToString(CultureInfo.InvariantCulture));
        string Said(string value) => value ?? "not tagged";
        Row("Matrix", Said(first.Tags.Matrix), Said(second.Tags.Matrix));
        Row("Primaries", Said(first.Tags.Primaries), Said(second.Tags.Primaries));
        Row("Transfer", Said(first.Tags.Transfer), Said(second.Tags.Transfer));
        Row("Range", Said(first.Tags.Range), Said(second.Tags.Range));
        Row("Bit depth", first.Tags.BitDepth.ToString(CultureInfo.InvariantCulture), second.Tags.BitDepth.ToString(CultureInfo.InvariantCulture));
        Row("HDR", first.Tags.IsHdr ? "yes" : "no", second.Tags.IsHdr ? "yes" : "no");
        text.AppendLine();
        var findings = Findings(first, second, a, b);
        if (findings.Count == 0)
            text.AppendLine("No tag, black level or framing differences found.");
        foreach (var finding in findings)
            text.AppendLine("- " + finding);
        text.AppendLine();
        text.AppendLine("Lightness, contrast, saturation and warmth are OKLab averages (0 to 100 scale) of the sampled frames,");
        text.AppendLine("black bars removed, converted to 8 bit sRGB by FFmpeg. Black level is on the 0 to 255 scale.");
        return text.ToString();
    }
}
