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
using MovieBarCodeGenerator.Core.Library;
using MovieBarCodeGenerator.Core.Rendering;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace MovieBarCodeGenerator.GUI;

/// <summary>
/// Choose a folder, look at what was found, tick what is wanted, make the images.
/// </summary>
public class LibraryForm : Form
{
    private readonly string _ffmpegPath;
    private readonly AnalysisCache _cache;

    private readonly TextBox _folder = new() { Width = 430 };
    private readonly Button _browse = new() { Text = "Browse...", AutoSize = true };
    private readonly Button _find = new() { Text = "Find videos", AutoSize = true };
    private readonly TextBox _output = new() { Width = 430 };
    private readonly Button _browseOutput = new() { Text = "Browse...", AutoSize = true };
    private readonly ComboBox _style = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly ComboBox _size = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly CheckBox _strips = Option("Strips", true);
    private readonly CheckBox _seasons = Option("Season sheets", true);
    private readonly CheckBox _shows = Option("Show posters", true);
    private readonly CheckBox _series = Option("Film series posters", true);
    private readonly CheckBox _proportional = Option("Width follows runtime", false);
    private readonly CheckBox _crop = Option("Remove black bars", true);
    private readonly CheckBox _skipCredits = Option("Skip credits", false);
    private readonly CheckBox _lowPriority = Option("Low priority", false);
    private readonly NumericUpDown _jobs = new() { Minimum = 1, Maximum = 16, Value = 2, Width = 45 };
    private readonly TreeView _tree = new() { Dock = DockStyle.Fill, CheckBoxes = true, LabelEdit = true, HideSelection = false };
    private readonly Button _up = new() { Text = "Move up", AutoSize = true };
    private readonly Button _down = new() { Text = "Move down", AutoSize = true };
    private readonly TextBox _skipStart = new() { Width = 55 };
    private readonly TextBox _skipEnd = new() { Width = 55 };
    private readonly Button _start = new() { Text = "Make images", AutoSize = true, Enabled = false };
    private readonly Button _open = new() { Text = "Open output folder", AutoSize = true, Enabled = false };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Top, Height = 16 };
    private readonly TextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false };

    private LibraryPlan _plan;
    private Corrections _corrections;
    private CancellationTokenSource _cancellation;
    private bool _filling;
    private string _madeFolder;

    private static CheckBox Option(string text, bool isChecked) => new() { Text = text, Checked = isChecked, AutoSize = true };

    public LibraryForm(string ffmpegPath = "ffmpeg.exe", AnalysisCache cache = null)
    {
        _ffmpegPath = ffmpegPath;
        _cache = cache ?? new AnalysisCache(null);

        Text = "Movie BarCode Generator - Library";
        ClientSize = new Size(900, 640);
        MinimumSize = new Size(700, 480);
        StartPosition = FormStartPosition.CenterParent;

        _style.Items.AddRange(StyleCatalog.All.Select(x => (object)x.DisplayName).ToArray());
        _style.SelectedIndex = 0;
        _size.Items.Add("Automatic");
        _size.Items.AddRange(OutputSize.PresetNames.Cast<object>().ToArray());
        _size.SelectedIndex = 0;

        Control Caption(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(6, 7, 0, 0) };
        FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4, 0, 4, 0) };
            row.Controls.AddRange(controls);
            return row;
        }

        var rows = new[]
        {
            Row(Caption("Media folder:"), _folder, _browse, _find),
            Row(Caption("Save images to:"), _output, _browseOutput),
            Row(Caption("Style:"), _style, Caption("Image size:"), _size, _strips, _seasons, _shows, _series, _proportional),
            Row(_crop, _skipCredits, _lowPriority, Caption("Files at once:"), _jobs),
        };
        var edit = Row(_up, _down, Caption("Selected show or series: skip at start"), _skipStart, Caption("at end"), _skipEnd);
        edit.Dock = DockStyle.Bottom;
        var run = Row(_start, _open);
        run.Dock = DockStyle.Top;

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 180 };
        bottom.Controls.Add(_log);
        bottom.Controls.Add(_progress);
        bottom.Controls.Add(run);

        // Docking is applied from the last control to the first.
        Controls.Add(_tree);
        Controls.Add(edit);
        Controls.Add(bottom);
        foreach (var row in rows.Reverse())
            Controls.Add(row);

        _browse.Click += (s, e) => Browse(_folder);
        _browseOutput.Click += (s, e) => Browse(_output);
        _find.Click += async (s, e) => await Find();
        _start.Click += async (s, e) => await StartOrCancel();
        _open.Click += (s, e) => OpenOutput();
        _up.Click += (s, e) => MoveSelected(-1);
        _down.Click += (s, e) => MoveSelected(1);
        _tree.AfterCheck += OnChecked;
        _tree.AfterLabelEdit += OnRenamed;
        _tree.BeforeLabelEdit += OnRenaming;
        _tree.AfterSelect += (s, e) => ShowSkips();
        _skipStart.Leave += (s, e) => SaveSkip(_skipStart, "skip-start");
        _skipEnd.Leave += (s, e) => SaveSkip(_skipEnd, "skip-end");
    }

    private void Browse(TextBox target)
    {
        using var dialog = new FolderBrowserDialog { SelectedPath = target.Text };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            target.Text = dialog.SelectedPath;
    }

    private async Task Find()
    {
        var folder = _folder.Text.Trim().Trim('"');
        if (folder.Length == 0)
            return;

        _find.Enabled = _start.Enabled = false;
        AppendLog($"Looking through '{folder}'...");
        try
        {
            // A network share can take a while: not on the window's thread.
            var (plan, corrections) = await Task.Run(() =>
            {
                var found = FolderWalker.Scan(folder);
                var changes = Corrections.LoadFor(_cache.Directory, found);
                changes.Apply(found);
                return (found, changes);
            });
            if (IsDisposed)
                return;
            _plan = plan;
            _corrections = corrections;
            if (_output.Text.Trim().Length == 0)
            {
                var name = LibraryRunner.SafeName(Path.GetFileName(plan.Root.TrimEnd('/', '\\')));
                _output.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), name + " barcodes");
            }
            Fill();
            foreach (var problem in plan.Problems.Concat(corrections.Warnings))
                AppendLog(problem);
            AppendLog($"Found {plan.Included.Count()} video(s) to read. Untick what you do not want; click a name twice to change it.");
            _start.Enabled = plan.Groups.Count > 0;
        }
        catch (Exception ex)
        {
            AppendLog("Error: " + ex.Message);
        }
        finally
        {
            _find.Enabled = true;
        }
    }

    private void Fill()
    {
        _filling = true;
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        foreach (var group in _plan.Groups)
        {
            var kind = group.Kind == GroupKind.Show ? "Show" : group.Kind == GroupKind.Series ? "Film series" : "Film";
            var node = new TreeNode($"{kind}: {group.DisplayName}") { Tag = group, Checked = group.Include && group.Items.Any(x => x.Include) };
            TreeNode season = null;
            foreach (var item in group.Items)
            {
                var parent = node;
                if (group.Kind == GroupKind.Show)
                {
                    var name = LibraryRunner.SeasonName(item.Season);
                    if (season == null || season.Text != name)
                    {
                        season = new TreeNode(name) { Checked = group.Include && group.Items.Any(x => x.Include && x.Season == item.Season) };
                        node.Nodes.Add(season);
                    }
                    parent = season;
                }
                parent.Nodes.Add(new TreeNode(ItemText(item)) { Tag = item, Checked = item.Include });
            }
            _tree.Nodes.Add(node);
            if (_plan.Groups.Count <= 12 && group.Kind != GroupKind.Film)
                node.Expand();
        }
        _tree.EndUpdate();
        _filling = false;
    }

    private static string ItemText(LibraryItem item) =>
        item.SkipReason == null ? item.DisplayName : $"{item.DisplayName}  (skipped: {item.SkipReason})";

    private static IEnumerable<TreeNode> Below(TreeNode node) => node.Nodes.Cast<TreeNode>().SelectMany(x => new[] { x }.Concat(Below(x)));

    private void OnChecked(object sender, TreeViewEventArgs e)
    {
        if (_filling)
            return;

        _filling = true;
        foreach (var node in Below(e.Node).Concat(new[] { e.Node }))
        {
            // Ticking a show or season does not bring back samples and copies: tick those themselves.
            var item = node.Tag as LibraryItem;
            node.Checked = e.Node.Checked && (node == e.Node || item?.SkipReason == null);
            if (item != null)
                SetIncluded(item, node.Checked);
        }
        for (var parent = e.Node.Parent; parent != null && e.Node.Checked; parent = parent.Parent)
            parent.Checked = true;
        var top = e.Node;
        while (top.Parent != null)
            top = top.Parent;
        var group = (LibraryGroup)top.Tag;
        if (group.Include != top.Checked)
        {
            group.Include = top.Checked;
            _corrections.SetGroup(group.Id, "include", top.Checked ? "yes" : "no");
        }
        _filling = false;
    }

    private void SetIncluded(LibraryItem item, bool include)
    {
        if (item.Include == include)
            return;
        item.Include = include;
        _corrections.SetItem(item.File.RelativePath, "include", include ? "yes" : "no");
    }

    private void OnRenaming(object sender, NodeLabelEditEventArgs e)
    {
        if (e.Node.Tag == null || _cancellation != null)
            e.CancelEdit = true;
    }

    private void OnRenamed(object sender, NodeLabelEditEventArgs e)
    {
        var text = e.Label?.Trim();
        e.CancelEdit = true; // the text is set below, with its number or kind
        if (string.IsNullOrEmpty(text))
            return;

        if (e.Node.Tag is LibraryGroup group)
        {
            var colon = text.IndexOf(": ", StringComparison.Ordinal);
            if (colon >= 0 && e.Node.Text.StartsWith(text.Substring(0, colon + 2)))
                text = text.Substring(colon + 2);
            group.Title = text;
            group.Year = null;
            _corrections.SetGroup(group.Id, "title", text);
            var prefix = e.Node.Text.Substring(0, e.Node.Text.IndexOf(": ", StringComparison.Ordinal) + 2);
            BeginInvoke(new Action(() => e.Node.Text = prefix + text));
        }
        else if (e.Node.Tag is LibraryItem item)
        {
            var label = item.EpisodeLabel;
            if (label != null && text.StartsWith(label))
                text = text.Substring(label.Length).TrimStart(' ', '-');
            item.Title = text;
            item.Year = null;
            _corrections.SetItem(item.File.RelativePath, "title", text);
            BeginInvoke(new Action(() => e.Node.Text = ItemText(item)));
        }
    }

    /// <summary>Change the place of an episode or film within its season or series.</summary>
    private void MoveSelected(int step)
    {
        var node = _tree.SelectedNode;
        if (node?.Tag is not LibraryItem || _cancellation != null)
            return;

        var parent = node.Parent;
        var index = node.Index + step;
        if (index < 0 || index >= parent.Nodes.Count)
            return;

        _filling = true;
        parent.Nodes.Remove(node);
        parent.Nodes.Insert(index, node);
        _tree.SelectedNode = node;
        _filling = false;

        var top = parent;
        while (top.Parent != null)
            top = top.Parent;
        var group = (LibraryGroup)top.Tag;
        var ordered = Below(top).Select(x => x.Tag).OfType<LibraryItem>().ToList();
        group.Items.Clear();
        group.Items.AddRange(ordered);
        for (int i = 0; i < ordered.Count; i++)
        {
            ordered[i].Order = i + 1;
            _corrections.SetItem(ordered[i].File.RelativePath, "order", (i + 1).ToString(CultureInfo.InvariantCulture));
        }
    }

    private LibraryGroup SelectedGroup()
    {
        var node = _tree.SelectedNode;
        while (node?.Parent != null)
            node = node.Parent;
        return node?.Tag as LibraryGroup;
    }

    private void ShowSkips()
    {
        var group = SelectedGroup();
        _skipStart.Text = group?.SkipStart?.ToString(CultureInfo.InvariantCulture) ?? "";
        _skipEnd.Text = group?.SkipEnd?.ToString(CultureInfo.InvariantCulture) ?? "";
    }

    private void SaveSkip(TextBox box, string key)
    {
        var group = SelectedGroup();
        if (group == null)
            return;
        double? value = FilmRange.TryParseTime(box.Text, out var seconds) ? seconds : null;
        if (box.Text.Trim().Length > 0 && value == null)
        {
            AppendLog("Times are seconds or m:ss.");
            return;
        }
        var current = key == "skip-start" ? group.SkipStart : group.SkipEnd;
        if (current == value)
            return;
        if (key == "skip-start")
            group.SkipStart = value;
        else
            group.SkipEnd = value;
        _corrections.SetGroup(group.Id, key, value?.ToString(CultureInfo.InvariantCulture) ?? "0");
    }

    private LibraryOptions Options()
    {
        var options = new LibraryOptions
        {
            Styles = new[] { StyleCatalog.All[_style.SelectedIndex] },
            Outputs = (_strips.Checked ? LibraryOutputs.Strips : 0) | (_seasons.Checked ? LibraryOutputs.Seasons : 0)
                | (_shows.Checked ? LibraryOutputs.Shows : 0) | (_series.Checked ? LibraryOutputs.Series : 0),
            ProportionalWidth = _proportional.Checked,
            RemoveBlackBars = _crop.Checked,
            SkipCredits = _skipCredits.Checked,
            Jobs = (int)_jobs.Value,
            OutputFolder = _output.Text.Trim().Trim('"'),
        };
        if (_size.SelectedIndex > 0)
        {
            var size = OutputSize.Parse((string)_size.SelectedItem);
            options.Width = size.Width;
            options.Height = size.Height;
            options.Dpi = size.Dpi;
        }
        return options;
    }

    private async Task StartOrCancel()
    {
        if (_cancellation != null)
        {
            _cancellation.Cancel();
            return;
        }

        var cancellation = new CancellationTokenSource();
        try
        {
            var options = Options();
            var plan = _plan;
            LibraryRunner.CheckLocation(plan.Root, options.OutputFolder, "output");
            _corrections.Save();

            _cancellation = cancellation;
            _start.Text = "Cancel";
            _find.Enabled = _tree.Enabled = false;
            _progress.Value = 0;
            var ffmpeg = new FfmpegWrapper(_ffmpegPath)
            {
                Priority = _lowPriority.Checked ? ProcessPriorityClass.BelowNormal : null,
                StallTimeout = TimeSpan.FromMinutes(10),
            };
            var lastPercent = -1;
            var progress = new PercentageProgressHandler(value =>
            {
                var percent = Math.Max(0, Math.Min(100, (int)(value * 100)));
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    Post(() => _progress.Value = percent);
                }
            });
            var summary = await Task.Run(() => new LibraryRunner(ffmpeg, _cache)
                .Run(plan, options, cancellation.Token, progress, line => Post(() => AppendLog(line))));
            if (IsDisposed)
                return;
            AppendLog(summary.ToString());
            _madeFolder = options.OutputFolder;
            _open.Enabled = Directory.Exists(_madeFolder);
        }
        catch (OperationCanceledException)
        {
            AppendLog("Cancelled. What was read is kept: the next run goes on from there.");
        }
        catch (Exception ex)
        {
            AppendLog("Error: " + ex.Message);
        }
        finally
        {
            _cancellation = null;
            cancellation.Dispose();
            if (!IsDisposed)
            {
                _start.Text = "Make images";
                _find.Enabled = _tree.Enabled = true;
            }
        }
    }

    /// <summary>Run on the window's thread, if the window is still there.</summary>
    private void Post(Action action)
    {
        try
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // Closed in the meantime.
        }
    }

    private void AppendLog(string line) => _log.AppendText(line.Replace("\r\n", "\n").Replace("\n", Environment.NewLine) + Environment.NewLine);

    private void OpenOutput()
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = Path.GetFullPath(_madeFolder), UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            AppendLog("Error: " + ex.Message);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _cancellation?.Cancel();
        base.OnFormClosed(e);
    }
}
