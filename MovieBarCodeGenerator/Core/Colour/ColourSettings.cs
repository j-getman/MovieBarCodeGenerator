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
using System.Globalization;
using System.Text;

namespace MovieBarCodeGenerator.Core.Colour;

/// <summary>Which colour stands for a moment.</summary>
public enum ColourFrom { Average, Vivid, Dominant, Median }

/// <summary>The space in which colours are averaged.</summary>
public enum MixSpace { Linear, Srgb, Oklab }

public enum OutputSpace { Srgb, DisplayP3, AdobeRgb }

/// <summary>
/// Colour choices applied when drawing from a scan. The default changes nothing.
/// </summary>
public class ColourSettings
{
    /// <summary>In stops.</summary>
    public double Exposure { get; set; }
    // All others from -100 to 100.
    public double Contrast { get; set; }
    public double BlackPoint { get; set; }
    public double WhitePoint { get; set; }
    public double Saturation { get; set; }
    public double Vibrance { get; set; }
    public double Temperature { get; set; }
    public double Tint { get; set; }
    /// <summary>Raises the middle tones; black and white stay where they are.</summary>
    public double Lift { get; set; }
    /// <summary>Contrast as a curve through black and white, so that nothing clips.</summary>
    public double Punch { get; set; }
    /// <summary>0 to 100: how far skin tones are spared from stronger saturation and vibrance.</summary>
    public double Skin { get; set; }
    /// <summary>The lightness, 0 to 100, that <see cref="Punch"/> turns around.</summary>
    public double Pivot { get; set; } = 50;
    /// <summary>Fit lift, punch and saturation to each film; see <see cref="CanvasLook"/>.</summary>
    public bool Adapt { get; set; }
    /// <summary>HDR brightness in nits that goes with these colors, or 0. Takes effect at the next scan of an HDR film.</summary>
    public int HdrWhite { get; set; }

    public ColourFrom From { get; set; }
    public MixSpace Mix { get; set; }
    public OutputSpace Space { get; set; }
    /// <summary>8 or 16 bits per channel in the file.</summary>
    public int Depth { get; set; } = 8;

    public bool Adjusts => Exposure != 0 || Contrast != 0 || BlackPoint != 0 || WhitePoint != 0
        || Saturation != 0 || Vibrance != 0 || Temperature != 0 || Tint != 0 || Lift != 0 || Punch != 0;

    public bool IsNeutral => !Adjusts && From == ColourFrom.Average && Mix == MixSpace.Linear && Space == OutputSpace.Srgb && Depth == 8;

    /// <summary>Null when nothing is changed, so that drawing takes its usual path.</summary>
    public ColourSettings OrNull() => IsNeutral ? null : Copy();

    public ColourSettings Copy() => (ColourSettings)MemberwiseClone();

    /// <summary>The same choices without the adjustments, for "before".</summary>
    public ColourSettings Unadjusted() => new() { From = From, Mix = Mix, Space = Space, Depth = Depth };

    public static readonly (string Key, double Limit)[] Sliders =
    {
        ("exposure", 5), ("contrast", 100), ("black", 100), ("white", 100),
        ("saturation", 100), ("vibrance", 100), ("temperature", 100), ("tint", 100),
        ("lift", 100), ("punch", 100), ("skin", 100),
    };

    public double Get(string key) => key switch
    {
        "exposure" => Exposure,
        "contrast" => Contrast,
        "black" => BlackPoint,
        "white" => WhitePoint,
        "saturation" => Saturation,
        "vibrance" => Vibrance,
        "temperature" => Temperature,
        "tint" => Tint,
        "lift" => Lift,
        "punch" => Punch,
        "skin" => Skin,
        _ => throw new ArgumentException(key),
    };

    public void Set(string key, string value)
    {
        ParameterValidationException Bad(string expected) => new($"Color setting '{key}={value}': expected {expected}.");

        T Choice<T>(params (string Name, T Value)[] choices)
        {
            foreach (var (name, result) in choices)
            {
                if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
                    return result;
            }
            throw Bad(string.Join(", ", choices.Select(x => x.Name)));
        }

        switch (key.ToLowerInvariant())
        {
            case "from":
                From = Choice(("average", ColourFrom.Average), ("vivid", ColourFrom.Vivid), ("dominant", ColourFrom.Dominant), ("median", ColourFrom.Median));
                return;
            case "mix":
                Mix = Choice(("linear", MixSpace.Linear), ("srgb", MixSpace.Srgb), ("oklab", MixSpace.Oklab));
                return;
            case "space":
                Space = Choice(("srgb", OutputSpace.Srgb), ("p3", OutputSpace.DisplayP3), ("adobergb", OutputSpace.AdobeRgb));
                return;
            case "depth":
                Depth = Choice(("8", 8), ("16", 16));
                return;
            case "adapt":
                Adapt = Choice(("on", true), ("off", false));
                return;
            case "hdrwhite":
                HdrWhite = int.TryParse(value, out var nits) && nits >= 100 && nits <= 400 ? nits : throw Bad("nits from 100 to 400");
                return;
            case "pivot":
                Pivot = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pivot) && pivot >= 5 && pivot <= 95
                    ? pivot : throw Bad("a number from 5 to 95");
                return;
        }

