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
using System.Globalization;

namespace MovieBarCodeGenerator.GUI;

/// <summary>A list of output sizes with a width and height of one's own, optionally keeping the shape.</summary>
public class SizePicker : FlowLayoutPanel
{
    private const string CustomEntry = "Custom";

    private readonly ComboBox _list = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 105 };
    private readonly TextBox _width = new() { Width = 46, MaxLength = 6 };
    private readonly TextBox _height = new() { Width = 46, MaxLength = 6 };
    private readonly CheckBox _lock = new() { Text = "Lock shape", AutoSize = true, Margin = new Padding(3, 5, 0, 0) };

    private readonly string _first;
    private bool _filling;
    /// <summary>Width over height, while locked.</summary>
    private double? _ratio;

    public event EventHandler Changed;

    /// <param name="first">The first entry of the list: a size, or a word such as "Automatic".</param>
    public SizePicker(string first)
    {
        _first = first;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        WrapContents = false;
        Margin = new Padding(0);

        _list.Items.Add(first);
        _list.Items.AddRange(OutputSize.PresetNames.Cast<object>().ToArray());
        _list.Items.Add(CustomEntry);
        Controls.AddRange(new Control[] { _list, _width, new Label { Text = "x", AutoSize = true, Margin = new Padding(0, 7, 0, 0) }, _height, _lock });

        _list.SelectedIndexChanged += (s, e) => { ShowChosen(); Changed?.Invoke(this, EventArgs.Empty); };
        _width.TextChanged += (s, e) => Typed(_width, _height, typedWidth: true);
        _height.TextChanged += (s, e) => Typed(_height, _width, typedWidth: false);
        _lock.CheckedChanged += (s, e) => _ratio = _lock.Checked ? CurrentRatio() : null;
        _list.SelectedIndex = 0;
    }

    /// <summary>The name in the list; setting one that is not there does nothing.</summary>
    public string Choice
    {
        get => (string)_list.SelectedItem;
        set
        {
            if (_list.Items.Contains(value))
                _list.SelectedItem = value;
        }
    }

    /// <summary>The size chosen; null for a first entry that is not a size.</summary>
    /// <exception cref="ParameterValidationException">The typed size cannot be used.</exception>
    public OutputSize Value
    {
        get
        {
            if (Choice == CustomEntry)
                return OutputSize.Custom(_width.Text, _height.Text);
            return Choice == _first && !char.IsDigit(_first[0]) ? null : OutputSize.Parse(Choice);
        }
    }

    public void SetCustom(string width, string height)
    {
        _list.SelectedItem = CustomEntry;
        _width.Text = width;
        _height.Text = height;
    }

    private void ShowChosen()
    {
        if (Choice == CustomEntry)
            return;
        var size = Value;
        _filling = true;
        _width.Text = size?.Width.ToString(CultureInfo.InvariantCulture) ?? "";
        _height.Text = size?.Height.ToString(CultureInfo.InvariantCulture) ?? "";
        _filling = false;
        // A newly picked size brings its own shape.
        if (_lock.Checked)
            _ratio = CurrentRatio();
    }

    private double? CurrentRatio() =>
        int.TryParse(_width.Text, out var width) && int.TryParse(_height.Text, out var height) && width > 0 && height > 0
            ? (double)width / height : null;

    private void Typed(TextBox typed, TextBox other, bool typedWidth)
    {
        if (_filling)
            return;
        _filling = true;
        if (_ratio != null && int.TryParse(typed.Text, out var side) && side > 0 && side <= 1_000_000)
            other.Text = OutputSize.Paired(side, _ratio.Value, typedWidth).ToString(CultureInfo.InvariantCulture);
        _list.SelectedItem = CustomEntry;
        _filling = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
