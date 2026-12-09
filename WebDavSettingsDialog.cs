using System.Drawing;
using System.Windows.Forms;

namespace DeskNote;

internal sealed class WebDavSettingsDialog : Form
{
    private readonly CheckBox _enabled;
    private readonly CheckBox _autoSync;
    private readonly TextBox _url;
    private readonly TextBox _userName;
    private readonly TextBox _password;
    private readonly Label _status;
    private readonly Button _testButton;
    private readonly Button _saveButton;
    private readonly Button _cancelButton;
    private readonly Color _paper;
    private readonly Color _ink;
    private readonly Color _field;
    private readonly Color _muted;
    private readonly Color _hover;
    private readonly Color _error;
    private readonly Color _success;
    private readonly bool _dark;
    private CancellationTokenSource? _testCancellation;
    private bool _testing;

    public WebDavSettingsDialog(WebDavSettings settings, string password, bool dark)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        _dark = dark;
        _paper = dark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(251, 250, 247);
        _ink = dark ? Color.FromArgb(228, 228, 232) : Color.FromArgb(33, 33, 33);
        _field = dark ? Color.FromArgb(23, 23, 27) : Color.FromArgb(241, 240, 235);
        _muted = dark ? Color.FromArgb(140, 140, 150) : Color.FromArgb(128, 128, 124);
        _hover = dark ? Color.FromArgb(46, 46, 53) : Color.FromArgb(231, 230, 224);
        _error = Color.FromArgb(196, 92, 78);
        _success = Color.FromArgb(72, 140, 92);

        Text = "云同步设置";
        ShowInTaskbar = false;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(540, 406);
        BackColor = _paper;
        ForeColor = _ink;
        Font = new Font("Microsoft YaHei UI", 9f);

        var title = CreateLabel("WebDAV 云同步", 16, 14, 508, 22, _ink, 11f);
        var subtitle = CreateLabel(
            "把便签和附件同步到你的 WebDAV 服务器（坚果云、Nextcloud、群晖等）。",
            16,
            40,
            508,
            20,
            _muted,
            9f);

        _enabled = CreateCheckBox("启用 WebDAV 云同步", 16, 68, 508, settings.Enabled);

        var urlLabel = CreateLabel("远端文件地址", 16, 102, 508, 18, _ink, 9f);
        _url = CreateTextBox(16, 122, 508, settings.Url);
        _url.PlaceholderText = "https://dav.example.com/.../DeskNote/note.txt";

        var urlHint = CreateLabel(
            "填写完整文件地址。地址以 / 结尾时会自动补上 note.txt；公网地址必须使用 HTTPS。",
            16,
            154,
            508,
            34,
            _muted,
            8.5f);
        urlHint.AutoEllipsis = false;

        var userNameLabel = CreateLabel("用户名", 16, 196, 246, 18, _ink, 9f);
        _userName = CreateTextBox(16, 216, 246, settings.UserName);
        _userName.PlaceholderText = "WebDAV 用户名";

        var passwordLabel = CreateLabel("密码 / 应用密码", 278, 196, 246, 18, _ink, 9f);
        _password = CreateTextBox(278, 216, 246, password);
        _password.PlaceholderText = "密码或应用密码";
        _password.UseSystemPasswordChar = true;

        _autoSync = CreateCheckBox(
            "保存便签或附件、从后台呼出时自动同步（关闭后可用 Ctrl+Shift+S 手动同步）",
            16,
            256,
            508,
            settings.AutoSync);

        var securityHint = CreateLabel(
            "密码使用 Windows DPAPI 加密。便签以 UTF-8 纯文本上传，附件存入同目录的 attachments 文件夹。",
            16,
            284,
            508,
            38,
            _muted,
            8.5f);
        securityHint.AutoEllipsis = false;

        _status = CreateLabel(
            settings.Enabled ? "填写后点击「测试连接」确认。" : "勾选「启用 WebDAV 云同步」后才会同步。",
            16,
            326,
            508,
            30,
            _muted,
            9f);
        _status.AutoEllipsis = false;

        _testButton = CreateButton("测试连接", 16, 360, 110, _paper, _ink, _hover);
        _cancelButton = CreateButton("取消", 356, 360, 72, _paper, _ink, _hover);
        _saveButton = CreateButton("保存", 436, 360, 88, _paper, _ink, _hover);

        _enabled.CheckedChanged += (_, _) => UpdateEnabledState();
        _testButton.Click += async (_, _) => await TestConnectionAsync();
        _saveButton.Click += (_, _) => Save();
        _cancelButton.DialogResult = DialogResult.Cancel;
        CancelButton = _cancelButton;
        AcceptButton = _saveButton;

        Controls.AddRange(
        [
            title,
            subtitle,
            _enabled,
            urlLabel,
            _url,
            urlHint,
            userNameLabel,
            _userName,
            passwordLabel,
            _password,
            _autoSync,
            securityHint,
            _status,
            _testButton,
            _cancelButton,
            _saveButton,
        ]);

