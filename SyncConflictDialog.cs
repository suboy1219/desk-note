using System.Drawing;
using System.Windows.Forms;

namespace DeskNote;

internal sealed class SyncConflictDialog : Form
{
    private readonly Color _paper;
    private readonly Color _ink;
    private readonly Color _field;
    private readonly Color _muted;
    private readonly Color _hover;
    private readonly bool _dark;

    public SyncConflictDialog(
        string localText,
        string remoteText,
        DateTimeOffset? remoteLastModified,
        bool dark)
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

        Text = "同步冲突";
        ShowInTaskbar = false;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(660, 500);
        BackColor = _paper;
        ForeColor = _ink;
        Font = new Font("Microsoft YaHei UI", 9f);

        var title = CreateLabel("本地和远端都有修改", 16, 14, 628, 22, _ink, 11f);
        var description = CreateLabel(
            "请选择保留哪一份。选择前不会改动本地或远端内容。",
            16,
            42,
            628,
            20,
            _muted,
            9f);

        var localLabel = CreateLabel("本地版本", 16, 78, 628, 18, _ink, 9f);
        var localPreview = CreatePreview(localText, 16, 98, 628, 150);
        localPreview.TabStop = false;

        var remoteSuffix = remoteLastModified is null
            ? string.Empty
            : "（远端修改于 " + remoteLastModified.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + "）";
        var remoteLabel = CreateLabel("远端版本" + remoteSuffix, 16, 258, 628, 18, _ink, 9f);
        var remotePreview = CreatePreview(remoteText, 16, 278, 628, 150);
        remotePreview.TabStop = false;

        var keepLocal = CreateButton("保留本地并上传", 16, 452, 150);
        var useRemote = CreateButton("使用远端并下载", 174, 452, 150);
        var later = CreateButton("稍后处理", 526, 452, 118);

        keepLocal.Click += (_, _) =>
        {
            Resolution = ConflictResolution.KeepLocal;
            DialogResult = DialogResult.OK;
            Close();
        };
        useRemote.Click += (_, _) =>
        {
            Resolution = ConflictResolution.UseRemote;
            DialogResult = DialogResult.OK;
            Close();
        };
        later.Click += (_, _) =>
        {
            Resolution = ConflictResolution.Cancel;
            DialogResult = DialogResult.Cancel;
            Close();
        };

        CancelButton = later;
        Controls.AddRange(
        [
            title,
            description,
            localLabel,
            localPreview,
            remoteLabel,
            remotePreview,
            keepLocal,
            useRemote,
            later,
        ]);
        ActiveControl = later;
        ResumeLayout(true);
    }

    public ConflictResolution Resolution { get; private set; } = ConflictResolution.Cancel;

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

    private TextBox CreatePreview(string text, int x, int y, int width, int height)
    {
        var preview = AttachmentRef.HumanizeMarkers(
            text.Replace("\r\n", "\n").Replace('\r', '\n'));
        if (preview.Length == 0)
        {
            preview = "（空）";
        }
        else if (preview.Length > 3000)
        {
            preview = preview[..3000] + "\n…（仅显示前 3000 个字符）";
        }

        return new TextBox
        {
            Text = preview,
            Bounds = new Rectangle(x, y, width, height),
            Multiline = true,
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            BackColor = _field,
            ForeColor = _ink,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Microsoft YaHei UI", 9.5f),
        };
    }

    private Button CreateButton(string text, int x, int y, int width)
    {
        var button = new Button
        {
            Text = text,
            Bounds = new Rectangle(x, y, width, 32),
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
}
