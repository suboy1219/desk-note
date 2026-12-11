using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using WpfApplicationCommands = System.Windows.Input.ApplicationCommands;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfCursors = System.Windows.Input.Cursors;
using WpfDataFormats = System.Windows.DataFormats;
using WpfDataObject = System.Windows.DataObject;
using WpfDataObjectPastingEventArgs = System.Windows.DataObjectPastingEventArgs;
using WpfIDataObject = System.Windows.IDataObject;
using WpfDocument = System.Windows.Documents.FlowDocument;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfFormattedText = System.Windows.Media.FormattedText;
using WpfFlowDirection = System.Windows.FlowDirection;
using WpfInlineUIContainer = System.Windows.Documents.InlineUIContainer;
using WpfKey = System.Windows.Input.Key;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfKeyboard = System.Windows.Input.Keyboard;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfModifierKeys = System.Windows.Input.ModifierKeys;
using WpfParagraph = System.Windows.Documents.Paragraph;
using WpfRichTextBox = System.Windows.Controls.RichTextBox;
using WpfRun = System.Windows.Documents.Run;
using WpfScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility;
using WpfScrollBar = System.Windows.Controls.Primitives.ScrollBar;
using WpfScrollViewer = System.Windows.Controls.ScrollViewer;
using WpfSeparator = System.Windows.Controls.Separator;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;
using WpfStyle = System.Windows.Style;
using WpfTextRange = System.Windows.Documents.TextRange;
using WpfTextBlock = System.Windows.Controls.TextBlock;
using WpfThickness = System.Windows.Thickness;
using WpfTypeface = System.Windows.Media.Typeface;
using WpfVisualTreeHelper = System.Windows.Media.VisualTreeHelper;
using WpfXamlReader = System.Windows.Markup.XamlReader;

namespace DeskNote;

internal sealed class NoteForm : Form
{
    private const int HotKeyId = 0x4E31;
    private const int CaptureHotKeyId = 0x4E32;
    private const int PinHotKeyId = 0x4E33;
    private const int SaveDelayMs = 600;
    private const int ClipboardCaptureDelayMs = 120;
    private const int ClipboardResetPollMs = 15000;
    private const double DocumentWidthGrowthReserve = 96;
    private static readonly double[] EntrySizes = [14, 15, 14.5, 15, 14, 14.5];

    private static readonly Palette LightPalette = new(
        Paper: Color.FromArgb(251, 250, 247),
        Ink: Color.FromArgb(33, 33, 33),
        Footer: Color.FromArgb(241, 240, 235),
        Muted: Color.FromArgb(128, 128, 124),
        Hover: Color.FromArgb(231, 230, 224),
        Hint: Color.FromArgb(165, 165, 160),
        Tints:
        [
            Color.FromArgb(255, 242, 222),
            Color.FromArgb(228, 241, 252),
            Color.FromArgb(230, 246, 233),
            Color.FromArgb(252, 233, 231),
            Color.FromArgb(242, 235, 250),
            Color.FromArgb(238, 241, 245),
        ],
        EntryInks:
        [
            Color.FromArgb(45, 38, 28),
            Color.FromArgb(30, 38, 48),
            Color.FromArgb(32, 42, 34),
            Color.FromArgb(46, 32, 33),
            Color.FromArgb(40, 33, 48),
            Color.FromArgb(36, 38, 40),
        ]);

    private static readonly Palette DarkPalette = new(
        Paper: Color.FromArgb(30, 30, 34),
        Ink: Color.FromArgb(228, 228, 232),
        Footer: Color.FromArgb(23, 23, 27),
        Muted: Color.FromArgb(140, 140, 150),
        Hover: Color.FromArgb(46, 46, 53),
        Hint: Color.FromArgb(140, 140, 150),
        Tints:
        [
            Color.FromArgb(54, 46, 32),
            Color.FromArgb(33, 48, 66),
            Color.FromArgb(36, 53, 41),
            Color.FromArgb(57, 37, 39),
            Color.FromArgb(47, 39, 61),
            Color.FromArgb(41, 45, 52),
        ],
        EntryInks:
        [
            Color.FromArgb(236, 229, 217),
            Color.FromArgb(217, 227, 238),
            Color.FromArgb(220, 234, 223),
            Color.FromArgb(238, 220, 220),
            Color.FromArgb(228, 220, 238),
            Color.FromArgb(225, 227, 230),
        ]);

    private readonly WpfRichTextBox _editor;
    private readonly ElementHost _editorElementHost;
    private readonly Label _hint;
    private readonly Label _status;
    private readonly Button _themeButton;
    private readonly Button _settingsButton;
    private readonly Button _captureButton;
    private readonly Button _syncButton;
    private readonly Button _attachButton;
    private readonly Button _notesTabButton;
    private readonly Button _clipboardTabButton;
    private readonly Panel _footer;
    private readonly Panel _editorHost;
    private readonly Panel _contentHost;
    private readonly Panel _tabBar;
    private readonly System.Windows.Forms.Timer _saveTimer;
    private readonly System.Windows.Forms.Timer _autoSyncTimer;
    private readonly System.Windows.Forms.Timer _clipboardCaptureTimer;
    private readonly System.Windows.Forms.Timer _clipboardResetTimer;
    private readonly ToolTip _toolTip = new();
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _trayMenu;
    private readonly ContextMenuStrip _syncMenu;
    private readonly ContextMenuStrip _captureMenu;
    private readonly ContextMenuStrip _settingsMenu;
    private readonly ToolStripMenuItem _captureMenuItem;
    private readonly ToolStripMenuItem _pinClipboardMenuItem;
    private readonly ToolStripMenuItem _captureSettingsMenuItem;
    private readonly ToolStripMenuItem _trayCaptureItem;
    private readonly ToolStripMenuItem _trayPinItem;
    private readonly ToolStripMenuItem _trayCaptureSettingsItem;
    private readonly AttachmentStore _attachmentStore;
    private readonly ClipboardHistoryStore _clipboardStore;
    private readonly ClipboardHistoryView _clipboardView;
    private readonly Font _tabFont = new("Microsoft YaHei UI", 10f);
    private readonly Font _selectedTabFont =
        new("Microsoft YaHei UI", 10f, FontStyle.Bold);
    private readonly List<PinnedImageForm> _pinnedWindows = [];
    private readonly string _appDirectory;
    private readonly string _notePath;
    private readonly string _settingsPath;

    private Palette _palette = LightPalette;
    private readonly bool _startHidden;
    private bool _dark;
    private bool _hotkeyRegistered;
    private bool _suppressDeactivate;
    private bool _suppressShowInFront;
    private bool _dirty;
    private bool _loading;
    private bool _isComposing;
    private bool _documentWidthUpdateQueued;
    private bool _applyingEntryColors;
    private int _compositionVersion;
    private bool _syncInProgress;
    private bool _syncQueued;
    private bool _foregroundSyncPending;
    private bool _attachmentBusy;
    private bool _captureInProgress;
    private bool _captureHotkeyRegistered;
    private bool _pinHotkeyRegistered;
    private bool _clipboardListenerRegistered;
    private bool _clipboardTabActive;
    private bool _closing;
    private int _clipboardCaptureAttempts;
    private uint _lastClipboardSequence;
    private string _colorSignature = string.Empty;
    private string _savedText = string.Empty;
    private uint _hotkeyModifiers = NativeMethods.ModAlt;
    private uint _hotkeyKey = NativeMethods.VkF3;
    private string _hotkeyText = "Alt+F3";
    private uint _captureHotkeyModifiers;
    private uint _captureHotkeyKey = NativeMethods.VkF1;
    private string _captureHotkeyText = "F1";
    private uint _pinHotkeyModifiers;
    private uint _pinHotkeyKey = NativeMethods.VkF3;
    private string _pinHotkeyText = "F3";
    private bool _snipHideNote = true;
    private string _snipSaveDirectory = string.Empty;
    private WebDavSettings _webDav = new();

    public NoteForm(bool startHidden = false, string? appDirectory = null)
    {
        SuspendLayout();
        _startHidden = startHidden;

        _appDirectory = appDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DeskNote");
        _notePath = Path.Combine(_appDirectory, "note.txt");
        _settingsPath = Path.Combine(_appDirectory, "settings.json");
        _attachmentStore = new AttachmentStore(_appDirectory);
        _clipboardStore = new ClipboardHistoryStore(_appDirectory);
        LoadSettings();

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "便签";
        Font = new Font("Microsoft YaHei UI", 10.5f);
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(420, 540);
        MinimumSize = new Size(300, 220);
        ShowInTaskbar = false;

        Icon = LoadAppIcon();

        _editor = new WpfRichTextBox
        {
            BorderThickness = new WpfThickness(0),
            Padding = new WpfThickness(0),
            FontFamily = new WpfFontFamily("Microsoft YaHei UI"),
            FontSize = 14,
            AcceptsTab = true,
            IsDocumentEnabled = true,
            VerticalScrollBarVisibility = WpfScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = WpfScrollBarVisibility.Auto,
            Document = CreateDocument(string.Empty),
        };
        _editor.ContextMenu = CreateContextMenu();
        WpfDataObject.AddPastingHandler(_editor, OnPaste);

        _editorElementHost = new ElementHost
        {
            Dock = DockStyle.Fill,
            Child = _editor,
        };

        _hint = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopLeft,
            Padding = new Padding(0),
            Font = new Font("Microsoft YaHei UI", 10.5f),
            Text = "随手记点什么…（支持换行，自动保存）",
            Cursor = Cursors.IBeam,
        };
        _hint.Click += (_, _) =>
        {
            _editorElementHost.Focus();
            _editor.Focus();
        };

        _editor.TextChanged += (_, _) =>
        {
            if (_applyingEntryColors)
            {
                return;
            }

            UpdateHint();

            if (!_loading)
            {
                MarkDirty();
            }

            ScheduleDocumentWidthUpdate();
        };
        _editor.AddHandler(System.Windows.Input.TextCompositionManager.PreviewTextInputStartEvent,
            new System.Windows.Input.TextCompositionEventHandler(OnCompositionStarted), true);
        _editor.AddHandler(System.Windows.Input.TextCompositionManager.PreviewTextInputUpdateEvent,
            new System.Windows.Input.TextCompositionEventHandler(OnCompositionStarted), true);
        _editor.AddHandler(System.Windows.Input.TextCompositionManager.PreviewTextInputEvent,
            new System.Windows.Input.TextCompositionEventHandler(OnCompositionCompleted), true);
        _editor.GotKeyboardFocus += (_, _) => _hint.Visible = false;
        _editor.LostKeyboardFocus += (_, _) =>
        {
            ScheduleCompositionCompletion();
            UpdateHint();
            ScheduleDocumentWidthUpdate();
        };
        _editor.PreviewKeyDown += OnEditorPreviewKeyDown;
        _editor.SizeChanged += (_, _) => ScheduleDocumentWidthUpdate();

