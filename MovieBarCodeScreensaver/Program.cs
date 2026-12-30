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

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MovieBarCodeScreensaver;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            SetProcessDPIAware();
        }
        catch (EntryPointNotFoundException)
        {
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var (mode, window) = SaverMath.Parse(args);
        var settings = SaverSettings.Load();
        if (mode == SaverMode.Configure)
        {
            Application.Run(Configure(settings));
            return;
        }

        var files = Pictures(settings.Folder);
        var random = new Random();
        files = files.OrderBy(x => random.Next()).ToList();
        if (mode == SaverMode.Preview)
        {
            if (window != IntPtr.Zero)
                Application.Run(new SaverForm(settings, files, Rectangle.Empty, 0, window));
            return;
        }
        var screens = Screen.AllScreens;
        for (int i = 1; i < screens.Length; i++)
            new SaverForm(settings, files, screens[i].Bounds, i * Math.Max(1, files.Count / screens.Length), IntPtr.Zero).Show();
        Application.Run(new SaverForm(settings, files, screens[0].Bounds, 0, IntPtr.Zero));
    }

    public static List<string> Pictures(string folder)
    {
        var types = new[] { ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff", ".mp4" };
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder).Where(x => types.Contains(Path.GetExtension(x).ToLowerInvariant())).ToList()
                : new List<string>();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            return new List<string>();
        }
    }

    private static Form Configure(SaverSettings settings)
    {
        var form = new Form
        {
            Text = "Movie barcode screensaver", ClientSize = new Size(470, 190), FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, StartPosition = FormStartPosition.CenterScreen, AutoScaleMode = AutoScaleMode.Dpi,
        };
        var folder = new TextBox { Left = 110, Top = 14, Width = 260, Text = settings.Folder };
        var browse = new Button { Left = 378, Top = 12, Width = 80, Text = "Browse..." };
        var seconds = new NumericUpDown { Left = 110, Top = 46, Width = 70, Minimum = 5, Maximum = 3600, Value = settings.Seconds };
        var dim = new NumericUpDown { Left = 110, Top = 78, Width = 70, Minimum = 0, Maximum = 90, Value = settings.Dim };
        var title = new CheckBox { Left = 110, Top = 110, Width = 340, Text = "Show the file's name for a few seconds", Checked = settings.Title };
        var ok = new Button { Left = 290, Top = 150, Width = 80, Text = "OK", DialogResult = DialogResult.OK };
        var cancel = new Button { Left = 378, Top = 150, Width = 80, Text = "Cancel", DialogResult = DialogResult.Cancel };
        Label Caption(string text, int top) => new() { Left = 10, Top = top, Width = 100, Text = text };
        form.Controls.AddRange(new Control[]
        {
            Caption("Pictures, MP4 in:", 17), folder, browse, Caption("Seconds each:", 49), seconds, Caption("Darker by (%):", 81), dim,
            title, ok, cancel,
        });
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        browse.Click += (s, e) =>
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = folder.Text };
            if (dialog.ShowDialog(form) == DialogResult.OK)
                folder.Text = dialog.SelectedPath;
        };
        ok.Click += (s, e) =>
        {
            new SaverSettings { Folder = folder.Text.Trim(), Seconds = (int)seconds.Value, Dim = (int)dim.Value, Title = title.Checked }.Save();
            form.Close();
        };
        cancel.Click += (s, e) => form.Close();
        return form;
    }

    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
}
