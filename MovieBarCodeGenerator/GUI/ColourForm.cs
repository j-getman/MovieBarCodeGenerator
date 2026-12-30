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
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace MovieBarCodeGenerator.GUI;

/// <summary>Colour settings beside the preview. Laid out in code.</summary>
public class ColourForm : Form
{
    private static readonly string[] Titles = { "Exposure (stops)", "Contrast", "Black point", "White point", "Saturation", "Vibrance", "Temperature (+ warmer)", "Tint (+ magenta)", "Lift", "Punch (no clipping)", "Spare skin tones" };

    private readonly Dictionary<string, (TrackBar Bar, NumericUpDown Box)> _sliders = new();
    private readonly ComboBox _from = Choice("Average", "Vivid", "Dominant", "Median");
    private readonly ComboBox _mix = Choice("Linear light", "sRGB (darker)", "OKLab");
    private readonly ComboBox _space = Choice("sRGB", "Display P3", "Adobe RGB");
    private readonly ComboBox _depth = Choice("8 bit", "16 bit");
    private readonly CheckBox _before = new() { Text = "Show before", AutoSize = true };
    private readonly ComboBox _preset = new() { Width = 150 };
    private readonly ComboBox _matrix = Choice("Auto", "bt601", "bt709", "bt2020");
    private readonly ComboBox _range = Choice("Auto", "limited", "full");
    private readonly ComboBox _toneMap;
    private readonly TextBox _peak = new() { Width = 60 };
    private readonly TextBox _white = new() { Width = 60 };
    private readonly string[] _toneKeys;
    private readonly Label _rescan = new() { AutoSize = true, ForeColor = Color.Firebrick, Visible = false, Text = "Source choices changed: press Scan." };
    private readonly Label _note = new() { AutoSize = true, MaximumSize = new Size(380, 0) };
    private readonly ColourPresets _presets;
    private readonly CheckBox _adapt = new() { Text = "Fit lift and contrast to each film", AutoSize = true };
    private double _pivot = 50;
    private bool _filling;

    public event EventHandler Changed;

