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
using System.Drawing;
using System.Globalization;

namespace MovieBarCodeGenerator.GUI;

/// <summary>A small dialog of labelled rows with OK and Cancel. Laid out in code.</summary>
public abstract class ExportForm : Form
{
    private readonly FlowLayoutPanel _rows = new()
    {
        FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
        Padding = new Padding(8),
    };
    protected readonly Button Ok = new() { Text = "OK", AutoSize = true };
    protected readonly FlowLayoutPanel Buttons = new() { AutoSize = true, WrapContents = false };

    protected ExportForm(string title, string ok)
    {
        Text = title;
        Ok.Text = ok;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(_rows);
    }

    protected void Row(string caption, params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        if (caption != null)
            row.Controls.Add(new Label { Text = caption, Width = 110, Margin = new Padding(3, 7, 0, 0) });
        row.Controls.AddRange(controls);
        _rows.Controls.Add(row);
    }

    protected void Finish()
    {
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        Buttons.Controls.AddRange(new Control[] { Ok, cancel });
        _rows.Controls.Add(Buttons);
        AcceptButton = Ok;
        CancelButton = cancel;
        Ok.Click += (s, e) =>
        {
            try
            {
                Accept();
                DialogResult = DialogResult.OK;
            }
            catch (ParameterValidationException ex)
            {
                MessageBox.Show(this, ex.Message, Text);
            }
        };
    }

    /// <summary>Read the controls into the settings.</summary>
    protected abstract void Accept();

    protected static ComboBox Choice(int width, params string[] entries)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width };
        box.Items.AddRange(entries);
        box.SelectedIndex = 0;
        return box;
    }

    protected static NumericUpDown Number(decimal least, decimal most, double value, int places = 0, decimal step = 1) => new()
    {
        Minimum = least, Maximum = most, DecimalPlaces = places, Increment = step, Width = 70,
        Value = Math.Max(least, Math.Min(most, (decimal)value)),
    };
}

/// <summary>"Print...": the true size of a sheet or canvas.</summary>
public class PrintForm : ExportForm
{
    private const string Custom = "Custom";

    private readonly ComboBox _size;
    private readonly NumericUpDown _width, _height, _bleed, _wrap;
    private readonly ComboBox _unit = Choice(50, "in", "cm");
    private readonly CheckBox _portrait = new() { Text = "Portrait", AutoSize = true };
    private readonly ComboBox _dpi = Choice(60, "300", "200");
    private readonly ComboBox _format = Choice(150, "PNG", "TIFF (16 bit)", "PDF");
    private readonly Label _note = new() { AutoSize = true, MaximumSize = new Size(380, 0) };
    private readonly MovieAnalysis _analysis;
    private readonly FilmRange _range;
    private readonly int _barWidth;
    private bool _filling;

    public PrintSpec Spec { get; private set; }
    /// <summary>Set when "Scan finer" was pressed: the number of samples to scan with.</summary>
    public int? FinerScan { get; private set; }

