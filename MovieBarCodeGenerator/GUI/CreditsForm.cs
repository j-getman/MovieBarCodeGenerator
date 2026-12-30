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

using MovieBarCodeGenerator.Core.Library;
using MovieBarCodeGenerator.Core.Rendering;
using System.Drawing;

namespace MovieBarCodeGenerator.GUI;

/// <summary>The words and pictures of a credits poster; every change shows at once.</summary>
public class CreditsForm : Form
{
    private readonly TextBox _quote = Box(2), _title = Box(), _year = Box(), _director = Box(), _writer = Box(),
        _cast = Box(5), _plot = Box(4), _rating = Box(), _art = Box(), _titleImage = Box();
    private readonly ComboBox _paper = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly string _film;
    private bool _filling;

    public CreditsInfo Info { get; private set; }
    public event Action Changed;

    private static TextBox Box(int lines = 1) => new()
    {
        Width = 320, Multiline = lines > 1, AcceptsReturn = lines > 1, Height = 20 * lines,
        ScrollBars = lines > 1 ? ScrollBars.Vertical : ScrollBars.None,
    };

    public CreditsForm(string film, CreditsInfo info)
    {
        _film = film;
        Info = info;
        Text = "Credits poster";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Padding = new Padding(8) };
        void Row(string caption, Control control, Control extra = null)
        {
            table.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(3, 6, 8, 0) });
            table.Controls.Add(control);
            table.Controls.Add(extra ?? new Label { AutoSize = true });
        }
        Button Choose(TextBox box)
        {
            var button = new Button { Text = "...", Width = 32 };
            button.Click += (s, e) =>
            {
                using var dialog = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|All files|*.*" };
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    box.Text = dialog.FileName;
            };
            return button;
        }
        _paper.Items.AddRange(CreditsInfo.Papers.Select(x => (object)x.Name).ToArray());
        Row("Quote at the top:", _quote);
        Row("Title:", _title);
        Row("Year:", _year);
        Row("Director:", _director);
        Row("Writer:", _writer);
        Row("Cast (one per line):", _cast);
        Row("Short plot:", _plot);
        Row("Rating:", _rating);
        Row("Paper:", _paper);
        Row("Art picture:", _art, Choose(_art));
        Row("Title picture:", _titleImage, Choose(_titleImage));
        var load = new Button { Text = "Read the .nfo beside the film", AutoSize = true };
        Row("", load);
        Controls.Add(table);
        Fill();

        foreach (var box in new[] { _quote, _title, _year, _director, _writer, _cast, _plot, _rating, _art, _titleImage })
            box.TextChanged += (s, e) => Take();
        _paper.SelectedIndexChanged += (s, e) => Take();
        load.Click += (s, e) =>
        {
            var read = Nfo.For(_film);
            if (read == null)
            {
                MessageBox.Show(this, "There is no readable .nfo of this film beside it.", Text);
                return;
            }
            (read.Quote, read.Art, read.TitleImage, read.Paper) = (Info.Quote, Info.Art, Info.TitleImage, Info.Paper);
            Info = read;
            Fill();
            Changed?.Invoke();
        };
        FormClosing += (s, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };
    }

    private void Fill()
    {
        _filling = true;
        _quote.Text = Info.Quote;
        _title.Text = Info.Title;
        _year.Text = Info.Year;
        _director.Text = Info.Director;
        _writer.Text = Info.Writer;
        _cast.Text = Info.Cast.Replace("\n", Environment.NewLine);
        _plot.Text = Info.Plot;
        _rating.Text = Info.Rating;
        _art.Text = Info.Art;
        _titleImage.Text = Info.TitleImage;
        _paper.SelectedIndex = Math.Max(0, Array.FindIndex(CreditsInfo.Papers, x => x.Name == Info.Paper));
        _filling = false;
    }

    private void Take()
    {
        if (_filling)
            return;
        Info = new CreditsInfo
        {
            Quote = _quote.Text, Title = _title.Text, Year = _year.Text, Director = _director.Text, Writer = _writer.Text,
            Cast = _cast.Text.Replace("\r\n", "\n"), Plot = _plot.Text, Rating = _rating.Text, Art = _art.Text.Trim().Trim('"'),
            TitleImage = _titleImage.Text.Trim().Trim('"'), Paper = (string)_paper.SelectedItem,
        };
        Changed?.Invoke();
    }
}
