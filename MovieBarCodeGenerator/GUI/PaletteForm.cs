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

using MovieBarCodeGenerator.Core.Analysis;
using MovieBarCodeGenerator.Core.Export;
using System.Collections.Generic;
using System.Drawing;

namespace MovieBarCodeGenerator.GUI;

/// <summary>The striking colors of a film or a season, to adjust, save and copy.</summary>
public class PaletteForm : Form
{
    private readonly PaletteFinder _finder;
    private readonly IReadOnlyList<PaletteFilm> _films;
    private readonly string _name;
    private readonly int? _year;
    private readonly NumericUpDown _count = new() { Minimum = PaletteFinder.Fewest, Maximum = PaletteFinder.Most, Value = 6, Width = 50 };
    private readonly TrackBar _striking = new() { Minimum = 0, Maximum = 100, Value = 80, TickFrequency = 10, Width = 200 };
    private readonly FlowLayoutPanel _swatches = new() { Dock = DockStyle.Fill, Padding = new Padding(4) };
    private readonly Button _save = new() { Text = "Save...", AutoSize = true };
    private readonly Button _copy = new() { Text = "Copy for Nightroost", AutoSize = true };
    private readonly ToolTip _tips = new();
    private readonly List<PaletteColor> _locked = new(), _rejected = new();
    private FilmPalette _palette;

    public PaletteForm(PaletteFinder finder, IReadOnlyList<PaletteFilm> films, string name, int? year)
    {
        _films = films;
        _finder = finder;
        _name = name;
        _year = year;
        Text = "Palette - " + name;
        ClientSize = new Size(880, 300);
        MinimumSize = new Size(560, 260);
        StartPosition = FormStartPosition.CenterParent;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(8, 7, 0, 0) };
        top.Controls.AddRange(new Control[] { Caption("Colors:"), _count, Caption("Most common"), _striking, Caption("Most striking"), _save, _copy });
        var hint = new Label
        {
            Dock = DockStyle.Bottom, AutoSize = false, Height = 24, Padding = new Padding(8, 4, 0, 0),
            Text = "Click a color to keep it. Right click to swap it for another.",
        };
        Controls.Add(_swatches);
        Controls.Add(hint);
        Controls.Add(top);

        _count.ValueChanged += (s, e) => Find();
        _striking.ValueChanged += (s, e) => Find();
        _save.Click += (s, e) => SaveFiles();
        _copy.Click += (s, e) => Clipboard.SetText(PaletteFiles.Json(_palette));
        Find();
    }

    private void Find()
    {
        _palette = _finder.Find((int)_count.Value, _striking.Value / 100.0, _locked, _rejected);
        _palette.Name = _name;
        _palette.Year = _year;

        foreach (Control old in _swatches.Controls.Cast<Control>().ToArray())
            old.Dispose();
        foreach (var color in _palette.Colors)
            _swatches.Controls.Add(Swatch(color, color.Weight.ToString("0%"), true));
        _swatches.Controls.Add(Swatch(_palette.Ground, "ground", false));
        _swatches.Controls.Add(Swatch(_palette.Light, "light", false));
    }

    private static bool Same(PaletteColor a, PaletteColor b) => a.R == b.R && a.G == b.G && a.B == b.B;

    private Control Swatch(PaletteColor color, string under, bool choosable)
    {
        var locked = _locked.Any(x => Same(x, color));
        var time = TimeSpan.FromSeconds(Math.Floor(color.Time)).ToString(@"h\:mm\:ss");
        var button = new Button
        {
            Size = new Size(80, 150),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(color.R, color.G, color.B),
            ForeColor = color.R * 0.3 + color.G * 0.6 + color.B * 0.1 > 140 ? Color.Black : Color.White,
            TextAlign = ContentAlignment.BottomCenter,
            Text = (locked ? "kept\n\n" : "") + $"{color.Hex}\n{under}" + (choosable ? "\n" + time : ""),
            Margin = new Padding(3),
        };
        button.FlatAppearance.BorderSize = locked ? 4 : 1;
        if (choosable)
        {
            _tips.SetToolTip(button, $"Strongest at {time}" + (_films.Count > 1 ? " of " + _films[color.Film].Name : ""));
            button.Click += (s, e) =>
            {
                if (_locked.RemoveAll(x => Same(x, color)) == 0)
                    _locked.Add(color);
                BeginInvoke(new Action(Find));
            };
            button.MouseUp += (s, e) =>
            {
                if (e.Button != MouseButtons.Right)
                    return;
                _locked.RemoveAll(x => Same(x, color));
                _rejected.Add(color);
                BeginInvoke(new Action(Find));
            };
        }
        return button;
    }

    private void SaveFiles()
    {
        var safe = string.Concat(_name.Split(Path.GetInvalidFileNameChars()));
        using var dialog = new SaveFileDialog
        {
            FileName = (safe.Length == 0 ? "palette" : safe) + "_palette.json",
            Filter = "Palette (png, ase, gpl, css, json)|*.json",
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            var files = PaletteFiles.Save(_palette, Path.ChangeExtension(dialog.FileName, null));
            MessageBox.Show(this, "Written:\n" + string.Join("\n", files), Text);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