    public PrintForm(PrintSpec spec, bool portrait, MovieAnalysis analysis = null, FilmRange range = null, int barWidth = 1)
        : base("Print", analysis == null ? "OK" : "Save...")
    {
        (Spec, _analysis, _range, _barWidth) = (spec, analysis, range, barWidth);
        _size = Choice(170, PrintSpec.Sizes.Select(x => x.Name).Concat(new[] { Custom }).ToArray());
        _width = Number(1, 500, spec.Width, 2);
        _height = Number(1, 500, spec.Height, 2);
        _bleed = Number(0, (decimal)PrintSpec.MostBleed, spec.Bleed, 3, 0.125m);
        _wrap = Number(0, (decimal)Core.Rendering.WrapMargin.MostInches, spec.Wrap, 2, 0.5m);
        _portrait.Checked = portrait;
        _dpi.SelectedItem = spec.Dpi == 200 ? "200" : "300";
        _format.SelectedIndex = spec.Format == "tif" ? 1 : spec.Format == "pdf" ? 2 : 0;
        var match = Array.FindIndex(PrintSpec.Sizes, x => Math.Abs(Math.Max(spec.Width, spec.Height) - x.Long) < 0.01
            && Math.Abs(Math.Min(spec.Width, spec.Height) - x.Short) < 0.01);
        _size.SelectedIndex = match >= 0 ? match : PrintSpec.Sizes.Length;

        Row("Size:", _size, _portrait);
        Row("Width x height:", _width, _height, _unit);
        Row("Resolution (dpi):", _dpi);
        Row("Bleed (in):", _bleed);
        Row("Canvas wrap (in):", _wrap);
        Row("File:", _format);
        Row(null, _note);
        var scan = new Button { Text = "Scan finer", AutoSize = true, Visible = false };
        Buttons.Controls.Add(scan);
        Finish();

        _size.SelectedIndexChanged += (s, e) => Picked();
        _portrait.CheckedChanged += (s, e) => Picked();
        _unit.SelectedIndexChanged += (s, e) =>
        {
            var factor = _unit.SelectedIndex == 1 ? 2.54m : 1 / 2.54m;
            _filling = true;
            _width.Value = Math.Max(1, Math.Min(500, _width.Value * factor));
            _height.Value = Math.Max(1, Math.Min(500, _height.Value * factor));
            _filling = false;
        };
        foreach (var box in new[] { _width, _height })
        {
            box.ValueChanged += (s, e) =>
            {
                if (!_filling)
                    _size.SelectedItem = Custom;
                Describe(scan);
            };
        }
        foreach (var control in new Control[] { _dpi, _bleed, _wrap })
            control.TextChanged += (s, e) => Describe(scan);
        scan.Click += (s, e) => { FinerScan = (int)scan.Tag; DialogResult = DialogResult.Retry; };
        Picked();
        Describe(scan);
    }

    private void Picked()
    {
        if ((string)_size.SelectedItem == Custom)
            return;
        var size = PrintSpec.Sizes[_size.SelectedIndex];
        var (width, height) = _portrait.Checked ? (size.Short, size.Long) : (size.Long, size.Short);
        var factor = _unit.SelectedIndex == 1 ? 2.54 : 1;
        _filling = true;
        _width.Value = (decimal)(width * factor);
        _height.Value = (decimal)(height * factor);
        _filling = false;
    }

    private PrintSpec Read()
    {
        // Sizes from the list are exact; typed ones are what the boxes say.
        var factor = _unit.SelectedIndex == 1 ? 2.54 : 1;
        var (width, height) = ((double)_width.Value / factor, (double)_height.Value / factor);
        if ((string)_size.SelectedItem != Custom)
        {
            var size = PrintSpec.Sizes[_size.SelectedIndex];
            (width, height) = _portrait.Checked ? (size.Short, size.Long) : (size.Long, size.Short);
        }
        return new PrintSpec
        {
            Width = width,
            Height = height,
            Dpi = int.Parse((string)_dpi.SelectedItem, CultureInfo.InvariantCulture),
            Bleed = (double)_bleed.Value,
            Wrap = (double)_wrap.Value,
            Format = _format.SelectedIndex == 1 ? "tif" : _format.SelectedIndex == 2 ? "pdf" : "png",
        };
    }

    private void Describe(Button scan)
    {
        try
        {
            var spec = Read();
            var layout = spec.Layout();
            var text = $"{layout.FileWidth} x {layout.FileHeight} pixels. ";
            int? finer = null;
            if (_analysis != null)
            {
                var detail = spec.Detail(_analysis, _range, _barWidth);
                text += detail.Text;
                finer = detail.FinerScan;
            }
            _note.Text = text;
            scan.Tag = finer;
            scan.Visible = finer != null;
        }
        catch (ParameterValidationException ex)
        {
            _note.Text = ex.Message;
            scan.Visible = false;
        }
    }