        var slider = Sliders.FirstOrDefault(x => x.Key == key.ToLowerInvariant());
        if (slider.Key == null)
            throw new ParameterValidationException($"Unknown color setting '{key}'. Known: {string.Join(", ", Sliders.Select(x => x.Key))}, from, mix, space, depth, pivot, adapt, hdrwhite.");
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !(Math.Abs(number) <= slider.Limit))
            throw Bad($"a number from {-slider.Limit} to {slider.Limit}");
        switch (slider.Key)
        {
            case "exposure": Exposure = number; break;
            case "contrast": Contrast = number; break;
            case "black": BlackPoint = number; break;
            case "white": WhitePoint = number; break;
            case "saturation": Saturation = number; break;
            case "vibrance": Vibrance = number; break;
            case "temperature": Temperature = number; break;
            case "tint": Tint = number; break;
            case "lift": Lift = number; break;
            case "punch": Punch = number; break;
            case "skin": Skin = number; break;
        }
    }

    /// <summary>"exposure=0.5,vibrance=20,space=p3".</summary>
    public static ColourSettings Parse(string text)
    {
        var result = new ColourSettings();
        foreach (var part in (text ?? "").Split(','))
        {
            if (part.Trim().Length == 0)
                continue;
            var equals = part.IndexOf('=');
            if (equals < 1)
                throw new ParameterValidationException($"'{part.Trim()}' is neither a saved preset nor name=value.");
            result.Set(part.Substring(0, equals).Trim(), part.Substring(equals + 1).Trim());
        }
        return result;
    }

    /// <summary>Everything that differs from the default, as <see cref="Parse"/> reads it.</summary>
    public override string ToString()
    {
        var parts = Sliders.Where(x => Get(x.Key) != 0)
            .Select(x => $"{x.Key}={Get(x.Key).ToString("0.###", CultureInfo.InvariantCulture)}")
            .ToList();
        if (From != ColourFrom.Average)
            parts.Add("from=" + From.ToString().ToLowerInvariant());
        if (Mix != MixSpace.Linear)
            parts.Add("mix=" + Mix.ToString().ToLowerInvariant());
        if (Space != OutputSpace.Srgb)
            parts.Add("space=" + (Space == OutputSpace.DisplayP3 ? "p3" : "adobergb"));
        if (Depth != 8)
            parts.Add("depth=" + Depth);
        if (Pivot != 50)
            parts.Add("pivot=" + Pivot.ToString("0.###", CultureInfo.InvariantCulture));
        if (Adapt)
            parts.Add("adapt=on");
        if (HdrWhite != 0)
            parts.Add("hdrwhite=" + HdrWhite);
        return string.Join(",", parts);
    }
}

/// <summary>Named colour settings in a small text file of the user, one "name: settings" per line.</summary>
public class ColourPresets
{
    private readonly SortedDictionary<string, string> _presets = new(StringComparer.OrdinalIgnoreCase);

    public string Path { get; }

    /// <summary>Looks that are always there, for wall prints: brighter and more vivid, adapted to each film.</summary>
    public static readonly (string Name, string Settings)[] BuiltIn =
    {
        ("Canvas", "lift=11,punch=6,saturation=5,skin=50,adapt=on"),
        ("Canvas Vivid", "lift=30,punch=14,saturation=18,vibrance=20,skin=75,adapt=on"),
    };

    private static string BuiltInSettings(string name)
    {
        var wanted = (name ?? "").Trim().Replace('-', ' ');
        return BuiltIn.FirstOrDefault(x => string.Equals(x.Name, wanted, StringComparison.OrdinalIgnoreCase)).Settings;
    }

    public static string DefaultPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MovieBarCodeGenerator", "color-presets.txt");

    public ColourPresets(string path = null)
    {
        Path = path ?? DefaultPath;
        if (!File.Exists(Path))
            return;
        foreach (var line in File.ReadAllLines(Path, Encoding.UTF8))
        {
            var colon = line.IndexOf(':');
            if (colon > 0 && !line.StartsWith("#"))
                _presets[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
        }
    }

    public IEnumerable<string> Names => BuiltIn.Select(x => x.Name).Concat(_presets.Keys.Where(x => BuiltInSettings(x) == null));

    public ColourSettings Get(string name) => BuiltInSettings(name) is { } builtIn ? ColourSettings.Parse(builtIn)
        : _presets.TryGetValue(name ?? "", out var text) ? ColourSettings.Parse(text) : null;

    /// <summary>A preset name, or settings written out.</summary>
    public ColourSettings Resolve(string text) => Get(text?.Trim()) ?? ColourSettings.Parse(text);

    public void Save(string name, ColourSettings settings)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > 60 || name.StartsWith("#") || name.IndexOfAny(new[] { ':', '=', ',', '\r', '\n' }) >= 0)
            throw new ParameterValidationException("Give the preset a short name without ':', '=' or ','.");
        if (BuiltInSettings(name) != null)
            throw new ParameterValidationException($"'{name}' is built in. Save it under another name.");
        _presets[name] = settings.ToString();
        Write();
    }

    public void Delete(string name)
    {
        if (_presets.Remove(name ?? ""))
            Write();
    }

    private void Write()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path)));
        File.WriteAllLines(Path, _presets.Select(x => $"{x.Key}: {x.Value}"), Encoding.UTF8);
    }
}
