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

using MovieBarCodeGenerator.Core.Export;
using System.Collections.Generic;

namespace MovieBarCodeGenerator.GUI;

/// <summary>"Animate...": a loop of the picture, with the moments to show for the person to change.</summary>
public class AnimateForm : ExportForm
{
    private readonly ComboBox _kind = Choice(150, "Unfold a moment", "Compress the film");
    private readonly NumericUpDown _seconds = Number((decimal)MotionSpec.Shortest, (decimal)MotionSpec.Longest, 30);
    private readonly ComboBox _size = Choice(90, "1080p", "4K");
    private readonly TextBox _moments = new() { Width = 260 };
    private readonly Button _pick = new() { Text = "Pick", AutoSize = true };

    public MotionSpec Spec { get; private set; }

    public AnimateForm(MotionSpec spec, Func<double, List<double>> suggest) : base("Animate", "Save...")
    {
        _kind.SelectedIndex = spec.Kind == MotionSpec.Compress ? 1 : 0;
        _seconds.Value = (decimal)spec.Seconds;
        _size.SelectedIndex = spec.FourK ? 1 : 0;
        Row("Kind:", _kind);
        Row("Seconds:", _seconds);
        Row("Size:", _size);
        Row("Moments:", _moments, _pick);
        Row(null, new Label { AutoSize = true, Text = "Times such as 0:12:30, 0:47:05. Left empty, they are picked." });
        _pick.Click += (s, e) => _moments.Text = string.Join(", ",
            suggest((double)_seconds.Value).Select(x => TimeSpan.FromSeconds(x).ToString(@"h\:mm\:ss")));
        _kind.SelectedIndexChanged += (s, e) => _moments.Enabled = _pick.Enabled = _kind.SelectedIndex == 0;
        _moments.Enabled = _pick.Enabled = _kind.SelectedIndex == 0;
        Finish();
    }

    protected override void Accept()
    {
        var unfold = _kind.SelectedIndex == 0;
        var result = new MotionSpec
        {
            Kind = unfold ? MotionSpec.Unfold : MotionSpec.Compress,
            Seconds = (double)_seconds.Value,
            FourK = _size.SelectedIndex == 1,
            Moments = unfold ? MotionSpec.ReadMoments(_moments.Text) : null,
        };
        result.Check();
        Spec = result;
    }
}