    protected override void Accept()
    {
        var spec = Read();
        spec.Layout();
        Spec = spec;
    }
}

/// <summary>Which screens to make backgrounds for.</summary>
public class WallpaperForm : ExportForm
{
    private readonly CheckedListBox _presets = new() { Width = 220, Height = 230, CheckOnClick = true };
    private readonly CheckBox _monitors = new() { Text = "This PC's monitors, and one image across all", AutoSize = true };
    private readonly TextBox _custom = new() { Width = 220 };
    private readonly ComboBox _quiet = Choice(80, "None", "Left", "Right", "Top", "Bottom");
    private readonly NumericUpDown _share;
    private readonly CheckBox _black = new() { Text = "Pure black around discs, rings and spirals (OLED)", AutoSize = true };

    public WallpaperSpec Spec { get; private set; }

    public WallpaperForm(WallpaperSpec spec, string ok) : base("Wallpaper", ok)
    {
        Spec = spec;
        _share = Number(5, 60, spec.QuietShare);
        foreach (var (name, width, height) in WallpaperSpec.Presets)
            _presets.Items.Add($"{name}  ({width} x {height})", spec.Sizes.Any(x => x.Name == name));
        _custom.Text = string.Join(", ", spec.Sizes.Where(x => WallpaperSpec.Presets.All(p => p.Name != x.Name)).Select(x => x.Name));
        _monitors.Checked = spec.Monitors != null;
        _quiet.SelectedIndex = (int)spec.Quiet;
        _black.Checked = spec.Black;
        Row("Sizes:", _presets);
        Row("Also (WxH):", _custom);
        Row(null, _monitors);
        Row("Quiet for icons:", _quiet, _share, new Label { Text = "% darker", AutoSize = true, Margin = new Padding(0, 7, 0, 0) });
        Row(null, _black);
        Finish();
    }

    protected override void Accept()
    {
        var spec = new WallpaperSpec { Quiet = (QuietSide)_quiet.SelectedIndex, QuietShare = (int)_share.Value, Black = _black.Checked };
        var names = _presets.CheckedIndices.Cast<int>().Select(i => WallpaperSpec.Presets[i].Name);
        spec.Add(string.Join(",", names) + "," + _custom.Text, WallpaperSpec.ReadMonitors);
        if (_monitors.Checked)
            spec.Monitors = WallpaperSpec.ReadMonitors();
        if (!spec.All().Any())
            throw new ParameterValidationException("Tick at least one size.");
        Spec = spec;
    }
}

/// <summary>Stills and a loop for a television.</summary>
public class TvForm : ExportForm
{
    private readonly NumericUpDown _seconds;
    private readonly ComboBox _fps = Choice(60, "30", "24");
    private readonly CheckBox _hevc = new() { Text = "HEVC 10 bit (less banding, newer TVs)", AutoSize = true };
    private readonly CheckBox _black = new() { Text = "Pure black around discs, rings and spirals (OLED)", AutoSize = true };

    public TvSpec Spec { get; private set; }

    public TvForm(TvSpec spec, string ok) : base("For a TV", ok)
    {
        Spec = spec;
        _seconds = Number(4, 600, spec.Seconds);
        _fps.SelectedItem = spec.Fps.ToString(CultureInfo.InvariantCulture);
        _hevc.Checked = spec.Hevc;
        _black.Checked = spec.Black;
        Row("Seconds each:", _seconds);
        Row("Frames a second:", _fps);
        Row(null, _hevc);
        Row(null, _black);
        Row(null, new Label { Text = "Makes a 3840 x 2160 still and a seamless MP4 loop. " + TvSpec.HowToPlay, AutoSize = true, MaximumSize = new Size(360, 0) });
        Finish();
    }

    protected override void Accept() => Spec = new TvSpec
    {
        Seconds = (double)_seconds.Value,
        Fps = int.Parse((string)_fps.SelectedItem, CultureInfo.InvariantCulture),
        Hevc = _hevc.Checked,
        Black = _black.Checked,
    };
}
