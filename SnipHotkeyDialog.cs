using System.Drawing;
using System.Windows.Forms;

namespace DeskNote;

internal sealed class SnipHotkeyDialog : Form
{
    private readonly Button _captureField;
    private readonly Button _pinField;
    private readonly Label _message;
    private readonly Label _hint;
    private readonly Color _paper;
    private readonly Color _ink;
    private readonly Color _field;
    private readonly Color _muted;
    private readonly Color _hover;
    private readonly Color _activeField;
    private readonly uint _showModifiers;
    private readonly uint _showKey;

    private uint _captureModifiers;
    private uint _captureKey;
    private uint _pinModifiers;
    private uint _pinKey;
    private Button? _listeningField;

    public SnipHotkeyDialog(
        uint captureModifiers,
        uint captureKey,
        uint pinModifiers,
        uint pinKey,
        uint showModifiers,
        uint showKey,
        bool dark)
    {
        _captureModifiers = captureModifiers;
        _captureKey = captureKey;
        _pinModifiers = pinModifiers;
        _pinKey = pinKey;
        _showModifiers = showModifiers;
        _showKey = showKey;

        _paper = dark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(251, 250, 247);
        _ink = dark ? Color.FromArgb(228, 228, 232) : Color.FromArgb(33, 33, 33);
        _field = dark ? Color.FromArgb(23, 23, 27) : Color.FromArgb(241, 240, 235);
        _muted = dark ? Color.FromArgb(140, 140, 150) : Color.FromArgb(128, 128, 124);
        _hover = dark ? Color.FromArgb(46, 46, 53) : Color.FromArgb(231, 230, 224);
        _activeField = dark ? Color.FromArgb(67, 56, 38) : Color.FromArgb(255, 238, 203);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "截图与贴图快捷键";
        ShowInTaskbar = false;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(430, 248);
        BackColor = _paper;
        ForeColor = _ink;
        Font = new Font("Microsoft YaHei UI", 9f);
        KeyPreview = true;
        ImeMode = ImeMode.Disable;

        var title = new Label
        {
            Text = "截图与贴图快捷键",
            Bounds = new Rectangle(16, 14, 398, 24),
            Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold),
            BackColor = _paper,
            ForeColor = _ink,
        };

        var description = new Label
        {
            Text = "点击快捷键框，然后直接按下新的组合键。",
            Bounds = new Rectangle(16, 42, 398, 20),
            BackColor = _paper,
            ForeColor = _muted,
        };

        var captureLabel = CreateLabel("区域截图", 16, 74, 88);
        var pinLabel = CreateLabel("贴图剪贴板", 16, 114, 88);
        _captureField = CreateField(110, 68);
        _pinField = CreateField(110, 108);
        _captureField.Click += (_, _) => BeginListening(_captureField);
        _pinField.Click += (_, _) => BeginListening(_pinField);

        _message = new Label
        {
            Bounds = new Rectangle(16, 150, 398, 20),
            BackColor = _paper,
            ForeColor = _muted,
            Text = "F1–F24 可单独使用；其他按键需搭配 Ctrl 或 Alt。",
        };

        _hint = new Label
        {
            Bounds = new Rectangle(16, 174, 398, 20),
            BackColor = _paper,
            ForeColor = _muted,
            Text = "点击快捷键框后按 Esc 可取消录入。",
        };

        var restoreButton = CreateButton("恢复 F1 / F3", 16, 204, 118);
        var cancelButton = CreateButton("取消", 254, 204, 72);
        var saveButton = CreateButton("保存", 334, 204, 80);

        restoreButton.Click += (_, _) =>
        {
            _captureModifiers = 0;
            _captureKey = NativeMethods.VkF1;
            _pinModifiers = 0;
            _pinKey = NativeMethods.VkF3;
            _listeningField = null;
            RefreshFields();
            SetMessage("已恢复默认 F1 / F3，点击「保存」生效。");
        };

