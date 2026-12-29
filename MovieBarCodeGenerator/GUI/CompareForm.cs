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
using MovieBarCodeGenerator.Core.Rendering;
using System.Drawing;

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

    public CompareForm(ComparedFile first, ComparedFile second, int style)
    {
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
        toolbar.Controls.AddRange(new Control[] { Caption("Style:"), _style, Caption("Align:"), _align, _copy });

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

    private void Draw()
    {
        var previous = _picture.Image;
        _picture.Image = ComparisonRenderer.Draw(
            _first, _second, StyleCatalog.All[_style.SelectedIndex], 1600, 640, _align.SelectedIndex == 1);
        previous?.Dispose();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _picture.Image?.Dispose();
        base.OnFormClosed(e);
    }
}
