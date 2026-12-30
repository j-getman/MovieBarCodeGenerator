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
using System.Drawing;

namespace MovieBarCodeGenerator.GUI;

/// <summary>The geometry of the round shape on screen; every change shows at once.</summary>
public class CircleForm : Form
{
    private readonly NumericUpDown _arc = Number(30, 360), _start = Number(0, 359), _hole = Number(0, 90), _zoom = Number(0.2M, 8);
    private readonly ComboBox _around = Choice("Clockwise", "Counterclockwise");
    private readonly ComboBox _time = Choice("From the center out", "From the outside in");
    private readonly ComboBox _framing = Choice("Whole", "Close up", "Sweep", "Free (drag the picture)");
    private readonly Button _reset = new() { Text = "As the shape comes", AutoSize = true };
    private ICircular _style;
    private CircleShape _shape;
    private bool _filling;

    /// <summary>The changed geometry, or null for the shape's own.</summary>
    public event Action<CircleShape> Changed;

    private static NumericUpDown Number(decimal least, decimal most) => new()
    {
        Minimum = least, Maximum = most, Width = 70, DecimalPlaces = least < 1 && least > 0 ? 2 : 0, Increment = least < 1 && least > 0 ? 0.1M : 5,
    };

    private static ComboBox Choice(params object[] items)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
        box.Items.AddRange(items);
        return box;
    }

    public CircleForm()
    {
        Text = "Circle";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(8) };
        void Row(string caption, Control control)
        {
            table.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(3, 7, 8, 0) });
            table.Controls.Add(control);
        }
        Row("Framing:", _framing);
        Row("Part of the circle (degrees):", _arc);
        Row("Starts at (degrees):", _start);
        Row("Direction:", _around);
        Row("Time (rings, spiral):", _time);
        Row("Hole (% of radius):", _hole);
        Row("Zoom (filling frames):", _zoom);
        Row("", _reset);
        Controls.Add(table);

        foreach (var number in new[] { _arc, _start, _hole, _zoom })
            number.ValueChanged += (s, e) => Take(number);
        foreach (var box in new[] { _around, _time, _framing })
            box.SelectedIndexChanged += (s, e) => Take(box);
        _reset.Click += (s, e) => Changed?.Invoke(null);
        FormClosing += (s, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    /// <summary>Show the geometry of this style, or grey everything out for a style that is not round.</summary>
    public void Show(IAnalysisRenderer style, double usualHole)
    {
        _style = style as ICircular;
        _shape = _style?.Shape.Copy();
        Enabled = _style != null;
        if (_style == null)
            return;
        _filling = true;
        var disc = _style is DiscRenderer;
        var spiral = _style.Name == "spiral";
        var whole = disc || _shape.Framing == CircleFraming.Whole;
        _framing.SelectedIndex = disc ? 0 : (int)_shape.Framing;
        _arc.Value = (decimal)_shape.Arc;
        _start.Value = (decimal)(CircleShape.Turns(_shape.Start / 360) * 360 % 360);
        _around.SelectedIndex = _shape.CounterClockwise ? 1 : 0;
        _time.SelectedIndex = _shape.Inward ? 1 : 0;
        _hole.Value = (decimal)Math.Round((_shape.Hole ?? (whole ? usualHole : 0)) * 100);
        _zoom.Value = (decimal)_shape.Zoom;
        _framing.Enabled = !disc;
        _time.Enabled = !disc;
        _arc.Enabled = whole && !spiral;
        _zoom.Enabled = !whole;
        _filling = false;
    }

    private void Take(Control changed)
    {
        if (_filling || _shape == null)
            return;
        if (changed == _arc)
            _shape.Arc = (double)_arc.Value;
        else if (changed == _start)
            _shape.Start = (double)_start.Value;
        else if (changed == _hole)
            _shape.Hole = (double)_hole.Value / 100;
        else if (changed == _zoom)
            _shape.Zoom = (double)_zoom.Value;
        else if (changed == _around)
            _shape.CounterClockwise = _around.SelectedIndex == 1;
        else if (changed == _time)
            _shape.Inward = _time.SelectedIndex == 1;
        else
            _shape.Framing = (CircleFraming)_framing.SelectedIndex;
        Changed?.Invoke(_shape.Copy());
    }
}
