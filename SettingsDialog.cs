using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeskNote;

internal sealed class SettingsDialog : Form
{
    private readonly Button _showField;
    private readonly Button _captureField;
    private readonly Button _pinField;
    private readonly CheckBox _hideNote;
    private readonly CheckBox _startAtLogin;
    private readonly TextBox _saveDirectory;
    private readonly Button _browseButton;
    private readonly Label _message;
    private readonly Color _paper;
    private readonly Color _ink;
    private readonly Color _field;
    private readonly Color _muted;
    private readonly Color _hover;
    private readonly Color _activeField;
    private readonly Color _error;
    private readonly bool _dark;

    private uint _showModifiers;
    private uint _showKey;
    private uint _captureModifiers;
    private uint _captureKey;
    private uint _pinModifiers;
    private uint _pinKey;
    private Button? _listeningField;

    public SettingsDialog(
        uint showModifiers,
        uint showKey,
        uint captureModifiers,
        uint captureKey,
        uint pinModifiers,
        uint pinKey,
        bool hideNote,
        string saveDirectory,
        bool startAtLogin,
        bool dark)
    {
        _showModifiers = showModifiers;
        _showKey = showKey;
        _captureModifiers = captureModifiers;
        _captureKey = captureKey;
        _pinModifiers = pinModifiers;
        _pinKey = pinKey;
        _dark = dark;

        _paper = dark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(251, 250, 247);
        _ink = dark ? Color.FromArgb(228, 228, 232) : Color.FromArgb(33, 33, 33);
        _field = dark ? Color.FromArgb(23, 23, 27) : Color.FromArgb(241, 240, 235);
        _muted = dark ? Color.FromArgb(140, 140, 150) : Color.FromArgb(128, 128, 124);
        _hover = dark ? Color.FromArgb(46, 46, 53) : Color.FromArgb(231, 230, 224);
        _activeField = dark ? Color.FromArgb(67, 56, 38) : Color.FromArgb(255, 238, 203);
        _error = Color.FromArgb(196, 92, 78);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "设置";
        ShowInTaskbar = false;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 600);
        MinimumSize = new Size(360, 220);
        BackColor = _paper;
        ForeColor = _ink;
        Font = new Font("Microsoft YaHei UI", 9f);
        KeyPreview = true;