    private static ComboBox Choice(params string[] entries)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        box.Items.AddRange(entries);
        box.SelectedIndex = 0;
        return box;
    }

    public ColourForm(ColourPresets presets, bool hasLibplacebo)
    {
        _presets = presets;
        _toneKeys = AnalysisSettings.ToneMaps.Where(x => hasLibplacebo || x != "bt2390").ToArray();
        _toneMap = Choice(_toneKeys.Select(x => x == "mobius" ? "Mobius (standard)"
            : x == "hable" ? "Hable (older, darker)" : x == "reinhard" ? "Reinhard (softer)" : "BT.2390 (libplacebo)").ToArray());
        _toneMap.Width = 180;

        Text = "Color";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ClientSize = new Size(450, 740);
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoScroll = true, Padding = new Padding(6) };
        void Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            row.Controls.AddRange(controls);
            table.Controls.Add(row);
        }
        Label Caption(string text, int width = 130) => new() { Text = text, Width = width, Margin = new Padding(3, 7, 0, 0) };

        var save = new Button { Text = "Save", AutoSize = true };
        var delete = new Button { Text = "Delete", AutoSize = true };
        Row(Caption("Preset:", 50), _preset, save, delete);
        for (int i = 0; i < ColourSettings.Sliders.Length; i++)
        {
            var (key, limit) = ColourSettings.Sliders[i];
            // Exposure moves in hundredths of a stop.
            var scale = key == "exposure" ? 100 : 1;
            var bar = new TrackBar { Minimum = (int)-limit * scale, Maximum = (int)limit * scale, TickStyle = TickStyle.None, AutoSize = false, Width = 160, Height = 26 };
            var box = new NumericUpDown { Minimum = (decimal)-limit, Maximum = (decimal)limit, DecimalPlaces = key == "exposure" ? 2 : 0, Increment = key == "exposure" ? 0.1m : 1, Width = 60 };
            var reset = new Button { Text = "0", Width = 26, Height = 23 };
            _sliders[key] = (bar, box);
            Row(Caption(Titles[i]), bar, box, reset);
            bar.ValueChanged += (s, e) => Move(() => box.Value = (decimal)bar.Value / scale);
            box.ValueChanged += (s, e) => Move(() => bar.Value = (int)Math.Round(box.Value * scale));
            reset.Click += (s, e) => box.Value = 0;
        }
        var resetAll = new Button { Text = "Reset all", AutoSize = true };
        Row(_adapt);
        Row(_before, resetAll);
        Row(Caption("Color from:"), _from, Caption("Smooth and Shots only"));
        Row(Caption("Mix colors in:"), _mix);
        Row(Caption("Output space:"), _space, _depth);
        _note.Text = "The preview is shown in sRGB. Frames are read as 8 bit sRGB (BT.709), so P3 and Adobe RGB hold no extra color "
            + "from the film; only your adjustments can reach further. 16 bit keeps the precision of averages; slit scan, palette, "
            + "strata, vivid, dominant, median and sRGB or OKLab mixing come from 8 bit pictures.";
        table.Controls.Add(_note);
        Row(Caption("Source (needs a new scan)", 250));
        Row(Caption("Matrix:"), _matrix);
        Row(Caption("Range:"), _range);
        Row(Caption("HDR tone mapping:"), _toneMap);
        Row(Caption("HDR peak (nits):"), _peak, Caption("Empty: from the file"));
        Row(Caption("HDR brightness:"), _white, Caption("Nits, 100-400. Empty: 203", 190));
        Row(Caption("Lower is brighter. For Mobius and Reinhard.", 380));
        table.Controls.Add(_rescan);
        Controls.Add(table);

        foreach (var box in new[] { _from, _mix, _space, _depth })
            box.SelectedIndexChanged += (s, e) => Notify();
        _before.CheckedChanged += (s, e) => Notify();
        _adapt.CheckedChanged += (s, e) => Notify();
        foreach (var control in new Control[] { _matrix, _range, _toneMap, _peak, _white })
        {
            control.TextChanged += (s, e) => _rescan.Visible = true;
            if (control is ComboBox box)
                box.SelectedIndexChanged += (s, e) => _rescan.Visible = true;
        }
        resetAll.Click += (s, e) => Show(new ColourSettings());
        _preset.DropDown += (s, e) => FillPresets();
        _preset.SelectedIndexChanged += (s, e) => Try(() => Show(_presets.Get((string)_preset.SelectedItem) ?? Settings));
        save.Click += (s, e) => Try(() => { _presets.Save(_preset.Text, Settings); FillPresets(); });
        delete.Click += (s, e) => Try(() => { _presets.Delete(_preset.Text); _preset.Text = ""; FillPresets(); });
        FillPresets();
    }

    /// <summary>What is set now.</summary>
    public ColourSettings Settings
    {
        get
        {
            var result = new ColourSettings
            {
                From = (ColourFrom)_from.SelectedIndex,
                Mix = (MixSpace)_mix.SelectedIndex,
                Space = (OutputSpace)_space.SelectedIndex,
                Depth = _depth.SelectedIndex == 1 ? 16 : 8,
                Adapt = _adapt.Checked,
                Pivot = _pivot,
                HdrWhite = _hdrWhite,
            };
            foreach (var pair in _sliders)
                result.Set(pair.Key, pair.Value.Box.Value.ToString(CultureInfo.InvariantCulture));
            return result;
        }
    }

    /// <summary>For the preview: without the adjustments while "before" is ticked, and always in sRGB.</summary>
    public ColourSettings ForPreview
    {
        get
        {
            var result = _before.Checked ? Settings.Unadjusted() : Settings;
            result.Space = OutputSpace.Srgb;
            result.Depth = 8;
            return result.OrNull();
        }
    }

    /// <summary>The source choices, to be used by the next scan.</summary>
    public AnalysisSettings Source
    {
        get
        {
            string Chosen(ComboBox box) => box.SelectedIndex == 0 && (string)box.SelectedItem == "Auto" ? null : (string)box.SelectedItem;
            var choice = new AnalysisSettings { Matrix = Chosen(_matrix), Range = Chosen(_range), ToneMap = _toneKeys[_toneMap.SelectedIndex] };
            if (_peak.Text.Trim().Length > 0)
            {
                choice.PeakNits = int.TryParse(_peak.Text.Trim(), out var nits) ? nits
                    : throw new ParameterValidationException("The HDR peak is a whole number of nits.");
            }
            if (_white.Text.Trim().Length > 0)
            {
                choice.ReferenceWhite = int.TryParse(_white.Text.Trim(), out var white) ? white
                    : throw new ParameterValidationException("HDR brightness is a whole number of nits.");
            }
            var result = new AnalysisSettings();
            result.UseSource(choice);
            return result;
        }
    }

    private int _hdrWhite;

    public void Scanned() => _rescan.Visible = false;

    private void Move(Action other)
    {
        if (_filling)
            return;
        _filling = true;
        other();
        _filling = false;
        Notify();
    }

    public void Show(ColourSettings settings)
    {
        _filling = true;
        foreach (var pair in _sliders)
        {
            var value = settings.Get(pair.Key);
            pair.Value.Box.Value = (decimal)value;
            pair.Value.Bar.Value = (int)Math.Round(value * (pair.Key == "exposure" ? 100 : 1));
        }
        _from.SelectedIndex = (int)settings.From;
        _mix.SelectedIndex = (int)settings.Mix;
        _space.SelectedIndex = (int)settings.Space;
        _depth.SelectedIndex = settings.Depth == 16 ? 1 : 0;
        _adapt.Checked = settings.Adapt;
        _pivot = settings.Pivot;
        // A preset made by matching an HDR copy brings its HDR brightness, and takes it away again.
        if (settings.HdrWhite != 0)
            _white.Text = settings.HdrWhite.ToString(CultureInfo.InvariantCulture);
        else if (_hdrWhite != 0 && _white.Text == _hdrWhite.ToString(CultureInfo.InvariantCulture))
            _white.Text = "";
        _hdrWhite = settings.HdrWhite;
        _filling = false;
        Notify();
    }

    private void Notify()
    {
        if (!_filling)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    private void FillPresets()
    {
        _preset.Items.Clear();
        _preset.Items.AddRange(_presets.Names.Cast<object>().ToArray());
    }

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is ParameterValidationException || ex is IOException || ex is UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Text);
        }
    }

    /// <summary>Closing only hides, so that the settings stay.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }
}
