using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using NineSolsMusicReplacer;
using CancellationTokenSource = System.Threading.CancellationTokenSource;

namespace PackTool;

/// <summary>
/// Music pack editor for MusicChanger. Scans a plugins folder for pack.json files,
/// lets the user edit entries (event, audio file, gainDb, loop mode, segment and loop points)
/// and previews playback with the plugin's own engine.
/// </summary>
internal sealed class MainForm : Form
{
    private const float MinGainDb = -30f;
    private const float MaxGainDb = 12f;
    private const float MaxSeconds = 86400f;
    private static string AudioFilter => Loc.S.AudioFilter;

    private static readonly Color InvalidColor = Color.FromArgb(255, 214, 214);
    private static readonly Color OkColor = Color.FromArgb(20, 120, 40);
    private static readonly Color WarnColor = Color.FromArgb(190, 90, 0);
    private static readonly Color ErrorColor = Color.FromArgb(190, 30, 30);

    private readonly PreviewPlayer _player = new PreviewPlayer();
    private readonly Timer _uiTimer = new Timer { Interval = 40 };
    private readonly Timer _editTimer = new Timer { Interval = 350 };
    private readonly string _startupPath;

    // --- document state ---
    private PackDocument _doc;
    private int _index = -1;
    private bool _dirty;
    private bool _loading; // controls are being populated from the model
    private string _currentPackPath;

    // --- folder / pack list ---
    private string _rootFolder;
    private List<string> _packFiles = new List<string>();
    private bool _loadingPacks;
    private Dictionary<string, string> _rootAudioIndex;

    // --- audio / playback state ---
    private string _audioPath;
    private double _audioDuration;
    private double _resumePos;
    private double _displayPos;
    private bool _paused;
    private CancellationTokenSource _waveCts;
    private string _wavePath;

    // --- controls ---
    private Panel _topBar;
    private TableLayoutPanel _topBarLeft;
    private FlowLayoutPanel _topBarRight;
    private Button _openFolderButton;
    private Label _packLabel;
    private ComboBox _packCombo;
    private Button _saveButton;
    private Label _languageLabel;
    private ComboBox _languageCombo;
    private bool _loadingLanguage;

    private TableLayoutPanel _leftPanel;
    private Label _entriesLabel;
    private ComboBox _entryCombo;
    private Button _addButton;
    private Button _removeButton;
    private TextBox _summaryBox;

    private TableLayoutPanel _grid;
    private Label _eventRowLabel;
    private Label _titleRowLabel;
    private Label _audioRowLabel;
    private Label _gainRowLabel;
    private Label _gainHint;
    private Label _loopRowLabel;
    private Label _startRowLabel;
    private Label _endRowLabel;
    private Label _loopStartRowLabel;
    private Label _loopEndRowLabel;
    private Label _startHint;
    private Label _loopStartHint;
    private Label _loopEndHint;
    private Label _eventLabel;
    private TextBox _titleBox;
    private TextBox _audioBox;
    private Button _pickAudioButton;
    private Label _audioInfoLabel;
    private TrackBar _gainSlider;
    private GainSliderPanel _gainHost;
    private TextBox _gainBox;
    private ComboBox _loopCombo;
    private TextBox _startBox;
    private TextBox _endBox;
    private TextBox _loopStartBox;
    private TextBox _loopEndBox;
    private Button _startInsertButton;
    private Button _endInsertButton;
    private Button _loopStartInsertButton;
    private Button _loopEndInsertButton;
    private Label _endHint;
    private Label _validationLabel;

    private FlowLayoutPanel _transportPanel;
    private Button _playButton;
    private Button _stopButton;
    private Button _loopTestButton;
    private NumericUpDown _loopTestSecondsBox;
    private SeekBar _seekBar;
    private Label _posLabel;
    private Label _zoomLabel;
    private Button _zoomOutButton;
    private Button _zoomInButton;
    private Button _zoomFitButton;
    private Label _zoomValueLabel;

    private StatusStrip _statusStrip;
    private ToolStripStatusLabel _statusLabel;

    private readonly ToolTip _toolTip = new ToolTip();

    // --- language ---
    private UiLanguage _language;

    // Audio info label state (kept so the label can be rebuilt when the language changes).
    private string _audioInfoBase;
    private bool _audioInfoOutside;
    private string _audioInfoError;

    public MainForm(string startupPath = null)
    {
        _startupPath = startupPath;
        _language = Loc.DetectFromSystem();
        LoadSettings();
        Loc.SetLanguage(_language);

        Text = "PackTool";
        Font = ChooseUiFont();
        MinimumSize = new Size(920, 660);
        Size = new Size(_initialWidth, _initialHeight);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        BuildUi();
        WireEvents();

        _loading = true;
        ClearEntryControls();
        _loading = false;
        UpdateTitle();
        UpdateSummary();
        ApplyLanguage();
    }

    private PackEntry CurrentEntry => _doc != null && _index >= 0 && _index < _doc.Tracks.Count ? _doc.Tracks[_index] : null;

    private bool IsRegionLoop => CurrentEntry != null && CurrentEntry.Loop == "region";

    // ================================================================ UI construction