        _editorHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14, 12, 9, 9),
        };
        _editorHost.Controls.Add(_editorElementHost);
        _editorHost.Controls.Add(_hint);
        _hint.BringToFront();

        _status = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Microsoft YaHei UI", 9f),
            Text = _hotkeyText + " 呼出 · 失焦自动靠后 · 内容自动保存",
            AutoEllipsis = true,
        };

        _themeButton = new Button
        {
            Dock = DockStyle.Right,
            Width = 58,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Microsoft YaHei UI", 9f),
            TextAlign = ContentAlignment.MiddleCenter,
            TabStop = false,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        _themeButton.FlatAppearance.BorderSize = 0;
        _themeButton.Click += (_, _) => ToggleTheme();
        _toolTip.SetToolTip(_themeButton, "切换亮色 / 暗色（Ctrl+T）");

        _settingsButton = new Button
        {
            Dock = DockStyle.Right,
            Width = 62,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Microsoft YaHei UI", 9f),
            TextAlign = ContentAlignment.MiddleCenter,
            Text = "设置",
            TabStop = false,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        _settingsButton.FlatAppearance.BorderSize = 0;
        _settingsButton.Click += (_, _) => OpenSettings();
        _toolTip.SetToolTip(_settingsButton, SettingsToolTip);

        _settingsMenu = new ContextMenuStrip();
        _settingsMenu.Items.Add("呼出快捷键…", null, (_, _) => ChangeHotkey());
        _settingsMenu.Items.Add("截图快捷键…", null, (_, _) => ConfigureSnipHotkeys());
        _settingsMenu.Opening += (_, _) =>
        {
            foreach (ToolStripItem item in _settingsMenu.Items)
            {
                item.Enabled = !_captureInProgress;
            }
        };
        _settingsButton.ContextMenuStrip = _settingsMenu;

        _syncButton = new Button
        {
            Dock = DockStyle.Right,
            Width = 62,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Microsoft YaHei UI", 9f),
            TextAlign = ContentAlignment.MiddleCenter,
            Text = "云同步",
            TabStop = false,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        _syncButton.FlatAppearance.BorderSize = 0;
        _syncButton.Click += (_, _) =>
        {
            if (_webDav.IsConfigured)
            {
                _ = SyncNowAsync(manual: true);
            }
            else
            {
                OpenWebDavSettings();
            }
        };

        _syncMenu = new ContextMenuStrip();
        _syncMenu.Items.Add("立即同步", null, async (_, _) => await SyncNowAsync(manual: true));
        _syncMenu.Items.Add("云同步设置…", null, (_, _) => OpenWebDavSettings());
        _syncMenu.Opening += (_, _) =>
        {
            _syncMenu.Items[0].Enabled = _webDav.IsConfigured && !_syncInProgress;
            _syncMenu.Items[1].Enabled = !_syncInProgress;
        };
        _syncButton.ContextMenuStrip = _syncMenu;
        _toolTip.SetToolTip(_syncButton, "设置 WebDAV 云同步");

        _attachButton = new Button
        {
            Dock = DockStyle.Right,
            Width = 48,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Microsoft YaHei UI", 9f),
            TextAlign = ContentAlignment.MiddleCenter,
            Text = "附件",
            TabStop = false,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        _attachButton.FlatAppearance.BorderSize = 0;
        _attachButton.Click += async (_, _) => await AddAttachmentAsync();
        _toolTip.SetToolTip(_attachButton, "添加图片或文件，保存后自动同步");

        _captureButton = new Button
        {
            Dock = DockStyle.Right,
            Width = 44,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Microsoft YaHei UI", 9f),
            TextAlign = ContentAlignment.MiddleCenter,
            Text = "截图",
            TabStop = false,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        _captureButton.FlatAppearance.BorderSize = 0;
        _captureButton.Click += (_, _) => _ = StartScreenshotAsync();
        _toolTip.SetToolTip(_captureButton, "区域截图（F1）");

        _captureMenu = new ContextMenuStrip();
        _captureMenu.ShowItemToolTips = true;
        _captureMenuItem = new ToolStripMenuItem(
            "区域截图",
            null,
            (_, _) => _ = StartScreenshotAsync());
        _pinClipboardMenuItem = new ToolStripMenuItem(
            "贴图剪贴板图片",
            null,
            (_, _) => PinClipboardImage());
        _captureSettingsMenuItem = new ToolStripMenuItem(
            "截图快捷键…",
            null,
            (_, _) => ConfigureSnipHotkeys());
        _captureMenu.Items.AddRange(
        [
            _captureMenuItem,
            _pinClipboardMenuItem,
            new ToolStripSeparator(),
            _captureSettingsMenuItem,
        ]);
        _captureMenu.Opening += (_, _) =>
        {
            _captureMenuItem.Enabled = !_captureInProgress;
            _pinClipboardMenuItem.Enabled = !_captureInProgress;
            _captureSettingsMenuItem.Enabled = !_captureInProgress;
        };
        _captureButton.ContextMenuStrip = _captureMenu;

        _footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 30,
            Padding = new Padding(12, 2, 6, 2),
        };
        _footer.Controls.Add(_status);
        _footer.Controls.Add(_themeButton);
        _footer.Controls.Add(_settingsButton);
        _footer.Controls.Add(_syncButton);
        _footer.Controls.Add(_attachButton);
        _footer.Controls.Add(_captureButton);

        _notesTabButton = CreateTabButton("便签", _tabFont);
        _notesTabButton.Click += (_, _) => SelectTab(clipboard: false);
        _clipboardTabButton = CreateTabButton("剪贴板", _tabFont);
        _clipboardTabButton.Click += (_, _) => SelectTab(clipboard: true);
        _tabBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 38,
        };
        _tabBar.Controls.Add(_notesTabButton);
        _tabBar.Controls.Add(_clipboardTabButton);
        _tabBar.Paint += PaintTabBar;

        _clipboardView = new ClipboardHistoryView(_clipboardStore, _dark)
        {
            Dock = DockStyle.Fill,
            Visible = false,
        };
        _clipboardView.CopyRequested += CopyClipboardEntryToClipboard;
        _clipboardView.StatusChanged += (text, error) =>
        {
            if (!IsDisposed)
            {
                SetStatus(text, error);
            }
        };

        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
        };
        _contentHost.Controls.Add(_editorHost);
        _contentHost.Controls.Add(_clipboardView);

        Controls.Add(_contentHost);
        Controls.Add(_tabBar);
        Controls.Add(_footer);
        UpdateTabLayout();

        _saveTimer = new System.Windows.Forms.Timer { Interval = SaveDelayMs };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNote();
            ApplyEntryColors();
        };

        _autoSyncTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _autoSyncTimer.Tick += (_, _) =>
        {
            _autoSyncTimer.Stop();
            _ = SyncNowAsync(manual: false);
        };

        _clipboardCaptureTimer = new System.Windows.Forms.Timer
        {
            Interval = ClipboardCaptureDelayMs,
        };
        _clipboardCaptureTimer.Tick += (_, _) => CaptureClipboardAfterChange();

        _clipboardResetTimer = new System.Windows.Forms.Timer
        {
            Interval = ClipboardResetPollMs,
        };
        _clipboardResetTimer.Tick += (_, _) => ClearExpiredClipboardHistory();

        ActiveControl = _editorElementHost;
        ApplyTheme();

        _trayMenu = new ContextMenuStrip();
        _trayMenu.ShowItemToolTips = true;
        _trayMenu.Items.Add("显示便签", null, (_, _) => ShowInFront());
        var hideItem = _trayMenu.Items.Add("隐藏便签", null, (_, _) => HideToBack());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayCaptureItem = new ToolStripMenuItem(
            "区域截图",
            null,
            (_, _) => _ = StartScreenshotAsync());
        _trayPinItem = new ToolStripMenuItem(
            "贴图剪贴板图片",
            null,
            (_, _) => PinClipboardImage());
        _trayCaptureSettingsItem = new ToolStripMenuItem(
            "截图快捷键…",
            null,
            (_, _) => ConfigureSnipHotkeys());
        _trayMenu.Items.Add(_trayCaptureItem);
        _trayMenu.Items.Add(_trayPinItem);
        _trayMenu.Items.Add(_trayCaptureSettingsItem);
        var traySettingsItem = _trayMenu.Items.Add(
            "设置…",
            null,
            (_, _) => OpenSettings());
        _trayMenu.Items.Add(new ToolStripSeparator());
        var syncNowItem = _trayMenu.Items.Add(
            "立即同步",
            null,
            async (_, _) => await SyncNowAsync(manual: true));
        var syncSettingsItem = _trayMenu.Items.Add(
            "云同步设置…",
            null,
            (_, _) => OpenWebDavSettings());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(HelpMenu.Create());
        _trayMenu.Items.Add("退出", null, (_, _) => Close());
        _trayMenu.Opening += (_, _) =>
        {
            hideItem.Enabled = Visible;
            _trayCaptureItem.Enabled = !_captureInProgress;
            _trayPinItem.Enabled = !_captureInProgress;
            _trayCaptureSettingsItem.Enabled = !_captureInProgress;
            traySettingsItem.Enabled = !_captureInProgress;
            syncNowItem.Enabled = _webDav.IsConfigured && !_syncInProgress;
            syncSettingsItem.Enabled = !_syncInProgress;
        };

        _trayIcon = new NotifyIcon
        {
            Icon = Icon ?? SystemIcons.Application,
            ContextMenuStrip = _trayMenu,
            Visible = true,
        };
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowInFront();
            }
        };
        UpdateHotkeyUi();
        UpdateSnipHotkeyUi();
        ResumeLayout(true);
        _clipboardResetTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_trayIcon is not null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }

            _trayMenu?.Dispose();
            _saveTimer?.Dispose();
            _autoSyncTimer?.Dispose();
            _clipboardCaptureTimer?.Dispose();
            _clipboardResetTimer?.Dispose();
            _syncMenu?.Dispose();
            _captureMenu?.Dispose();
            _settingsMenu?.Dispose();
            _tabFont.Dispose();
            _selectedTabFont.Dispose();
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UpdateFooterLayout();
        LoadNote();
        ClearExpiredClipboardHistory();

        if (_webDav.IsConfigured && _webDav.AutoSync)
        {
            BeginInvoke((Action)(() => _ = SyncNowAsync(manual: false)));
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);

        if (WindowState == FormWindowState.Minimized)
        {
            HideToBack();
        }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        // Child fonts and bounds finish scaling after the form receives this event.
        BeginInvoke((Action)UpdateFooterLayout);
    }

    private void UpdateFooterLayout()
    {
        UpdateTabLayout();
        _footer.SuspendLayout();
        try
        {
            var height = LogicalToDeviceUnits(26);
            foreach (var (button, minWidth) in new[]
            {
                (_themeButton, 58), (_settingsButton, 62),
                (_syncButton, 62), (_attachButton, 48),
                (_captureButton, 44),
            })
            {
                var text = TextRenderer.MeasureText(button.Text, button.Font,
                    Size.Empty, TextFormatFlags.SingleLine);
                button.Width = Math.Max(LogicalToDeviceUnits(minWidth),
                    text.Width + LogicalToDeviceUnits(12));
                height = Math.Max(height, text.Height + LogicalToDeviceUnits(8));
            }
            _footer.Height = height + _footer.Padding.Vertical;
        }
        finally
        {
            _footer.ResumeLayout(true);
        }
    }

    private void UpdateTabLayout()
    {
        var height = LogicalToDeviceUnits(38);
        var padding = LogicalToDeviceUnits(8);
        var top = LogicalToDeviceUnits(3);
        var buttonHeight = height - top - LogicalToDeviceUnits(2);
        _tabBar.Height = height;
        _notesTabButton.SetBounds(
            padding,
            top,
            LogicalToDeviceUnits(62),
            buttonHeight);
        _clipboardTabButton.SetBounds(
            _notesTabButton.Right + LogicalToDeviceUnits(2),
            top,
            LogicalToDeviceUnits(86),
            buttonHeight);
        _tabBar.Invalidate();
    }

    private Button CreateTabButton(string text, Font font)
    {
        var button = new Button
        {
            Text = text,
            Font = font,
            FlatStyle = FlatStyle.Flat,
            TextAlign = ContentAlignment.MiddleCenter,
            TabStop = false,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private void PaintTabBar(object? sender, PaintEventArgs e)
    {
        var height = _tabBar.ClientSize.Height;
        if (height <= 0)
        {
            return;
        }

        using var linePen = new Pen(_palette.Hover);
        e.Graphics.DrawLine(linePen, 0, height - 1, _tabBar.ClientSize.Width, height - 1);

        var selected = _clipboardTabActive
            ? _clipboardTabButton
            : _notesTabButton;
        using var accentPen = new Pen(
            _palette.Ink,
            Math.Max(1f, LogicalToDeviceUnits(2)));
        e.Graphics.DrawLine(
            accentPen,
            selected.Left,
            height - 2,
            selected.Right - 1,
            height - 2);
    }

    private void ApplyTabAppearance()
    {
        foreach (var (button, selected) in new[]
        {
            (_notesTabButton, !_clipboardTabActive),
            (_clipboardTabButton, _clipboardTabActive),
        })
        {
            button.BackColor = _palette.Paper;
            button.ForeColor = selected ? _palette.Ink : _palette.Muted;
            button.Font = selected ? _selectedTabFont : _tabFont;
            button.FlatAppearance.MouseOverBackColor = _palette.Hover;
            button.FlatAppearance.MouseDownBackColor = _palette.Hover;
        }

        _tabBar.Invalidate();
    }

    private void SelectTab(bool clipboard)
    {
        if (_clipboardTabActive == clipboard)
        {
            FocusActiveTab();
            return;
        }

        var noteSaveFailed = false;
        if (clipboard)
        {
            var hadUnsavedNote = _dirty;
            SaveNote();
            noteSaveFailed = hadUnsavedNote && _dirty;
        }

        _clipboardTabActive = clipboard;
        _editorHost.Visible = !clipboard;
        _clipboardView.Visible = clipboard;
        _syncButton.Visible = !clipboard;
        _attachButton.Visible = !clipboard;
        _captureButton.Visible = !clipboard;

        if (clipboard)
        {
            _clipboardView.BringToFront();
            _clipboardView.RefreshHistory();
            if (!noteSaveFailed)
            {
                SetStatus("剪贴板历史 · 保留最近 "
                    + ClipboardHistoryStore.MaxEntries + " 条 · 每天 23:00 自动清空");
            }
        }
        else
        {
            _editorHost.BringToFront();
            SetStatus(_hotkeyText + " 呼出 · 失焦自动靠后 · 内容自动保存");
        }

        _footer.PerformLayout();
        ApplyTabAppearance();
        FocusActiveTab();
    }

    private void FocusActiveTab()
    {
        if (_clipboardTabActive)
        {
            _clipboardView.FocusSearch();
            return;
        }

        _editorElementHost.Focus();
        _editor.Focus();
        WpfKeyboard.Focus(_editor);
    }

    private void QueueClipboardCapture()
    {
        if (_closing || IsDisposed || !_clipboardListenerRegistered)
        {
            return;
        }

        _clipboardCaptureAttempts = 0;
        _clipboardCaptureTimer.Stop();
        _clipboardCaptureTimer.Start();
    }

    private void CaptureClipboardAfterChange()
    {
        _clipboardCaptureTimer.Stop();
        if (_closing || IsDisposed || !_clipboardListenerRegistered)
        {
            return;
        }

        var sequence = NativeMethods.GetClipboardSequenceNumber();
        if (sequence != 0 && sequence == _lastClipboardSequence)
        {
            return;
        }

        try
        {
            var entry = ReadClipboardEntry(DateTime.Now);
            if (sequence != 0)
            {
                _lastClipboardSequence = sequence;
            }

            if (entry is null)
            {
                return;
            }

            if (_clipboardTabActive)
            {
                _clipboardView.NotifyEntryAdded();
            }

            if (!string.IsNullOrEmpty(_clipboardStore.LastError))
            {
                SetStatus(_clipboardStore.LastError, error: true);
            }
            else if (_clipboardTabActive)
            {
                SetStatus(
                    "已记录" + DescribeClipboardEntry(entry)
                    + " · 共 " + _clipboardStore.Entries.Count + " 条");
            }
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            _clipboardCaptureAttempts++;
            if (_clipboardCaptureAttempts < 4)
            {
                _clipboardCaptureTimer.Start();
            }
        }
    }

    private ClipboardHistoryEntry? ReadClipboardEntry(DateTime copiedAt)
    {
        var data = Clipboard.GetDataObject();
        if (data is null)
        {
            return null;
        }

        if (data.GetDataPresent(DataFormats.FileDrop))
        {
            var fileData = data.GetData(DataFormats.FileDrop);
            var files = fileData as string[]
                ?? (fileData as StringCollection)?.Cast<string>().ToArray();
            if (files is { Length: > 0 })
            {
                return _clipboardStore.AddFiles(files, copiedAt);
            }
        }

        var text = data.GetDataPresent(DataFormats.UnicodeText)
            ? data.GetData(DataFormats.UnicodeText) as string
            : null;
        text ??= data.GetDataPresent(DataFormats.Text)
            ? data.GetData(DataFormats.Text) as string
            : null;
        if (!string.IsNullOrEmpty(text))
        {
            return _clipboardStore.AddText(text, copiedAt);
        }

        if (data.GetDataPresent(DataFormats.Bitmap)
            || data.GetDataPresent(DataFormats.Dib))
        {
            using var image = Clipboard.GetImage();
            if (image is not null)
            {
                return _clipboardStore.AddImage(image, copiedAt);
            }
        }

        return null;
    }

    private void CopyClipboardEntryToClipboard(ClipboardHistoryEntry entry)
    {
        if (_closing || IsDisposed)
        {
            return;
        }

        string? error = null;
        var copied = false;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                SetClipboardEntry(entry);
                copied = true;
                break;
            }
            catch (Exception ex) when (ex is ExternalException
                or IOException
                or UnauthorizedAccessException
                or ArgumentException
                or InvalidOperationException)
            {
                error = ex.Message;
                if (attempt < 3)
                {
                    System.Threading.Thread.Sleep(50);
                }
            }
        }

        if (!copied)
        {
            SetStatus("复制失败：" + (error ?? "剪贴板暂时不可用"), error: true);
            return;
        }

        _lastClipboardSequence = NativeMethods.GetClipboardSequenceNumber();
        SetStatus("已复制" + DescribeClipboardEntry(entry) + "到剪贴板");
    }

    private void SetClipboardEntry(ClipboardHistoryEntry entry)
    {
        switch (entry.Kind)
        {
            case ClipboardEntryKind.Text:
                Clipboard.SetText(entry.Text ?? string.Empty, TextDataFormat.UnicodeText);
                break;

            case ClipboardEntryKind.Files:
                var files = new StringCollection();
                files.AddRange(entry.Files.ToArray());
                Clipboard.SetFileDropList(files);
                break;

            case ClipboardEntryKind.Image:
                var path = _clipboardStore.GetImagePath(entry);
                if (path is null)
                {
                    throw new FileNotFoundException("图片文件已丢失。");
                }

                using (var stream = File.OpenRead(path))
                using (var source = Image.FromStream(stream))
                using (var image = SnipService.Clone(source))
                {
                    Clipboard.SetImage(image);
                }

                break;
        }
    }

    private static string DescribeClipboardEntry(ClipboardHistoryEntry entry) =>
        entry.Kind switch
        {
            ClipboardEntryKind.Text => "文本",
            ClipboardEntryKind.Image => "图片",
            ClipboardEntryKind.Files => "文件",
            _ => "内容",
        };

    private void ClearExpiredClipboardHistory()
    {
        if (_closing || IsDisposed)
        {
            return;
        }

        var removed = _clipboardView.ClearExpired(DateTime.Now);
        if (removed <= 0)
        {
            return;
        }

        if (!string.IsNullOrEmpty(_clipboardStore.LastError))
        {
            SetStatus(_clipboardStore.LastError, error: true);
        }
        else if (_clipboardTabActive)
        {
            SetStatus("已按每日 23:00 计划清空 " + removed + " 条剪贴板记录");
        }
    }

    protected override void SetVisibleCore(bool value)
    {
        if (!IsHandleCreated && _startHidden)
        {
            CreateHandle();
            value = false;
        }

        base.SetVisibleCore(value);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyTitleBarTheme();
        if (!_suppressShowInFront)
        {
            ShowInFront();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        ApplyTitleBarTheme();

        _hotkeyRegistered = NativeMethods.RegisterHotKey(
            Handle,
            HotKeyId,
            _hotkeyModifiers,
            _hotkeyKey);

        if (!_hotkeyRegistered)
        {
            // Changing ShowInTaskbar recreates the handle. Wait until the
            // current handle has finished being created before doing so.
            BeginInvoke((Action)(() =>
            {
                if (!IsDisposed && !_hotkeyRegistered)
                {
                    ShowInTaskbar = true;
                }
            }));
            _status.ForeColor = Color.FromArgb(196, 92, 78);
            _status.Text = _hotkeyText + " 注册失败：已被占用，暂在任务栏显示";
            Text = "便签（" + _hotkeyText + " 不可用）";
        }

        RegisterSnipHotkeys();
        _clipboardListenerRegistered = NativeMethods.AddClipboardFormatListener(Handle);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_clipboardListenerRegistered)
        {
            NativeMethods.RemoveClipboardFormatListener(Handle);
            _clipboardListenerRegistered = false;
        }

        if (_hotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(Handle, HotKeyId);
            _hotkeyRegistered = false;
        }

        UnregisterSnipHotkeys();
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WmClipboardUpdate)
        {
            QueueClipboardCapture();
            return;
        }

        if (m.Msg == NativeMethods.WmHotKey)
        {
            switch (m.WParam.ToInt32())
            {
                case HotKeyId:
                    ToggleWindow();
                    return;
                case CaptureHotKeyId:
                    _ = StartScreenshotAsync();
                    return;
                case PinHotKeyId:
                    PinClipboardImage();
                    return;
            }
        }

        base.WndProc(ref m);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);

        if (!_suppressDeactivate)
        {
            TopMost = true;
            if (_foregroundSyncPending)
            {
                _foregroundSyncPending = false;
                ScheduleAutoSync();
            }
        }
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);

        if (_suppressDeactivate || !Visible)
        {
            return;
        }

        SaveNote();
        _foregroundSyncPending = true;
        TopMost = false;
        NativeMethods.SetWindowPos(
            Handle,
            NativeMethods.HwndBottom,
            0,
            0,
            0,
            0,
            NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _closing = true;
        _autoSyncTimer.Stop();
        _clipboardCaptureTimer.Stop();
        _clipboardResetTimer.Stop();
        SaveNote();
        ClosePinnedWindows();
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_isComposing)
        {
            return base.ProcessCmdKey(ref msg, keyData);
        }

        if (keyData == Keys.Escape)
        {
            HideToBack();
            return true;
        }

        if (keyData == (Keys.Control | Keys.S))
        {
            SaveNote();
            return true;
        }

        if (keyData == (Keys.Control | Keys.Shift | Keys.S))
        {
            _ = SyncNowAsync(manual: true);
            return true;
        }

        if (keyData == (Keys.Control | Keys.T))
        {
            ToggleTheme();
            return true;
        }

        if (MatchesHotkey(
                keyData,
                _captureHotkeyModifiers,
                _captureHotkeyKey))
        {
            _ = StartScreenshotAsync();
            return true;
        }

        if (MatchesHotkey(keyData, _pinHotkeyModifiers, _pinHotkeyKey))
        {
            PinClipboardImage();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static Icon? LoadAppIcon()
    {
        try
        {
            using var stream = typeof(NoteForm).Assembly.GetManifestResourceStream("DeskNote.app.ico");
            if (stream is null)
            {
                return null;
            }

            return new Icon(stream, 32, 32);
        }
        catch (Exception ex) when (ex is IOException || ex is ArgumentException)
        {
            return null;
        }
    }

    private void ToggleTheme()
    {
        _dark = !_dark;
        ApplyTheme();
        SaveSettings();
    }

    private void OpenSettings()
    {
        if (_captureInProgress || _closing || IsDisposed || HasModalDialogOpen())
        {
            return;
        }

        if (!Visible)
        {
            ShowInFront();
        }

        var wasTopMost = TopMost;
        var accepted = false;
        _suppressDeactivate = true;
        TopMost = false;
        try
        {
            var startup = new StartupRegistration(Application.ExecutablePath);
            using var dialog = new SettingsDialog(
                _hotkeyModifiers,
                _hotkeyKey,
                _captureHotkeyModifiers,
                _captureHotkeyKey,
                _pinHotkeyModifiers,
                _pinHotkeyKey,
                _snipHideNote,
                _snipSaveDirectory,
                startup.Enabled,
                _dark)
            {
                Owner = this,
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                accepted = ApplySettings(dialog, startup);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            MessageBox.Show(this, "无法读取开机自启动设置：" + ex.Message,
                "设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;
            Activate();
            FocusActiveTab();
        }

        if (accepted)
        {
            SetStatus("设置已保存");
        }
    }

    private bool ApplySettings(SettingsDialog dialog, StartupRegistration startup)
    {
        var showChanged = !SameHotkey(
            dialog.ShowModifiers,
            dialog.ShowKey,
            _hotkeyModifiers,
            _hotkeyKey);
        var captureChanged = !SameHotkey(
            dialog.CaptureModifiers,
            dialog.CaptureKey,
            _captureHotkeyModifiers,
            _captureHotkeyKey);
        var pinChanged = !SameHotkey(
            dialog.PinModifiers,
            dialog.PinKey,
            _pinHotkeyModifiers,
            _pinHotkeyKey);

        var previousShowModifiers = _hotkeyModifiers;
        var previousShowKey = _hotkeyKey;
        var previousCaptureModifiers = _captureHotkeyModifiers;
        var previousCaptureKey = _captureHotkeyKey;
        var previousPinModifiers = _pinHotkeyModifiers;
        var previousPinKey = _pinHotkeyKey;
        var previousShowRegistered = _hotkeyRegistered;
        var previousCaptureRegistered = _captureHotkeyRegistered;
        var previousPinRegistered = _pinHotkeyRegistered;
        string? failed = null;
        string? startupError = null;

        {
            if (showChanged && _hotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(Handle, HotKeyId);
                _hotkeyRegistered = false;
            }

            if (captureChanged && _captureHotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(Handle, CaptureHotKeyId);
                _captureHotkeyRegistered = false;
            }

            if (pinChanged && _pinHotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(Handle, PinHotKeyId);
                _pinHotkeyRegistered = false;
            }

            if (showChanged)
            {
                _hotkeyRegistered = NativeMethods.RegisterHotKey(
                    Handle,
                    HotKeyId,
                    dialog.ShowModifiers,
                    dialog.ShowKey);
                if (!_hotkeyRegistered)
                {
                    failed = HotkeyDialog.Describe(dialog.ShowModifiers, dialog.ShowKey);
                }
            }

            if (failed is null && captureChanged)
            {
                _captureHotkeyRegistered = NativeMethods.RegisterHotKey(
                    Handle,
                    CaptureHotKeyId,
                    dialog.CaptureModifiers,
                    dialog.CaptureKey);
                if (!_captureHotkeyRegistered)
                {
                    failed = HotkeyDialog.Describe(dialog.CaptureModifiers, dialog.CaptureKey);
                }
            }

            if (failed is null && pinChanged)
            {
                _pinHotkeyRegistered = NativeMethods.RegisterHotKey(
                    Handle,
                    PinHotKeyId,
                    dialog.PinModifiers,
                    dialog.PinKey);
                if (!_pinHotkeyRegistered)
                {
                    failed = HotkeyDialog.Describe(dialog.PinModifiers, dialog.PinKey);
                }
            }

            if (failed is null)
            {
                try
                {
                    startup.SetEnabled(dialog.StartAtLoginSetting);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    failed = string.Empty;
                    startupError = "开机自启动设置失败，设置未保存：" + ex.Message;
                }
            }

            if (failed is not null)
            {
                if (showChanged && _hotkeyRegistered)
                {
                    NativeMethods.UnregisterHotKey(Handle, HotKeyId);
                    _hotkeyRegistered = false;
                }

                if (captureChanged && _captureHotkeyRegistered)
                {
                    NativeMethods.UnregisterHotKey(Handle, CaptureHotKeyId);
                    _captureHotkeyRegistered = false;
                }

                if (pinChanged && _pinHotkeyRegistered)
                {
                    NativeMethods.UnregisterHotKey(Handle, PinHotKeyId);
                    _pinHotkeyRegistered = false;
                }

                if (showChanged && previousShowRegistered)
                {
                    _hotkeyRegistered = NativeMethods.RegisterHotKey(
                        Handle,
                        HotKeyId,
                        previousShowModifiers,
                        previousShowKey);
                }

                if (captureChanged && previousCaptureRegistered)
                {
                    _captureHotkeyRegistered = NativeMethods.RegisterHotKey(
                        Handle,
                        CaptureHotKeyId,
                        previousCaptureModifiers,
                        previousCaptureKey);
                }

                if (pinChanged && previousPinRegistered)
                {
                    _pinHotkeyRegistered = NativeMethods.RegisterHotKey(
                        Handle,
                        PinHotKeyId,
                        previousPinModifiers,
                        previousPinKey);
                }

                UpdateHotkeyUi();
                SyncWindowAvailability();
                var message = startupError ?? failed + " 注册失败，可能已被其他程序占用。设置未保存。";
                SetStatus(message, error: true);
                MessageBox.Show(
                    this,
                    message,
                    "设置",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return false;
            }

            _hotkeyModifiers = dialog.ShowModifiers;
            _hotkeyKey = dialog.ShowKey;
            _captureHotkeyModifiers = dialog.CaptureModifiers;
            _captureHotkeyKey = dialog.CaptureKey;
            _pinHotkeyModifiers = dialog.PinModifiers;
            _pinHotkeyKey = dialog.PinKey;
            _hotkeyText = HotkeyDialog.Describe(_hotkeyModifiers, _hotkeyKey);
            _captureHotkeyText = HotkeyDialog.Describe(
                _captureHotkeyModifiers,
                _captureHotkeyKey);
            _pinHotkeyText = HotkeyDialog.Describe(_pinHotkeyModifiers, _pinHotkeyKey);
        }

        _snipHideNote = dialog.HideNoteSetting;
        _snipSaveDirectory = dialog.SaveDirectorySetting;
        var saved = SaveSettings();
        SyncWindowAvailability();
        UpdateHotkeyUi();
        if (!saved)
        {
            SetStatus("设置已应用，但写入 settings.json 失败", error: true);
        }

        return saved;
    }

    private void SyncWindowAvailability()
    {
        if (_hotkeyRegistered)
        {
            if (ShowInTaskbar)
            {
                ShowInTaskbar = false;
            }
        }
        else if (!ShowInTaskbar)
        {
            ShowInTaskbar = true;
        }

        Text = _hotkeyRegistered
            ? "便签"
            : "便签（" + _hotkeyText + " 不可用）";
    }

    private void ChangeHotkey()
    {
        var previousModifiers = _hotkeyModifiers;
        var previousKey = _hotkeyKey;
        var wasTopMost = TopMost;

        if (_hotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(Handle, HotKeyId);
            _hotkeyRegistered = false;
        }

        TopMost = false;
        _suppressDeactivate = true;
        try
        {
            using var dialog = new HotkeyDialog(_hotkeyModifiers, _hotkeyKey, _dark)
            {
                Owner = this,
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            var requestedText = HotkeyDialog.Describe(dialog.Modifiers, dialog.KeyCode);
            if (!TryRegisterHotkey(dialog.Modifiers, dialog.KeyCode))
            {
                _status.ForeColor = Color.FromArgb(196, 92, 78);
                _status.Text = requestedText + " 注册失败，仍使用 " + _hotkeyText;
                MessageBox.Show(
                    this,
                    requestedText + " 注册失败，可能已被系统或其他程序占用。",
                    "更换快捷键",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            _status.ForeColor = _palette.Muted;
            _status.Text = "快捷键已更新：" + _hotkeyText;
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;

            if (!_hotkeyRegistered)
            {
                _hotkeyRegistered = NativeMethods.RegisterHotKey(
                    Handle,
                    HotKeyId,
                    previousModifiers,
                    previousKey);

                if (!_hotkeyRegistered)
                {
                    ShowInTaskbar = true;
                    Text = "便签（" + _hotkeyText + " 不可用）";
                }
            }
        }

        Activate();
        FocusActiveTab();
    }

    private bool TryRegisterHotkey(uint modifiers, uint key)
    {
        if (modifiers == _hotkeyModifiers && key == _hotkeyKey && _hotkeyRegistered)
        {
            return true;
        }

        if (_hotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(Handle, HotKeyId);
            _hotkeyRegistered = false;
        }

        if (NativeMethods.RegisterHotKey(Handle, HotKeyId, modifiers, key))
        {
            _hotkeyRegistered = true;
            _hotkeyModifiers = modifiers;
            _hotkeyKey = key;
            _hotkeyText = HotkeyDialog.Describe(modifiers, key);
            ShowInTaskbar = false;
            Text = "便签";
            SaveSettings();
            UpdateHotkeyUi();
            return true;
        }

        _hotkeyRegistered = NativeMethods.RegisterHotKey(
            Handle,
            HotKeyId,
            _hotkeyModifiers,
            _hotkeyKey);

        if (!_hotkeyRegistered)
        {
            ShowInTaskbar = true;
            Text = "便签（" + _hotkeyText + " 不可用）";
        }

        return false;
    }

    private void UpdateHotkeyUi()
    {
        _toolTip.SetToolTip(_settingsButton, SettingsToolTip);
        UpdateTrayText();
        UpdateSnipHotkeyUi();
    }

    private string SettingsToolTip =>
        "打开设置：呼出 " + _hotkeyText + "，截图 " + _captureHotkeyText
        + "（右键可快速调整）";

    private void UpdateTrayText()
    {
        if (_trayIcon is null)
        {
            return;
        }

        var text = "DeskNote 便签 · " + _hotkeyText
            + " · " + _captureHotkeyText + " 截图";
        _trayIcon.Text = text.Length <= 63
            ? text
            : text[..62] + "…";
    }

    private void NormalizeSnipHotkeys()
    {
        if (!SnipHotkeyRules.IsValid(_captureHotkeyModifiers, _captureHotkeyKey)
            || SameHotkey(
                _captureHotkeyModifiers,
                _captureHotkeyKey,
                _hotkeyModifiers,
                _hotkeyKey))
        {
            _captureHotkeyModifiers = 0;
            _captureHotkeyKey = NativeMethods.VkF1;
        }

        if (!SnipHotkeyRules.IsValid(_pinHotkeyModifiers, _pinHotkeyKey)
            || SameHotkey(
                _pinHotkeyModifiers,
                _pinHotkeyKey,
                _hotkeyModifiers,
                _hotkeyKey)
            || SameHotkey(
                _pinHotkeyModifiers,
                _pinHotkeyKey,
                _captureHotkeyModifiers,
                _captureHotkeyKey))
        {
            _pinHotkeyModifiers = 0;
            _pinHotkeyKey = NativeMethods.VkF3;
        }

        if (SameHotkey(
                _pinHotkeyModifiers,
                _pinHotkeyKey,
                _captureHotkeyModifiers,
                _captureHotkeyKey))
        {
            _pinHotkeyModifiers = NativeMethods.ModControl | NativeMethods.ModAlt;
            _pinHotkeyKey = NativeMethods.VkV;
        }
    }

    private void RegisterSnipHotkeys()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        _captureHotkeyRegistered = NativeMethods.RegisterHotKey(
            Handle,
            CaptureHotKeyId,
            _captureHotkeyModifiers,
            _captureHotkeyKey);
        _pinHotkeyRegistered = NativeMethods.RegisterHotKey(
            Handle,
            PinHotKeyId,
            _pinHotkeyModifiers,
            _pinHotkeyKey);
        UpdateSnipHotkeyUi();
    }

    private void UnregisterSnipHotkeys()
    {
        if (!IsHandleCreated)
        {
            _captureHotkeyRegistered = false;
            _pinHotkeyRegistered = false;
            return;
        }

        if (_captureHotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(Handle, CaptureHotKeyId);
            _captureHotkeyRegistered = false;
        }

        if (_pinHotkeyRegistered)
        {
            NativeMethods.UnregisterHotKey(Handle, PinHotKeyId);
            _pinHotkeyRegistered = false;
        }
    }

    private void UpdateSnipHotkeyUi()
    {
        if (_captureButton is null || _captureMenu is null)
        {
            return;
        }

        var captureHint = _captureHotkeyRegistered
            ? _captureHotkeyText
            : _captureHotkeyText + " 不可用";

        _toolTip.SetToolTip(
            _captureButton,
            "区域截图（" + captureHint + "）\n右键可贴图或更换快捷键");
        _captureMenuItem.ShortcutKeyDisplayString = _captureHotkeyText;
        _captureMenuItem.ToolTipText = _captureHotkeyRegistered
            ? "截取屏幕区域"
            : _captureHotkeyText + " 已被其他程序占用，仍可从按钮或托盘截图";
        _pinClipboardMenuItem.ShortcutKeyDisplayString = _pinHotkeyText;
        _pinClipboardMenuItem.ToolTipText = _pinHotkeyRegistered
            ? "把剪贴板中的图片贴到桌面"
            : _pinHotkeyText + " 已被其他程序占用，仍可从按钮或托盘贴图";

        if (_trayCaptureItem is not null)
        {
            _trayCaptureItem.ShortcutKeyDisplayString = _captureHotkeyText;
            _trayCaptureItem.ToolTipText = _captureHotkeyRegistered
                ? "截取屏幕区域"
                : _captureHotkeyText + " 已被其他程序占用，可从按钮或托盘截图";
        }

        if (_trayPinItem is not null)
        {
            _trayPinItem.ShortcutKeyDisplayString = _pinHotkeyText;
            _trayPinItem.ToolTipText = _pinHotkeyRegistered
                ? "把剪贴板中的图片贴到桌面"
                : _pinHotkeyText + " 已被其他程序占用，可从按钮或托盘贴图";
        }

        if (_trayIcon is not null)
        {
            UpdateTrayText();
        }
    }

    private void ConfigureSnipHotkeys()
    {
        if (_captureInProgress || _closing || HasModalDialogOpen())
        {
            return;
        }

        var previousCaptureModifiers = _captureHotkeyModifiers;
        var previousCaptureKey = _captureHotkeyKey;
        var previousPinModifiers = _pinHotkeyModifiers;
        var previousPinKey = _pinHotkeyKey;
        var wasTopMost = TopMost;
        var accepted = false;
        var captureModifiers = 0u;
        var captureKey = 0u;
        var pinModifiers = 0u;
        var pinKey = 0u;

        UnregisterSnipHotkeys();
        _suppressDeactivate = true;
        TopMost = false;
        try
        {
            using var dialog = new SnipHotkeyDialog(
                _captureHotkeyModifiers,
                _captureHotkeyKey,
                _pinHotkeyModifiers,
                _pinHotkeyKey,
                _hotkeyModifiers,
                _hotkeyKey,
                _dark)
            {
                Owner = this,
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                accepted = true;
                captureModifiers = dialog.CaptureModifiers;
                captureKey = dialog.CaptureKey;
                pinModifiers = dialog.PinModifiers;
                pinKey = dialog.PinKey;
            }
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;
            Activate();
            FocusActiveTab();
            if (!accepted)
            {
                RegisterSnipHotkeys();
                UpdateHotkeyUi();
            }
        }

        if (!accepted)
        {
            if (!_captureHotkeyRegistered || !_pinHotkeyRegistered)
            {
                SetStatus("截图快捷键暂时无法恢复，可能已被其他程序占用", error: true);
            }

            return;
        }

        var unchanged = SameHotkey(
                captureModifiers,
                captureKey,
                previousCaptureModifiers,
                previousCaptureKey)
            && SameHotkey(
                pinModifiers,
                pinKey,
                previousPinModifiers,
                previousPinKey);

        _captureHotkeyModifiers = captureModifiers;
        _captureHotkeyKey = captureKey;
        _pinHotkeyModifiers = pinModifiers;
        _pinHotkeyKey = pinKey;
        _captureHotkeyText = HotkeyDialog.Describe(captureModifiers, captureKey);
        _pinHotkeyText = HotkeyDialog.Describe(pinModifiers, pinKey);
        RegisterSnipHotkeys();

        if (_captureHotkeyRegistered && _pinHotkeyRegistered)
        {
            SaveSettings();
            UpdateHotkeyUi();
            SetStatus(unchanged
                ? "截图快捷键没有变化"
                : "截图快捷键已更新：" + _captureHotkeyText + " / " + _pinHotkeyText);
            return;
        }

        var failed = !_captureHotkeyRegistered
            ? _captureHotkeyText
            : _pinHotkeyText;
        UnregisterSnipHotkeys();
        _captureHotkeyModifiers = previousCaptureModifiers;
        _captureHotkeyKey = previousCaptureKey;
        _pinHotkeyModifiers = previousPinModifiers;
        _pinHotkeyKey = previousPinKey;
        _captureHotkeyText = HotkeyDialog.Describe(
            _captureHotkeyModifiers,
            _captureHotkeyKey);
        _pinHotkeyText = HotkeyDialog.Describe(_pinHotkeyModifiers, _pinHotkeyKey);
        RegisterSnipHotkeys();
        UpdateHotkeyUi();
        SetStatus(failed + " 注册失败，仍使用原快捷键", error: true);
        MessageBox.Show(
            this,
            failed + " 注册失败，可能已被其他程序占用。\n\n已继续使用原来的截图快捷键。",
            "截图快捷键",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
        Activate();
        FocusActiveTab();
    }

    private async Task StartScreenshotAsync()
    {
        if (_captureInProgress
            || _isComposing
            || _closing
            || IsDisposed
            || HasModalDialogOpen())
        {
            return;
        }

        _captureInProgress = true;
        var wasVisible = Visible;
        var previousForeground = NativeMethods.GetForegroundWindow();
        var wasForeground = previousForeground == Handle;
        var hideNote = _snipHideNote && wasVisible;
        var resumeAutoSync = false;
        var pinnedTopMostSuspended = false;
        try
        {
            SaveNote();
            resumeAutoSync = _autoSyncTimer.Enabled;
            _autoSyncTimer.Stop();
            if (hideNote)
            {
                _suppressDeactivate = true;
                try
                {
                    Hide();
                }
                finally
                {
                    _suppressDeactivate = false;
                }
            }

            await Task.Delay(hideNote ? 180 : 0);
            if (_closing || IsDisposed)
            {
                return;
            }

            SuspendPinnedTopMostGuard();
            pinnedTopMostSuspended = true;

            SnipResult? result;
            using (var screenshot = SnipService.CaptureVirtualScreen(out var screenBounds))
            using (var overlay = new ScreenCaptureOverlay(
                screenshot,
                screenBounds,
                _snipSaveDirectory))
            {
                overlay.ShowDialog();
                result = overlay.Result;
            }

            RestoreAfterCapture(hideNote, wasVisible, wasForeground, previousForeground);

            if (result is null || result.Action == SnipAction.Cancel)
            {
                return;
            }

            var image = result.TakeImage();
            try
            {
                switch (result.Action)
                {
                    case SnipAction.Copy:
                        if (image is null)
                        {
                            ShowSnipMessage("复制截图失败：截图数据为空", ToolTipIcon.Warning);
                        }
                        else if (SnipService.TryCopyToClipboard(image, out var copyError))
                        {
                            ShowSnipMessage("截图已复制到剪贴板");
                        }
                        else
                        {
                            ShowSnipMessage(
                                "复制截图失败：" + (copyError ?? "无法读取截图"),
                                ToolTipIcon.Warning);
                        }

                        break;
                    case SnipAction.Note:
                        if (image is null)
                        {
                            ShowSnipMessage("加入便签失败：截图数据为空", ToolTipIcon.Warning);
                        }
                        else
                        {
                            await InsertScreenshotAsync(image);
                        }

                        break;
                    case SnipAction.Pin:
                        if (image is not null
                            && TryShowPinnedImage(image, result.ScreenBounds))
                        {
                            image = null;
                        }

                        break;
                    case SnipAction.Save:
                        ShowSnipMessage("截图已保存：" + result.SavedPath);
                        break;
                }
            }
            finally
            {
                image?.Dispose();
            }
        }
        catch (Exception ex)
        {
            RestoreAfterCapture(hideNote, wasVisible, wasForeground, previousForeground);

            ShowSnipMessage("截图失败：" + ex.Message, ToolTipIcon.Warning);
        }
        finally
        {
            if (pinnedTopMostSuspended)
            {
                ResumePinnedTopMostGuard();
            }

            _captureInProgress = false;
            if (resumeAutoSync && !_closing && !IsDisposed)
            {
                ScheduleAutoSync();
            }
        }
    }

    private void PinClipboardImage()
    {
        if (_captureInProgress || _closing || IsDisposed || HasModalDialogOpen())
        {
            return;
        }

        try
        {
            var image = SnipService.TryReadClipboardImage(out var error);
            if (image is null)
            {
                ShowSnipMessage(
                    string.IsNullOrEmpty(error)
                        ? "剪贴板里没有图片。先截图或复制一张图片再试。"
                        : "读取剪贴板失败：" + error,
                    ToolTipIcon.Warning);
                return;
            }

            if (!TryShowPinnedImage(image, null))
            {
                image.Dispose();
            }
        }
        catch (Exception ex)
        {
            ShowSnipMessage("贴图失败：" + ex.Message, ToolTipIcon.Warning);
        }
    }

    private async Task InsertScreenshotAsync(Bitmap image)
    {
        await InsertImageAttachmentAsync(image, "截图", bringNoteToFront: true);
    }

    private async Task InsertClipboardImageAsync()
    {
        if (_closing || IsDisposed || HasModalDialogOpen())
        {
            return;
        }

        if (_attachmentBusy)
        {
            SetStatus("正在处理其他附件，请稍后再试", error: true);
            return;
        }

        var image = SnipService.TryReadClipboardImage(out var error);
        if (image is null)
        {
            SetStatus(
                "加入便签失败：" + (error ?? "剪贴板里没有图片。"),
                error: true);
            return;
        }

        try
        {
            await InsertImageAttachmentAsync(image, "粘贴图片", bringNoteToFront: false);
        }
        finally
        {
            image.Dispose();
        }
    }

    private async Task InsertImageAttachmentAsync(
        Bitmap image,
        string prefix,
        bool bringNoteToFront)
    {
        if (_closing || IsDisposed)
        {
            return;
        }

        if (_attachmentBusy)
        {
            ShowSnipMessage("正在处理其他附件，请稍后再试", ToolTipIcon.Warning);
            return;
        }

        _attachmentBusy = true;
        _attachButton.Enabled = false;
        try
        {
            if (bringNoteToFront)
            {
                ShowInFront();
            }

            SetStatus("正在把图片加入便签…");
            var attachment = await _attachmentStore.ImportImageAsync(
                image,
                SnipService.GetDefaultFileName(prefix),
                CancellationToken.None);
            if (_closing || IsDisposed)
            {
                return;
            }

            InsertAttachment(attachment);
            SaveNote();
            if (_dirty)
            {
                SetStatus("图片已加入界面，但保存失败，请重试", error: true);
                return;
            }

            SetStatus(
                _webDav.IsConfigured && _webDav.AutoSync
                    ? "图片已加入便签，正在自动同步…"
                    : "图片已加入便签：" + attachment.FileName);
        }
        catch (Exception ex) when (ex is AttachmentException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException
            or OutOfMemoryException)
        {
            if (!IsDisposed)
            {
                SetStatus("加入便签失败：" + ex.Message, error: true);
                ShowSnipMessage("加入便签失败：" + ex.Message, ToolTipIcon.Warning);
            }
        }
        finally
        {
            _attachmentBusy = false;
            if (!IsDisposed)
            {
                _attachButton.Enabled = true;
            }
        }
    }

    private bool TryShowPinnedImage(Bitmap image, Rectangle? bounds)
    {
        if (_closing || IsDisposed)
        {
            return false;
        }

        PinnedImageForm? pinned = null;
        try
        {
            pinned = new PinnedImageForm(image, _dark, bounds);
            pinned.FormClosed += (_, _) => _pinnedWindows.Remove(pinned);
            _pinnedWindows.Add(pinned);
            pinned.Show();
            return true;
        }
        catch
        {
            if (pinned is null)
            {
                image.Dispose();
            }
            else
            {
                _pinnedWindows.Remove(pinned);
                pinned.Dispose();
            }

            throw;
        }
    }

    private void ClosePinnedWindows()
    {
        foreach (var pinned in _pinnedWindows.ToArray())
        {
            pinned.Close();
        }

        _pinnedWindows.Clear();
    }

    private void SuspendPinnedTopMostGuard()
    {
        foreach (var pinned in _pinnedWindows.ToArray())
        {
            pinned.SuspendTopMostGuard();
        }
    }

    private void ResumePinnedTopMostGuard()
    {
        foreach (var pinned in _pinnedWindows.ToArray())
        {
            pinned.ResumeTopMostGuard();
        }
    }

    private void ShowSnipMessage(string text, ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (IsDisposed)
        {
            return;
        }

        if (Visible)
        {
            SetStatus(text, icon is ToolTipIcon.Warning or ToolTipIcon.Error);
        }

        _trayIcon.ShowBalloonTip(2400, "DeskNote", text, icon);
    }

    private static bool MatchesHotkey(Keys keyData, uint modifiers, uint key)
    {
        var actualKey = (uint)(keyData & Keys.KeyCode);
        var actualModifiers = 0u;
        if ((keyData & Keys.Control) != 0)
        {
            actualModifiers |= NativeMethods.ModControl;
        }

        if ((keyData & Keys.Alt) != 0)
        {
            actualModifiers |= NativeMethods.ModAlt;
        }

        if ((keyData & Keys.Shift) != 0)
        {
            actualModifiers |= NativeMethods.ModShift;
        }

        return actualKey == key && actualModifiers == modifiers;
    }

    private static bool SameHotkey(
        uint firstModifiers,
        uint firstKey,
        uint secondModifiers,
        uint secondKey) =>
        firstModifiers == secondModifiers && firstKey == secondKey;

    private bool HasModalDialogOpen()
    {
        foreach (Form form in Application.OpenForms)
        {
            if (form != this && form.Modal)
            {
                return true;
            }
        }

        return false;
    }

    private static void RestoreForegroundWindow(IntPtr window)
    {
        if (window == IntPtr.Zero)
        {
            return;
        }

        var foreground = NativeMethods.GetForegroundWindow();
        var foregroundThread = NativeMethods.GetWindowThreadProcessId(foreground, IntPtr.Zero);
        var currentThread = NativeMethods.GetCurrentThreadId();
        var attached = false;
        try
        {
            if (foregroundThread != 0 && foregroundThread != currentThread)
            {
                attached = NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);
            }

            NativeMethods.SetForegroundWindow(window);
        }
        finally
        {
            if (attached)
            {
                NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
            }
        }
    }

    private void RestoreAfterScreenshot(
        bool wasVisible,
        bool wasForeground,
        IntPtr previousForeground)
    {
        if (IsDisposed)
        {
            return;
        }

        if (wasVisible)
        {
            if (wasForeground)
            {
                ShowInFront();
                return;
            }

            ShowInBackground();
        }

        RestoreForegroundWindow(previousForeground);
    }

    private void RestoreAfterCapture(
        bool hideNote,
        bool wasVisible,
        bool wasForeground,
        IntPtr previousForeground)
    {
        if (hideNote)
        {
            RestoreAfterScreenshot(wasVisible, wasForeground, previousForeground);
            return;
        }

        RestoreForegroundWindow(previousForeground);
    }

    private void ShowInBackground()
    {
        _suppressShowInFront = true;
        _suppressDeactivate = true;
        try
        {
            Show();
            TopMost = false;
        }
        finally
        {
            _suppressDeactivate = false;
            _suppressShowInFront = false;
        }
    }

    private void ApplyTheme()
    {
        _palette = _dark ? DarkPalette : LightPalette;

        BackColor = _palette.Paper;
        _contentHost.BackColor = _palette.Paper;
        _editorHost.BackColor = _palette.Paper;
        _editorElementHost.BackColor = _palette.Paper;
        _editor.Background = ToBrush(_palette.Paper);
        _editor.Foreground = ToBrush(_palette.Ink);
        _editor.CaretBrush = ToBrush(_palette.Ink);
        _editor.Document.Foreground = ToBrush(_palette.Ink);
        ApplyScrollBarStyle();

        _hint.BackColor = _palette.Paper;
        _hint.ForeColor = _palette.Hint;

        _footer.BackColor = _palette.Footer;
        _status.BackColor = _palette.Footer;
        _status.ForeColor = _palette.Muted;
        _tabBar.BackColor = _palette.Paper;
        _clipboardView.ApplyTheme(_dark);
        ApplyTabAppearance();

        _themeButton.BackColor = _palette.Footer;
        _themeButton.ForeColor = _palette.Muted;
        _themeButton.FlatAppearance.MouseOverBackColor = _palette.Hover;
        _themeButton.FlatAppearance.MouseDownBackColor = _palette.Hover;
        _themeButton.Text = _dark ? "亮色" : "暗色";

        _settingsButton.BackColor = _palette.Footer;
        _settingsButton.ForeColor = _palette.Muted;
        _settingsButton.FlatAppearance.MouseOverBackColor = _palette.Hover;
        _settingsButton.FlatAppearance.MouseDownBackColor = _palette.Hover;

        _syncButton.BackColor = _palette.Footer;
        _syncButton.FlatAppearance.MouseOverBackColor = _palette.Hover;
        _syncButton.FlatAppearance.MouseDownBackColor = _palette.Hover;
        _attachButton.BackColor = _palette.Footer;
        _attachButton.ForeColor = _palette.Muted;
        _attachButton.FlatAppearance.MouseOverBackColor = _palette.Hover;
        _attachButton.FlatAppearance.MouseDownBackColor = _palette.Hover;
        _captureButton.BackColor = _palette.Footer;
        _captureButton.ForeColor = _palette.Muted;
        _captureButton.FlatAppearance.MouseOverBackColor = _palette.Hover;
        _captureButton.FlatAppearance.MouseDownBackColor = _palette.Hover;
        _syncMenu.BackColor = _palette.Paper;
        _syncMenu.ForeColor = _palette.Muted;
        foreach (ToolStripItem item in _syncMenu.Items)
        {
            item.ForeColor = _palette.Muted;
        }

        _captureMenu.BackColor = _palette.Paper;
        _captureMenu.ForeColor = _palette.Muted;
        foreach (ToolStripItem item in _captureMenu.Items)
        {
            item.ForeColor = _palette.Muted;
        }

        _settingsMenu.BackColor = _palette.Paper;
        _settingsMenu.ForeColor = _palette.Muted;
        foreach (ToolStripItem item in _settingsMenu.Items)
        {
            item.ForeColor = _palette.Muted;
        }

        _toolTip.SetToolTip(_themeButton, _dark ? "切换到亮色主题（Ctrl+T）" : "切换到暗色主题（Ctrl+T）");
        _toolTip.SetToolTip(_settingsButton, SettingsToolTip);
        UpdateSyncButton();
        UpdateSnipHotkeyUi();

        if (IsHandleCreated)
        {
            ApplyTitleBarTheme();
            ApplyEntryColors();
        }

        Invalidate(true);
    }

    private void ApplyTitleBarTheme()
    {
        var enabled = _dark ? 1 : 0;
        var result = NativeMethods.DwmSetWindowAttribute(
            Handle,
            NativeMethods.DwmUseImmersiveDarkMode,
            ref enabled,
            sizeof(int));

        if (result != 0)
        {
            enabled = _dark ? 1 : 0;
            NativeMethods.DwmSetWindowAttribute(
                Handle,
                NativeMethods.DwmUseImmersiveDarkModeLegacy,
                ref enabled,
                sizeof(int));
        }

        NativeMethods.SetWindowPos(
            Handle,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            NativeMethods.SwpNoMove
            | NativeMethods.SwpNoSize
            | NativeMethods.SwpNoZOrder
            | NativeMethods.SwpNoActivate
            | NativeMethods.SwpFrameChanged);
    }

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath));
                if (settings is not null)
                {
                    _dark = settings.Theme == "dark";
                    if (HotkeyDialog.IsValid(settings.HotkeyModifiers, settings.HotkeyKey))
                    {
                        _hotkeyModifiers = settings.HotkeyModifiers;
                        _hotkeyKey = settings.HotkeyKey;
                    }

                    if (SnipHotkeyRules.IsValid(
                            settings.CaptureHotkeyModifiers,
                            settings.CaptureHotkeyKey))
                    {
                        _captureHotkeyModifiers = settings.CaptureHotkeyModifiers;
                        _captureHotkeyKey = settings.CaptureHotkeyKey;
                    }

                    if (SnipHotkeyRules.IsValid(
                            settings.PinHotkeyModifiers,
                            settings.PinHotkeyKey))
                    {
                        _pinHotkeyModifiers = settings.PinHotkeyModifiers;
                        _pinHotkeyKey = settings.PinHotkeyKey;
                    }

                    _snipHideNote = settings.SnipHideNote;
                    _snipSaveDirectory = settings.SnipSaveDirectory ?? string.Empty;
                    _webDav = settings.WebDav ?? new WebDavSettings();
                    _webDav.PendingAttachmentDeletions ??= [];
                }
            }
        }
        catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
        {
        }

        NormalizeSnipHotkeys();
        _hotkeyText = HotkeyDialog.Describe(_hotkeyModifiers, _hotkeyKey);
        _captureHotkeyText = HotkeyDialog.Describe(_captureHotkeyModifiers, _captureHotkeyKey);
        _pinHotkeyText = HotkeyDialog.Describe(_pinHotkeyModifiers, _pinHotkeyKey);
    }

    private bool SaveSettings()
    {
        try
        {
            WriteSettings();
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            _status.ForeColor = Color.FromArgb(196, 92, 78);
            _status.Text = "保存设置失败：" + ex.Message;
            return false;
        }
    }

    private void PersistSyncSettings()
    {
        if (InvokeRequired)
        {
            Invoke(new Action(PersistSyncSettings));
            return;
        }

        // Unlike the UI save, failure must stop publication before cleanup work can be lost.
        WriteSettings();
    }

    private void WriteSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        var json = JsonSerializer.Serialize(
            new AppSettings
            {
                Theme = _dark ? "dark" : "light",
                HotkeyModifiers = _hotkeyModifiers,
                HotkeyKey = _hotkeyKey,
                CaptureHotkeyModifiers = _captureHotkeyModifiers,
                CaptureHotkeyKey = _captureHotkeyKey,
                PinHotkeyModifiers = _pinHotkeyModifiers,
                PinHotkeyKey = _pinHotkeyKey,
                SnipHideNote = _snipHideNote,
                SnipSaveDirectory = _snipSaveDirectory,
                WebDav = _webDav,
            },
            new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(_settingsPath + ".tmp", json);
        File.Move(_settingsPath + ".tmp", _settingsPath, overwrite: true);
    }

    private void ToggleWindow()
    {
        if (Visible && ContainsFocus)
        {
            HideToBack();
            return;
        }

        ShowInFront();
    }

    internal void ActivateFromLaunch()
    {
        if (!_closing && !IsDisposed && !Disposing)
        {
            ShowInFront();
        }
    }

    private void ShowInFront()
    {
        var wasVisible = Visible;
        _suppressDeactivate = true;
        try
        {
            if (!Visible)
            {
                Show();
            }

            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }

            TopMost = true;
            ForceForeground();
            FocusActiveTab();
        }
        finally
        {
            _suppressDeactivate = false;
        }

        if (!wasVisible || _foregroundSyncPending)
        {
            _foregroundSyncPending = false;
            ScheduleAutoSync();
        }
    }

    private void HideToBack()
    {
        _suppressDeactivate = true;
        try
        {
            SaveNote();
            Hide();
        }
        finally
        {
            _suppressDeactivate = false;
        }
    }

    private void ForceForeground()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        var foregroundThread = NativeMethods.GetWindowThreadProcessId(foreground, IntPtr.Zero);
        var currentThread = NativeMethods.GetCurrentThreadId();
        var attached = false;

        try
        {
            if (foregroundThread != 0 && foregroundThread != currentThread)
            {
                attached = NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);
            }

            NativeMethods.SetWindowPos(
                Handle,
                NativeMethods.HwndTopMost,
                0,
                0,
                0,
                0,
                NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpShowWindow);

            NativeMethods.SetForegroundWindow(Handle);
            Activate();
        }
        finally
        {
            if (attached)
            {
                NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
            }
        }
    }

    private void MarkDirty()
    {
        _dirty = GetEditorText() != _savedText;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void OnCompositionStarted(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        _isComposing = true;
        _compositionVersion++;
        _saveTimer.Stop();
        _autoSyncTimer.Stop();
    }

    private void OnCompositionCompleted(object sender, System.Windows.Input.TextCompositionEventArgs e) =>
        ScheduleCompositionCompletion();

    private void ScheduleCompositionCompletion()
    {
        if (!_isComposing)
        {
            return;
        }

        var version = ++_compositionVersion;
        // PreviewTextInput runs before WPF commits the composition to the document.
        _editor.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsDisposed || version != _compositionVersion)
            {
                return;
            }

            _isComposing = false;
            MarkDirty();
            ScheduleDocumentWidthUpdate();
            ScheduleAutoSync();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void LoadNote()
    {
        _loading = true;
        try
        {
            if (File.Exists(_notePath))
            {
                SetEditorText(File.ReadAllText(_notePath));
                _dirty = false;
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            _status.ForeColor = Color.FromArgb(196, 92, 78);
            _status.Text = "读取便签失败：" + ex.Message;
        }
        finally
        {
            _loading = false;
        }

        _savedText = GetEditorText();
        UpdateHint();
        ApplyEntryColors();
    }

    private void SaveNote()
    {
        if (!_dirty || (_isComposing && !_closing))
        {
            return;
        }

        try
        {
            var directory = Path.GetDirectoryName(_notePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var text = GetEditorText();
            File.WriteAllText(_notePath, NormalizeNewLines(text));
            _savedText = text;
            _dirty = false;
            _status.ForeColor = _palette.Muted;
            _status.Text = "已保存 " + DateTime.Now.ToString("HH:mm:ss") + " · " + _hotkeyText + " 呼出";
            ScheduleAutoSync();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            _status.ForeColor = Color.FromArgb(196, 92, 78);
            _status.Text = "保存失败：" + ex.Message;
        }
    }

    private async Task AddAttachmentAsync()
    {
        if (_attachmentBusy)
        {
            return;
        }

        string? selectedPath = null;
        var wasTopMost = TopMost;
        _suppressDeactivate = true;
        TopMost = false;
        try
        {
            selectedPath = AttachmentPicker.Choose(this, "选择图片或文件");
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;
            Activate();
            FocusActiveTab();
        }

        if (string.IsNullOrEmpty(selectedPath))
        {
            return;
        }

        _attachmentBusy = true;
        _attachButton.Enabled = false;
        try
        {
            SetStatus("正在保存附件…");
            var attachment = await _attachmentStore
                .ImportAsync(selectedPath, CancellationToken.None);
            if (_closing || IsDisposed)
            {
                return;
            }

            InsertAttachment(attachment);
            SaveNote();
            if (_dirty)
            {
                SetStatus("附件已加入界面，但保存失败，请重试", error: true);
                return;
            }

            SetStatus(
                _webDav.IsConfigured && _webDav.AutoSync
                    ? "已添加附件：" + attachment.FileName + "，正在自动同步…"
                    : "已添加附件：" + attachment.FileName);
        }
        catch (Exception ex) when (ex is AttachmentException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            if (IsDisposed)
            {
                return;
            }

            SetStatus("添加附件失败：" + ex.Message, error: true);
            ShowSyncMessage(ex.Message, "添加附件", MessageBoxIcon.Warning);
        }
        finally
        {
            _attachmentBusy = false;
            if (!IsDisposed)
            {
                _attachButton.Enabled = true;
            }
        }
    }

    private void InsertAttachment(AttachmentRef attachment)
    {
        var paragraph = CreateAttachmentParagraph(attachment);
        var blocks = _editor.Document.Blocks;
        var current = _editor.CaretPosition.Paragraph;
        if (current is null)
        {
            blocks.Add(paragraph);
        }
        else
        {
            var currentText = GetParagraphText(current)
                .Replace("\uFFFC", string.Empty)
                .Trim();
            var replaceEmptyLine = currentText.Length == 0 && GetAttachment(current) is null;
            blocks.InsertAfter(current, paragraph);
            if (replaceEmptyLine)
            {
                blocks.Remove(current);
            }
        }

        ApplyEntryColors();
        _editor.CaretPosition = paragraph.ContentEnd;
        _editor.Focus();
        paragraph.BringIntoView();
        MarkDirty();
    }

    private async Task OpenAttachmentAsync(AttachmentRef attachment)
    {
        try
        {
            SaveNote();
            var localValid = await _attachmentStore
                .HasValidCopyAsync(attachment, verifyHash: true, CancellationToken.None);
            if (!localValid)
            {
                if (!_webDav.IsConfigured)
                {
                    SetStatus("附件尚未下载到本机，请先配置并启用云同步", error: true);
                    ShowSyncMessage(
                        "这个附件只存在于远端，当前没有可用的本地副本。",
                        "打开附件",
                        MessageBoxIcon.Warning);
                    return;
                }

                if (_syncInProgress)
                {
                    SetStatus("云同步正在进行，附件稍后可用，请再点一次", error: true);
                    return;
                }

                SetStatus("正在下载附件…");
                var service = new WebDavSyncService(_webDav, _attachmentStore);
                await service.EnsureAttachmentDownloadedAsync(
                    attachment,
                    CancellationToken.None);
            }

            if (_closing || IsDisposed)
            {
                return;
            }

            var path = _attachmentStore.GetLocalPath(attachment);
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                WorkingDirectory = Path.GetDirectoryName(path) ?? _appDirectory,
                UseShellExecute = true,
            });
            SetStatus("已打开附件：" + attachment.FileName);
        }
        catch (Exception ex) when (ex is AttachmentException
            or WebDavException
            or IOException
            or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception
            or InvalidOperationException)
        {
            if (IsDisposed)
            {
                return;
            }

            SetStatus("打开附件失败：" + ex.Message, error: true);
            ShowSyncMessage(ex.Message, "打开附件", MessageBoxIcon.Warning);
        }
    }

    private async Task EditAttachmentAsync(WpfButton button, WpfParagraph paragraph)
    {
        if (_attachmentBusy)
        {
            return;
        }

        if (_syncInProgress)
        {
            SetStatus("正在同步，请稍后再编辑附件", error: true);
            return;
        }

        var original = GetAttachment(button);
        if (original is null)
        {
            return;
        }

        var accepted = false;
        var editedName = string.Empty;
        string? replacementPath = null;
        var wasTopMost = TopMost;
        _suppressDeactivate = true;
        TopMost = false;
        try
        {
            using var dialog = new AttachmentEditDialog(original, _dark)
            {
                Owner = this,
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                accepted = true;
                editedName = dialog.FileNameSetting;
                replacementPath = dialog.ReplacementPath;
            }
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;
            Activate();
            FocusActiveTab();
        }

        if (!accepted || string.IsNullOrWhiteSpace(editedName))
        {
            return;
        }

        _attachmentBusy = true;
        _attachButton.Enabled = false;
        try
        {
            AttachmentRef updated;
            AttachmentRef? importedAliasSource = null;
            if (!string.IsNullOrEmpty(replacementPath))
            {
                SetStatus("正在替换附件…");
                var imported = await _attachmentStore
                    .ImportAsync(replacementPath, CancellationToken.None);
                updated = imported.WithFileName(editedName);
                if (!string.Equals(
                        updated.RelativePath,
                        imported.RelativePath,
                        StringComparison.Ordinal))
                {
                    _attachmentStore.CopyLocal(imported, updated);
                    importedAliasSource = imported;
                }
            }
            else
            {
                updated = original.WithFileName(editedName);
                if (string.Equals(
                        updated.RelativePath,
                        original.RelativePath,
                        StringComparison.Ordinal))
                {
                    SetStatus("附件没有变化");
                    return;
                }

                SetStatus("正在更新附件…");
                if (!await _attachmentStore
                        .HasValidCopyAsync(original, verifyHash: true, CancellationToken.None))
                {
                    if (!_webDav.IsConfigured)
                    {
                        throw new AttachmentException("附件文件不在本机，暂时无法修改名称。");
                    }

                    var service = new WebDavSyncService(_webDav, _attachmentStore);
                    await service.EnsureAttachmentDownloadedAsync(
                        original,
                        CancellationToken.None);
                }

                _attachmentStore.CopyLocal(original, updated);
            }

            if (_closing || IsDisposed)
            {
                return;
            }

            UpdateAttachmentButton(button, updated);
            MarkDirty();
            SaveNote();
            ApplyEntryColors();
            UpdateHint();
            if (_dirty)
            {
                SetStatus("附件已在界面更新，但保存失败，未清理旧文件", error: true);
                return;
            }

            if (!string.Equals(
                updated.RelativePath,
                original.RelativePath,
                StringComparison.Ordinal))
            {
                if (!IsLocalAttachmentPathReferenced(original))
                {
                    _attachmentStore.DeleteLocal(original);
                }

                if (!IsRemoteAttachmentPathReferenced(original))
                {
                    QueueRemoteAttachmentDeletion(original);
                }
            }

            if (importedAliasSource is not null
                && !IsLocalAttachmentPathReferenced(importedAliasSource))
            {
                _attachmentStore.DeleteLocal(importedAliasSource);
            }

            SetStatus(
                _webDav.IsConfigured && _webDav.AutoSync
                    ? "已更新附件：" + updated.FileName + "，正在自动同步…"
                    : "已更新附件：" + updated.FileName);
            paragraph.BringIntoView();
        }
        catch (Exception ex) when (ex is AttachmentException
            or WebDavException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            if (IsDisposed)
            {
                return;
            }

            SetStatus("编辑附件失败：" + ex.Message, error: true);
            ShowSyncMessage(ex.Message, "编辑附件", MessageBoxIcon.Warning);
        }
        finally
        {
            _attachmentBusy = false;
            if (!IsDisposed)
            {
                _attachButton.Enabled = true;
                _editor.Focus();
            }
        }
    }

    private void DeleteAttachment(WpfButton button, WpfParagraph paragraph)
    {
        if (_attachmentBusy)
        {
            return;
        }

        if (_syncInProgress)
        {
            SetStatus("正在同步，请稍后再删除附件", error: true);
            return;
        }

        var attachment = GetAttachment(button);
        if (attachment is null)
        {
            return;
        }

        var cloudHint = _webDav.IsConfigured
            ? "\n已启用云同步时，云端文件会在下次成功同步后清理。"
            : string.Empty;
        if (!ConfirmAttachmentDeletion(attachment, cloudHint))
        {
            return;
        }

        var extraText = GetParagraphText(paragraph)
            .Replace("\uFFFC", string.Empty)
            .Trim();
        var blocks = _editor.Document.Blocks;
        WpfParagraph? preservedText = null;
        if (extraText.Length > 0)
        {
            preservedText = new WpfParagraph(new WpfRun(extraText))
            {
                Margin = new WpfThickness(0),
                Padding = new WpfThickness(0),
            };
            blocks.InsertAfter(paragraph, preservedText);
        }

        blocks.Remove(paragraph);
        if (!blocks.OfType<WpfParagraph>().Any())
        {
            var empty = new WpfParagraph
            {
                Margin = new WpfThickness(0),
                Padding = new WpfThickness(0),
            };
            blocks.Add(empty);
        }

        MarkDirty();
        SaveNote();
        ApplyEntryColors();
        UpdateHint();
        if (_dirty)
        {
            _editor.CaretPosition = preservedText?.ContentStart ?? _editor.Document.ContentEnd;
            _editor.Focus();
            SetStatus("附件已从界面移除，但保存失败，未清理附件文件", error: true);
            return;
        }

        var remoteReferenced = IsRemoteAttachmentPathReferenced(attachment);
        var localReferenced = IsLocalAttachmentPathReferenced(attachment);
        if (!localReferenced)
        {
            _attachmentStore.DeleteLocal(attachment);
        }

        if (!remoteReferenced)
        {
            QueueRemoteAttachmentDeletion(attachment);
        }

        _editor.CaretPosition = preservedText?.ContentStart ?? _editor.Document.ContentEnd;
        _editor.Focus();
        SetStatus("已删除附件：" + attachment.FileName);
    }

    private bool ConfirmAttachmentDeletion(AttachmentRef attachment, string cloudHint)
    {
        var wasTopMost = TopMost;
        _suppressDeactivate = true;
        TopMost = false;
        try
        {
            return MessageBox.Show(
                this,
                "删除附件「" + attachment.FileName + "」？\n\n"
                + "这会从便签移除图标并清理本机缓存。" + cloudHint,
                "删除附件",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;
            Activate();
            FocusActiveTab();
        }
    }

    private bool IsLocalAttachmentPathReferenced(AttachmentRef attachment)
    {
        return AttachmentRef.FindAll(GetEditorText()).Any(
            item => _attachmentStore.LocalPathsEqual(item, attachment));
    }

    private bool IsRemoteAttachmentPathReferenced(AttachmentRef attachment)
    {
        return AttachmentRef.FindAll(GetEditorText()).Any(
            item => string.Equals(
                item.RelativePath,
                attachment.RelativePath,
                StringComparison.Ordinal));
    }

    private void QueueRemoteAttachmentDeletion(AttachmentRef attachment)
    {
        if (!_webDav.IsConfigured)
        {
            return;
        }

        _webDav.QueueAttachmentDeletion(attachment.RelativePath);
        SaveSettings();
    }

    private void OpenWebDavSettings()
    {
        if (_syncInProgress)
        {
            return;
        }

        if (!Visible)
        {
            ShowInFront();
        }

        if (_syncInProgress)
        {
            return;
        }

        var storedPassword = SecretProtector.Unprotect(_webDav.PasswordProtected);
        var passwordUnreadable = !string.IsNullOrEmpty(_webDav.PasswordProtected)
            && string.IsNullOrEmpty(storedPassword);
        var previous = _webDav.Clone();
        var previousPassword = storedPassword;
        var accepted = false;
        var wasTopMost = TopMost;
        _suppressDeactivate = true;
        TopMost = false;

        try
        {
            using var dialog = new WebDavSettingsDialog(_webDav, storedPassword, _dark)
            {
                Owner = this,
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            accepted = true;
            var connectionChanged = passwordUnreadable
                || !string.Equals(previous.Url.Trim(), dialog.UrlSetting, StringComparison.Ordinal)
                || !string.Equals(previous.UserName, dialog.UserNameSetting, StringComparison.Ordinal)
                || !string.Equals(previousPassword, dialog.PasswordSetting, StringComparison.Ordinal);

            string? protectedPassword = null;
            if (connectionChanged)
            {
                try
                {
                    protectedPassword = SecretProtector.Protect(dialog.PasswordSetting);
                }
                catch (Exception ex) when (ex is CryptographicException or FormatException)
                {
                    ShowSyncMessage(
                        "无法使用 Windows 凭据保护保存密码：" + ex.Message,
                        "云同步设置",
                        MessageBoxIcon.Warning);
                    return;
                }
            }

            _webDav.Enabled = dialog.EnabledSetting;
            _webDav.AutoSync = dialog.AutoSyncSetting;
            _webDav.Url = dialog.UrlSetting;
            _webDav.UserName = dialog.UserNameSetting;

            if (connectionChanged)
            {
                _webDav.PasswordProtected = protectedPassword ?? string.Empty;
                _webDav.PendingAttachmentDeletions.Clear();
                _webDav.ResetSyncState();
            }
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;
            Activate();
            FocusActiveTab();
        }

        if (!accepted)
        {
            return;
        }

        SaveSettings();
        UpdateSyncButton();
        if (_webDav.IsConfigured)
        {
            _ = SyncNowAsync(manual: true);
        }
        else
        {
            SetStatus("云同步已关闭");
        }
    }

    private async Task SyncNowAsync(bool manual)
    {
        if (_isComposing)
        {
            if (manual)
            {
                SetStatus("请完成输入后再同步");
            }

            return;
        }

        if (_syncInProgress)
        {
            if (!manual)
            {
                _syncQueued = true;
            }
            else
            {
                SetStatus("正在同步，请稍候…");
            }

            return;
        }

        if (manual && !Visible)
        {
            ShowInFront();
        }

        if (!_webDav.IsConfigured)
        {
            if (manual)
            {
                SetStatus("尚未配置云同步");
                OpenWebDavSettings();
            }

            return;
        }

        var localText = GetEditorText();
        var localCanonical = WebDavSyncService.Canonicalize(localText);
        _syncInProgress = true;
        UpdateSyncButton();
        SetStatus("正在同步…");

        try
        {
            var service = new WebDavSyncService(_webDav, _attachmentStore, PersistSyncSettings);
            var allowConflictPrompt = manual || Visible || !_startHidden;
            var result = await service.SyncAsync(
                localText,
                info => ShowConflictDialogOnUiThread(info, allowConflictPrompt),
                CancellationToken.None);

            if (IsDisposed)
            {
                return;
            }

            switch (result.Status)
            {
                case WebDavSyncStatus.Uploaded:
                    SetStatus("已上传 " + DateTime.Now.ToString("HH:mm:ss"));
                    break;
                case WebDavSyncStatus.Downloaded:
                    if (_isComposing || !string.Equals(
                            WebDavSyncService.Canonicalize(GetEditorText()),
                            localCanonical,
                            StringComparison.Ordinal))
                    {
                        _webDav.ResetSyncState();
                        SetStatus("同步期间内容有变化，请再次同步以处理冲突", error: true);
                    }
                    else
                    {
                        ApplyRemoteNote(result.Text ?? string.Empty);
                        SetStatus("已下载远端内容 " + DateTime.Now.ToString("HH:mm:ss"));
                    }

                    break;
                case WebDavSyncStatus.UpToDate:
                    SetStatus("已是最新 " + DateTime.Now.ToString("HH:mm:ss"));
                    break;
                case WebDavSyncStatus.Conflict:
                    SetStatus("同步冲突，点击「云同步」处理", error: true);
                    break;
                case WebDavSyncStatus.NotConfigured:
                    SetStatus("尚未配置云同步");
                    break;
                case WebDavSyncStatus.Failed:
                    SetStatus("同步失败：" + result.Message, error: true);
                    if (manual)
                    {
                        ShowSyncMessage(
                            result.Message ?? "同步失败，请检查设置和网络。",
                            "云同步失败",
                            MessageBoxIcon.Warning);
                    }

                    break;
            }

            if (!string.IsNullOrEmpty(result.Warning))
            {
                SetStatus(result.Warning, error: true);
                if (manual)
                {
                    ShowSyncMessage(
                        result.Warning,
                        "附件同步",
                        MessageBoxIcon.Warning);
                }
            }

            SaveSettings();
        }
        finally
        {
            _syncInProgress = false;
            if (!IsDisposed)
            {
                UpdateSyncButton();
            }

            if (_syncQueued && !_closing && !IsDisposed)
            {
                _syncQueued = false;
                ScheduleAutoSync();
            }
        }
    }

    private ConflictResolution ShowConflictDialogOnUiThread(ConflictInfo info, bool allowPrompt)
    {
        if (!allowPrompt || IsDisposed || !IsHandleCreated)
        {
            return ConflictResolution.Cancel;
        }

        if (InvokeRequired)
        {
            try
            {
                var result = Invoke(
                    new Func<ConflictInfo, bool, ConflictResolution>(ShowConflictDialogOnUiThread),
                    info,
                    allowPrompt);
                return result is ConflictResolution resolution
                    ? resolution
                    : ConflictResolution.Cancel;
            }
            catch (InvalidOperationException)
            {
                return ConflictResolution.Cancel;
            }
        }

        return ShowConflictDialog(info, allowPrompt: Visible);
    }

    private ConflictResolution ShowConflictDialog(ConflictInfo info, bool allowPrompt)
    {
        if (!allowPrompt || _isComposing)
        {
            return ConflictResolution.Cancel;
        }

        var wasTopMost = TopMost;
        _suppressDeactivate = true;
        TopMost = false;

        try
        {
            using var dialog = new SyncConflictDialog(
                info.LocalText,
                info.RemoteText,
                info.RemoteLastModified,
                _dark)
            {
                Owner = this,
            };
            dialog.ShowDialog(this);
            return dialog.Resolution;
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;
            Activate();
            FocusActiveTab();
        }
    }

    private void ApplyRemoteNote(string text)
    {
        _loading = true;
        try
        {
            SetEditorText(text);
            _savedText = GetEditorText();
            _dirty = false;

            var directory = Path.GetDirectoryName(_notePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_notePath, NormalizeNewLines(text));
            UpdateHint();
            ApplyEntryColors();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _webDav.ResetSyncState();
            SetStatus("同步已下载，但写入本地失败：" + ex.Message, error: true);
        }
        finally
        {
            _loading = false;
        }
    }

    private void ScheduleAutoSync()
    {
        if (_closing || !_webDav.IsConfigured || !_webDav.AutoSync)
        {
            return;
        }

        _autoSyncTimer.Stop();
        _autoSyncTimer.Start();
    }

    private void UpdateSyncButton()
    {
        _syncButton.Text = _syncInProgress ? "同步中" : "云同步";
        _syncButton.Cursor = _syncInProgress ? Cursors.WaitCursor : Cursors.Hand;
        _syncButton.ForeColor = _syncInProgress || !_webDav.IsConfigured
            ? _palette.Muted
            : _palette.Ink;
        _toolTip.SetToolTip(
            _syncButton,
            _syncInProgress
                ? "正在同步…"
                : _webDav.IsConfigured
                    ? "点击立即同步；右键打开设置（Ctrl+Shift+S）"
                    : "设置 WebDAV 云同步");
    }

    private void SetStatus(string text, bool error = false)
    {
        _status.ForeColor = error ? Color.FromArgb(196, 92, 78) : _palette.Muted;
        _status.Text = text;
    }

    private void ShowSyncMessage(string text, string caption, MessageBoxIcon icon)
    {
        var wasTopMost = TopMost;
        _suppressDeactivate = true;
        TopMost = false;

        try
        {
            MessageBox.Show(this, text, caption, MessageBoxButtons.OK, icon);
        }
        finally
        {
            _suppressDeactivate = false;
            TopMost = wasTopMost;
            Activate();
            FocusActiveTab();
        }
    }

    private void ApplyEntryColors()
    {
        if (_editor.Document is null || _isComposing || _applyingEntryColors)
        {
            return;
        }

        var paragraphs = _editor.Document.Blocks.OfType<WpfParagraph>().ToList();
        var signatureBuilder = new StringBuilder();
        foreach (var paragraph in paragraphs)
        {
            var attachment = GetAttachment(paragraph);
            var visibleText = GetParagraphText(paragraph)
                .Replace("\uFFFC", string.Empty);
            signatureBuilder
                .Append(attachment?.ToMarker() ?? string.Empty)
                .Append('\u001E')
                .Append(visibleText.Trim().Length == 0 ? '0' : '1')
                .Append('\u001F');
        }

        signatureBuilder.Append(_dark ? 'd' : 'l');
        var signature = signatureBuilder.ToString();
        if (signature == _colorSignature)
        {
            return;
        }

        _colorSignature = signature;

        var entryIndex = 0;
        var viewState = CaptureEditorViewState();

        _applyingEntryColors = true;
        try
        {
            foreach (var paragraph in paragraphs)
            {
                var attachment = GetAttachment(paragraph);
                var line = GetParagraphText(paragraph).Replace("\uFFFC", string.Empty).Trim();
                if (line.Length == 0 && attachment is null)
                {
                    paragraph.Background = null;
                    paragraph.Margin = new WpfThickness(0);
                    continue;
                }

                var variant = entryIndex++ % _palette.Tints.Length;
                paragraph.Background = ToBrush(_palette.Tints[variant]);
                paragraph.Foreground = ToBrush(_palette.EntryInks[variant]);
                paragraph.FontSize = EntrySizes[variant];
                paragraph.Margin = new WpfThickness(0, 12, 0, 0);
            }
        }
        finally
        {
            _applyingEntryColors = false;
        }

        UpdateDocumentWidth();
        RestoreEditorViewState(viewState);
    }

    private void UpdateDocumentWidth()
    {
        if (IsDisposed || _closing || _editor.Document is null || _isComposing)
        {
            return;
        }

        var maxWidth = 0.0;
        var typeface = new WpfTypeface(
            _editor.FontFamily,
            _editor.FontStyle,
            _editor.FontWeight,
            _editor.FontStretch);
        var pixelsPerDip = WpfVisualTreeHelper.GetDpi(_editor).PixelsPerDip;

        foreach (var paragraph in _editor.Document.Blocks.OfType<WpfParagraph>())
        {
            var fontSize = paragraph.FontSize;
            if (double.IsNaN(fontSize) || fontSize <= 0)
            {
                fontSize = _editor.FontSize;
            }

            if (GetAttachment(paragraph) is not null)
            {
                foreach (var container in paragraph.Inlines.OfType<WpfInlineUIContainer>())
                {
                    if (container.Child is WpfButton attachmentButton)
                    {
                        attachmentButton.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                        maxWidth = Math.Max(maxWidth, attachmentButton.DesiredSize.Width);
                    }
                }
            }

            foreach (var line in GetParagraphText(paragraph).Split('\n'))
            {
                var visibleLine = line.Replace("\uFFFC", string.Empty);
                if (visibleLine.Length == 0)
                {
                    continue;
                }

                var formatted = new WpfFormattedText(
                    visibleLine,
                    CultureInfo.CurrentUICulture,
                    WpfFlowDirection.LeftToRight,
                    typeface,
                    fontSize,
                    WpfBrushes.Black,
                    pixelsPerDip);
                maxWidth = Math.Max(maxWidth, formatted.WidthIncludingTrailingWhitespace);
            }
        }

        var width = Math.Max(GetEditorViewportWidth(), maxWidth + 28);
        var currentWidth = _editor.Document.PageWidth;
        var isEditing = _editor.IsKeyboardFocusWithin;

        if (!double.IsNaN(currentWidth))
        {
            var withinTolerance = Math.Abs(currentWidth - width) <= 2;
            var withinEditingReserve = isEditing
                && width < currentWidth
                && width >= currentWidth - DocumentWidthGrowthReserve;
            if (withinTolerance || withinEditingReserve)
            {
                return;
            }

            if (isEditing && width > currentWidth)
            {
                width = Math.Max(width, currentWidth + DocumentWidthGrowthReserve);
            }
        }

        if (double.IsNaN(currentWidth) || Math.Abs(currentWidth - width) > 2)
        {
            var viewState = CaptureEditorViewState();
            _editor.Document.PageWidth = width;
            RestoreEditorViewState(viewState);
        }
    }

    private void ScheduleDocumentWidthUpdate()
    {
        if (_documentWidthUpdateQueued)
        {
            return;
        }

        _documentWidthUpdateQueued = true;
        _editor.Dispatcher.BeginInvoke(new Action(() =>
        {
            _documentWidthUpdateQueued = false;
            UpdateDocumentWidth();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private double GetEditorViewportWidth()
    {
        if (GetEditorScrollViewer() is { } viewer
            && viewer.ViewportWidth > 0)
        {
            return viewer.ViewportWidth;
        }

        return Math.Max(_editor.ActualWidth, 240);
    }

    private WpfScrollViewer? GetEditorScrollViewer() =>
        _editor.Template?.FindName("PART_ContentHost", _editor) as WpfScrollViewer;

    private EditorViewState CaptureEditorViewState()
    {
        var viewer = GetEditorScrollViewer();
        return new EditorViewState(
            viewer,
            viewer?.HorizontalOffset ?? 0,
            viewer?.VerticalOffset ?? 0);
    }

    private void RestoreEditorViewState(EditorViewState state)
    {
        if (state.Viewer is null)
        {
            return;
        }

        _editor.UpdateLayout();
        state.Viewer.UpdateLayout();
        state.Viewer.ScrollToHorizontalOffset(state.HorizontalOffset);
        state.Viewer.ScrollToVerticalOffset(state.VerticalOffset);
        EnsureCaretVisible(state.Viewer);
    }

    private void EnsureCaretVisible(WpfScrollViewer viewer)
    {
        if (!_editor.IsKeyboardFocusWithin
            || viewer.ViewportWidth <= 0
            || viewer.ViewportHeight <= 0)
        {
            return;
        }

        var caret = _editor.CaretPosition.GetCharacterRect(
            System.Windows.Documents.LogicalDirection.Forward);
        if (caret.IsEmpty)
        {
            return;
        }

        const double padding = 6;
        var horizontal = viewer.HorizontalOffset;
        var vertical = viewer.VerticalOffset;

        if (caret.Right > viewer.ViewportWidth - padding)
        {
            horizontal += caret.Right - viewer.ViewportWidth + padding;
        }
        else if (caret.Left < padding)
        {
            horizontal = Math.Max(0, horizontal + caret.Left - padding);
        }

        if (caret.Bottom > viewer.ViewportHeight - padding)
        {
            vertical += caret.Bottom - viewer.ViewportHeight + padding;
        }
        else if (caret.Top < padding)
        {
            vertical = Math.Max(0, vertical + caret.Top - padding);
        }

        if (Math.Abs(horizontal - viewer.HorizontalOffset) > 0.5)
        {
            viewer.ScrollToHorizontalOffset(horizontal);
        }

        if (Math.Abs(vertical - viewer.VerticalOffset) > 0.5)
        {
            viewer.ScrollToVerticalOffset(vertical);
        }
    }

    private WpfDocument CreateDocument(string text)
    {
        var document = new WpfDocument
        {
            PagePadding = new WpfThickness(0),
            FontFamily = new WpfFontFamily("Microsoft YaHei UI"),
            FontSize = 14,
            Foreground = ToBrush(_palette.Ink),
        };

        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (var line in normalized.Split('\n'))
        {
            if (AttachmentRef.TryParseLine(line, out var attachment))
            {
                document.Blocks.Add(CreateAttachmentParagraph(attachment!));
            }
            else
            {
                document.Blocks.Add(new WpfParagraph(new WpfRun(line))
                {
                    Margin = new WpfThickness(0),
                    Padding = new WpfThickness(0),
                });
            }
        }

        return document;
    }

    private string GetEditorText()
    {
        var builder = new StringBuilder();
        var paragraphs = _editor.Document.Blocks.OfType<WpfParagraph>().ToList();
        for (var index = 0; index < paragraphs.Count; index++)
        {
            if (index > 0)
            {
                builder.Append('\n');
            }

            var paragraph = paragraphs[index];
            var attachment = GetAttachment(paragraph);
            if (attachment is not null)
            {
                builder.Append(attachment.ToMarker());
                var extraText = GetParagraphText(paragraph)
                    .Replace("\uFFFC", string.Empty)
                    .Trim();
                if (extraText.Length > 0)
                {
                    builder.Append('\n').Append(extraText);
                }
            }
            else
            {
                builder.Append(GetParagraphText(paragraph));
            }
        }

        return builder.ToString();
    }

    private void SetEditorText(string text)
    {
        _colorSignature = string.Empty;
        _editor.Document = CreateDocument(text);
        _editor.CaretPosition = _editor.Document.ContentStart;
    }

    private static string GetParagraphText(WpfParagraph paragraph) =>
        new WpfTextRange(paragraph.ContentStart, paragraph.ContentEnd)
            .Text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');

    private WpfParagraph CreateAttachmentParagraph(AttachmentRef attachment)
    {
        var caption = new WpfTextBlock
        {
            FontFamily = new WpfFontFamily("Microsoft YaHei UI"),
            FontSize = 14,
            TextWrapping = System.Windows.TextWrapping.NoWrap,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
        };
        caption.Inlines.Add(new WpfRun("\uD83D\uDCCE ")
        {
            FontFamily = new WpfFontFamily("Segoe UI Emoji"),
            FontSize = 15,
        });
        var fileName = new WpfRun();
        caption.Inlines.Add(fileName);
        var button = new WpfButton
        {
            Content = caption,
            Tag = attachment.ToMarker(),
            ToolTip = attachment.FileName + "\n点击打开 · 右键编辑或删除",
            Padding = new WpfThickness(2, 0, 2, 0),
            Height = 22,
            MinWidth = 26,
            BorderThickness = new WpfThickness(0),
            Background = WpfBrushes.Transparent,
            Focusable = false,
            Cursor = WpfCursors.Hand,
        };
        fileName.Text = attachment.FileName;
        button.Click += (_, e) =>
        {
            e.Handled = true;
            if (GetAttachment(button) is { } current)
            {
                _ = OpenAttachmentAsync(current);
            }
        };

        var paragraph = new WpfParagraph(new WpfInlineUIContainer(button))
        {
            Margin = new WpfThickness(0),
            Padding = new WpfThickness(0),
        };
        button.SetBinding(WpfButton.ForegroundProperty,
            new System.Windows.Data.Binding(nameof(WpfParagraph.Foreground)) { Source = paragraph });
        button.ContextMenu = CreateAttachmentContextMenu(button, paragraph);
        return paragraph;
    }

    private WpfContextMenu CreateAttachmentContextMenu(
        WpfButton button,
        WpfParagraph paragraph)
    {
        var menu = new WpfContextMenu();
        var open = new WpfMenuItem { Header = "打开" };
        var edit = new WpfMenuItem { Header = "编辑附件…" };
        var delete = new WpfMenuItem { Header = "删除附件" };

        open.Click += (_, _) =>
        {
            if (GetAttachment(button) is { } attachment)
            {
                _ = OpenAttachmentAsync(attachment);
            }
        };
        edit.Click += (_, _) => _ = EditAttachmentAsync(button, paragraph);
        delete.Click += (_, _) => DeleteAttachment(button, paragraph);

        menu.Items.Add(open);
        menu.Items.Add(edit);
        menu.Items.Add(new WpfSeparator());
        menu.Items.Add(delete);
        menu.Opened += (_, _) => ApplyContextMenuTheme(menu);
        ApplyContextMenuTheme(menu);
        return menu;
    }

    private void ApplyContextMenuTheme(WpfContextMenu menu) =>
        ContextMenuTheme.Apply(menu, _palette.Paper, _palette.Ink, _palette.Muted, _palette.Hover);

    private static AttachmentRef? GetAttachment(WpfParagraph paragraph)
    {
        foreach (var inline in paragraph.Inlines)
        {
            if (inline is WpfInlineUIContainer container
                && container.Child is WpfButton button
                && GetAttachment(button) is { } attachment)
            {
                return attachment;
            }
        }

        return null;
    }

    private static AttachmentRef? GetAttachment(WpfButton button) =>
        button.Tag is string marker
            && AttachmentRef.TryParseLine(marker, out var attachment)
                ? attachment
                : null;

    private static void UpdateAttachmentButton(WpfButton button, AttachmentRef attachment)
    {
        button.Tag = attachment.ToMarker();
        button.ToolTip = attachment.FileName + "\n点击打开 · 右键编辑或删除";
        if (button.Content is WpfTextBlock caption
            && caption.Inlines.LastInline is WpfRun fileName)
        {
            fileName.Text = attachment.FileName;
        }
    }

    private void UpdateHint() =>
        _hint.Visible = GetEditorText().Length == 0 && !_editor.IsKeyboardFocusWithin;

    private void OnPaste(object sender, WpfDataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(WpfDataFormats.UnicodeText))
        {
            e.FormatToApply = WpfDataFormats.UnicodeText;
        }
        else if (e.DataObject.GetDataPresent(WpfDataFormats.Text))
        {
            e.FormatToApply = WpfDataFormats.Text;
        }
        else if (HasClipboardImage(e.DataObject))
        {
            e.CancelCommand();
            BeginInvoke((Action)(() => _ = InsertClipboardImageAsync()));
        }
        else
        {
            e.CancelCommand();
        }
    }

    private static bool HasClipboardImage(WpfIDataObject data)
    {
        if (data.GetDataPresent(WpfDataFormats.Bitmap)
            || data.GetDataPresent(WpfDataFormats.Dib))
        {
            return true;
        }

        try
        {
            return Clipboard.ContainsImage();
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return false;
        }
    }

    private void OnEditorPreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (_isComposing)
        {
            return;
        }

        if (e.Key == WpfKey.Escape)
        {
            HideToBack();
            e.Handled = true;
        }
        else if (WpfKeyboard.Modifiers == (WpfModifierKeys.Control | WpfModifierKeys.Shift)
            && e.Key == WpfKey.S)
        {
            _ = SyncNowAsync(manual: true);
            e.Handled = true;
        }
        else if (WpfKeyboard.Modifiers == WpfModifierKeys.Control && e.Key == WpfKey.S)
        {
            SaveNote();
            e.Handled = true;
        }
        else if (WpfKeyboard.Modifiers == WpfModifierKeys.Control && e.Key == WpfKey.T)
        {
            ToggleTheme();
            e.Handled = true;
        }
        else if (WpfKeyboard.Modifiers == WpfModifierKeys.Control
            && (e.Key == WpfKey.B || e.Key == WpfKey.I || e.Key == WpfKey.U))
        {
            e.Handled = true;
        }
    }

    private WpfContextMenu CreateContextMenu()
    {
        var menu = new WpfContextMenu();
        menu.Items.Add(CreateMenuItem("撤销", WpfApplicationCommands.Undo));
        menu.Items.Add(CreateMenuItem("重做", WpfApplicationCommands.Redo));
        menu.Items.Add(new WpfSeparator());
        menu.Items.Add(CreateMenuItem("剪切", WpfApplicationCommands.Cut));
        menu.Items.Add(CreateMenuItem("复制", WpfApplicationCommands.Copy));
        menu.Items.Add(CreateMenuItem("粘贴", WpfApplicationCommands.Paste));
        menu.Items.Add(new WpfSeparator());
        menu.Items.Add(CreateMenuItem("全选", WpfApplicationCommands.SelectAll));
        menu.Opened += (_, _) => ApplyContextMenuTheme(menu);
        ApplyContextMenuTheme(menu);
        return menu;
    }

    private WpfMenuItem CreateMenuItem(string header, System.Windows.Input.RoutedUICommand command) =>
        new()
        {
            Header = header,
            Command = command,
            CommandTarget = _editor,
        };

    private static WpfSolidColorBrush ToBrush(Color color)
    {
        var brush = new WpfSolidColorBrush(
            System.Windows.Media.Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private void ApplyScrollBarStyle()
    {
        var track = $"{_palette.Footer.R:X2}{_palette.Footer.G:X2}{_palette.Footer.B:X2}";
        var thumb = (_dark ? "77" : "66")
            + $"{_palette.Muted.R:X2}{_palette.Muted.G:X2}{_palette.Muted.B:X2}";

        var xaml = $@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ScrollBar'>
  <Style.Triggers>
    <Trigger Property='Orientation' Value='Vertical'>
      <Setter Property='Width' Value='10' />
      <Setter Property='Background' Value='#{track}' />
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Grid Background='{{TemplateBinding Background}}'>
              <Track x:Name='PART_Track' IsDirectionReversed='True'>
                <Track.DecreaseRepeatButton>
                  <RepeatButton Command='{{x:Static ScrollBar.PageUpCommand}}' Opacity='0' Focusable='False' />
                </Track.DecreaseRepeatButton>
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType='Thumb'>
                        <Border CornerRadius='3' Margin='2' Background='#{thumb}' />
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
                <Track.IncreaseRepeatButton>
                  <RepeatButton Command='{{x:Static ScrollBar.PageDownCommand}}' Opacity='0' Focusable='False' />
                </Track.IncreaseRepeatButton>
              </Track>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Trigger>
    <Trigger Property='Orientation' Value='Horizontal'>
      <Setter Property='Height' Value='10' />
      <Setter Property='Background' Value='#{track}' />
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Grid Background='{{TemplateBinding Background}}'>
              <Track x:Name='PART_Track' Orientation='Horizontal' IsDirectionReversed='False'>
                <Track.DecreaseRepeatButton>
                  <RepeatButton Command='{{x:Static ScrollBar.PageLeftCommand}}' Opacity='0' Focusable='False' />
                </Track.DecreaseRepeatButton>
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType='Thumb'>
                        <Border CornerRadius='3' Margin='2' Background='#{thumb}' />
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
                <Track.IncreaseRepeatButton>
                  <RepeatButton Command='{{x:Static ScrollBar.PageRightCommand}}' Opacity='0' Focusable='False' />
                </Track.IncreaseRepeatButton>
              </Track>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Trigger>
  </Style.Triggers>
</Style>";

        _editor.Resources[typeof(WpfScrollBar)] = (WpfStyle)WpfXamlReader.Parse(xaml);
    }

    private static string NormalizeNewLines(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

    private readonly record struct EditorViewState(
        WpfScrollViewer? Viewer,
        double HorizontalOffset,
        double VerticalOffset);

    private sealed record Palette(
        Color Paper,
        Color Ink,
        Color Footer,
        Color Muted,
        Color Hover,
        Color Hint,
        Color[] Tints,
        Color[] EntryInks);
}
