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
using MovieBarCodeGenerator.Core.Rendering;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace MovieBarCodeGenerator.GUI;

/// <summary>Two scanned copies of a film: their strips, their numbers and what their tags say.</summary>
public class CompareForm : Form
{
    private readonly ComparedFile _first, _second;
    private readonly ComboBox _style = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly ComboBox _align = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly Button _copy = new() { Text = "Copy text", AutoSize = true };
    private readonly PictureBox _picture = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White };
    private readonly TextBox _text = new()
    {
        Dock = DockStyle.Bottom, Height = 300, Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = ScrollBars.Both, TabStop = false,
    };

    private readonly Button _match = new() { AutoSize = true, Visible = false };
    private readonly Button _keepFilm = new() { Text = "Save for this film", AutoSize = true, Visible = false };
    private readonly Button _keepPreset = new() { Text = "Save as preset...", AutoSize = true, Visible = false };
    private readonly Func<string, int, CancellationToken, MovieAnalysis> _rescan;
    private readonly CancellationTokenSource _closing = new();
    private ColourSettings _matched;

    /// <param name="rescan">Scans an HDR copy again at another reference white.</param>
    public CompareForm(ComparedFile first, ComparedFile second, int style, Func<string, int, CancellationToken, MovieAnalysis> rescan = null)
    {
        _rescan = rescan;
        _first = first;
        _second = second;
        Text = $"Movie BarCode Generator {Utils.VersionName} - Compare";
        ClientSize = new Size(1000, 760);
        MinimumSize = new Size(640, 500);
        StartPosition = FormStartPosition.CenterParent;

        _style.Items.AddRange(StyleCatalog.All.Select(x => (object)x.DisplayName).ToArray());
        _style.SelectedIndex = style;
        _align.Items.AddRange(new object[] { "By proportion", "By time" });
        _align.SelectedIndex = 0;
        _text.Font = new Font(FontFamily.GenericMonospace, 9);
        _text.Text = Comparison.Report(first, second).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        Control Caption(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(8, 7, 0, 0) };
        toolbar.Controls.AddRange(new Control[] { Caption("Style:"), _style, Caption("Align:"), _align, _copy, _match, _keepFilm, _keepPreset });
        // Only the newer tone map has a brightness to fit, and only one HDR copy gives it something to follow.
        _match.Text = first.Tags.IsHdr ? "Match A to B" : "Match B to A";
        _match.Visible = rescan != null && first.Tags.IsHdr != second.Tags.IsHdr;
        _match.Click += async (s, e) => await Match();
        _keepFilm.Click += (s, e) => KeepForFilm();
        _keepPreset.Click += (s, e) => KeepAsPreset();

        // Docking is applied from the last control to the first.
        Controls.Add(_picture);
        Controls.Add(_text);
        Controls.Add(toolbar);

        _style.SelectedIndexChanged += (s, e) => Draw();
        _align.SelectedIndexChanged += (s, e) => Draw();
        _copy.Click += (s, e) => Clipboard.SetText(_text.Text);
        Shown += (s, e) => _text.Select(0, 0);
        Draw();
    }

    private ComparedFile Hdr => _first.Tags.IsHdr ? _first : _second;

    private async Task Match()
    {
        var hdr = Hdr;
        var sdr = hdr == _first ? _second : _first;
        _match.Enabled = false;
        var caption = _match.Text;
        _match.Text = "Matching...";
        try
        {
            var white = AnalysisSettings.DefaultWhite;
            var before = hdr.Analysis;
            var token = _closing.Token;
            var (analysis, result, used) = await Task.Run(() =>
            {
                var current = before;
                var at = white;
                var fit = HdrMatch.Fit(current, sdr.Analysis, at);
                // The first fit is an estimate: scan at it, then look once or twice more.
                for (var round = 0; round < 2 && fit != null && Math.Abs(fit.White - at) >= 5; round++)
                {
                    at = fit.White;
                    current = _rescan(hdr.Path, at, token);
                    fit = HdrMatch.Fit(current, sdr.Analysis, at);
                }
                return (current, fit, at);
            });
            if (IsDisposed)
                return;
            if (result == null)
            {
                MessageBox.Show(this, "Too few scenes were found in both copies to match them.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // The last fit refers to the scan it was made from: keep its white and its saturation together.
            var saturation = Math.Abs(result.White - used) < 5 ? result.Saturation : 0;
            var was = PictureStats.Of(before);
            var other = PictureStats.Of(sdr.Analysis);
            hdr.Analysis = analysis;
            _matched = new ColourSettings { Saturation = saturation, HdrWhite = used };
            hdr.Colour = new ColourSettings { Saturation = saturation }.OrNull();
            var now = PictureStats.Of(analysis, hdr.Colour);
            string N(double value) => value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            var letter = hdr == _first ? "A" : "B";
            var summary = $"Matched {letter}: HDR brightness {used} nits (was {white}), saturation {saturation:+0;-0;0}, from {result.Pairs} shared scenes.\n"
                + $"Lightness {N(was.Lightness)} to {N(now.Lightness)} (other copy {N(other.Lightness)}). "
                + $"Saturation {N(was.Saturation)} to {N(now.Saturation)} (other copy {N(other.Saturation)})."
                + (result.Limited ? "\nThe fit reached the limit of its range, so the copies still differ." : "")
                + "\nNothing is saved and the default stays as it is.";
            _text.Text = (summary + "\n\n" + Comparison.Report(_first, _second)).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            _text.Select(0, 0);
            _keepFilm.Visible = _keepPreset.Visible = true;
            Draw();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed)
            {
                _match.Enabled = true;
                _match.Text = caption;
            }
        }
    }

    private void KeepForFilm()
    {
        try
        {
            new FilmSettings().Save(Hdr.Path, _matched);
            MessageBox.Show(this, "Saved. Explore uses it when it scans this film.", Text);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void KeepAsPreset()
    {
        using var dialog = new Form
        {
            Text = "Save as preset", ClientSize = new Size(280, 76), FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false,
        };
        var name = new TextBox { Location = new Point(12, 12), Width = 256, Text = "HDR match" };
        var save = new Button { Text = "Save", Location = new Point(112, 44), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", Location = new Point(193, 44), DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange(new Control[] { name, save, cancel });
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            new ColourPresets().Save(name.Text, _matched);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Draw()
    {
        var previous = _picture.Image;
        _picture.Image = ComparisonRenderer.Draw(
            _first, _second, StyleCatalog.All[_style.SelectedIndex], 1600, 640, _align.SelectedIndex == 1);
        previous?.Dispose();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closing.Cancel();
        _picture.Image?.Dispose();
        base.OnFormClosed(e);
    }
}