    private void BuildUi()
    {
        var s = Loc.S;

        // ---- top bar ----
        _topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 42,
            Padding = new Padding(6, 6, 8, 4),
        };
        _topBarLeft = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        _topBarLeft.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _topBarLeft.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _topBarLeft.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _topBarLeft.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _openFolderButton = new Button { Text = s.OpenFolder, AutoSize = true, Height = 28, Anchor = AnchorStyles.Left, Margin = new Padding(2, 0, 8, 0) };
        _packLabel = new Label { Text = s.PackLabel, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(4, 0, 2, 0) };
        _packCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(2, 3, 8, 0) };
        _topBarLeft.Controls.Add(_openFolderButton, 0, 0);
        _topBarLeft.Controls.Add(_packLabel, 1, 0);
        _topBarLeft.Controls.Add(_packCombo, 2, 0);

        _topBarRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
        };
        _languageLabel = new Label { Text = s.LanguageLabel, AutoSize = true, Margin = new Padding(4, 6, 2, 0) };
        _languageCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, Margin = new Padding(2, 3, 2, 0) };
        _languageCombo.Items.AddRange(new object[]
        {
            new LanguageItem(UiLanguage.Ru, "Русский"),
            new LanguageItem(UiLanguage.En, "English"),
            new LanguageItem(UiLanguage.ZhTw, "繁體中文"),
        });
        _languageCombo.SelectedIndex = 1;
        foreach (LanguageItem li in _languageCombo.Items)
            if (li.Language == _language) _languageCombo.SelectedItem = li;
        _toolTip.SetToolTip(_languageCombo, "Язык / Language / 語言");
        _topBarRight.Controls.AddRange(new Control[] { _languageLabel, _languageCombo });

        _topBar.Controls.Add(_topBarLeft);
        _topBar.Controls.Add(_topBarRight);

        // ---- left panel: entries ----
        _leftPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Left,
            Width = 280,
            Padding = new Padding(8, 8, 6, 8),
            ColumnCount = 1,
            RowCount = 4,
        };
        _leftPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _leftPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _leftPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _leftPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _leftPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _entriesLabel = new Label { Text = s.EntriesLabel, AutoSize = true, Margin = new Padding(2, 2, 2, 4) };
        _entryCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 0, 6) };
        var entryButtons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = 28,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 6),
            Padding = new Padding(0),
        };
        entryButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        entryButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        entryButtons.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _addButton = new Button { Text = s.Add, AutoSize = false, Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 0, 3, 0) };
        _removeButton = new Button { Text = s.Remove, AutoSize = false, Dock = DockStyle.Fill, Height = 28, Margin = new Padding(3, 0, 0, 0) };
        entryButtons.Controls.Add(_addButton, 0, 0);
        entryButtons.Controls.Add(_removeButton, 1, 0);

        _summaryBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = SystemColors.Window,
            TabStop = false,
        };

        _leftPanel.Controls.Add(_entriesLabel, 0, 0);
        _leftPanel.Controls.Add(_entryCombo, 0, 1);
        _leftPanel.Controls.Add(entryButtons, 0, 2);
        _leftPanel.Controls.Add(_summaryBox, 0, 3);

        // ---- right panel: editor ----
        _grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 6, 10, 4),
            ColumnCount = 3,
            RowCount = 0,
            AutoScroll = true,
        };
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _eventLabel = new Label { Text = "—", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Anchor = AnchorStyles.Left, Margin = new Padding(3, 4, 3, 4) };
        _titleBox = MakeTextBox();
        _audioBox = MakeTextBox();
        _audioBox.ReadOnly = true;
        _audioBox.BackColor = SystemColors.Control;
        _pickAudioButton = new Button { Text = s.Choose, AutoSize = true, Height = 26, Margin = new Padding(6, 2, 3, 2) };
        var audioPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        audioPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        audioPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        audioPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        audioPanel.Controls.Add(_audioBox, 0, 0);
        audioPanel.Controls.Add(_pickAudioButton, 1, 0);
        _audioInfoLabel = new Label { Text = "", AutoSize = true, ForeColor = Color.DimGray, Anchor = AnchorStyles.Left, Margin = new Padding(3, 0, 3, 4) };

        _gainSlider = new TrackBar
        {
            Minimum = (int)Math.Round(MinGainDb * 10f),
            Maximum = (int)Math.Round(MaxGainDb * 10f),
            SmallChange = 1,
            LargeChange = 10,
            TickFrequency = 50,
            TickStyle = TickStyle.None,
            AutoSize = false,
            Height = 26,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 2, 3, 2),
        };
        // 0 dB sits at (0 - Min) / (Max - Min) of the slider travel.
        _gainHost = new GainSliderPanel(_gainSlider, (0.0 - MinGainDb) / (MaxGainDb - MinGainDb), WarnColor)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 2, 3, 2),
        };
        _gainBox = new TextBox { Dock = DockStyle.Fill, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 3, 3, 3) };
        var gainPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        gainPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        gainPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72f));
        gainPanel.Controls.Add(_gainHost, 0, 0);
        gainPanel.Controls.Add(_gainBox, 1, 0);

        _loopCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(3, 3, 3, 3) };
        FillLoopCombo("whole");

        _startBox = MakeSecondsBox();
        _endBox = MakeSecondsBox();
        _loopStartBox = MakeSecondsBox();
        _loopEndBox = MakeSecondsBox();
        _startInsertButton = MakeInsertButton();
        _endInsertButton = MakeInsertButton();
        _loopStartInsertButton = MakeInsertButton();
        _loopEndInsertButton = MakeInsertButton();
        _endHint = MakeHint(s.HintSegmentEnd);

        _validationLabel = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(3, 4, 3, 2),
            Text = "",
        };

        _transportPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 0) };
        _playButton = new Button { Text = s.Play, Width = 150, Height = 28, Margin = new Padding(0, 1, 8, 1) };
        _stopButton = new Button { Text = s.Stop, Width = 100, Height = 28, Margin = new Padding(0, 1, 8, 1) };
        _loopTestButton = new Button { Text = s.LoopTest, AutoSize = true, Height = 28, Margin = new Padding(0, 1, 2, 1) };
        _loopTestSecondsBox = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 5,
            Value = 3,
            Width = 44,
            TextAlign = HorizontalAlignment.Center,
            Margin = new Padding(0, 4, 8, 1),
            TabStop = true,
        };
        _toolTip.SetToolTip(_playButton, s.TooltipPlay);
        _transportPanel.Controls.AddRange(new Control[] { _playButton, _stopButton, _loopTestButton, _loopTestSecondsBox });

        _seekBar = new SeekBar { Dock = DockStyle.Fill, Margin = new Padding(3, 4, 3, 4) };
        _posLabel = new Label
        {
            AutoSize = true,
            Font = new Font("Consolas", 11.5f, FontStyle.Bold),
            Text = s.PosInitial,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 2, 3, 2),
        };
        _saveButton = new Button
        {
            Text = s.Save,
            AutoSize = true,
            MinimumSize = new Size(110, 28),
            Height = 28,
            Margin = new Padding(8, 2, 3, 2),
            Anchor = AnchorStyles.Right,
            Enabled = false,
        };
        _toolTip.SetToolTip(_saveButton, s.SaveTooltip);

        _zoomLabel = new Label { Text = s.ZoomLabel, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(8, 9, 2, 0) };
        _zoomOutButton = new Button { Text = "−", AutoSize = false, Width = 28, Height = 28, Margin = new Padding(2, 4, 2, 4), Padding = new Padding(0), TabStop = false };
        _zoomInButton = new Button { Text = "+", AutoSize = false, Width = 28, Height = 28, Margin = new Padding(2, 4, 2, 4), Padding = new Padding(0), TabStop = false };
        _zoomValueLabel = new Label { Text = Loc.Fmt(s.ZoomValue, "1.0"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(2, 9, 2, 0) };
        _zoomFitButton = new Button { Text = s.ZoomFit, AutoSize = true, Height = 28, Margin = new Padding(8, 4, 0, 4), TabStop = false };
        _toolTip.SetToolTip(_zoomOutButton, s.TooltipSeekBar);
        _toolTip.SetToolTip(_zoomInButton, s.TooltipSeekBar);
        _toolTip.SetToolTip(_zoomFitButton, s.TooltipSeekBar);
        _toolTip.SetToolTip(_seekBar, s.TooltipSeekBar);

        _eventRowLabel = MakeLabel(s.EventLabel);
        _titleRowLabel = MakeLabel(s.TitleLabel);
        _audioRowLabel = MakeLabel(s.AudioFileLabel);
        _gainRowLabel = MakeLabel(s.GainLabel);
        _gainHint = MakeHint($"{MinGainDb:0} … +{MaxGainDb:0}");
        _loopRowLabel = MakeLabel(s.LoopLabel);
        _startRowLabel = MakeLabel(s.StartLabel);
        _endRowLabel = MakeLabel(s.EndLabel);
        _loopStartRowLabel = MakeLabel(s.LoopStartLabel);
        _loopEndRowLabel = MakeLabel(s.LoopEndLabel);
        _startHint = MakeHint(s.HintZeroStart);
        _loopStartHint = MakeHint(s.HintRegionSeconds);
        _loopEndHint = MakeHint(s.HintRegionSeconds);

        AddGridRow(_eventRowLabel, _eventLabel, null, true);
        AddGridRow(_titleRowLabel, _titleBox, null, true);
        AddGridRow(_audioRowLabel, audioPanel, null, true);
        AddGridRow(null, _audioInfoLabel, null, true);
        AddGridRow(_gainRowLabel, gainPanel, _gainHint);
        AddGridRow(_loopRowLabel, _loopCombo, null, true);
        AddGridRow(_startRowLabel, MakeSecondsField(_startBox, _startInsertButton), _startHint);
        AddGridRow(_endRowLabel, MakeSecondsField(_endBox, _endInsertButton), _endHint);
        AddGridRow(_loopStartRowLabel, MakeSecondsField(_loopStartBox, _loopStartInsertButton), _loopStartHint);
        AddGridRow(_loopEndRowLabel, MakeSecondsField(_loopEndBox, _loopEndInsertButton), _loopEndHint);
        AddGridSpanRow(_validationLabel);
        AddGridSpanRow(_transportPanel);
        AddGridFillRow(_seekBar, 86);
        AddPositionRow(36);

        _toolTip.SetToolTip(_startBox, s.TooltipStart);
        _toolTip.SetToolTip(_endBox, s.TooltipEnd);
        _toolTip.SetToolTip(_loopStartBox, s.TooltipLoopStart);
        _toolTip.SetToolTip(_loopEndBox, s.TooltipLoopEnd);
        _toolTip.SetToolTip(_startInsertButton, s.TooltipInsertPosition);
        _toolTip.SetToolTip(_endInsertButton, s.TooltipInsertPosition);
        _toolTip.SetToolTip(_loopStartInsertButton, s.TooltipInsertPosition);
        _toolTip.SetToolTip(_loopEndInsertButton, s.TooltipInsertPosition);

        // ---- status bar ----
        _statusStrip = new StatusStrip { SizingGrip = true };
        _statusLabel = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft, Text = s.InitialStatus };
        _statusStrip.Items.Add(_statusLabel);

        // Docking order: fill first, then edges (last added = docked first).
        Controls.Add(_grid);
        Controls.Add(_leftPanel);
        Controls.Add(_topBar);
        Controls.Add(_statusStrip);
    }

    /// <summary>Bottom row: position readout on the left, zoom controls right-aligned in the middle, Save on the far right.</summary>
    private void AddPositionRow(int height)
    {
        _grid.RowCount++;
        _grid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        int r = _grid.RowCount - 1;

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var zoomPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        // RightToLeft flow: first added sits closest to the Save button.
        zoomPanel.Controls.Add(_zoomFitButton);
        zoomPanel.Controls.Add(_zoomInButton);
        zoomPanel.Controls.Add(_zoomValueLabel);
        zoomPanel.Controls.Add(_zoomOutButton);
        zoomPanel.Controls.Add(_zoomLabel);

        bottom.Controls.Add(_posLabel, 0, 0);
        bottom.Controls.Add(zoomPanel, 1, 0);
        bottom.Controls.Add(_saveButton, 2, 0);

        _grid.Controls.Add(bottom, 0, r);
        _grid.SetColumnSpan(bottom, 3);
    }

    /// <summary>Row that takes all remaining height (but never less than minHeight, so the grid scrolls on small windows).</summary>
    private void AddGridFillRow(Control control, int minHeight)
    {
        control.MinimumSize = new Size(0, minHeight);
        _grid.RowCount++;
        _grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        int r = _grid.RowCount - 1;
        _grid.Controls.Add(control, 0, r);
        _grid.SetColumnSpan(control, 3);
    }

    private static Label MakeLabel(string text) => new Label
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3, 4, 10, 4),
    };

    private static Label MakeHint(string text) => new Label
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        ForeColor = Color.DimGray,
        Margin = new Padding(8, 4, 3, 4),
    };

    private static TextBox MakeTextBox() => new TextBox
    {
        Dock = DockStyle.Fill,
        Margin = new Padding(3, 3, 3, 3),
    };

    private static TextBox MakeSecondsBox() => new TextBox
    {
        Dock = DockStyle.Fill,
        Margin = new Padding(3, 3, 3, 3),
        TextAlign = HorizontalAlignment.Right,
    };

    private static Button MakeInsertButton() => new Button
    {
        Text = "↓",
        AutoSize = false,
        Size = new Size(30, 23),
        Margin = new Padding(2, 3, 3, 3),
        Padding = new Padding(0),
        TabStop = false,
        Anchor = AnchorStyles.Right,
    };

    /// <summary>Seconds text box with a small "insert current position" button on its right.</summary>
    private static TableLayoutPanel MakeSecondsField(TextBox box, Button insertButton)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(box, 0, 0);
        panel.Controls.Add(insertButton, 1, 0);
        return panel;
    }

    /// <summary>Makes a drop-down list wide enough to show every item in full (plus a scrollbar if needed).</summary>
    private static int MeasureDropDownWidth(ComboBox combo)
    {
        int width = combo.Width;
        foreach (object item in combo.Items)
        {
            string text = item?.ToString() ?? "";
            Size sz = TextRenderer.MeasureText(text, combo.Font);
            width = Math.Max(width, sz.Width + SystemInformation.VerticalScrollBarWidth + 16);
        }
        return width;
    }

    private void ApplyDropDownWidths()
    {
        _packCombo.DropDownWidth = MeasureDropDownWidth(_packCombo);
        _entryCombo.DropDownWidth = MeasureDropDownWidth(_entryCombo);
    }

    private void AddGridRow(Control label, Control control, Control aux = null, bool controlSpans = false)
    {
        _grid.RowCount++;
        _grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        int r = _grid.RowCount - 1;
        if (label != null) _grid.Controls.Add(label, 0, r);
        if (control != null)
        {
            _grid.Controls.Add(control, 1, r);
            if (controlSpans) _grid.SetColumnSpan(control, 2);
        }
        if (aux != null) _grid.Controls.Add(aux, 2, r);
    }

    private void AddGridSpanRow(Control control, int height = 0)
    {
        _grid.RowCount++;
        _grid.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.AutoSize));
        int r = _grid.RowCount - 1;
        _grid.Controls.Add(control, 0, r);
        _grid.SetColumnSpan(control, 3);
    }

    private void WireEvents()
    {
        _openFolderButton.Click += OpenFolderButton_Click;
        _packCombo.SelectedIndexChanged += PackCombo_SelectedIndexChanged;
        _saveButton.Click += (s, e) => TrySave();
        _languageCombo.SelectedIndexChanged += LanguageCombo_SelectedIndexChanged;

        _entryCombo.SelectedIndexChanged += EntryCombo_SelectedIndexChanged;
        _addButton.Click += AddEntryButton_Click;
        _removeButton.Click += RemoveEntryButton_Click;

        _titleBox.TextChanged += TitleBox_TextChanged;
        _pickAudioButton.Click += PickAudioButton_Click;

        _gainSlider.ValueChanged += GainSlider_ValueChanged;
        _gainBox.TextChanged += GainBox_TextChanged;
        _gainBox.Leave += GainBox_Leave;

        _loopCombo.SelectedIndexChanged += LoopCombo_SelectedIndexChanged;

        foreach (var box in new[] { _startBox, _endBox, _loopStartBox, _loopEndBox })
        {
            box.TextChanged += NumericBox_TextChanged;
            box.Leave += NumericBox_Leave;
            box.KeyDown += NumericBox_KeyDown;
        }
        _startInsertButton.Click += InsertPositionButton_Click;
        _endInsertButton.Click += InsertPositionButton_Click;
        _loopStartInsertButton.Click += InsertPositionButton_Click;
        _loopEndInsertButton.Click += InsertPositionButton_Click;

        _playButton.Click += PlayButton_Click;
        _stopButton.Click += (s, e) => { StopPlayback(true); SetStatus(Loc.S.StatusStopped, false); };
        _loopTestButton.Click += LoopTestButton_Click;
        _loopTestSecondsBox.ValueChanged += (s, e) => UpdateLoopTestUi();
        _seekBar.SeekRequested += SeekBar_SeekRequested;
        _seekBar.ZoomChanged += () => UpdateZoomUi();
        _zoomInButton.Click += (s, e) => _seekBar.ZoomBy(1.5);
        _zoomOutButton.Click += (s, e) => _seekBar.ZoomBy(1.0 / 1.5);
        _zoomFitButton.Click += (s, e) => _seekBar.FitAll();

        _uiTimer.Tick += UiTimer_Tick;
        _editTimer.Tick += (s, e) => { _editTimer.Stop(); ApplyNumericEdits(); };
        UpdateZoomUi();
        UpdateLoopTestUi();
    }

    // ================================================================ language

    private Font ChooseUiFont()
    {
        string family = "Segoe UI";
        if (Loc.Current == UiLanguage.ZhTw)
        {
            foreach (var cand in new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "Microsoft YaHei UI", "Microsoft YaHei" })
            {
                try
                {
                    if (FontFamily.Families.Any(f => string.Equals(f.Name, cand, StringComparison.OrdinalIgnoreCase)))
                    {
                        family = cand;
                        break;
                    }
                }
                catch { }
            }
        }
        try { return new Font(family, 9f); }
        catch { return new Font("Segoe UI", 9f); }
    }

    private void LanguageCombo_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (_loadingLanguage) return;
        if (!(_languageCombo.SelectedItem is LanguageItem li)) return;
        if (li.Language == _language && Loc.Current == li.Language) return;
        _language = li.Language;
        Loc.SetLanguage(_language);
        ApplyLanguage();
        SaveSettings();
    }

    /// <summary>Refreshes every localized text without touching the document or playback state.</summary>
    private void ApplyLanguage()
    {
        var s = Loc.S;
        SuspendLayout();
        try
        {
            _loadingLanguage = true;
            foreach (LanguageItem li in _languageCombo.Items)
                if (li.Language == _language) _languageCombo.SelectedItem = li;
            _loadingLanguage = false;

            Font = ChooseUiFont();
            _eventLabel.Font = new Font(Font, FontStyle.Bold);

            // top bar
            _openFolderButton.Text = s.OpenFolder;
            _packLabel.Text = s.PackLabel;
            _saveButton.Text = s.Save;
            _toolTip.SetToolTip(_saveButton, s.SaveTooltip);
            _languageLabel.Text = s.LanguageLabel;

            // left panel
            _entriesLabel.Text = s.EntriesLabel;
            _addButton.Text = s.Add;
            _removeButton.Text = s.Remove;

            // editor rows
            _titleRowLabel.Text = s.TitleLabel;
            _audioRowLabel.Text = s.AudioFileLabel;
            _pickAudioButton.Text = s.Choose;
            _gainRowLabel.Text = s.GainLabel;
            _loopRowLabel.Text = s.LoopLabel;
            _startRowLabel.Text = s.StartLabel;
            _endRowLabel.Text = s.EndLabel;
            _loopStartRowLabel.Text = s.LoopStartLabel;
            _loopEndRowLabel.Text = s.LoopEndLabel;
            _startHint.Text = s.HintZeroStart;
            _loopStartHint.Text = s.HintRegionSeconds;
            _loopEndHint.Text = s.HintRegionSeconds;
            _eventRowLabel.Text = s.EventLabel;

            _toolTip.SetToolTip(_startBox, s.TooltipStart);
            _toolTip.SetToolTip(_endBox, s.TooltipEnd);
            _toolTip.SetToolTip(_loopStartBox, s.TooltipLoopStart);
            _toolTip.SetToolTip(_loopEndBox, s.TooltipLoopEnd);
            _toolTip.SetToolTip(_startInsertButton, s.TooltipInsertPosition);
            _toolTip.SetToolTip(_endInsertButton, s.TooltipInsertPosition);
            _toolTip.SetToolTip(_loopStartInsertButton, s.TooltipInsertPosition);
            _toolTip.SetToolTip(_loopEndInsertButton, s.TooltipInsertPosition);
            _toolTip.SetToolTip(_playButton, s.TooltipPlay);
            _toolTip.SetToolTip(_seekBar, s.TooltipSeekBar);
            _toolTip.SetToolTip(_zoomOutButton, s.TooltipSeekBar);
            _toolTip.SetToolTip(_zoomInButton, s.TooltipSeekBar);
            _toolTip.SetToolTip(_zoomFitButton, s.TooltipSeekBar);
            UpdateLoopTestUi();

            string loopValue = CurrentEntry?.Loop ?? "whole";
            FillLoopCombo(loopValue);
            ApplyDropDownWidths();
            _posLabel.Text = FormatPosition(_displayPos);

            UpdateEndEnabled();
            UpdateAudioInfoLabel();
            RefreshValidation();
            UpdateTransportButtons();
            UpdateSummary();

            if (!_player.Active)
                SetStatus(_doc == null ? s.InitialStatus : "", false);
        }
        finally
        {
            ResumeLayout(true);
        }
    }

    private void FillLoopCombo(string selectedValue)
    {
        var s = Loc.S;
        bool prev = _loading;
        _loading = true;
        _loopCombo.Items.Clear();
        _loopCombo.Items.AddRange(new object[]
        {
            new LoopItem("whole", s.LoopWhole),
            new LoopItem("region", s.LoopRegion),
            new LoopItem("once", s.LoopOnce),
        });
        SelectLoop(selectedValue);
        _loading = prev;
    }

    // ================================================================ formatting helpers

    private static string Inv(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    private static string FormatSeconds3(double v) => Math.Max(0, v).ToString("0.000", CultureInfo.InvariantCulture);

    private static string FormatGain(double db) => db.ToString("0.0#", CultureInfo.InvariantCulture);

    private static double Clamp(double v, double min, double max) => v < min ? min : (v > max ? max : v);

    private double ClampToDuration(double seconds)
    {
        if (_audioDuration <= 0) return Math.Max(0, seconds);
        return Clamp(seconds, 0, _audioDuration);
    }

    private string FormatPosition(double pos) => $"{Inv(pos)} s / {Inv(_audioDuration)} s";

    private void SetStatus(string text, bool error)
    {
        if (IsDisposed) return;
        _statusLabel.Text = text ?? "";
        _statusLabel.ForeColor = error ? ErrorColor : SystemColors.ControlText;
    }

    private void UpdateTitle()
    {
        string name = _doc != null ? _doc.DisplayName : "PackTool";
        Text = _doc != null
            ? $"{name}{(_dirty ? " *" : "")} - MusicChanger PackTool"
            : "MusicChanger PackTool";
    }

    private void MarkDirty()
    {
        if (_dirty) return;
        _dirty = true;
        UpdateTitle();
    }

    private void UpdateSummary()
    {
        var s = Loc.S;
        var sb = new StringBuilder();
        if (_doc == null)
        {
            sb.AppendLine(s.SummaryNoPackLine);
            sb.AppendLine();
            sb.AppendLine(s.SummaryNoPackHint);
        }
        else
        {
            sb.AppendLine(Loc.Fmt(s.SummaryPack, _doc.DisplayName));
            sb.AppendLine(Loc.Fmt(s.SummaryVersion, _doc.Version, _doc.Id));
            sb.AppendLine(Loc.Fmt(s.SummaryEntries, _doc.Tracks.Count));
            sb.AppendLine(Loc.Fmt(s.SummaryFile, _doc.FilePath));
            sb.AppendLine();
            sb.AppendLine(s.SummaryHintsTitle);
            sb.AppendLine(s.SummaryHint1);
            sb.AppendLine(s.SummaryHint2);
            sb.AppendLine(s.SummaryHint3);
            sb.AppendLine(s.SummaryHint4);
            sb.AppendLine(s.SummaryHint5);
            sb.AppendLine(s.SummaryHint6);
            sb.AppendLine(s.SummaryHint7);
            sb.AppendLine(s.SummaryHint8);
        }
        _summaryBox.Text = sb.ToString();
        _summaryBox.SelectionLength = 0;
    }

    // ================================================================ settings

    private static string SettingsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NineSolsPackTool");
    private static string SettingsFile => Path.Combine(SettingsDir, "settings.json");

    private string _lastPackPath;
    private int _initialWidth = 1000;
    private int _initialHeight = 720;

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsFile)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(SettingsFile, Encoding.UTF8));
            var r = doc.RootElement;
            if (r.TryGetProperty("rootFolder", out var rf) && rf.ValueKind == JsonValueKind.String) _rootFolder = rf.GetString();
            if (r.TryGetProperty("lastPack", out var lp) && lp.ValueKind == JsonValueKind.String) _lastPackPath = lp.GetString();
            if (r.TryGetProperty("language", out var lang) && lang.ValueKind == JsonValueKind.String &&
                Loc.TryParseCode(lang.GetString(), out UiLanguage parsed))
            {
                _language = parsed;
            }
            if (r.TryGetProperty("width", out var w) && w.TryGetInt32(out int ww) && ww >= 920) _initialWidth = ww;
            if (r.TryGetProperty("height", out var h) && h.TryGetInt32(out int hh) && hh >= 660) _initialHeight = hh;
        }
        catch { }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            var sz = WindowState == FormWindowState.Normal ? Size : RestoreBounds.Size;
            string json = "{\n" +
                "  \"rootFolder\": " + JsonSerializer.Serialize(_rootFolder ?? "") + ",\n" +
                "  \"lastPack\": " + JsonSerializer.Serialize(_currentPackPath ?? "") + ",\n" +
                "  \"language\": " + JsonSerializer.Serialize(Loc.Code(_language)) + ",\n" +
                "  \"width\": " + sz.Width.ToString(CultureInfo.InvariantCulture) + ",\n" +
                "  \"height\": " + sz.Height.ToString(CultureInfo.InvariantCulture) + "\n}\n";
            File.WriteAllText(SettingsFile, json, new UTF8Encoding(false));
        }
        catch { }
    }

    private static string DefaultBrowseFolder()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string profiles = Path.Combine(appData, "com.kesomannen.gale", "nine-sols", "profiles");
        if (Directory.Exists(profiles)) return profiles;
        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    // ================================================================ startup / folders / packs

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!string.IsNullOrEmpty(_startupPath))
        {
            if (Directory.Exists(_startupPath)) TryOpenRoot(_startupPath, null);
            else if (File.Exists(_startupPath))
            {
                string full = Path.GetFullPath(_startupPath);
                TryOpenRoot(Path.GetDirectoryName(full), full);
            }
        }
        else if (!string.IsNullOrEmpty(_rootFolder) && Directory.Exists(_rootFolder))
        {
            TryOpenRoot(_rootFolder, _lastPackPath);
        }
    }

    private void OpenFolderButton_Click(object sender, EventArgs e)
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = Loc.S.FolderBrowserDescription,
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
        };
        string start = !string.IsNullOrEmpty(_rootFolder) && Directory.Exists(_rootFolder) ? _rootFolder : DefaultBrowseFolder();
        try { dlg.SelectedPath = start; } catch { }
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        TryOpenRoot(dlg.SelectedPath, null);
    }

    private bool TryOpenRoot(string folder, string selectPackPath)
    {
        if (!Directory.Exists(folder)) return false;
        if (!ConfirmDiscardIfDirty()) return false;

        string fullRoot;
        List<string> found;
        try
        {
            fullRoot = Path.GetFullPath(folder);
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            found = Directory.EnumerateFiles(fullRoot, PackDocument.ManifestName, opts)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            var s = Loc.S;
            MessageBox.Show(this, Loc.Fmt(s.DialogScanFailed, ex.Message), s.DialogErrorTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        if (found.Count == 0)
        {
            var s = Loc.S;
            MessageBox.Show(this, Loc.Fmt(s.DialogNoPacksFound, PackDocument.ManifestName, folder), s.DialogNoPacksTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        _rootFolder = fullRoot;
        _rootAudioIndex = null;
        _packFiles = found;

        _loadingPacks = true;
        _packCombo.Items.Clear();
        foreach (var p in _packFiles) _packCombo.Items.Add(FormatPackLabel(p));
        int idx = 0;
        if (!string.IsNullOrEmpty(selectPackPath))
        {
            int foundIdx = _packFiles.FindIndex(p => string.Equals(p, selectPackPath, StringComparison.OrdinalIgnoreCase));
            if (foundIdx >= 0) idx = foundIdx;
        }
        if (_packCombo.Items.Count > 0) _packCombo.SelectedIndex = idx;
        _loadingPacks = false;
        ApplyDropDownWidths();

        LoadPack(_packFiles[idx]);
        SaveSettings();
        return true;
    }

    private string FormatPackLabel(string path)
    {
        try
        {
            var d = PackDocument.Load(path);
            string dir = Path.GetDirectoryName(path) ?? "";
            string rel = !string.IsNullOrEmpty(_rootFolder) ? Path.GetRelativePath(_rootFolder, dir) : dir;
            if (string.IsNullOrEmpty(rel)) rel = ".";
            return $"{d.DisplayName} v{d.Version} — {rel}";
        }
        catch
        {
            return path + " (" + Loc.S.ReadError + ")";
        }
    }

    private void PackCombo_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (_loadingPacks) return;
        int idx = _packCombo.SelectedIndex;
        if (idx < 0 || idx >= _packFiles.Count) return;
        string path = _packFiles[idx];
        if (_doc != null && string.Equals(path, _currentPackPath, StringComparison.OrdinalIgnoreCase)) return;
        if (!ConfirmDiscardIfDirty())
        {
            RevertPackComboSelection();
            return;
        }
        LoadPack(path);
    }

    private void RevertPackComboSelection()
    {
        _loadingPacks = true;
        int idx = _packFiles.FindIndex(p => string.Equals(p, _currentPackPath, StringComparison.OrdinalIgnoreCase));
        _packCombo.SelectedIndex = idx;
        _loadingPacks = false;
    }

    private void LoadPack(string path)
    {
        _editTimer.Stop();
        StopPlayback(false);
        _waveCts?.Cancel();
        _waveCts = null;

        PackDocument doc;
        try
        {
            doc = PackDocument.Load(path);
        }
        catch (Exception ex)
        {
            var s = Loc.S;
            MessageBox.Show(this, Loc.Fmt(s.DialogReadFailed, path, ex.Message), s.DialogErrorTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            _doc = null;
            _index = -1;
            _currentPackPath = null;
            _dirty = false;
            _loading = true;
            RebuildEntryCombo();
            ClearEntryControls();
            _loading = false;
            UpdateTitle();
            UpdateSummary();
            return;
        }

        _doc = doc;
        _currentPackPath = doc.FilePath;
        _lastPackPath = doc.FilePath;
        _dirty = false;
        _index = doc.Tracks.Count > 0 ? 0 : -1;

        RebuildEntryCombo();
        LoadEntryIntoControls();
        UpdateTitle();
        UpdateSummary();
        SetStatus(Loc.Fmt(Loc.S.StatusPackOpened, doc.FilePath, doc.Tracks.Count), false);
    }

    // ================================================================ entry combo

    private static string EntryLabel(PackEntry e) => string.IsNullOrWhiteSpace(e.Title) ? e.Event : $"{e.Event} — {e.Title}";

    private void RebuildEntryCombo()
    {
        bool prev = _loading;
        _loading = true;
        _entryCombo.Items.Clear();
        if (_doc != null)
            foreach (var t in _doc.Tracks) _entryCombo.Items.Add(EntryLabel(t));
        if (_doc != null && _index >= 0 && _index < _doc.Tracks.Count) _entryCombo.SelectedIndex = _index;
        _entryCombo.DropDownWidth = MeasureDropDownWidth(_entryCombo);
        _loading = prev;
    }

    private void RefreshCurrentEntryComboLabel()
    {
        if (_doc == null || _index < 0 || _index >= _doc.Tracks.Count) return;
        if (_index >= _entryCombo.Items.Count) return;
        string label = EntryLabel(_doc.Tracks[_index]);
        if (Equals(_entryCombo.Items[_index], label)) return;
        bool prev = _loading;
        _loading = true;
        _entryCombo.Items[_index] = label;
        _entryCombo.SelectedIndex = _index;
        _entryCombo.DropDownWidth = MeasureDropDownWidth(_entryCombo);
        _loading = prev;
    }

    private void EntryCombo_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (_loading || _doc == null) return;
        int sel = _entryCombo.SelectedIndex;
        if (sel < 0 || sel >= _doc.Tracks.Count || sel == _index) return;
        _index = sel;
        LoadEntryIntoControls();
    }

    // ================================================================ loading an entry into controls

    private void LoadEntryIntoControls()
    {
        _editTimer.Stop();
        var e = CurrentEntry;
        if (e == null)
        {
            ClearEntryControls();
            return;
        }

        _loading = true;
        _eventLabel.Text = e.Event;
        _titleBox.Text = e.Title ?? "";
        _audioBox.Text = e.Instrumental ?? "";
        _gainSlider.Value = Math.Max(_gainSlider.Minimum, Math.Min(_gainSlider.Maximum, (int)Math.Round(e.GainDb * 10f)));
        _gainBox.Text = FormatGain(e.GainDb);
        _gainBox.BackColor = SystemColors.Window;
        SelectLoop(e.Loop);
        _startBox.Text = FormatSeconds3(e.Start);
        _endBox.Text = FormatSeconds3(e.End);
        _loopStartBox.Text = FormatSeconds3(e.LoopStart);
        _loopEndBox.Text = FormatSeconds3(e.LoopEnd);
        _startBox.BackColor = _endBox.BackColor = _loopStartBox.BackColor = _loopEndBox.BackColor = SystemColors.Window;
        _loading = false;

        SetEntryControlsEnabled(true);
        UpdateEndEnabled();
        StopPlayback(false);
        LoadAudio();
        RefreshValidation();
        UpdateTransportButtons();
    }

    private void ClearEntryControls()
    {
        bool prev = _loading;
        _loading = true;
        _eventLabel.Text = "—";
        _titleBox.Text = "";
        _audioBox.Text = "";
        _gainSlider.Value = 0;
        _gainBox.Text = "0.0";
        _gainBox.BackColor = SystemColors.Window;
        SelectLoop("whole");
        _startBox.Text = "0.000";
        _endBox.Text = "0.000";
        _loopStartBox.Text = "0.000";
        _loopEndBox.Text = "0.000";
        _startBox.BackColor = _endBox.BackColor = _loopStartBox.BackColor = _loopEndBox.BackColor = SystemColors.Window;
        _loading = prev;

        _editTimer.Stop();
        _uiTimer.Stop();
        _player.Stop();
        _paused = false;
        _waveCts?.Cancel();
        _waveCts = null;
        _wavePath = null;
        _audioPath = null;
        _audioDuration = 0;
        _resumePos = 0;
        _displayPos = 0;

        SetEntryControlsEnabled(false);
        UpdateEndEnabled();
        _seekBar.Duration = 0;
        _seekBar.SetPeaks(null);
        _seekBar.SetRanges(0, 0, false, 0, 0);
        _seekBar.SetPositionImmediate(0);
        _posLabel.Text = FormatPosition(0);
        _validationLabel.Text = "";
        _audioInfoBase = null;
        _audioInfoOutside = false;
        _audioInfoError = null;
        UpdateAudioInfoLabel();
        _playButton.Text = Loc.S.Play;
        _stopButton.Enabled = false;
        _loopTestButton.Enabled = false;
    }

    private void SetEntryControlsEnabled(bool en)
    {
        _titleBox.Enabled = en;
        _pickAudioButton.Enabled = en;
        _gainSlider.Enabled = en;
        _gainBox.Enabled = en;
        _loopCombo.Enabled = en;
        _startBox.Enabled = en;
        _removeButton.Enabled = en;
        _entryCombo.Enabled = _doc != null && _doc.Tracks.Count > 0;
        _addButton.Enabled = _doc != null;
        _saveButton.Enabled = _doc != null;
        _playButton.Enabled = en && _audioPath != null && _audioDuration > 0;
    }

    private void UpdateEndEnabled()
    {
        bool en = CurrentEntry != null;
        bool region = en && IsRegionLoop;
        _endBox.Enabled = en && !IsRegionLoop;
        _endHint.Text = IsRegionLoop ? Loc.S.EndHintRegionUnused : Loc.S.HintSegmentEnd;
        _endHint.ForeColor = IsRegionLoop ? WarnColor : Color.DimGray;
        _loopStartBox.Enabled = region;
        _loopEndBox.Enabled = region;
        _loopStartHint.ForeColor = region ? Color.DimGray : SystemColors.GrayText;
        _loopEndHint.ForeColor = region ? Color.DimGray : SystemColors.GrayText;
        UpdateInsertButtonsEnabled();
    }

    /// <summary>Refreshes text and tooltips that depend on the loop-test lead time spin box.</summary>
    private void UpdateLoopTestUi()
    {
        if (_loopTestButton == null || _loopTestSecondsBox == null) return;
        var s = Loc.S;
        string val = ((int)_loopTestSecondsBox.Value).ToString(CultureInfo.InvariantCulture);
        _loopTestButton.Text = Loc.Fmt(s.LoopTest, val);
        _toolTip.SetToolTip(_loopTestButton, Loc.Fmt(s.TooltipLoopTest, val));
        _toolTip.SetToolTip(_loopTestSecondsBox, s.TooltipLoopTestSeconds);
    }

    private void UpdateInsertButtonsEnabled()
    {
        bool en = CurrentEntry != null && _audioPath != null && _audioDuration > 0;
        _startInsertButton.Enabled = en;
        _loopStartInsertButton.Enabled = en;
        _loopEndInsertButton.Enabled = en;
        _endInsertButton.Enabled = en && _endBox.Enabled;
    }

    private void SelectLoop(string loop)
    {
        for (int i = 0; i < _loopCombo.Items.Count; i++)
        {
            if (_loopCombo.Items[i] is LoopItem li && li.Value == loop)
            {
                _loopCombo.SelectedIndex = i;
                return;
            }
        }
        _loopCombo.SelectedIndex = 0;
    }

    // ================================================================ audio resolution / loading

    private string ResolveAudioPath(PackDocument doc, string relative, out bool outsidePack)
    {
        outsidePack = false;
        if (doc == null || string.IsNullOrWhiteSpace(relative)) return null;
        string rel = relative.Replace('\\', '/').Trim();
        try
        {
            string direct = Path.GetFullPath(Path.Combine(doc.PackDir, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(direct)) return direct;
        }
        catch { }

        // Fallback: the same file name found anywhere under the opened plugins folder.
        if (!string.IsNullOrEmpty(_rootFolder))
        {
            string name = Path.GetFileName(rel);
            if (!string.IsNullOrEmpty(name))
            {
                var idx = GetRootAudioIndex();
                if (idx.TryGetValue(name, out string found))
                {
                    outsidePack = true;
                    return found;
                }
            }
        }
        return null;
    }

    private Dictionary<string, string> GetRootAudioIndex()
    {
        if (_rootAudioIndex != null) return _rootAudioIndex;
        var idx = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (var f in Directory.EnumerateFiles(_rootFolder, "*.*", opts))
            {
                string ext = Path.GetExtension(f);
                if (!ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".wav", StringComparison.OrdinalIgnoreCase)) continue;
                string name = Path.GetFileName(f);
                if (!idx.ContainsKey(name)) idx[name] = f;
            }
        }
        catch { }
        _rootAudioIndex = idx;
        return idx;
    }

    private void LoadAudio()
    {
        var e = CurrentEntry;
        _waveCts?.Cancel();
        _waveCts = null;
        _wavePath = null;

        _audioPath = null;
        _audioDuration = 0;
        _audioInfoBase = null;
        _audioInfoOutside = false;
        _audioInfoError = null;
        _seekBar.SetPeaks(null);
        _seekBar.Duration = 0;

        if (e == null)
        {
            UpdateAudioInfoLabel();
            UpdateSeekBarRanges();
            UpdatePositionUi(0);
            return;
        }

        _audioPath = ResolveAudioPath(_doc, e.Instrumental, out bool outsidePack);
        if (_audioPath == null)
        {
            UpdateAudioInfoLabel();
            _resumePos = 0;
            UpdateSeekBarRanges();
            UpdatePositionUi(0);
            return;
        }

        var layer = AudioSourceFactory.Open(_audioPath, out string info, out string error, streaming: true);
        if (layer == null)
        {
            _audioInfoError = error ?? "";
            _audioPath = null;
            UpdateAudioInfoLabel();
            _resumePos = 0;
            UpdateSeekBarRanges();
            UpdatePositionUi(0);
            return;
        }

        int sampleRate = layer.SampleRate;
        int channels = layer.Channels;
        long frames = layer.Frames;
        _audioDuration = sampleRate > 0 ? frames / (double)sampleRate : 0;
        layer.Dispose();

        _audioInfoBase = $"{Inv(_audioDuration)} s · {sampleRate} Hz · {channels} ch · {info}";
        _audioInfoOutside = outsidePack;
        UpdateAudioInfoLabel();

        _seekBar.Duration = _audioDuration;
        _resumePos = ClampToDuration(e.Start);
        UpdateSeekBarRanges();
        UpdatePositionUi(_resumePos);
        StartWaveformLoad(_audioPath);
    }

    private void UpdateAudioInfoLabel()
    {
        var s = Loc.S;
        var entry = CurrentEntry;
        if (entry == null)
        {
            _audioInfoLabel.ForeColor = Color.DimGray;
            _audioInfoLabel.Text = _doc == null ? s.NoPacksHint : (_doc.Tracks.Count == 0 ? s.NoEntriesHint : s.NoAudioSelected);
            return;
        }
        if (string.IsNullOrWhiteSpace(entry.Instrumental))
        {
            _audioInfoLabel.ForeColor = Color.DimGray;
            _audioInfoLabel.Text = s.NoAudioSelected;
        }
        else if (_audioPath != null)
        {
            _audioInfoLabel.ForeColor = _audioInfoOutside ? WarnColor : Color.DimGray;
            _audioInfoLabel.Text = (_audioInfoBase ?? "") + (_audioInfoOutside ? " · " + s.OutsidePack : "");
        }
        else if (_audioInfoError != null)
        {
            _audioInfoLabel.ForeColor = Color.Firebrick;
            _audioInfoLabel.Text = Loc.Fmt(s.ErrAudioOpen, _audioInfoError);
        }
        else
        {
            _audioInfoLabel.ForeColor = Color.Firebrick;
            _audioInfoLabel.Text = Loc.Fmt(s.FileNotFound, entry.Instrumental);
        }
    }

    private void StartWaveformLoad(string path)
    {
        var cts = new CancellationTokenSource();
        _waveCts = cts;
        _wavePath = path;
        Task.Run(() =>
        {
            float[] peaks = null;
            try
            {
                peaks = Waveform.Compute(path, cts.Token);
            }
            catch
            {
                // No waveform overview is fine: the seek bar still works without it.
            }
            if (cts.IsCancellationRequested || peaks == null) return;
            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (!IsDisposed && _waveCts == cts && _wavePath == path) _seekBar.SetPeaks(peaks);
                    }));
                }
            }
            catch { }
        });
    }

    private void UpdateSeekBarRanges()
    {
        var e = CurrentEntry;
        if (e == null || _audioDuration <= 0)
        {
            _seekBar.SetRanges(0, 0, false, 0, 0);
            return;
        }
        double dur = _audioDuration;
        bool region = e.Loop == "region";
        double segStart = Clamp(e.Start, 0, dur);
        double segEnd = region ? dur : (e.End > 0 ? Clamp(e.End, 0, dur) : dur);
        if (segEnd < segStart) segEnd = dur;
        _seekBar.SetRanges(segStart, segEnd, region, Clamp(e.LoopStart, 0, dur), Clamp(e.LoopEnd, 0, dur));
    }

    private void UpdatePositionUi(double pos)
    {
        _displayPos = pos;
        _seekBar.SetPositionImmediate(pos);
        _posLabel.Text = FormatPosition(pos);
    }

    // ================================================================ playback

    private void PlayButton_Click(object sender, EventArgs e)
    {
        if (CurrentEntry == null) return;
        if (_player.Active && !_player.IsFinished)
        {
            try
            {
                if (_paused) { _player.Resume(); _paused = false; SetStatus(Loc.S.StatusPlaying, false); }
                else { _player.Pause(); _paused = true; SetStatus(Loc.S.StatusPaused, false); }
            }
            catch (Exception ex)
            {
                SetStatus(Loc.Fmt(Loc.S.ErrPlayback, ex.Message), true);
                StopPlayback(true);
            }
            UpdateTransportButtons();
            return;
        }

        if (_audioDuration > 0 && _resumePos >= _audioDuration - 0.0005)
            _resumePos = ClampToDuration(CurrentEntry.Start);
        StartPlaybackAt(_resumePos);
    }

    private bool StartPlaybackAt(double seconds, bool stayPaused = false, string statusOverride = null)
    {
        var e = CurrentEntry;
        if (e == null) return false;
        if (_audioPath == null || _audioDuration <= 0)
        {
            SetStatus(Loc.Fmt(Loc.S.ErrAudioNotFound, e.Instrumental ?? ""), true);
            UpdateTransportButtons();
            return false;
        }

        int loopMode;
        float loopStart = 0f, loopEnd = 0f, end = 0f;
        switch (e.Loop)
        {
            case "once":
                loopMode = MusicMixProvider.LoopOnce;
                end = e.End;
                break;
            case "region":
                loopMode = MusicMixProvider.LoopRegion;
                loopStart = e.LoopStart;
                loopEnd = e.LoopEnd;
                end = 0f; // ignored by region, mirroring the plugin
                break;
            default:
                loopMode = MusicMixProvider.LoopWhole;
                end = e.End;
                break;
        }

        double startAt = ClampToDuration(seconds);
        if (!_player.Start(_audioPath, loopMode, loopStart, loopEnd, e.GainDb, e.Start, end, (float)startAt, out string error))
        {
            SetStatus(Loc.Fmt(Loc.S.ErrPlaybackStart, error), true);
            _uiTimer.Stop();
            _player.Stop();
            _paused = false;
            UpdateTransportButtons();
            return false;
        }

        _paused = false;
        if (stayPaused)
        {
            try { _player.Pause(); _paused = true; } catch { }
        }
        _resumePos = startAt;
        _uiTimer.Start();
        UpdateTransportButtons();
        SetStatus(statusOverride ?? Loc.Fmt(Loc.S.StatusPlayingFrom, Inv(startAt)), false);
        return true;
    }

    private void StopPlayback(bool resetPosition)
    {
        _uiTimer.Stop();
        _player.Stop();
        _paused = false;
        var e = CurrentEntry;
        if (resetPosition && e != null) _resumePos = ClampToDuration(e.Start);
        UpdateSeekBarRanges();
        UpdatePositionUi(_resumePos);
        UpdateTransportButtons();
    }

    private void RestartIfActive()
    {
        if (!_player.Active || _audioPath == null || CurrentEntry == null) return;
        bool wasPaused = _paused;
        double pos = _player.IsFinished ? ClampToDuration(CurrentEntry.Start) : _player.PositionSeconds;
        StartPlaybackAt(pos, wasPaused, Loc.Fmt(Loc.S.StatusSettingsApplied, Inv(pos)));
    }

    private void UpdateTransportButtons()
    {
        var e = CurrentEntry;
        bool hasAudio = e != null && _audioPath != null && _audioDuration > 0;
        bool active = hasAudio && _player.Active && !_player.IsFinished;

        _playButton.Enabled = hasAudio;
        _playButton.Text = active ? (_paused ? Loc.S.Resume : Loc.S.Pause) : Loc.S.Play;
        _stopButton.Enabled = active;
        _stopButton.Text = Loc.S.Stop;

        bool canLoopTest = hasAudio && e.Loop != "once";
        if (canLoopTest && e.Loop == "region")
        {
            canLoopTest = e.LoopEnd > e.LoopStart && e.LoopStart >= 0 &&
                          e.LoopEnd <= _audioDuration + 0.001 && e.Start < e.LoopEnd;
        }
        _loopTestButton.Enabled = canLoopTest;
        UpdateInsertButtonsEnabled();
        UpdateZoomUi();
    }

    private void UpdateZoomUi()
    {
        if (_zoomLabel == null) return;
        var s = Loc.S;
        _zoomLabel.Text = s.ZoomLabel;
        _zoomFitButton.Text = s.ZoomFit;
        _zoomValueLabel.Text = Loc.Fmt(s.ZoomValue, _seekBar.Zoom.ToString("0.0", CultureInfo.InvariantCulture));
        bool hasAudio = CurrentEntry != null && _audioPath != null && _audioDuration > 0;
        _zoomOutButton.Enabled = hasAudio && _seekBar.IsZoomed;
        _zoomFitButton.Enabled = hasAudio && _seekBar.IsZoomed;
        _zoomInButton.Enabled = hasAudio && _seekBar.Zoom < SeekBar.MaxZoom - 0.001;
    }

    private void LoopTestButton_Click(object sender, EventArgs e)
    {
        var entry = CurrentEntry;
        if (entry == null || _audioPath == null || _audioDuration <= 0) return;
        double dur = _audioDuration;
        double lead = (double)_loopTestSecondsBox.Value;
        double from, wrapTo;
        string desc;

        if (entry.Loop == "region")
        {
            if (!(entry.LoopEnd > entry.LoopStart) || entry.LoopEnd > dur + 0.001 || entry.Start >= entry.LoopEnd)
            {
                SetStatus(Loc.S.StatusInvalidRegion, true);
                return;
            }
            from = Math.Max(entry.LoopStart, entry.LoopEnd - lead);
            wrapTo = entry.LoopStart;
            desc = Loc.Fmt(Loc.S.StatusLoopTestRegion, Inv(from), Inv(entry.LoopEnd), Inv(wrapTo));
        }
        else if (entry.Loop == "whole")
        {
            double segStart = Clamp(entry.Start, 0, dur);
            double segEnd = entry.End > 0 ? Clamp(entry.End, 0, dur) : dur;
            if (segEnd <= segStart) { segStart = 0; segEnd = dur; }
            from = Math.Max(segStart, segEnd - lead);
            if (from >= segEnd) from = segStart;
            wrapTo = segStart;
            desc = Loc.Fmt(Loc.S.StatusLoopTestWhole, Inv(from), Inv(segEnd), Inv(wrapTo));
        }
        else
        {
            return;
        }

        StartPlaybackAt(from, false, desc);
    }

    private void SeekBar_SeekRequested(double seconds)
    {
        if (CurrentEntry == null) return;
        double pos = ClampToDuration(seconds);
        _resumePos = pos;
        _displayPos = pos;
        _posLabel.Text = FormatPosition(pos);

        if (_player.Active && !_player.IsFinished)
        {
            _player.Seek((float)pos);
        }
        else
        {
            UpdateSeekBarRanges();
        }
    }

    private void UiTimer_Tick(object sender, EventArgs e)
    {
        if (!_player.Active)
        {
            _uiTimer.Stop();
            return;
        }
        if (_player.IsFinished)
        {
            StopPlayback(true);
            SetStatus(Loc.S.StatusTrackFinished, false);
            return;
        }
        double pos = _player.PositionSeconds;
        if (Math.Abs(pos - _displayPos) > 0.0005)
        {
            _displayPos = pos;
            if (!_seekBar.IsDragging) _seekBar.Position = pos;
            _posLabel.Text = FormatPosition(pos);
        }
    }

    // ================================================================ editing handlers

    private void TitleBox_TextChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        var entry = CurrentEntry;
        if (entry == null) return;
        string t = _titleBox.Text ?? "";
        if (t == (entry.Title ?? "")) return;
        entry.Title = t;
        MarkDirty();
        RefreshCurrentEntryComboLabel();
    }

    private void GainSlider_ValueChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        var entry = CurrentEntry;
        if (entry == null) return;
        float db = (float)Math.Round(_gainSlider.Value / 10.0, 1);
        _loading = true;
        _gainBox.Text = FormatGain(db);
        _gainBox.BackColor = SystemColors.Window;
        _loading = false;
        if (Math.Abs(db - entry.GainDb) > 1e-4f)
        {
            entry.GainDb = db;
            MarkDirty();
        }
        _player.SetGainDb(db);
    }

    private void GainBox_TextChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        var entry = CurrentEntry;
        if (entry == null) return;
        string t = (_gainBox.Text ?? "").Trim().Replace(',', '.');
        if (!float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float db) ||
            float.IsNaN(db) || float.IsInfinity(db) || db < MinGainDb - 0.0001f || db > MaxGainDb + 0.0001f)
        {
            _gainBox.BackColor = InvalidColor;
            return;
        }
        _gainBox.BackColor = SystemColors.Window;
        db = (float)Math.Round(Math.Clamp(db, MinGainDb, MaxGainDb), 1);
        _loading = true;
        _gainSlider.Value = (int)Math.Round(db * 10f);
        _loading = false;
        if (Math.Abs(db - entry.GainDb) > 1e-4f)
        {
            entry.GainDb = db;
            MarkDirty();
            _player.SetGainDb(db);
        }
    }

    private void GainBox_Leave(object sender, EventArgs e)
    {
        if (_gainBox.BackColor == InvalidColor && CurrentEntry != null)
        {
            _loading = true;
            _gainBox.Text = FormatGain(CurrentEntry.GainDb);
            _gainBox.BackColor = SystemColors.Window;
            _loading = false;
        }
    }

    private void LoopCombo_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        var entry = CurrentEntry;
        if (entry == null || !(_loopCombo.SelectedItem is LoopItem li)) return;
        if (li.Value == entry.Loop) return;
        entry.Loop = li.Value;
        MarkDirty();
        UpdateEndEnabled();
        UpdateSeekBarRanges();
        RefreshValidation();
        UpdateTransportButtons();
        RestartIfActive();
    }

    private void NumericBox_TextChanged(object sender, EventArgs e)
    {
        if (_loading || CurrentEntry == null) return;
        _editTimer.Stop();
        _editTimer.Start();
    }

    private void NumericBox_Leave(object sender, EventArgs e)
    {
        if (_loading || CurrentEntry == null) return;
        _editTimer.Stop();
        ApplyNumericEdits();
    }

    private void NumericBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Enter) return;
        if (_loading || CurrentEntry == null) return;
        _editTimer.Stop();
        ApplyNumericEdits();
        e.SuppressKeyPress = true;
        e.Handled = true;
    }

    /// <summary>Copies the track's current position (as seconds with milliseconds) into the field next to the clicked button.</summary>
    private void InsertPositionButton_Click(object sender, EventArgs e)
    {
        if (CurrentEntry == null || _audioPath == null || _audioDuration <= 0) return;
        TextBox target;
        if (sender == _startInsertButton) target = _startBox;
        else if (sender == _endInsertButton) target = _endBox;
        else if (sender == _loopStartInsertButton) target = _loopStartBox;
        else if (sender == _loopEndInsertButton) target = _loopEndBox;
        else return;
        // The loop fields are disabled outside region mode, but their insert buttons stay usable:
        // writing the text and calling ApplyNumericEdits works regardless of the text box's Enabled state.

        _editTimer.Stop();
        bool prev = _loading;
        _loading = true;
        target.Text = FormatSeconds3(ClampToDuration(_displayPos));
        target.BackColor = SystemColors.Window;
        _loading = prev;
        ApplyNumericEdits();
    }

    private bool TryParseSeconds(TextBox box, out float value)
    {
        value = 0f;
        string t = (box.Text ?? "").Trim().Replace(',', '.');
        if (!float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ||
            float.IsNaN(v) || float.IsInfinity(v) || v < 0f || v > MaxSeconds)
        {
            box.BackColor = InvalidColor;
            return false;
        }
        box.BackColor = SystemColors.Window;
        value = (float)Math.Round(v, 3);
        return true;
    }

    /// <summary>Reads the four numeric fields into the current entry. Returns false if a field is invalid.</summary>
    private bool ApplyNumericEdits()
    {
        if (_loading || CurrentEntry == null) return true;
        var e = CurrentEntry;
        bool valid = true, changed = false, startChanged = false;

        if (TryParseSeconds(_startBox, out float v))
        {
            if (Math.Abs(v - e.Start) > 1e-6f) { e.Start = v; changed = true; startChanged = true; }
        }
        else valid = false;

        if (TryParseSeconds(_endBox, out v))
        {
            if (Math.Abs(v - e.End) > 1e-6f) { e.End = v; changed = true; }
        }
        else valid = false;

        if (TryParseSeconds(_loopStartBox, out v))
        {
            if (Math.Abs(v - e.LoopStart) > 1e-6f) { e.LoopStart = v; changed = true; }
        }
        else valid = false;

        if (TryParseSeconds(_loopEndBox, out v))
        {
            if (Math.Abs(v - e.LoopEnd) > 1e-6f) { e.LoopEnd = v; changed = true; }
        }
        else valid = false;

        if (changed)
        {
            MarkDirty();
            UpdateSeekBarRanges();
            if (startChanged && !_player.Active)
            {
                _resumePos = ClampToDuration(e.Start);
                UpdatePositionUi(_resumePos);
            }
            RestartIfActive();
            UpdateTransportButtons();
        }
        RefreshValidation();
        return valid;
    }

    // ================================================================ validation

    private List<string> CollectEntryIssues(PackEntry e, double duration, bool audioAvailable)
    {
        var s = Loc.S;
        var issues = new List<string>();
        if (string.IsNullOrWhiteSpace(e.Instrumental)) issues.Add(s.IssueNoAudio);
        else if (!audioAvailable) issues.Add(Loc.Fmt(s.IssueAudioNotFound, e.Instrumental));
        if (string.IsNullOrWhiteSpace(e.Title)) issues.Add(s.IssueEmptyTitle);

        if (audioAvailable && duration > 0)
        {
            if (e.Start >= duration) issues.Add(Loc.Fmt(s.IssueStartBeyondEnd, Inv(duration)));
        }

        switch (e.Loop)
        {
            case "region":
                if (!(e.LoopEnd > e.LoopStart)) issues.Add(s.IssueRegionEndNotGreater);
                if (e.Start >= e.LoopEnd) issues.Add(s.IssueRegionStartPastLoopEnd);
                if (audioAvailable && e.LoopEnd > duration + 0.001) issues.Add(Loc.Fmt(s.IssueRegionLoopEndTooLong, Inv(duration)));
                break;
            default: // whole / once
                if (e.End > 0 && e.End <= e.Start) issues.Add(s.IssueEmptySegment);
                if (audioAvailable && duration > 0 && e.End > duration + 0.001) issues.Add(Loc.Fmt(s.IssueEndTooLong, Inv(duration)));
                break;
        }
        return issues;
    }

    private void RefreshValidation()
    {
        var e = CurrentEntry;
        if (e == null)
        {
            _validationLabel.Text = "";
            return;
        }
        var issues = CollectEntryIssues(e, _audioDuration, _audioPath != null && _audioDuration > 0);
        if (issues.Count == 0)
        {
            _validationLabel.Text = Loc.S.ValidationOk;
            _validationLabel.ForeColor = OkColor;
        }
        else
        {
            _validationLabel.Text = "⚠ " + string.Join("; ", issues);
            _validationLabel.ForeColor = WarnColor;
        }
    }

    // ================================================================ add / remove / audio picker

    private void AddEntryButton_Click(object sender, EventArgs e)
    {
        if (_doc == null) return;
        string eventName;
        using (var dlg = new EventPromptDialog(_doc.Tracks))
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            eventName = dlg.EventName;
        }
        if (_doc.Tracks.Any(t => t.Event == eventName))
        {
            MessageBox.Show(this, Loc.Fmt(Loc.S.DialogDuplicateEvent, eventName), Loc.S.DialogNewEntryTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var fd = new OpenFileDialog
        {
            Title = Loc.Fmt(Loc.S.AudioFileDialogTitle, eventName),
            Filter = AudioFilter,
            CheckFileExists = true,
        };
        string audioDir = Path.Combine(_doc.PackDir, "audio");
        fd.InitialDirectory = Directory.Exists(audioDir) ? audioDir : _doc.PackDir;
        if (fd.ShowDialog(this) != DialogResult.OK) return;

        if (!TryImportAudio(fd.FileName, _doc, out string rel, out string err))
        {
            if (err != "cancelled")
                MessageBox.Show(this, Loc.Fmt(Loc.S.DialogCopyFailed, err), Loc.S.DialogErrorTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var entry = new PackEntry
        {
            Event = eventName,
            Title = Path.GetFileNameWithoutExtension(rel),
            Instrumental = rel,
            Vocals = "",
            GainDb = 0f,
            Start = 0f,
            End = 0f,
            Loop = "whole",
            LoopStart = 0f,
            LoopEnd = 0f,
        };
        _doc.Tracks.Add(entry);
        _index = _doc.Tracks.Count - 1;
        MarkDirty();
        RebuildEntryCombo();
        LoadEntryIntoControls();
        UpdateSummary();
        SetStatus(Loc.Fmt(Loc.S.StatusEntryAdded, eventName, rel), false);
    }

    private void RemoveEntryButton_Click(object sender, EventArgs e)
    {
        var entry = CurrentEntry;
        if (_doc == null || entry == null) return;
        var r = MessageBox.Show(this,
            Loc.Fmt(Loc.S.DialogRemoveConfirm, entry.Event),
            Loc.S.DialogRemoveTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (r != DialogResult.Yes) return;

        StopPlayback(false);
        _doc.Tracks.RemoveAt(_index);
        if (_doc.Tracks.Count == 0) _index = -1;
        else _index = Math.Min(_index, _doc.Tracks.Count - 1);
        MarkDirty();
        RebuildEntryCombo();
        LoadEntryIntoControls();
        UpdateSummary();
        SetStatus(Loc.Fmt(Loc.S.StatusEntryRemoved, entry.Event), false);
    }

    private void PickAudioButton_Click(object sender, EventArgs e)
    {
        var entry = CurrentEntry;
        if (_doc == null || entry == null) return;

        using var dlg = new OpenFileDialog
        {
            Title = Loc.Fmt(Loc.S.AudioFileDialogTitle, entry.Event),
            Filter = AudioFilter,
            CheckFileExists = true,
        };
        if (_audioPath != null && File.Exists(_audioPath)) dlg.InitialDirectory = Path.GetDirectoryName(_audioPath);
        else
        {
            string ad = Path.Combine(_doc.PackDir, "audio");
            dlg.InitialDirectory = Directory.Exists(ad) ? ad : _doc.PackDir;
        }
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (!TryImportAudio(dlg.FileName, _doc, out string rel, out string err))
        {
            if (err != "cancelled")
                MessageBox.Show(this, Loc.Fmt(Loc.S.DialogCopyFailed, err), Loc.S.DialogErrorTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (entry.Instrumental != rel)
        {
            entry.Instrumental = rel;
            MarkDirty();
        }
        _loading = true;
        _audioBox.Text = entry.Instrumental;
        _loading = false;

        StopPlayback(false);
        LoadAudio();
        RefreshValidation();
        UpdateTransportButtons();
        SetStatus(Loc.Fmt(Loc.S.StatusAudioFile, rel), false);
    }

    /// <summary>
    /// Copies the chosen file into &lt;pack&gt;\audio (if it is not already there) and returns the
    /// pack-relative path "audio/&lt;file&gt;". Returns false with err="cancelled" if the user
    /// declined to overwrite an existing file.
    /// </summary>
    private bool TryImportAudio(string sourcePath, PackDocument doc, out string relative, out string error)
    {
        relative = null;
        error = null;
        string fullSource;
        try { fullSource = Path.GetFullPath(sourcePath); }
        catch (Exception ex) { error = ex.Message; return false; }

        string fileName = Path.GetFileName(fullSource);
        string audioDir = Path.Combine(doc.PackDir, "audio");
        string dest = Path.GetFullPath(Path.Combine(audioDir, fileName));

        if (!string.Equals(fullSource, dest, StringComparison.OrdinalIgnoreCase))
        {
            if (File.Exists(dest))
            {
                var r = MessageBox.Show(this,
                    Loc.Fmt(Loc.S.DialogReplaceFile, fileName),
                    Loc.S.DialogReplaceFileTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes)
                {
                    error = "cancelled";
                    return false;
                }
            }
            try
            {
                Directory.CreateDirectory(audioDir);
                File.Copy(fullSource, dest, true);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
        relative = "audio/" + fileName;
        return true;
    }

    // ================================================================ saving

    private bool ConfirmDiscardIfDirty()
    {
        if (!_dirty || _doc == null) return true;
        var r = MessageBox.Show(this, Loc.S.DialogUnsaved, Loc.S.DialogUnsavedTitle,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (r == DialogResult.Cancel) return false;
        if (r == DialogResult.Yes) return TrySave();
        return true;
    }

    private bool TrySave()
    {
        if (_doc == null) return false;
        _editTimer.Stop();
        var s = Loc.S;
        if (!ApplyNumericEdits())
        {
            MessageBox.Show(this, s.DialogInvalidFields,
                s.DialogSavingTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        // Hard errors: pack would be skipped or broken by the plugin.
        var hard = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in _doc.Tracks)
        {
            if (string.IsNullOrWhiteSpace(t.Event)) hard.Add(s.HardEmptyEvent);
            else if (!seen.Add(t.Event)) hard.Add(Loc.Fmt(s.HardDuplicateEvent, t.Event));
            if (string.IsNullOrWhiteSpace(t.Instrumental)) hard.Add(Loc.Fmt(s.HardNoAudio, t.Event));
        }
        if (hard.Count > 0)
        {
            MessageBox.Show(this, Loc.Fmt(s.DialogCannotSave, string.Join("\n• ", hard)), s.DialogErrorTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        // Soft warnings: plugin will still load the pack, but something looks off.
        var warnings = new List<string>();
        foreach (var t in _doc.Tracks)
        {
            bool inPack = false;
            try
            {
                string full = Path.GetFullPath(Path.Combine(_doc.PackDir, t.Instrumental.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar)));
                inPack = File.Exists(full);
            }
            catch { }
            if (!inPack) warnings.Add(Loc.Fmt(s.WarnMissingInPack, t.Event, t.Instrumental));
        }
        if (CurrentEntry != null)
        {
            string prefix = CurrentEntry.Event + ":";
            foreach (var issue in CollectEntryIssues(CurrentEntry, _audioDuration, _audioPath != null && _audioDuration > 0))
            {
                if (!warnings.Any(w => w.StartsWith(prefix, StringComparison.Ordinal)))
                    warnings.Add(prefix + " " + issue);
            }
        }
        if (warnings.Count > 0)
        {
            var r = MessageBox.Show(this, Loc.Fmt(s.DialogWarnings, string.Join("\n• ", warnings)),
                s.DialogSaveWarningsTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return false;
        }

        try
        {
            _doc.Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.Fmt(s.DialogSaveFailed, ex.Message), s.DialogErrorTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        _dirty = false;
        UpdateTitle();
        UpdateSummary();
        SaveSettings();
        SetStatus(Loc.Fmt(s.StatusSaved, _doc.FilePath, DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)), false);
        return true;
    }

    // ================================================================ keyboard / closing

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S))
        {
            if (_doc != null) TrySave();
            return true;
        }
        if (keyData == Keys.Space && _doc != null && !(ActiveControl is TextBoxBase))
        {
            if (_playButton.Enabled) PlayButton_Click(_playButton, EventArgs.Empty);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // WinForms reports CloseReason.TaskManagerClosing for any WM_CLOSE posted from outside
        // the process (Task Manager, Process.CloseMainWindow, etc.), so only Windows shutdown
        // is allowed to skip the unsaved-changes check.
        if (e.CloseReason != CloseReason.WindowsShutDown && !ConfirmDiscardIfDirty())
        {
            e.Cancel = true;
            return;
        }
        _uiTimer.Stop();
        _editTimer.Stop();
        _waveCts?.Cancel();
        _player.Dispose();
        SaveSettings();
        base.OnFormClosing(e);
    }

    private sealed class LoopItem
    {
        public readonly string Value;
        private readonly string _text;

        public LoopItem(string value, string text)
        {
            Value = value;
            _text = text;
        }

        public override string ToString() => _text;
    }

    private sealed class LanguageItem
    {
        public readonly UiLanguage Language;
        private readonly string _text;

        public LanguageItem(UiLanguage language, string text)
        {
            Language = language;
            _text = text;
        }

        public override string ToString() => _text;
    }
}