        var title = new Label
        {
            Text = "设置",
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6),
            Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold),
            BackColor = _paper,
            ForeColor = _ink,
        };
        var subtitle = CreateLabel(
            "调整启动、全局快捷键和截图设置，点击「保存」后生效。",
            _muted,
            9f);

        var showLabel = CreateLabel("呼出 / 收起便签", _ink, 9f);
        _startAtLogin = new CheckBox
        {
            Text = "开机自启动",
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6),
            Checked = startAtLogin,
            BackColor = _paper,
            ForeColor = _ink,
            UseVisualStyleBackColor = false,
        };
        var startupHint = CreateLabel(
            "登录 Windows 后在后台运行，按呼出快捷键显示便签。",
            _muted,
            8.5f);
        _showField = CreateField();
        _showField.Click += (_, _) => BeginListening(_showField);

        var hotkeyHint = CreateLabel(
            "需包含 Ctrl 或 Alt，Shift 可搭配使用。",
            _muted,
            8.5f);

        var captureLabel = CreateLabel("区域截图", _ink, 9f);
        _captureField = CreateField();
        _captureField.Click += (_, _) => BeginListening(_captureField);

        var pinLabel = CreateLabel("贴图剪贴板", _ink, 9f);
        _pinField = CreateField();
        _pinField.Click += (_, _) => BeginListening(_pinField);

        var snipHint = CreateLabel(
            "F1–F24 可单独使用；其他按键需搭配 Ctrl 或 Alt。",
            _muted,
            8.5f);

        _hideNote = new CheckBox
        {
            Text = "截图时暂时隐藏便签，避免便签出现在截图中",
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 10),
            Checked = hideNote,
            BackColor = _paper,
            ForeColor = _ink,
            FlatStyle = FlatStyle.Standard,
            UseVisualStyleBackColor = false,
        };

        var directoryLabel = CreateLabel("保存位置", _ink, 9f);
        _saveDirectory = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 8, 0),
            Text = saveDirectory,
            PlaceholderText = "留空则保存到「图片」文件夹",
            BackColor = _field,
            ForeColor = _ink,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Microsoft YaHei UI", 9.5f),
        };
        _browseButton = CreateButton("浏览…", 86);
        _browseButton.Margin = Padding.Empty;
        _browseButton.Click += (_, _) => BrowseSaveDirectory();

        var directoryHint = CreateLabel(
            "「保存」截图时会优先打开这个文件夹。",
            _muted,
            8.5f);

        _message = CreateLabel(
            "点击快捷键框后直接按下新的组合键；Esc 取消录入。",
            _muted,
            9f);

        var restoreButton = CreateButton("恢复默认", 108);
        var cancelButton = CreateButton("取消", 72);
        var saveButton = CreateButton("保存", 74);
        restoreButton.Margin = new Padding(0, 6, 0, 0);
        cancelButton.Margin = new Padding(8, 6, 0, 0);
        saveButton.Margin = new Padding(8, 6, 0, 0);

        restoreButton.Click += (_, _) =>
        {
            _showModifiers = NativeMethods.ModAlt;
            _showKey = NativeMethods.VkF3;
            _captureModifiers = 0;
            _captureKey = NativeMethods.VkF1;
            _pinModifiers = 0;
            _pinKey = NativeMethods.VkF3;
            _hideNote.Checked = true;
            _startAtLogin.Checked = false;
            _saveDirectory.Text = string.Empty;
            _listeningField = null;
            RefreshFields();
            SetMessage("已恢复默认设置，点击「保存」生效。");
        };

        cancelButton.DialogResult = DialogResult.Cancel;
        CancelButton = cancelButton;
        saveButton.Click += (_, _) => SaveAndClose();
        AcceptButton = saveButton;

        var directoryRow = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6),
            ColumnCount = 2,
            RowCount = 1,
        };
        directoryRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        directoryRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        directoryRow.Controls.Add(_saveDirectory, 0, 0);
        directoryRow.Controls.Add(_browseButton, 1, 0);

        var content = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = Padding.Empty,
            ColumnCount = 2,
            RowCount = 0,
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(content, title);
        AddRow(content, subtitle);
        AddSection(content, "启动");
        AddRow(content, _startAtLogin);
        AddRow(content, startupHint);
        AddSection(content, "快捷键");
        AddRow(content, showLabel, _showField);
        AddRow(content, hotkeyHint);
        AddSection(content, "截屏");
        AddRow(content, captureLabel, _captureField);
        AddRow(content, pinLabel, _pinField);
        AddRow(content, snipHint);
        AddRow(content, _hideNote);
        AddRow(content, directoryLabel, directoryRow);
        AddRow(content, directoryHint);

        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(16, 12, 16, 6),
            Margin = Padding.Empty,
        };
        scroll.Controls.Add(content);

        // Keep the status and actions accessible even when the settings need scrolling.
        var footer = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 6, 16, 14),
            Margin = Padding.Empty,
            ColumnCount = 4,
            RowCount = 2,
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(_message, 0, 0);
        footer.SetColumnSpan(_message, 4);
        footer.Controls.Add(restoreButton, 0, 1);
        footer.Controls.Add(cancelButton, 2, 1);
        footer.Controls.Add(saveButton, 3, 1);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            ColumnCount = 1,
            RowCount = 2,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(scroll, 0, 0);
        layout.Controls.Add(footer, 0, 1);
        Controls.Add(layout);

        RefreshFields();
        ResumeLayout(true);
    }

    public uint ShowModifiers => _showModifiers;

    public uint ShowKey => _showKey;

    public uint CaptureModifiers => _captureModifiers;

    public uint CaptureKey => _captureKey;

    public uint PinModifiers => _pinModifiers;

    public uint PinKey => _pinKey;

    public bool HideNoteSetting => _hideNote.Checked;

    public bool StartAtLoginSetting => _startAtLogin.Checked;

    public string SaveDirectorySetting => _saveDirectory.Text.Trim();

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitToWorkingArea(Screen.FromControl(Owner ?? this).WorkingArea, center: true);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        FitToWorkingArea(Screen.FromRectangle(e.SuggestedRectangle).WorkingArea, center: false);
    }

    private void FitToWorkingArea(Rectangle workingArea, bool center)
    {
        // WinForms scales the controls before Load / DpiChanged. Constrain the window
        // afterwards so a high-DPI or smaller monitor can use the scrollable body.
        MinimumSize = new Size(
            Math.Min(MinimumSize.Width, workingArea.Width),
            Math.Min(MinimumSize.Height, workingArea.Height));
        var width = Math.Min(Width, workingArea.Width);
        var height = Math.Min(Height, workingArea.Height);
        var origin = center ? Owner?.Bounds ?? workingArea : Bounds;
        var x = center ? origin.Left + (origin.Width - width) / 2 : Left;
        var y = center ? origin.Top + (origin.Height - height) / 2 : Top;
        Bounds = new Rectangle(
            Math.Clamp(x, workingArea.Left, workingArea.Right - width),
            Math.Clamp(y, workingArea.Top, workingArea.Bottom - height),
            width,
            height);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTitleBarTheme();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_listeningField is null)
        {
            base.OnKeyDown(e);
            return;
        }

        e.Handled = true;
        e.SuppressKeyPress = true;

        if (e.KeyCode == Keys.Escape)
        {
            _listeningField = null;
            RefreshFields();
            SetMessage("已取消录入。");
            return;
        }

        if (IsModifierKey(e.KeyCode))
        {
            SetMessage("请继续按下一个普通按键。");
            return;
        }

        var modifiers = 0u;
        if ((e.Modifiers & Keys.Control) != 0)
        {
            modifiers |= NativeMethods.ModControl;
        }

        if ((e.Modifiers & Keys.Alt) != 0)
        {
            modifiers |= NativeMethods.ModAlt;
        }

        if ((e.Modifiers & Keys.Shift) != 0)
        {
            modifiers |= NativeMethods.ModShift;
        }

        var key = (uint)e.KeyCode;
        var isShowField = _listeningField == _showField;
        var valid = isShowField
            ? HotkeyDialog.IsValid(modifiers, key)
            : SnipHotkeyRules.IsValid(modifiers, key);
        if (!valid)
        {
            SetMessage(
                e.KeyCode == Keys.F4 && modifiers == NativeMethods.ModAlt
                    ? "Alt+F4 是关闭窗口的系统组合，请换一个。"
                    : isShowField
                        ? "请使用包含 Ctrl 或 Alt 的组合键。"
                        : "请使用 F1–F24 单键，或包含 Ctrl / Alt 的组合键。",
                error: true);
            return;
        }

        if (isShowField)
        {
            if (MatchesHotkey(modifiers, key, _captureModifiers, _captureKey)
                || MatchesHotkey(modifiers, key, _pinModifiers, _pinKey))
            {
                SetMessage("呼出便签不能与截图快捷键相同。", error: true);
                return;
            }

            _showModifiers = modifiers;
            _showKey = key;
        }
        else if (_listeningField == _captureField)
        {
            if (MatchesHotkey(modifiers, key, _showModifiers, _showKey))
            {
                SetMessage("区域截图不能与呼出便签使用同一个快捷键。", error: true);
                return;
            }

            if (MatchesHotkey(modifiers, key, _pinModifiers, _pinKey))
            {
                SetMessage("区域截图和贴图不能使用同一个快捷键。", error: true);
                return;
            }

            _captureModifiers = modifiers;
            _captureKey = key;
        }
        else
        {
            if (MatchesHotkey(modifiers, key, _showModifiers, _showKey))
            {
                SetMessage("贴图不能与呼出便签使用同一个快捷键。", error: true);
                return;
            }

            if (MatchesHotkey(modifiers, key, _captureModifiers, _captureKey))
            {
                SetMessage("区域截图和贴图不能使用同一个快捷键。", error: true);
                return;
            }

            _pinModifiers = modifiers;
            _pinKey = key;
        }

        var description = HotkeyDialog.Describe(modifiers, key);
        _listeningField = null;
        RefreshFields();
        SetMessage("已设为 " + description + "，点击「保存」生效。");
    }

    private void BeginListening(Button field)
    {
        _listeningField = field;
        RefreshFields();
        field.Focus();
        SetMessage("请按下新的快捷键；Esc 取消录入。");
    }

    private void SaveAndClose()
    {
        _listeningField = null;
        RefreshFields();

        if (!HotkeyDialog.IsValid(_showModifiers, _showKey))
        {
            SetMessage("请为呼出便签设置一个包含 Ctrl 或 Alt 的快捷键。", error: true);
            return;
        }

        if (!SnipHotkeyRules.IsValid(_captureModifiers, _captureKey)
            || !SnipHotkeyRules.IsValid(_pinModifiers, _pinKey))
        {
            SetMessage("请为区域截图和贴图各设置一个有效快捷键。", error: true);
            return;
        }

        if (MatchesHotkey(_showModifiers, _showKey, _captureModifiers, _captureKey)
            || MatchesHotkey(_showModifiers, _showKey, _pinModifiers, _pinKey)
            || MatchesHotkey(_captureModifiers, _captureKey, _pinModifiers, _pinKey))
        {
            SetMessage("呼出、截图和贴图需要使用不同的快捷键。", error: true);
            return;
        }

        var directory = SaveDirectorySetting;
        if (directory.Length > 0 && !Directory.Exists(directory))
        {
            SetMessage("保存位置不存在，请重新选择。", error: true);
            _saveDirectory.Focus();
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private void BrowseSaveDirectory()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择截图默认保存文件夹",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = SnipService.GetSaveDirectory(SaveDirectorySetting),
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _saveDirectory.Text = dialog.SelectedPath;
            SetMessage("保存位置已选择，点击「保存」生效。");
        }
    }

    private void RefreshFields()
    {
        _showField.Text = _listeningField == _showField
            ? "请按键…"
            : HotkeyDialog.Describe(_showModifiers, _showKey);
        _captureField.Text = _listeningField == _captureField
            ? "请按键…"
            : HotkeyDialog.Describe(_captureModifiers, _captureKey);
        _pinField.Text = _listeningField == _pinField
            ? "请按键…"
            : HotkeyDialog.Describe(_pinModifiers, _pinKey);

        _showField.BackColor = _listeningField == _showField ? _activeField : _field;
        _captureField.BackColor = _listeningField == _captureField ? _activeField : _field;
        _pinField.BackColor = _listeningField == _pinField ? _activeField : _field;
        _showField.ForeColor = _ink;
        _captureField.ForeColor = _ink;
        _pinField.ForeColor = _ink;
    }

    private void SetMessage(string text, bool error = false)
    {
        _message.Text = text;
        _message.ForeColor = error ? _error : _muted;
    }

    private Label CreateLabel(
        string text,
        Color color,
        float size) =>
        new()
        {
            Text = text,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6),
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = _paper,
            ForeColor = color,
            Font = new Font("Microsoft YaHei UI", size),
        };

    private void AddSection(TableLayoutPanel content, string text)
    {
        AddRow(content, new Label
        {
            Text = text,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 12, 0, 6),
            BackColor = _paper,
            ForeColor = _ink,
            Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
        });
        AddRow(content, new Panel
        {
            Height = 1,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 6),
            BackColor = _hover,
        });
    }

    private static void AddRow(TableLayoutPanel content, Control first, Control? second = null)
    {
        var row = content.RowCount++;
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.Controls.Add(first, 0, row);
        if (second is null)
        {
            content.SetColumnSpan(first, 2);
        }
        else
        {
            content.Controls.Add(second, 1, row);
        }
    }

    private Button CreateField()
    {
        var button = new Button
        {
            Height = 34,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6),
            FlatStyle = FlatStyle.Flat,
            BackColor = _field,
            ForeColor = _ink,
            Font = new Font("Microsoft YaHei UI", 11f),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            TabStop = true,
        };
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = _hover;
        button.FlatAppearance.MouseOverBackColor = _hover;
        return button;
    }

    private Button CreateButton(string text, int width)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(width, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = _paper,
            ForeColor = _ink,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = _hover;
        button.FlatAppearance.MouseOverBackColor = _hover;
        button.FlatAppearance.MouseDownBackColor = _hover;
        return button;
    }

    private void ApplyTitleBarTheme()
    {
        var enabled = _dark ? 1 : 0;
        if (NativeMethods.DwmSetWindowAttribute(
                Handle,
                NativeMethods.DwmUseImmersiveDarkMode,
                ref enabled,
                sizeof(int)) != 0)
        {
            enabled = _dark ? 1 : 0;
            NativeMethods.DwmSetWindowAttribute(
                Handle,
                NativeMethods.DwmUseImmersiveDarkModeLegacy,
                ref enabled,
                sizeof(int));
        }
    }

    private static bool MatchesHotkey(
        uint firstModifiers,
        uint firstKey,
        uint secondModifiers,
        uint secondKey) =>
        firstModifiers == secondModifiers && firstKey == secondKey;

    private static bool IsModifierKey(Keys key) =>
        key is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
            or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
            or Keys.Menu or Keys.LMenu or Keys.RMenu
            or Keys.LWin or Keys.RWin;
}