        cancelButton.DialogResult = DialogResult.Cancel;
        CancelButton = cancelButton;
        saveButton.Click += (_, _) => SaveAndClose();
        AcceptButton = saveButton;

        Controls.AddRange(
        [
            title,
            description,
            captureLabel,
            pinLabel,
            _captureField,
            _pinField,
            _message,
            _hint,
            restoreButton,
            cancelButton,
            saveButton,
        ]);

        RefreshFields();
        ResumeLayout(true);
    }

    public uint CaptureModifiers => _captureModifiers;

    public uint CaptureKey => _captureKey;

    public uint PinModifiers => _pinModifiers;

    public uint PinKey => _pinKey;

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
        if (!SnipHotkeyRules.IsValid(modifiers, key))
        {
            SetMessage(e.KeyCode == Keys.F4 && modifiers == NativeMethods.ModAlt
                ? "Alt+F4 是关闭窗口的系统组合，请换一个。"
                : "请使用 F1–F24 单键，或包含 Ctrl / Alt 的组合键。");
            return;
        }

        if (MatchesHotkey(modifiers, key, _showModifiers, _showKey))
        {
            SetMessage("这个组合已用于呼出便签，请换一个。");
            return;
        }

        if (_listeningField == _captureField)
        {
            if (MatchesHotkey(modifiers, key, _pinModifiers, _pinKey))
            {
                SetMessage("截图和贴图不能使用同一个快捷键。");
                return;
            }

            _captureModifiers = modifiers;
            _captureKey = key;
        }
        else
        {
            if (MatchesHotkey(modifiers, key, _captureModifiers, _captureKey))
            {
                SetMessage("截图和贴图不能使用同一个快捷键。");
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

        if (!SnipHotkeyRules.IsValid(_captureModifiers, _captureKey)
            || !SnipHotkeyRules.IsValid(_pinModifiers, _pinKey))
        {
            SetMessage("请为区域截图和贴图各设置一个有效快捷键。");
            return;
        }

        if (MatchesHotkey(_captureModifiers, _captureKey, _showModifiers, _showKey)
            || MatchesHotkey(_pinModifiers, _pinKey, _showModifiers, _showKey))
        {
            SetMessage("截图快捷键不能与呼出便签的快捷键相同。");
            return;
        }

        if (MatchesHotkey(
                _captureModifiers,
                _captureKey,
                _pinModifiers,
                _pinKey))
        {
            SetMessage("截图和贴图不能使用同一个快捷键。");
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private void RefreshFields()
    {
        _captureField.Text = _listeningField == _captureField
            ? "请按键…"
            : HotkeyDialog.Describe(_captureModifiers, _captureKey);
        _pinField.Text = _listeningField == _pinField
            ? "请按键…"
            : HotkeyDialog.Describe(_pinModifiers, _pinKey);

        _captureField.BackColor = _listeningField == _captureField ? _activeField : _field;
        _pinField.BackColor = _listeningField == _pinField ? _activeField : _field;
        _captureField.ForeColor = _ink;
        _pinField.ForeColor = _ink;
    }

    private void SetMessage(string text)
    {
        _message.Text = text;
        _message.ForeColor = _muted;
    }

    private Label CreateLabel(string text, int x, int y, int width) =>
        new()
        {
            Text = text,
            Bounds = new Rectangle(x, y, width, 22),
            BackColor = _paper,
            ForeColor = _ink,
        };

    private Button CreateField(int x, int y)
    {
        var button = new Button
        {
            Bounds = new Rectangle(x, y, 304, 34),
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

    private Button CreateButton(string text, int x, int y, int width)
    {
        var button = new Button
        {
            Text = text,
            Bounds = new Rectangle(x, y, width, 30),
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
        var enabled = BackColor.GetBrightness() < 0.45f ? 1 : 0;
        var result = NativeMethods.DwmSetWindowAttribute(
            Handle,
            NativeMethods.DwmUseImmersiveDarkMode,
            ref enabled,
            sizeof(int));
        if (result != 0)
        {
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
