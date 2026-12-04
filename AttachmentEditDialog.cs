using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DeskNote;

internal static class AttachmentPicker
{
    public const string Filter =
        "图片或文件|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.tif;*.tiff;*.heic;*.heif;*.pdf;*.txt;*.doc;*.docx;*.xls;*.xlsx;*.ppt;*.pptx;*.zip;*.*|图片|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.tif;*.tiff;*.heic;*.heif|所有文件|*.*";

    public static string? Choose(Form owner, string title)
    {
        using var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = Filter,
            CheckFileExists = true,
            Multiselect = false,
            RestoreDirectory = true,
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }
}

internal sealed class AttachmentEditDialog : Form
{
    private readonly bool _dark;
    private readonly Color _paper;
    private readonly Color _ink;
    private readonly Color _field;
    private readonly Color _muted;
    private readonly Color _hover;
    private readonly TextBox _name;
    private readonly Label _replacement;

    public AttachmentEditDialog(AttachmentRef attachment, bool dark)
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

        Text = "编辑附件";
        ShowInTaskbar = false;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(500, 264);
        BackColor = _paper;
        ForeColor = _ink;
        Font = new Font("Microsoft YaHei UI", 9f);

        var title = CreateLabel("编辑附件", 16, 14, 468, 22, _ink, 11f);
        var nameLabel = CreateLabel("附件文件名", 16, 48, 468, 18, _ink, 9f);
        _name = new TextBox
        {
            Text = attachment.FileName,
            Bounds = new Rectangle(16, 68, 468, 25),
            BackColor = _field,
            ForeColor = _ink,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Microsoft YaHei UI", 9.5f),
        };
        _name.SelectAll();

        var description = CreateLabel(
            "回形针旁显示附件名称，替换文件会更新此条记录。\n"
            + "大小 " + FormatSize(attachment.Size) + " · 扩展名会影响系统默认打开方式。",
            16,
            102,
            468,
            38,
            _muted,
            8.5f);
        description.AutoEllipsis = false;

        var replace = CreateButton("替换文件…", 16, 150, 118);
        _replacement = CreateLabel("未替换，保留原文件", 146, 155, 338, 20, _muted, 9f);

        var nameHint = CreateLabel(
            "修改名称后，云端附件路径也会更新；旧文件会在同步成功后清理。",
            16,
            188,
            468,
            20,
            _muted,
            8.5f);
        nameHint.AutoEllipsis = false;

        var save = CreateButton("保存", 272, 220, 100);
        var cancel = CreateButton("取消", 384, 220, 100);
        save.BackColor = _hover;
        cancel.BackColor = _paper;

        replace.Click += (_, _) => ChooseReplacement();
        save.Click += (_, _) => SaveAndClose();
        cancel.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };
        AcceptButton = save;
        CancelButton = cancel;

        Controls.AddRange(
        [
            title,
            nameLabel,
            _name,
            description,
            replace,
            _replacement,
            nameHint,
            save,
            cancel,
        ]);
        ActiveControl = _name;
        ResumeLayout(true);
    }

    public string FileNameSetting { get; private set; } = string.Empty;

    public string? ReplacementPath { get; private set; }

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

    private void ChooseReplacement()
    {
        var selected = AttachmentPicker.Choose(this, "替换附件文件");
        if (string.IsNullOrEmpty(selected))
        {
            return;
        }

        ReplacementPath = selected;
        var fileName = Path.GetFileName(selected);
        _name.Text = fileName;
        _name.SelectAll();
        _replacement.Text = "将替换为：" + fileName;
        _replacement.ForeColor = _ink;
    }

    private void SaveAndClose()
    {
        var name = _name.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(
                this,
                "请填写附件文件名。",
                "编辑附件",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            _name.Focus();
            return;
        }

        if (name is "." or ".."
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || name.Contains('\\')
            || name.Contains('/'))
        {
            MessageBox.Show(
                this,
                "文件名不能包含路径分隔符或其他非法字符。",
                "编辑附件",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            _name.Focus();
            _name.SelectAll();
            return;
        }

        FileNameSetting = name;
        DialogResult = DialogResult.OK;
        Close();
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

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024)
        {
            return bytes + " B";
        }

        if (bytes < 1024L * 1024)
        {
            return (bytes / 1024d).ToString("0.0") + " KB";
        }

        return (bytes / 1024d / 1024d).ToString("0.0") + " MB";
    }
}