        UpdateEnabledState();
        ResumeLayout(true);
    }

    public bool EnabledSetting { get; private set; }

    public bool AutoSyncSetting { get; private set; }

    public string UrlSetting { get; private set; } = string.Empty;

    public string UserNameSetting { get; private set; } = string.Empty;

    public string PasswordSetting { get; private set; } = string.Empty;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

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

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _testCancellation?.Cancel();
        _testCancellation?.Dispose();
        _testCancellation = null;
        base.OnFormClosing(e);
    }

    private async Task TestConnectionAsync()
    {
        if (_testing)
        {
            return;
        }

        var url = _url.Text.Trim();
        if (!WebDavClient.TryNormalizeUri(url, out _, out var error, out var insecure))
        {
            SetStatus(error, isError: true);
            _url.Focus();
            return;
        }

        _testing = true;
        _testCancellation?.Cancel();
        _testCancellation?.Dispose();
        _testCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(18));
        SetBusy(true);
        SetStatus("正在连接…", isError: false);

        try
        {
            using var client = new WebDavClient(
                url,
                _userName.Text.Trim(),
                _password.Text);
            await client.TestAsync(_testCancellation.Token);
            if (!IsDisposed)
            {
                SetStatus(
                    insecure
                        ? "连接成功。注意：HTTP 会明文传输密码，建议改用 HTTPS。"
                        : "连接成功，可以保存。",
                    isError: false,
                    warning: insecure);
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                SetStatus("测试已取消或超时，请检查服务器地址和网络。", isError: true);
            }
        }
        catch (WebDavException ex)
        {
            if (!IsDisposed)
            {
                SetStatus(ex.Message, isError: true);
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                SetStatus("测试失败：" + ex.Message, isError: true);
            }
        }
        finally
        {
            _testing = false;
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }
    }

    private void Save()
    {
        var url = _url.Text.Trim();
        if (_enabled.Checked)
        {
            if (!WebDavClient.TryNormalizeUri(url, out _, out var error, out var insecure))
            {
                SetStatus(error, isError: true);
                _url.Focus();
                return;
            }

            if (insecure)
            {
                var answer = MessageBox.Show(
                    this,
                    "当前地址使用 HTTP，用户名和密码可能被同一网络中的其他人看到。\n\n仍要保存吗？",
                    "WebDAV 安全提示",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }
            }
        }

        EnabledSetting = _enabled.Checked;
        AutoSyncSetting = _autoSync.Checked;
        UrlSetting = url;
        UserNameSetting = _userName.Text.Trim();
        PasswordSetting = _password.Text;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void UpdateEnabledState()
    {
        _autoSync.Enabled = _enabled.Checked;
    }

    private void SetBusy(bool busy)
    {
        _testButton.Enabled = !busy;
        _saveButton.Enabled = !busy;
        _testButton.Text = busy ? "测试中…" : "测试连接";
    }

    private void SetStatus(string text, bool isError, bool warning = false)
    {
        _status.Text = text;
        _status.ForeColor = isError
            ? _error
            : warning ? Color.FromArgb(180, 128, 48) : _success;
    }

    private Label CreateLabel(
        string text,
        int x,
        int y,
        int width,
        int height,
        Color color,
        float size)
    {
        return new Label
        {
            Text = text,
            Bounds = new Rectangle(x, y, width, height),
            BackColor = _paper,
            ForeColor = color,
            Font = new Font("Microsoft YaHei UI", size),
            AutoEllipsis = true,
        };
    }

    private TextBox CreateTextBox(int x, int y, int width, string text)
    {
        return new TextBox
        {
            Bounds = new Rectangle(x, y, width, 28),
            Text = text,
            BackColor = _field,
            ForeColor = _ink,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Microsoft YaHei UI", 9.5f),
        };
    }

    private CheckBox CreateCheckBox(string text, int x, int y, int width, bool isChecked)
    {
        return new ThemedCheckBox(_muted)
        {
            Text = text,
            Bounds = new Rectangle(x, y, width, 24),
            Checked = isChecked,
            BackColor = _paper,
            ForeColor = _ink,
            FlatStyle = FlatStyle.Standard,
            UseVisualStyleBackColor = false,
        };
    }

    private sealed class ThemedCheckBox : CheckBox
    {
        private readonly Color _disabledForeColor;

        public ThemedCheckBox(Color disabledForeColor)
        {
            _disabledForeColor = disabledForeColor;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled)
            {
                base.OnPaint(e);
                return;
            }

            // WinForms' default disabled text can be black on a dark background.
            e.Graphics.Clear(BackColor);
            var state = Checked
                ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedDisabled
                : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled;
            var glyph = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
            CheckBoxRenderer.DrawCheckBox(e.Graphics,
                new Point(0, (ClientSize.Height - glyph.Height) / 2), state);
            var textLeft = glyph.Width + LogicalToDeviceUnits(4);
            TextRenderer.DrawText(e.Graphics, Text, Font,
                new Rectangle(textLeft, 0, Math.Max(0, ClientSize.Width - textLeft), ClientSize.Height),
                _disabledForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    private Button CreateButton(
        string text,
        int x,
        int y,
        int width,
        Color paper,
        Color ink,
        Color hover)
    {
        var button = new Button
        {
            Text = text,
            Bounds = new Rectangle(x, y, width, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = paper,
            ForeColor = ink,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = hover;
        button.FlatAppearance.MouseOverBackColor = hover;
        button.FlatAppearance.MouseDownBackColor = hover;
        return button;
    }
}
