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
using MovieBarCodeGenerator.Core.Export;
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
    private readonly SizePicker _size = new(AutomaticSize);
    private const string AutomaticSize = "Automatic";
    private readonly ComboBox _layout = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 105 };
    private const int GalleryLayout = 1, PrintLayout = 2, WallpaperLayout = 3;
    private readonly Button _exportSettings = new() { Text = "Print or wallpaper settings...", AutoSize = true };
    private readonly CheckBox _tv = Option("For a TV (4K stills and loops)", false);
    private readonly Button _tvSettings = new() { Text = "TV settings...", AutoSize = true };
    private readonly Button _canvasPrint = new() { Text = "Canvas print", AutoSize = true };
    private PrintSpec _printSpec = new();
    private WallpaperSpec _wallpaperSpec = DefaultWallpapers();
    private TvSpec _tvSpec = new();
    private readonly CheckBox _dark = Option("Black", false);
    private readonly CheckBox _labels = Option("Labels", false);
    private readonly CheckBox _keepShape = Option("Keep the changing shape", false);
    private readonly CheckBox _singles = Option("Disc per episode or film", true);
    private readonly CheckBox _discs = Option("Season disc pages", true);
    private readonly CheckBox _repeats = Option("Remove repeated openings and credits", false);
    private readonly CheckBox _keepRepeats = Option("Keep them in the selection", false);
    private readonly TextBox _year = new() { Width = 45 };
    private readonly TextBox _subtitle = new() { Width = 130 };
    private readonly PictureBox _preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(32, 32, 32) };
    private readonly Label _previewNote = new() { Dock = DockStyle.Bottom, Height = 34, TextAlign = ContentAlignment.MiddleCenter };
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 250 };
    private int _previewVersion;
    private readonly CheckBox _strips = Option("Strips", true);
    private readonly CheckBox _canvasTrim = Option("Trim logos and credits", true);
    private readonly CheckBox _seasons = Option("Season sheets", true);
    private readonly CheckBox _shows = Option("Show posters", true);
    private readonly CheckBox _series = Option("Film series posters", true);
    private readonly CheckBox _proportional = Option("Width follows runtime", false);
    private readonly CheckBox _crop = Option("Remove black bars", true);
    private readonly CheckBox _skipCredits = Option("Skip credits", false);
    private readonly CheckBox _lowPriority = Option("Low priority", false);
    private readonly ComboBox _preset = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ColourPresets _presets = new();
    private const string NoPreset = "As filmed";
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

        Text = $"Movie BarCode Generator {Utils.VersionName} - Library";
        ClientSize = new Size(1180, 720);
        MinimumSize = new Size(900, 560);
        StartPosition = FormStartPosition.CenterParent;

        ShapeList.Fill(_style);
        _style.SelectedIndex = 0;

        _layout.Items.AddRange(new object[] { "Plain", "Gallery poster", "Print", "Wallpaper" });
        _layout.SelectedIndex = 0;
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
            Row(Caption("Shape:"), _style, Caption("Color:"), _preset, Caption("Layout:"), _layout, Caption("Image size:"), _size, _strips, _seasons, _shows, _series, _proportional),
            Row(_dark, _labels, _singles, _discs, _canvasPrint, _exportSettings, _canvasTrim, _tv, _tvSettings),
            Row(_crop, _keepShape, _skipCredits, _repeats, _lowPriority, Caption("Files at once:"), _jobs),
        };
        var edit = Row(_up, _down, _paletteButton, Caption("Selected: skip at start"), _skipStart, Caption("at end"), _skipEnd,
            Caption("Poster year:"), _year, Caption("line:"), _subtitle, _keepRepeats);
        edit.Dock = DockStyle.Bottom;
        var run = Row(_start, _open);
        run.Dock = DockStyle.Top;

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 180 };
        bottom.Controls.Add(_log);
        bottom.Controls.Add(_progress);
        bottom.Controls.Add(run);

        var pane = new Panel { Dock = DockStyle.Right, Width = 340, Padding = new Padding(4) };
        pane.Controls.Add(_preview);
        pane.Controls.Add(_previewNote);
        _previewNote.Text = "Find videos, then select one, a season or a show.";

        // Docking is applied from the last control to the first.
        Controls.Add(_tree);
        Controls.Add(new Splitter { Dock = DockStyle.Right, Width = 5 });
        Controls.Add(pane);
        Controls.Add(edit);
        Controls.Add(bottom);
        foreach (var row in rows.Reverse())
            Controls.Add(row);

        _browse.Click += (s, e) => Browse(_folder);
        _paletteButton.Click += async (s, e) => await ShowPalette();
        _browseOutput.Click += (s, e) => Browse(_output);
        _find.Click += async (s, e) => await Find();
        _start.Click += async (s, e) => await StartOrCancel();
        _open.Click += (s, e) => OpenOutput();
        _up.Click += (s, e) => MoveSelected(-1);
        _down.Click += (s, e) => MoveSelected(1);
        _tree.AfterCheck += OnChecked;
        _tree.AfterLabelEdit += OnRenamed;
        _tree.BeforeLabelEdit += OnRenaming;
        _tree.AfterSelect += (s, e) => { ShowSkips(); QueuePreview(); };
        _previewTimer.Tick += async (s, e) => { _previewTimer.Stop(); await ShowPreview(); };
        _year.Leave += (s, e) => SaveWords(_year, "year");
        _subtitle.Leave += (s, e) => SaveWords(_subtitle, "subtitle");
        _keepRepeats.Click += (s, e) => SaveKeepRepeats();
        foreach (var box in new[] { _strips, _seasons, _shows, _series, _proportional, _crop, _skipCredits, _tv, _dark, _labels, _singles, _discs, _repeats, _keepShape, _canvasTrim })
            box.CheckedChanged += (s, e) => { EnableOptions(); QueuePreview(); };
        _style.SelectedIndexChanged += (s, e) => QueuePreview();
        _layout.SelectedIndexChanged += (s, e) => { EnableOptions(); QueuePreview(); };
        _exportSettings.Click += (s, e) => ShowExportSettings();
        _tvSettings.Click += (s, e) =>
        {
            using var dialog = new TvForm(_tvSpec, "OK");
            if (dialog.ShowDialog(this) == DialogResult.OK)
                _tvSpec = dialog.Spec;
        };
        _canvasPrint.Click += (s, e) => ChooseCanvasPrint();
        _preset.Items.Add(NoPreset);
        _preset.SelectedIndex = 0;
        _preset.DropDown += (s, e) => FillPresets();
        _preset.SelectedIndexChanged += (s, e) => QueuePreview();
        FillPresets();
        _size.Changed += (s, e) => QueuePreview();
        EnableOptions();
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
            group.PosterYear ??= group.Year?.ToString(CultureInfo.InvariantCulture);
            if (group.PosterYear != null)
                _corrections.SetGroup(group.Id, "year", group.PosterYear);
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
        _year.Text = group?.PosterYear ?? group?.Year?.ToString(CultureInfo.InvariantCulture) ?? "";
        _subtitle.Text = group?.Subtitle ?? "";
        var items = SelectedItems();
        _keepRepeats.Checked = items.Count > 0 && items.All(x => x.KeepRepeats);
        _keepRepeats.Enabled = _repeats.Checked && group?.Kind == GroupKind.Show;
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

    /// <summary>The episodes of the selected node: one, a season or all of a show.</summary>
    private List<LibraryItem> SelectedItems()
    {
        var node = _tree.SelectedNode;
        if (node == null)
            return new List<LibraryItem>();
        return new[] { node }.Concat(Below(node)).Select(x => x.Tag).OfType<LibraryItem>().ToList();
    }

    private void EnableOptions()
    {
        var export = _layout.SelectedIndex >= PrintLayout;
        _exportSettings.Enabled = export;
        _canvasTrim.Enabled = export || _tv.Checked;
        _tvSettings.Enabled = _tv.Checked;
        foreach (var box in new[] { _strips, _seasons, _shows, _series, _proportional })
            box.Enabled = !export;
        _size.Enabled = !export;
        _dark.Enabled = _labels.Enabled = _singles.Enabled = _discs.Enabled = _layout.SelectedIndex == GalleryLayout;
        _keepRepeats.Enabled = _repeats.Checked && SelectedGroup()?.Kind == GroupKind.Show;
    }

    private void SaveWords(TextBox box, string key)
    {
        var group = SelectedGroup();
        if (group == null)
            return;
        var text = box.Text.Trim();
        var current = key == "year" ? group.PosterYear ?? group.Year?.ToString(CultureInfo.InvariantCulture) : group.Subtitle;
        if ((current ?? "") == text)
            return;
        if (key == "year")
            group.PosterYear = text;
        else
            group.Subtitle = text.Length > 0 ? text : null;
        _corrections.SetGroup(group.Id, key, text);
        QueuePreview();
    }

    private void SaveKeepRepeats()
    {
        foreach (var item in SelectedItems())
        {
            item.KeepRepeats = _keepRepeats.Checked;
            _corrections.SetItem(item.File.RelativePath, "cuts", item.KeepRepeats ? "no" : "yes");
        }
        QueuePreview();
    }

    private readonly Button _paletteButton = new() { Text = "Palette...", AutoSize = true };

    /// <summary>The colors of the selected film, episode, season or show, from what has been scanned.</summary>
    private async Task ShowPalette()
    {
        var node = _tree.SelectedNode;
        var group = SelectedGroup();
        if (group == null)
        {
            MessageBox.Show(this, "Select a film, an episode, a season or a show first.", Text);
            return;
        }
        try
        {
            var options = Options();
            var item = node.Tag as LibraryItem;
            var season = node.Tag == null ? node.Nodes.Cast<TreeNode>().Select(x => x.Tag).OfType<LibraryItem>().FirstOrDefault()?.Season : null;
            var copy = group.Snapshot();
            var items = item != null ? copy.Items.Where(x => x.File == item.File).ToList()
                : copy.Items.Where(x => x.Include && (season == null || x.Season == season)).ToList();
            var trim = _canvasTrim.Checked;
            var (films, finder) = await Task.Run(() =>
            {
                var scans = new LibraryRunner(new FfmpegWrapper(_ffmpegPath), _cache).PaletteFilms(options, copy, items, trim);
                return (scans, scans.Count == 0 ? null : new PaletteFinder(scans));
            });
            if (IsDisposed)
                return;
            if (finder == null)
            {
                MessageBox.Show(this, "Nothing here has been scanned yet: run Make images first.", Text);
                return;
            }
            var name = item != null ? item.Title : season != null ? $"{copy.Title}, season {season}" : copy.Title;
            new PaletteForm(finder, films, name, item?.Year ?? copy.Year).Show(this);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void QueuePreview()
    {
        _previewVersion++;
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    /// <summary>The selected picture, drawn from what has been scanned before. Films are not read.</summary>
    private async Task ShowPreview()
    {
        var node = _tree.SelectedNode;
        var group = SelectedGroup();
        if (group == null)
            return;

        var version = ++_previewVersion;
        LibraryPreview preview;
        try
        {
            var options = Options();
            var item = node.Tag as LibraryItem;
            var season = node.Tag == null ? node.Nodes.Cast<TreeNode>().Select(x => x.Tag).OfType<LibraryItem>().FirstOrDefault()?.Season : null;
            // The tree may change the plan while the picture is drawn elsewhere.
            var copy = group.Snapshot();
            var root = _plan.Root;
            var side = Math.Max(1000, 2 * Math.Max(_preview.Width, _preview.Height)); // small type stays legible when scaled down
            _previewNote.Text = "Drawing...";
            preview = await Task.Run(() => new LibraryRunner(new FfmpegWrapper(_ffmpegPath), _cache)
                .Preview(new LibraryPlan { Root = root }, options, copy, season, item, side));
        }
        catch (Exception ex)
        {
            preview = new LibraryPreview { Message = ex.Message };
        }
        if (version != _previewVersion || IsDisposed)
        {
            preview.Picture?.Dispose();
            return;
        }
        var previous = _preview.Image;
        _preview.Image = preview.Picture;
        previous?.Dispose();
        _previewNote.Text = preview.Cuts != null ? "Cuts: " + preview.Cuts
            : preview.Message ?? "Preview from the scan. Make images writes it at full size.";
    }

    /// <summary>The presets saved in Explore.</summary>
    private void FillPresets()
    {
        var chosen = (string)_preset.SelectedItem;
        var names = new ColourPresets(_presets.Path).Names.ToArray();
        if (names.Length == _preset.Items.Count - 1 && names.All(x => _preset.Items.Contains(x)))
            return;
        _preset.Items.Clear();
        _preset.Items.Add(NoPreset);
        _preset.Items.AddRange(names.Cast<object>().ToArray());
        _preset.SelectedItem = _preset.Items.Contains(chosen) ? chosen : NoPreset;
    }

    private static WallpaperSpec DefaultWallpapers()
    {
        var spec = new WallpaperSpec();
        spec.Sizes.Add(WallpaperSpec.Presets.First(x => x.Name == "4k"));
        return spec;
    }

    /// <summary>A canvas print is a choice of shape, color and layout; all three stay changeable.</summary>
    private void ChooseCanvasPrint()
    {
        _style.SelectedIndex = StyleCatalog.All.ToList().FindIndex(x => x.Name == CanvasPrint.Shape);
        FillPresets();
        _preset.SelectedItem = CanvasPrint.Color;
        _layout.SelectedIndex = PrintLayout;
        _printSpec = new PrintSpec();
        _crop.Checked = true;
        _canvasTrim.Checked = true;
    }

    private void ShowExportSettings()
    {
        if (_layout.SelectedIndex == PrintLayout)
        {
            using var dialog = new PrintForm(_printSpec, false);
            if (dialog.ShowDialog(this) == DialogResult.OK)
                _printSpec = dialog.Spec;
        }
        else if (_layout.SelectedIndex == WallpaperLayout)
        {
            using var dialog = new WallpaperForm(_wallpaperSpec, "OK");
            if (dialog.ShowDialog(this) == DialogResult.OK)
                _wallpaperSpec = dialog.Spec;
        }
        QueuePreview();
    }

    private LibraryOptions Options()
    {
        var options = new LibraryOptions
        {
            Styles = new[] { StyleCatalog.All[_style.SelectedIndex] },
            Outputs = (_layout.SelectedIndex == PrintLayout ? LibraryOutputs.Print
                    : _layout.SelectedIndex == WallpaperLayout ? LibraryOutputs.Wallpapers
                    : (_strips.Checked ? LibraryOutputs.Strips : 0) | (_seasons.Checked ? LibraryOutputs.Seasons : 0)
                        | (_shows.Checked ? LibraryOutputs.Shows : 0) | (_series.Checked ? LibraryOutputs.Series : 0)
                        | (_singles.Checked ? LibraryOutputs.Singles : 0) | (_discs.Checked ? LibraryOutputs.Discs : 0))
                | (_tv.Checked ? LibraryOutputs.Tv : 0),
            TrimForWall = _canvasTrim.Checked && (_tv.Checked || _layout.SelectedIndex >= PrintLayout),
            Print = _printSpec,
            Wallpaper = _wallpaperSpec,
            Tv = _tvSpec,
            Gallery = _layout.SelectedIndex == GalleryLayout,
            Dark = _dark.Checked,
            Labels = _labels.Checked,
            KeepShape = _keepShape.Checked,
            RemoveRepeats = _repeats.Checked,
            Colour = _preset.SelectedIndex > 0 ? new ColourPresets(_presets.Path).Get((string)_preset.SelectedItem)?.OrNull() : null,
            ProportionalWidth = _proportional.Checked,
            RemoveBlackBars = _crop.Checked,
            SkipCredits = _skipCredits.Checked,
            Jobs = (int)_jobs.Value,
            OutputFolder = _output.Text.Trim().Trim('"'),
        };
        if (options.Colour is { HdrWhite: > 0 })
            options.Source = new AnalysisSettings { ReferenceWhite = options.Colour.HdrWhite };
        if (_size.Value is { } size)
        {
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
            QueuePreview();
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
        _previewTimer.Dispose();
        _preview.Image?.Dispose();
        base.OnFormClosed(e);
    }
}
