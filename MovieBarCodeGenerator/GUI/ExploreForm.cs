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
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace MovieBarCodeGenerator.GUI;

/// <summary>
/// Scan a film once, then try styles and sizes on it. Laid out in code to stay small.
/// </summary>
public class ExploreForm : Form
{
    private const string WindowSize = "1920x1080";

    private readonly FfmpegWrapper _ffmpeg;
    private readonly AnalysisCache _cache;

    private readonly TextBox _input = new() { Width = 420 };
    private readonly Button _browse = new() { Text = "Browse...", AutoSize = true };
    private readonly Button _scan = new() { Text = "Scan", AutoSize = true };
    private readonly ComboBox _style = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly SizePicker _size = new(WindowSize);
    private readonly ComboBox _layout = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 105 };
    private readonly ComboBox _color = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private const int PlainLayout = 0, GalleryLayout = 1, PrintLayout = 2, WallpaperLayout = 3, CreditsLayout = 4;
    private const string AsFilmed = "As filmed", CustomColor = "Custom";
    private readonly Button _print = new() { Text = "Print...", AutoSize = true, Enabled = false };
    private readonly Button _wallpaper = new() { Text = "Wallpaper...", AutoSize = true, Enabled = false };
    private readonly Button _tv = new() { Text = "For a TV...", AutoSize = true, Enabled = false };
    private readonly Button _animate = new() { Text = "Animate...", AutoSize = true, Enabled = false };
    private MotionSpec _motionSpec = new();
    private AnalysisSettings _scannedSettings;
    private PrintSpec _printSpec = new();
    private WallpaperSpec _wallpaperSpec = new();
    private TvSpec _tvSpec = new();
    private int _samples = AnalysisSettings.DefaultSampleCount;
    private bool _choosingColor;
    private bool Gallery => _layout.SelectedIndex == GalleryLayout;
    private bool Credits => _layout.SelectedIndex == CreditsLayout;
    private readonly Button _posterText = new() { Text = "Poster text...", AutoSize = true, Enabled = false };
    private CreditsForm _creditsForm;
    private readonly CheckBox _dark = new() { Text = "Black", AutoSize = true, Enabled = false };
    private readonly TextBox _title = new() { Width = 150, Enabled = false };
    private readonly TextBox _year = new() { Width = 45, Enabled = false };
    private readonly TextBox _under = new() { Width = 150, Enabled = false };
    private readonly NumericUpDown _barWidth = new() { Minimum = 1, Maximum = 500, Value = 1, Width = 55 };
    private readonly TextBox _trimStart = new() { Width = 60 };
    private readonly TextBox _trimEnd = new() { Width = 60 };
    private readonly CheckBox _crop = new() { Text = "Remove black bars", AutoSize = true };
    private readonly CheckBox _keepShape = new() { Text = "Keep the changing shape", AutoSize = true, Enabled = false };
    private readonly CheckBox _fast = new() { Text = "Fast (keyframes)", AutoSize = true };
    private readonly CheckBox _skipCredits = new() { Text = "Skip credits", AutoSize = true };
    private readonly Button _colourButton = new() { Text = "Adjust color...", AutoSize = true };
    private ColourForm _colour;
    private readonly Button _compare = new() { Text = "Compare with...", AutoSize = true, Enabled = false };
    private bool _rendering, _renderAgain;
    private readonly Button _canvas = new() { Text = "Canvas print", AutoSize = true };
    private readonly CheckBox _canvasTrim = new() { Text = "Trim logos and end credits", AutoSize = true };
    private readonly NumericUpDown _detail = new() { Minimum = 0, Maximum = 100, Value = 100, Increment = 10, Width = 50 };
    private readonly NumericUpDown _wrap = new() { Minimum = 0, Maximum = (decimal)WrapMargin.MostInches, DecimalPlaces = 1, Increment = 0.5m, Width = 45 };
    private bool _scannedCropped;
    private string _trimNote = "";
    private MovieAnalysis _shownAnalysis;
    private readonly Button _save = new() { Text = "Save...", AutoSize = true, Enabled = false };
    private readonly PictureBox _preview = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(32, 32, 32) };
    private readonly PictureBox _frame = new() { Dock = DockStyle.Left, Width = 192, SizeMode = PictureBoxSizeMode.Zoom };
    private readonly Label _status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly System.Windows.Forms.Timer _resizeTimer = new() { Interval = 200 };

    private MovieAnalysis _analysis;
    private string _analysedPath;
    private CancellationTokenSource _scanCancellation;
    private int _renderVersion;
    // What the preview on screen was drawn with, for hovering.
    private IAnalysisRenderer _shownStyle;
    private Size _shownSize;
    private FilmRange _shownRange;
    private int _shownSample = -1;

    public ExploreForm(FfmpegWrapper ffmpeg, string inputPath, bool removeBlackBars, AnalysisCache cache = null)
    {
        _ffmpeg = ffmpeg;
        _cache = cache ?? new AnalysisCache(null);

        Text = $"Movie BarCode Generator {Utils.VersionName} - Explore";
        ClientSize = new Size(1100, 700);
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterParent;
        AllowDrop = true;

        _input.Text = inputPath;
        _crop.Checked = removeBlackBars;
        ShapeList.Fill(_style);
        _style.SelectedIndex = 0;

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        Control Caption(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(8, 7, 0, 0) };
        toolbar.Controls.AddRange(new Control[] { _input, _browse, _scan, _crop, _fast });
        toolbar.SetFlowBreak(_fast, true);
        toolbar.Controls.AddRange(new Control[]
        {
            Caption("Shape:"), _style, _circle,
            Caption("Color:"), _color,
            Caption("Layout:"), _layout, _posterText,
            Caption("Save size:"), _size,
            Caption("Bar width:"), _barWidth,
            Caption("Trim start:"), _trimStart,
            Caption("end:"), _trimEnd,
            _skipCredits, _keepShape, _colourButton, _save, _print, _wallpaper, _tv, _animate, _compare, _paletteButton,
        });
        toolbar.SetFlowBreak(_paletteButton, true);
        toolbar.Controls.AddRange(new Control[] { _dark, Caption("Title:"), _title, Caption("Year:"), _year, Caption("Line under:"), _under });
        toolbar.SetFlowBreak(_under, true);
        toolbar.Controls.AddRange(new Control[] { _canvas, _canvasTrim, Caption("Bar detail (Smooth):"), _detail, Caption("Wrap margin (in):"), _wrap });

        _layout.Items.AddRange(new object[] { "Plain", "Gallery poster", "Print", "Wallpaper", "Credits poster" });
        _layout.SelectedIndex = PlainLayout;
        FillColors();
        _color.SelectedIndex = 0;
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 112, Padding = new Padding(4) };
        bottom.Controls.Add(_status);
        bottom.Controls.Add(_frame);

        // Docking is applied from the last control to the first.
        Controls.Add(_preview);
        Controls.Add(bottom);
        Controls.Add(toolbar);

        _status.Text = "Choose a video, then Scan. Move the mouse over the preview to see the time and frame.";

        _browse.Click += (s, e) => BrowseInput();
        _scan.Click += async (s, e) => await ScanOrCancel();
        _save.Click += async (s, e) =>
        {
            if (_layout.SelectedIndex == PrintLayout)
                await PrintPicture();
            else if (_layout.SelectedIndex == WallpaperLayout)
                await ExportWallpapers();
            else
                await SavePicture();
        };
        _colourButton.Click += (s, e) => ShowColour();
        _posterText.Click += (s, e) => ShowPosterText();
        _compare.Click += async (s, e) => await Compare();
        _paletteButton.Click += async (s, e) => await ShowPalette();
        _style.SelectedIndexChanged += async (s, e) =>
        {
            ShowCircle();
            await Restyle();
        };
        _circle.Click += (s, e) => OpenCircle();
        _preview.MouseDown += (s, e) => StartDrag(e);
        _preview.MouseUp += (s, e) => _dragFrom = null;
        _preview.MouseEnter += (s, e) => _preview.Focus();
        _preview.MouseWheel += async (s, e) => await ZoomCircle(e.Delta);
        _size.Changed += async (s, e) => await Restyle();
        _layout.SelectedIndexChanged += async (s, e) => await ToggleLayout();
        _color.DropDown += (s, e) => FillColors();
        _color.SelectedIndexChanged += (s, e) => ChooseColor();
        _print.Click += async (s, e) => await PrintPicture();
        _wallpaper.Click += async (s, e) => await ExportWallpapers();
        _tv.Click += async (s, e) => await ExportTv();
        _animate.Click += async (s, e) => await Animate();
        _dark.CheckedChanged += async (s, e) => await Restyle();
        _title.TextChanged += async (s, e) => await Restyle();
        _year.TextChanged += async (s, e) => await Restyle();
        _under.TextChanged += async (s, e) => await Restyle();
        _barWidth.ValueChanged += async (s, e) => await Restyle();
        _trimStart.TextChanged += async (s, e) => await Restyle();
        _trimEnd.TextChanged += async (s, e) => await Restyle();
        _skipCredits.CheckedChanged += async (s, e) => await Restyle();
        _keepShape.CheckedChanged += async (s, e) => await Restyle();
        _canvas.Click += async (s, e) => await CanvasButton();
        _canvasTrim.CheckedChanged += async (s, e) => await Restyle();
        _detail.ValueChanged += async (s, e) => await Restyle();
        _preview.SizeChanged += (s, e) => { _resizeTimer.Stop(); _resizeTimer.Start(); };
        _resizeTimer.Tick += async (s, e) => { _resizeTimer.Stop(); await Restyle(); };
        _preview.MouseMove += async (s, e) =>
        {
            if (_dragFrom != null)
                await DragCircle(e.Location);
            else
                ShowMoment(e.Location);
        };
        DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (s, e) => _input.Text = ((string[])e.Data.GetData(DataFormats.FileDrop)).FirstOrDefault() ?? _input.Text;
    }

    private readonly Button _circle = new() { Text = "Circle...", AutoSize = true, Enabled = false };
    private readonly Dictionary<string, CircleShape> _shapes = new();
    private CircleForm _circleForm;
    private (Point Mouse, CircleShape Shape)? _dragFrom;

    private readonly Button _paletteButton = new() { Text = "Palette...", AutoSize = true, Enabled = false };

    /// <summary>The striking colors of what is chosen: without what the ticks leave out.</summary>
    private async Task ShowPalette()
    {
        var analysis = _analysis;
        if (analysis == null)
            return;
        var film = new PaletteFilm
        {
            Analysis = analysis,
            Range = CurrentRange(analysis, _skipCredits.Checked, _trimStart.Text, _trimEnd.Text),
            Cuts = _canvasTrim.Checked ? CanvasTrim.Detect(analysis) : null,
            Name = _title.Text,
        };
        var (name, year) = (_title.Text, int.TryParse(_year.Text, out var y) ? y : (int?)null);
        try
        {
            _status.Text = "Finding the colors...";
            var form = await Task.Run(() => new PaletteFinder(new[] { film }));
            if (IsDisposed)
                return;
            _status.Text = "";
            new PaletteForm(form, new[] { film }, name, year).Show(this);
        }
        catch (Exception ex) when (ex is ParameterValidationException || ex is ArgumentException)
        {
            _status.Text = ex.Message;
        }
    }

    private IAnalysisRenderer SelectedStyle
    {
        get
        {
            var style = StyleCatalog.All[_style.SelectedIndex];
            return style is ICircular round && _shapes.TryGetValue(style.Name, out var shape) ? round.With(shape.Copy()) : style;
        }
    }

    private void ShowCircle()
    {
        var style = SelectedStyle;
        _circle.Enabled = style is ICircular;
        _circleForm?.Show(style, style is DiscRenderer ? DiscRenderer.Hole : style.Name == "spiral" ? 0.14 : 0.16);
    }

    private void OpenCircle()
    {
        if (_circleForm == null)
        {
            _circleForm = new CircleForm { StartPosition = FormStartPosition.Manual, Location = new Point(Math.Max(0, Right - 380), Top + 90) };
            _circleForm.Changed += async shape => await ChangeCircle(shape);
        }
        ShowCircle();
        if (!_circleForm.Visible)
            _circleForm.Show(this);
        _circleForm.Activate();
    }

    private async Task ChangeCircle(CircleShape shape)
    {
        var name = StyleCatalog.All[_style.SelectedIndex].Name;
        if (shape == null)
            _shapes.Remove(name);
        else
            _shapes[name] = shape;
        ShowCircle();
        await Restyle();
    }

    /// <summary>Rings and spirals are moved by dragging the picture: this takes their centre where it is.</summary>
    private void StartDrag(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _analysis == null || Gallery || SelectedStyle is not PolarRenderer round)
            return;
        var shape = round.Shape.Copy();
        if (shape.Framing != CircleFraming.Free)
        {
            var placed = shape.Place(_shownSize.Width, _shownSize.Height, 0, 0.96);
            shape.Framing = CircleFraming.Free;
            shape.CentreX = 0.5 + (placed.X / _shownSize.Width - 0.5) / shape.Zoom;
            shape.CentreY = 0.5 + (placed.Y / _shownSize.Height - 0.5) / shape.Zoom;
        }
        _dragFrom = (e.Location, shape);
    }

    private async Task DragCircle(Point mouse)
    {
        var (from, start) = _dragFrom.Value;
        // A click is not a drag.
        if (Math.Abs(mouse.X - from.X) + Math.Abs(mouse.Y - from.Y) < 4)
            return;
        var shape = start.Copy();
        shape.CentreX += (mouse.X - from.X) / (shape.Zoom * _shownSize.Width);
        shape.CentreY += (mouse.Y - from.Y) / (shape.Zoom * _shownSize.Height);
        await ChangeCircle(shape);
    }

    private async Task ZoomCircle(int delta)
    {
        if (_analysis == null || Gallery || SelectedStyle is not PolarRenderer round || round.Shape.Framing == CircleFraming.Whole)
            return;
        var shape = round.Shape.Copy();
        shape.Zoom = Math.Min(CircleShape.MostZoom, Math.Max(CircleShape.LeastZoom, shape.Zoom * Math.Pow(1.1, delta / 120.0)));
        await ChangeCircle(shape);
    }

    private void EnsureColour()
    {
        if (_colour != null)
            return;
        _colour = new ColourForm(new ColourPresets(), _ffmpeg.HasFilter("libplacebo"));
        _colour.Changed += async (s, e) => { NameColor(); await Restyle(); };
        _colour.Location = new Point(Math.Max(0, Right - _colour.Width), Top + 60);
    }

    private void FillColors()
    {
        _choosingColor = true;
        var chosen = (string)_color.SelectedItem;
        _color.Items.Clear();
        _color.Items.Add(AsFilmed);
        _color.Items.AddRange(new ColourPresets().Names.Cast<object>().ToArray());
        _color.Items.Add(CustomColor);
        if (chosen != null && _color.Items.Contains(chosen))
            _color.SelectedItem = chosen;
        _choosingColor = false;
    }

    /// <summary>A color from the list, for whatever shape is chosen.</summary>
    private void ChooseColor()
    {
        if (_choosingColor)
            return;
        var name = (string)_color.SelectedItem;
        if (name == CustomColor)
        {
            ShowColour();
            return;
        }
        EnsureColour();
        _choosingColor = true;
        _colour.Show(name == AsFilmed ? new ColourSettings() : new ColourPresets().Get(name) ?? new ColourSettings());
        _choosingColor = false;
    }

    /// <summary>After the sliders moved, say which color this is now.</summary>
    private void NameColor()
    {
        if (_choosingColor)
            return;
        var text = _colour.Settings.ToString();
        var presets = new ColourPresets();
        _choosingColor = true;
        FillColors();
        _choosingColor = true;
        var name = text.Length == 0 ? AsFilmed : presets.Names.FirstOrDefault(x => presets.Get(x).ToString() == text) ?? CustomColor;
        _color.SelectedItem = name;
        _choosingColor = false;
    }

    private void ShowPosterText()
    {
        if (_creditsForm == null)
            return;
        if (!_creditsForm.Visible)
            _creditsForm.Show(this);
        _creditsForm.Activate();
    }

    /// <summary>The words of the .nfo beside the film, else what its name says; the rest can be typed.</summary>
    private void NewCredits(string path)
    {
        _creditsForm?.Dispose();
        var (title, year) = PosterText.TitleAndYear(Path.GetFileNameWithoutExtension(path), null);
        var info = Nfo.For(path) ?? new CreditsInfo();
        if (info.Title.Length == 0)
            info.Title = title;
        if (info.Year.Length == 0)
            info.Year = year ?? "";
        _creditsForm = new CreditsForm(path, info);
        _creditsForm.Changed += async () => await Restyle();
    }

    private void ShowColour()
    {
        EnsureColour();
        if (!_colour.Visible)
            _colour.Show(this);
        _colour.Activate();
    }

    /// <summary>Set everything for a strip for the wall; see <see cref="CanvasPrint"/>.</summary>
    private async Task CanvasButton()
    {
        if (_scanCancellation != null)
            return;
        var rescan = _analysis != null && !_scannedCropped;
        _crop.Checked = true;
        _style.SelectedIndex = StyleCatalog.All.ToList().FindIndex(x => x.Name == CanvasPrint.Shape);
        _layout.SelectedIndex = PrintLayout;
        _size.Choice = CanvasPrint.Size;
        _barWidth.Value = 1;
        _keepShape.Checked = false;
        _canvasTrim.Checked = true;
        _color.SelectedItem = CanvasPrint.Color;
        _printSpec = new PrintSpec();
        if (rescan || _analysis == null && _input.Text.Trim().Length > 0)
            await ScanOrCancel();
        else
            await Restyle();
    }

    private void BrowseInput()
    {
        using var dialog = new OpenFileDialog { CheckFileExists = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _input.Text = dialog.FileName;
        }
    }

    private async Task ScanOrCancel()
    {
        if (_scanCancellation != null)
        {
            _scanCancellation.Cancel();
            return;
        }

        var path = _input.Text.Trim().Trim('"');
        if (path.Length == 0)
        {
            _status.Text = "Choose a video first.";
            return;
        }

        var settings = new AnalysisSettings { RemoveBlackBars = _crop.Checked, KeyframesOnly = _fast.Checked, SampleCount = _samples };
        try
        {
            settings.UseSource(_colour?.Source);
        }
        catch (ParameterValidationException ex)
        {
            _status.Text = ex.Message;
            return;
        }
        // What was saved for this film by matching its copies; a choice made now comes first.
        ColourSettings saved = null;
        try
        {
            saved = new FilmSettings().Get(path);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
        }
        if (saved is { HdrWhite: > 0 } && settings.ReferenceWhite == null)
            settings.ReferenceWhite = saved.HdrWhite;
        var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        _scan.Text = "Cancel";
        _status.Text = "Scanning...";
        try
        {
            var lastPercent = -1;
            var progress = new PercentageProgressHandler(x =>
            {
                var percent = (int)(x * 100);
                if (percent != lastPercent && IsHandleCreated)
                {
                    lastPercent = percent;
                    BeginInvoke(new Action(() => { if (_scanCancellation == cancellation) _status.Text = $"Scanning... {percent}%"; }));
                }
            });
            var earlier = _cache.HasEarlier(path, settings)
                || _cache.Has(path, settings) && new AnalysisProvider(_ffmpeg, _cache).TryGetCached(path, settings) == null;
            var analysis = await Task.Run(() => new AnalysisProvider(_ffmpeg, _cache)
                .GetAnalysis(path, settings, cancellation.Token, progress));
            if (IsDisposed)
                return;
            _analysis = analysis;
            _analysedPath = path;
            _scannedCropped = settings.RemoveBlackBars;
            _scannedSettings = settings;
            if (saved != null && (string)_color.SelectedItem == AsFilmed)
            {
                EnsureColour();
                _choosingColor = true;
                _colour.Show(saved);
                _choosingColor = false;
                NameColor();
            }
            else
            {
                saved = null;
            }
            _colour?.Scanned();
            _save.Enabled = _paletteButton.Enabled = _compare.Enabled = _print.Enabled = _wallpaper.Enabled = _tv.Enabled = _animate.Enabled = true;
            NewCredits(path);
            _posterText.Enabled = Credits;
            var (title, year) = PosterText.TitleAndYear(Path.GetFileNameWithoutExtension(path), null);
            _title.Text = title;
            _year.Text = year ?? "";
            _keepShape.Enabled = analysis.ChangesShape;
            _status.Text = $"Scanned {FormatTime(analysis.Duration)}{(earlier ? " again, as this version reads it differently" : "")}. "
                + (analysis.Warning != null ? "Warning: " + analysis.Warning + " " : "")
                + (saved != null ? $"Using the match saved for this film ({saved}). " : "")
                + (Shapes.Note(analysis) ?? "Styles and sizes now change without decoding again.");
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            _status.Text = "Error: " + ex.Message;
        }
        finally
        {
            _scanCancellation = null;
            cancellation.Dispose();
            if (!IsDisposed)
                _scan.Text = "Scan";
        }
        await Restyle();
    }

    private FilmRange CurrentRange(MovieAnalysis analysis, bool skipCredits, string trimStartText, string trimEndText)
    {
        double trimStart = 0, trimEnd = 0;
        // A half typed time is simply ignored until it makes sense.
        if (trimStartText.Trim().Length > 0 && !FilmRange.TryParseTime(trimStartText, out trimStart))
            trimStart = 0;
        if (trimEndText.Trim().Length > 0 && !FilmRange.TryParseTime(trimEndText, out trimEnd))
            trimEnd = 0;
        var range = skipCredits ? CreditsDetector.Detect(analysis) : new FilmRange(0, analysis.Duration);
        return range.Trim(analysis.Duration, trimStart, trimEnd);
    }

    /// <summary>The preview keeps the shape of the size chosen for saving.</summary>
    private Size PreviewSize(OutputSize target)
    {
        var scale = Math.Min((double)_preview.ClientSize.Width / target.Width, (double)_preview.ClientSize.Height / target.Height);
        return new Size(Math.Max(8, (int)(target.Width * scale)), Math.Max(8, (int)(target.Height * scale)));
    }

    private OutputSize TargetSize() => _size.Value;

    /// <summary>Posters are upright: swap the screen size for a 4:5 sheet and back.</summary>
    private async Task ToggleLayout()
    {
        _dark.Enabled = _title.Enabled = _year.Enabled = _under.Enabled = Gallery;
        _posterText.Enabled = Credits && _creditsForm != null;
        var upright = Gallery || Credits;
        if (upright && (_size.Choice == WindowSize || _size.Choice == CanvasPrint.Size))
            _size.Choice = "4x5";
        else if (!upright && _size.Choice == "4x5")
            _size.Choice = WindowSize;
        if (_layout.SelectedIndex == PrintLayout && _size.Choice == WindowSize)
            _size.Choice = CanvasPrint.Size;
        else if (_layout.SelectedIndex != PrintLayout && _size.Choice == CanvasPrint.Size)
            _size.Choice = upright ? "4x5" : WindowSize;
        await Restyle();
    }

    /// <summary>The words and paper of a poster, taken on the window's thread; null for a plain picture.</summary>
    private (string Title, string Year, string Under, bool Dark)? Poster() =>
        Gallery ? (_title.Text, _year.Text, _under.Text, _dark.Checked) : null;

    private static Bitmap Draw(
        MovieAnalysis analysis, IAnalysisRenderer style, Size size, int barWidth, FilmRange range,
        (string Title, string Year, string Under, bool Dark)? poster, ColourSettings colour, bool keepShape,
        List<(Rectangle Area, PixelImage Picture)> layers = null, double detail = 1, CreditsInfo credits = null)
    {
        if (credits != null)
        {
            // Words are set at a size fit to read and scaled down, so that a small preview is laid out like the print.
            var scale = Math.Max(1, 1600.0 / Math.Max(size.Width, size.Height));
            var sheet = CreditsPoster.Draw(credits, analysis, range, style,
                (int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale), colour, Math.Max(1, (int)Math.Round(barWidth * scale)), keepShape);
            if (scale == 1)
                return sheet;
            using (sheet)
                return new Bitmap(sheet, size);
        }

        if (poster == null)
        {
            var settings = Settings(size, barWidth, range);
            settings.Detail = detail;
            settings.Colour = colour;
            settings.KeepShape = keepShape;
            var picture = style.Render(analysis, settings);
            layers?.Add((new Rectangle(Point.Empty, size), picture));
            return picture.ToBitmap();
        }

        var (title, year, under, dark) = poster.Value;
        var look = new GalleryLook { Width = size.Width, Height = size.Height, Dark = dark, Colour = colour, KeepShape = keepShape };
        var film = new PosterFilm { Title = title, Analysis = analysis, Range = range };
        var bitmap = style is DiscRenderer
            ? GalleryComposer.Single(film, title, year, under, look, (DiscRenderer)style)
            : GalleryComposer.Strips(new[] { new SheetRow { Load = () => film } }, style, barWidth,
                new GalleryText { Title = title, Year = year, Side = under }, look);
        layers?.AddRange(look.Layers);
        return bitmap;
    }

    private async Task Restyle()
    {
        var analysis = _analysis;
        if (analysis == null || IsDisposed || WindowState == FormWindowState.Minimized)
            return;

        // One drawing at a time: a slider that keeps moving only leaves the latest to be drawn.
        var version = ++_renderVersion;
        if (_rendering)
        {
            _renderAgain = true;
            return;
        }
        var colour = _colour?.ForPreview;
        var keepShape = _keepShape.Checked;
        var style = SelectedStyle;
        var poster = Poster();
        var credits = Credits ? _creditsForm?.Info.Copy() : null;
        try
        {
            var target = TargetSize();
            var size = PreviewSize(target);
            // Bars keep the proportion they will have in the saved picture.
            var barWidth = Math.Max(1, (int)Math.Round((double)_barWidth.Value * size.Width / target.Width));
            var range = CurrentRange(analysis, _skipCredits.Checked, _trimStart.Text, _trimEnd.Text);
            var (trim, detail) = (_canvasTrim.Checked, (double)_detail.Value / 100);
            _rendering = true;
            var note = "";
            var bitmap = await Task.Run(() =>
            {
                if (trim)
                {
                    analysis = CanvasTrim.Apply(analysis, ref range, out var cuts);
                    note = $"Left out: {CanvasTrim.Describe(cuts)}. Untick 'Trim logos and end credits' to keep it.";
                }
                return Draw(analysis, style, size, barWidth, range, poster, colour, keepShape, null, detail, credits);
            });
            if (IsDisposed || version != _renderVersion && !_renderAgain)
            {
                bitmap.Dispose();
                return;
            }
            var previous = _preview.Image;
            _preview.SizeMode = PictureBoxSizeMode.CenterImage;
            _preview.Image = bitmap;
            previous?.Dispose();
            // Hovering reads times off a plain picture only.
            _shownStyle = poster == null && credits == null ? style : null;
            _shownSize = size;
            _shownRange = range;
            _shownAnalysis = analysis;
            if (note != _trimNote)
            {
                _trimNote = note;
                if (note.Length > 0)
                    _status.Text = note;
            }
        }
        catch (Exception ex) when (ex is ArgumentException || ex is ParameterValidationException)
        {
            _status.Text = ex.Message;
        }
        finally
        {
            _rendering = false;
        }
        if (_renderAgain && !IsDisposed)
        {
            _renderAgain = false;
            await Restyle();
        }
    }

    private static RenderSettings Settings(Size size, int barWidth, FilmRange range) => new()
    {
        Width = size.Width,
        Height = size.Height,
        BarWidth = barWidth,
        Start = range.Start,
        End = range.End,
    };

    private void ShowMoment(Point mouse)
    {
        if (_analysis == null || _shownStyle == null)
            return;

        var x = mouse.X - (_preview.ClientSize.Width - _shownSize.Width) / 2;
        var y = mouse.Y - (_preview.ClientSize.Height - _shownSize.Height) / 2;
        var fraction = x >= 0 && y >= 0 && x < _shownSize.Width && y < _shownSize.Height
            ? _shownStyle.TimeAt(x + 0.5, y + 0.5, _shownSize.Width, _shownSize.Height)
            : null;
        if (fraction == null)
            return;

        var time = _shownRange.Start + fraction.Value * _shownRange.Length;
        _status.Text = FormatTime(time);
        var index = 0;
        var shown = _shownAnalysis;
        while (index + 1 < shown.Samples.Count && shown.Samples[index + 1].Time <= time)
            index++;
        if (index == _shownSample && _frame.Image != null)
            return;

        _shownSample = index;
        var sample = shown.Samples[index];
        var thumbnail = new PixelImage(_analysis.ThumbnailWidth, _analysis.ThumbnailHeight);
        Array.Copy(sample.Thumbnail, thumbnail.Pixels, thumbnail.Pixels.Length);
        var picture = thumbnail.ToBitmap();
        if (sample.BarX != 0 || sample.BarY != 0)
        {
            // Show the frame in its own shape again.
            var x0 = sample.BarX * picture.Width / MovieAnalysis.Columns;
            var y0 = sample.BarY * picture.Height / MovieAnalysis.Rows;
            var framed = new Bitmap(picture.Width, picture.Height);
            using (var graphics = Graphics.FromImage(framed))
            {
                graphics.Clear(Color.Black);
                graphics.DrawImage(picture, new Rectangle(x0, y0, picture.Width - 2 * x0, picture.Height - 2 * y0));
            }
            picture.Dispose();
            picture = framed;
        }
        var previous = _frame.Image;
        _frame.Image = picture;
        previous?.Dispose();
    }

    /// <summary>Scan a second video the same way and show both together, without any color adjustments.</summary>
    private async Task Compare()
    {
        if (_scanCancellation != null || _analysis == null)
            return;
        using var dialog = new OpenFileDialog { CheckFileExists = true, Title = "Compare with" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var paths = new[] { _analysedPath, dialog.FileName };
        var (fast, style) = (_fast.Checked, _style.SelectedIndex);
        var cancellation = new CancellationTokenSource();
        _scanCancellation = cancellation;
        _scan.Text = "Cancel";
        _compare.Enabled = false;
        _status.Text = "Scanning for the comparison, black bars removed...";
        try
        {
            var files = await Task.Run(() => paths.Select(path =>
            {
                // Bars would count as picture, and as black, in one copy and not in the other.
                var settings = new AnalysisSettings { RemoveBlackBars = true, KeyframesOnly = fast };
                return new ComparedFile
                {
                    Path = path,
                    Name = Path.GetFileName(path),
                    Analysis = new AnalysisProvider(_ffmpeg, _cache).GetAnalysis(path, settings, cancellation.Token),
                    Tags = _ffmpeg.GetMediaInfo(path, cancellation.Token).Tags,
                };
            }).ToArray());
            if (IsDisposed)
                return;
            _status.Text = "Compared.";
            new CompareForm(files[0], files[1], style, (path, white, token) => new AnalysisProvider(_ffmpeg, _cache)
                .GetAnalysis(path, new AnalysisSettings { RemoveBlackBars = true, KeyframesOnly = fast, ReferenceWhite = white }, token)).Show(this);
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Comparison cancelled.";
        }
        catch (Exception ex)
        {
            _status.Text = "Error: " + ex.Message;
        }
        finally
        {
            _scanCancellation = null;
            cancellation.Dispose();
            if (!IsDisposed)
            {
                _scan.Text = "Scan";
                _compare.Enabled = true;
            }
        }
    }

    /// <summary>What is on screen, ready to be drawn at any size.</summary>
    private PictureSource CurrentSource()
    {
        var analysis = _analysis;
        var range = CurrentRange(analysis, _skipCredits.Checked, _trimStart.Text, _trimEnd.Text);
        if (_canvasTrim.Checked)
            analysis = CanvasTrim.Apply(analysis, ref range, out _);
        return new PictureSource
        {
            Analysis = analysis,
            Range = range,
            Shape = SelectedStyle,
            Colour = _colour?.Settings.OrNull(),
            BarWidth = (int)_barWidth.Value,
            Detail = (double)_detail.Value / 100,
            KeepShape = _keepShape.Checked,
            Credits = Credits ? _creditsForm?.Info.Copy() : null,
            Poster = Gallery ? new PosterWords { Title = _title.Text, Year = _year.Text, Under = _under.Text, Dark = _dark.Checked } : null,
        };
    }

    private async Task PrintPicture()
    {
        if (_analysis == null || _scanCancellation != null)
            return;
        try
        {
            var source = CurrentSource();
            using var dialog = new PrintForm(_printSpec, Gallery || Credits, source.Analysis, source.Range, source.BarWidth);
            var answer = dialog.ShowDialog(this);
            if (answer == DialogResult.Retry && dialog.FinerScan is { } samples)
            {
                _samples = samples;
                await ScanOrCancel();
                return;
            }
            if (answer != DialogResult.OK)
                return;
            _printSpec = dialog.Spec;
            var format = _printSpec.Format;
            using var save = new SaveFileDialog
            {
                DefaultExt = "." + format,
                Filter = $"{format.ToUpperInvariant()}|*.{format}",
                FileName = Path.GetFileNameWithoutExtension(_analysedPath) + SelectedStyle.FileNameSuffix + "_print." + format,
                OverwritePrompt = true,
            };
            if (save.ShowDialog(this) != DialogResult.OK)
                return;
            var (spec, path) = (_printSpec, save.FileName);
            await Export("Drawing the print...", () => { spec.Export(source, path); return $"Saved '{path}'."; });
        }
        catch (ParameterValidationException ex)
        {
            _status.Text = ex.Message;
        }
    }

    private string ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private async Task ExportWallpapers()
    {
        if (_analysis == null)
            return;
        using var dialog = new WallpaperForm(_wallpaperSpec, "Save...");
        if (dialog.ShowDialog(this) != DialogResult.OK || ChooseFolder() is not { } folder)
            return;
        var spec = _wallpaperSpec = dialog.Spec;
        var source = CurrentSource();
        var name = Path.GetFileNameWithoutExtension(_analysedPath) + SelectedStyle.FileNameSuffix;
        await Export("Drawing wallpapers...", () => $"Saved {spec.Export(source, folder, name).Count} images in '{folder}'.");
    }

    private async Task ExportTv()
    {
        if (_analysis == null)
            return;
        using var dialog = new TvForm(_tvSpec, "Save...");
        if (dialog.ShowDialog(this) != DialogResult.OK || ChooseFolder() is not { } folder)
            return;
        var spec = _tvSpec = dialog.Spec;
        var source = CurrentSource();
        var name = Path.GetFileNameWithoutExtension(_analysedPath) + SelectedStyle.FileNameSuffix;
        var ffmpeg = _ffmpeg.FfmpegExecutablePath;
        await Export("Writing the still and the loop for the TV...", () =>
        {
            spec.ExportStill(source, folder, name);
            spec.ExportLoop(ffmpeg, 1, (i, width, height) => source.Render(width, height, spec.Black), Path.Combine(folder, name + "_loop.mp4"));
            return $"Saved the still and the loop in '{folder}'. {TvSpec.HowToPlay}";
        });
    }

    private async Task Animate()
    {
        if (_analysis == null || _scanCancellation != null)
            return;
        try
        {
            var analysis = _analysis;
            var range = CurrentRange(analysis, _skipCredits.Checked, _trimStart.Text, _trimEnd.Text);
            var source = new PictureSource
            {
                Analysis = analysis, Range = range, Shape = SelectedStyle, Colour = _colour?.Settings.OrNull(),
                BarWidth = (int)_barWidth.Value, Detail = (double)_detail.Value / 100, KeepShape = _keepShape.Checked,
            };
            var trim = _canvasTrim.Checked;
            using var dialog = new AnimateForm(_motionSpec, seconds => MotionSpec.Suggest(analysis, range, seconds));
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            var spec = _motionSpec = dialog.Spec;
            using var save = new SaveFileDialog
            {
                DefaultExt = ".mp4", Filter = "MP4|*.mp4", OverwritePrompt = true,
                FileName = Path.GetFileNameWithoutExtension(_analysedPath) + SelectedStyle.FileNameSuffix + "_" + spec.Kind + ".mp4",
            };
            if (save.ShowDialog(this) != DialogResult.OK)
                return;
            var path = save.FileName;
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(_analysedPath), StringComparison.OrdinalIgnoreCase))
                throw new ParameterValidationException("The output cannot be the input video.");
            var keyFrames = new KeyFrames(_ffmpeg, _cache, _analysedPath, _scannedSettings, analysis, spec.KeyFrameSide);
            var ffmpeg = _ffmpeg.FfmpegExecutablePath;
            await Export("Reading the frames and writing the video; this takes a few minutes...", () =>
            {
                using var animation = spec.Prepare(source, trim, keyFrames);
                MotionSpec.Write(ffmpeg, animation, path);
                return $"Saved '{path}'. Put it in the screensaver's folder to have it play there.";
            });
            // Moments picked for this film are not those of the next one.
            _motionSpec.Moments = null;
        }
        catch (ParameterValidationException ex)
        {
            _status.Text = ex.Message;
        }
    }

    private async Task Export(string doing, Func<string> work)
    {
        _print.Enabled = _wallpaper.Enabled = _tv.Enabled = _animate.Enabled = _save.Enabled = false;
        _status.Text = doing;
        try
        {
            var done = await Task.Run(work);
            _status.Text = done;
        }
        catch (Exception ex)
        {
            _status.Text = "Unable to save: " + ex.Message;
        }
        finally
        {
            _print.Enabled = _wallpaper.Enabled = _tv.Enabled = _animate.Enabled = _save.Enabled = true;
        }
    }

    private async Task SavePicture()
    {
        var analysis = _analysis;
        using var dialog = new SaveFileDialog
        {
            DefaultExt = ".png",
            Filter = "Png|*.png|Tiff (16 bit)|*.tif|Jpeg|*.jpg|Bitmap|*.bmp",
            FileName = Path.GetFileName(StyleOutputPath.Get(null, _analysedPath, SelectedStyle.FileNameSuffix)),
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var path = dialog.FileName;
        _save.Enabled = false;
        try
        {
            if (File.Exists(_analysedPath) && string.Equals(Path.GetFullPath(path), Path.GetFullPath(_analysedPath), StringComparison.OrdinalIgnoreCase))
                throw new ParameterValidationException("The output cannot be the input video.");

            var style = SelectedStyle;
            var target = TargetSize();
            var range = CurrentRange(analysis, _skipCredits.Checked, _trimStart.Text, _trimEnd.Text);
            var (barWidth, poster) = ((int)_barWidth.Value, Poster());
            var credits = Credits ? _creditsForm?.Info.Copy() : null;
            var colour = _colour?.Settings.OrNull();
            var keepShape = _keepShape.Checked;
            var (trim, detail) = (_canvasTrim.Checked, (double)_detail.Value / 100);
            var dpi = target.Dpi ?? (_wrap.Value > 0 ? OutputSize.DefaultPrintDpi : null);
            var wrap = WrapMargin.Pixels((double)_wrap.Value, dpi);
            _status.Text = "Saving...";
            await Task.Run(() =>
            {
                var layers = new List<(Rectangle Area, PixelImage Picture)>();
                if (trim)
                    analysis = CanvasTrim.Apply(analysis, ref range, out _);
                using var bitmap = Draw(analysis, style, new Size(target.Width, target.Height), barWidth, range, poster, colour, keepShape, layers, detail, credits);
                ImageWriter.Save(bitmap, path, colour, dpi, layers, wrap);
            });
            _status.Text = $"Saved '{path}'.";
        }
        catch (Exception ex)
        {
            _status.Text = "Unable to save the image: " + ex.Message;
        }
        finally
        {
            _save.Enabled = true;
        }
    }

    private static string FormatTime(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss");

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _scanCancellation?.Cancel();
        _resizeTimer.Dispose();
        _creditsForm?.Dispose();
        _preview.Image?.Dispose();
        _frame.Image?.Dispose();
        base.OnFormClosed(e);
    }
}
