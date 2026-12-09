using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DeskNote;

internal sealed class ClipboardHistoryView : UserControl
{
    private static readonly Color ErrorColor = Color.FromArgb(196, 92, 78);

    private readonly ClipboardHistoryStore _store;
    private readonly Panel _header;
    private readonly Label _title;
    private readonly Label _summary;
    private readonly Label _searchLabel;
    private readonly TextBox _search;
    private readonly Button _clearButton;
    private readonly Panel _listHost;
    private readonly FlowLayoutPanel _list;
    private readonly Label _empty;
    private readonly ToolTip _toolTip = new();
    private readonly ContextMenuStrip _entryMenu;
    private readonly ToolStripMenuItem _copyMenuItem;
    private readonly ToolStripMenuItem _deleteMenuItem;
    private readonly Font _titleFont = new("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
    private readonly Font _bodyFont = new("Microsoft YaHei UI", 9.5f);
    private readonly Font _metaFont = new("Microsoft YaHei UI", 8.5f);

    private ClipboardHistoryEntry? _contextEntry;
    private bool _dark;

    public ClipboardHistoryView(ClipboardHistoryStore store, bool dark)
    {
        _store = store;
        _dark = dark;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Color.FromArgb(251, 250, 247);
        Font = _bodyFont;
        Padding = new Padding(14, 4, 14, 8);
        DoubleBuffered = true;

        _title = new Label
        {
            Text = "剪贴板历史",
            Font = _titleFont,
            AutoEllipsis = true,
            UseMnemonic = false,
        };

        _summary = new Label
        {
            Font = _metaFont,
            AutoEllipsis = true,
            UseMnemonic = false,
        };

        _searchLabel = new Label
        {
            Text = "搜索",
            Font = _metaFont,
            AutoEllipsis = true,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Cursor = Cursors.IBeam,
        };

        _search = new TextBox
        {
            PlaceholderText = "搜索剪贴板记录…",
            BorderStyle = BorderStyle.FixedSingle,
            Font = _bodyFont,
        };
        _search.TextChanged += (_, _) => RefreshHistory();
        _searchLabel.Click += (_, _) => _search.Focus();

        _clearButton = new Button
        {
            Text = "清空",
            FlatStyle = FlatStyle.Flat,
            Font = _metaFont,
            TabStop = true,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        _clearButton.FlatAppearance.BorderSize = 1;
        _clearButton.Click += (_, _) => ClearWithConfirmation();

        _header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 78,
        };
        _header.Controls.Add(_title);
        _header.Controls.Add(_summary);
        _header.Controls.Add(_searchLabel);
        _header.Controls.Add(_search);
        _header.Controls.Add(_clearButton);
        _header.Resize += (_, _) => LayoutHeader();

        _list = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(0, 6, 0, 0),
        };
        _list.ClientSizeChanged += (_, _) => ResizeCards();

        _empty = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = _bodyFont,
            AutoEllipsis = true,
            UseMnemonic = false,
        };

        _listHost = new Panel
        {
            Dock = DockStyle.Fill,
        };
        _listHost.Controls.Add(_list);
        _listHost.Controls.Add(_empty);
        _empty.BringToFront();

        _entryMenu = new ContextMenuStrip();
        _copyMenuItem = new ToolStripMenuItem("复制到剪贴板");
        _deleteMenuItem = new ToolStripMenuItem("删除此记录");
        _copyMenuItem.Click += (_, _) => CopyContextEntry();
        _deleteMenuItem.Click += (_, _) => DeleteContextEntry();
        _entryMenu.Items.Add(_copyMenuItem);
        _entryMenu.Items.Add(_deleteMenuItem);
        _entryMenu.Opening += (_, _) =>
        {
            _contextEntry = _entryMenu.SourceControl?.Tag as ClipboardHistoryEntry;
            _copyMenuItem.Enabled = _contextEntry is not null;
            _deleteMenuItem.Enabled = _contextEntry is not null;
        };

        Controls.Add(_listHost);
        Controls.Add(_header);

        LayoutHeader();
        ApplyTheme(dark);
        ResumeLayout(true);
    }

    public event Action<ClipboardHistoryEntry>? CopyRequested;

    public event Action<string, bool>? StatusChanged;

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        var paper = dark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(251, 250, 247);
        var ink = dark ? Color.FromArgb(228, 228, 232) : Color.FromArgb(33, 33, 33);
        var muted = dark ? Color.FromArgb(140, 140, 150) : Color.FromArgb(128, 128, 124);
        var field = dark ? Color.FromArgb(23, 23, 27) : Color.FromArgb(241, 240, 235);
        var hover = dark ? Color.FromArgb(46, 46, 53) : Color.FromArgb(231, 230, 224);
        var hint = dark ? Color.FromArgb(140, 140, 150) : Color.FromArgb(165, 165, 160);

        BackColor = paper;
        _header.BackColor = paper;
        _title.BackColor = paper;
        _title.ForeColor = ink;
        _summary.BackColor = paper;
        _summary.ForeColor = muted;
        _searchLabel.BackColor = paper;
        _searchLabel.ForeColor = muted;
        _search.BackColor = field;
        _search.ForeColor = ink;
        _clearButton.BackColor = field;
        _clearButton.ForeColor = ink;
        _clearButton.FlatAppearance.BorderColor = hover;
        _clearButton.FlatAppearance.MouseOverBackColor = hover;
        _clearButton.FlatAppearance.MouseDownBackColor = hover;
        _list.BackColor = paper;
        _listHost.BackColor = paper;
        _empty.BackColor = paper;
        _empty.ForeColor = hint;

        _entryMenu.BackColor = paper;
        _entryMenu.ForeColor = ink;
        _copyMenuItem.ForeColor = ink;
        _deleteMenuItem.ForeColor = ink;

        RefreshHistory();
    }

    public void NotifyEntryAdded()
    {
        RefreshHistory();
        if (!IsDisposed && _list.Controls.Count > 0)
        {
            _list.ScrollControlIntoView(_list.Controls[0]);
        }
    }

    public int ClearExpired(DateTime now)
    {
        var removed = _store.ClearDue(now);
        if (removed > 0)
        {
            RefreshHistory();
        }

        return removed;
    }

    public void FocusSearch() => _search.Focus();

    public void RefreshHistory()
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        var query = _search.Text.Trim();
        var visible = string.IsNullOrEmpty(query)
            ? _store.Entries.ToList()
            : _store.Entries.Where(entry => Matches(entry, query)).ToList();
        var total = _store.Entries.Count;

        _toolTip.RemoveAll();
        _list.SuspendLayout();
        try
        {
            var oldCards = _list.Controls.Cast<Control>().ToArray();
            _list.Controls.Clear();
            foreach (var card in oldCards)
            {
                card.Dispose();
            }

            foreach (var entry in visible)
            {
                _list.Controls.Add(CreateCard(entry));
            }
        }
        finally
        {
            _list.ResumeLayout(true);
        }

        _list.Visible = visible.Count > 0;
        _empty.Visible = visible.Count == 0;
        if (_empty.Visible)
        {
            _empty.Text = total == 0
                ? "还没有剪贴板记录\r\n复制文本、图片或文件后会出现在这里。\r\n最多保留最近 "
                    + ClipboardHistoryStore.MaxEntries + " 条，每天 23:00 自动清空。"
                : "没有匹配的记录\r\n换个关键词试试。";
            _empty.BringToFront();
        }

        _clearButton.Enabled = total > 0;
        if (!string.IsNullOrEmpty(_store.LastError))
        {
            _summary.Text = _store.LastError;
            _summary.ForeColor = ErrorColor;
        }
        else
        {
            _summary.ForeColor = _dark
                ? Color.FromArgb(140, 140, 150)
                : Color.FromArgb(128, 128, 124);
            _summary.Text = string.IsNullOrEmpty(query)
                ? total == 0
                    ? "还没有记录 · 上限 " + ClipboardHistoryStore.MaxEntries + " 条"
                    : "共 " + total + " / " + ClipboardHistoryStore.MaxEntries
                        + " 条 · 每天 23:00 自动清空"
                : "找到 " + visible.Count + " 条 / 共 " + total + " 条 · 每天 23:00 自动清空";
        }

        ResizeCards();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            _entryMenu.Dispose();
            _titleFont.Dispose();
            _bodyFont.Dispose();
            _metaFont.Dispose();
        }

        base.Dispose(disposing);
    }

    private void LayoutHeader()
    {
        if (_header.ClientSize.Width <= 0)
        {
            return;
        }

        var unit = DeviceDpi / 96f;
        int Scale(int value) => (int)Math.Round(value * unit);

        var width = _header.ClientSize.Width;
        var clearWidth = Scale(56);
        var clearHeight = Scale(26);
        _clearButton.SetBounds(
            Math.Max(0, width - clearWidth),
            Scale(1),
            clearWidth,
            clearHeight);
        _title.SetBounds(0, 0, Math.Max(0, width - clearWidth - Scale(8)), Scale(24));
        _summary.SetBounds(0, Scale(25), width, Scale(18));
        var searchLabelWidth = Scale(32);
        _searchLabel.SetBounds(0, Scale(45), searchLabelWidth, Scale(27));
        _search.SetBounds(
            searchLabelWidth + Scale(4),
            Scale(46),
            Math.Max(0, width - searchLabelWidth - Scale(4)),
            Scale(27));
    }

    private Control CreateCard(ClipboardHistoryEntry entry)
    {
        var unit = DeviceDpi / 96f;
        int Scale(int value) => (int)Math.Round(value * unit);

        var cardBackground = _dark
            ? Color.FromArgb(38, 38, 44)
            : Color.FromArgb(246, 245, 240);
        var ink = _dark ? Color.FromArgb(228, 228, 232) : Color.FromArgb(33, 33, 33);
        var muted = _dark ? Color.FromArgb(140, 140, 150) : Color.FromArgb(128, 128, 124);
        var field = _dark ? Color.FromArgb(23, 23, 27) : Color.FromArgb(241, 240, 235);

        var card = new Panel
        {
            Width = GetCardWidth(),
            Height = Scale(56),
            Margin = new Padding(0, 0, 0, Scale(5)),
            BackColor = cardBackground,
            Tag = entry,
            Cursor = Cursors.Hand,
        };

        var meta = new Label
        {
            Text = entry.CopiedAt.ToString("HH:mm:ss") + "  ·  " + DescribeKind(entry),
            Font = _metaFont,
            BackColor = cardBackground,
            ForeColor = muted,
            AutoEllipsis = true,
            UseMnemonic = false,
            Tag = entry,
        };
        meta.SetBounds(Scale(8), Scale(4), card.Width - Scale(66), Scale(16));
        meta.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(meta);

        var copyButton = new Button
        {
            Text = "复制",
            Font = _metaFont,
            FlatStyle = FlatStyle.Flat,
            BackColor = field,
            ForeColor = ink,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            TabStop = true,
        };
        copyButton.FlatAppearance.BorderSize = 1;
        copyButton.FlatAppearance.BorderColor = _dark
            ? Color.FromArgb(60, 60, 68)
            : Color.FromArgb(224, 222, 214);
        copyButton.FlatAppearance.MouseOverBackColor = _dark
            ? Color.FromArgb(46, 46, 53)
            : Color.FromArgb(231, 230, 224);
        copyButton.SetBounds(card.Width - Scale(50), Scale(3), Scale(42), Scale(22));
        copyButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        copyButton.Click += (_, _) => CopyRequested?.Invoke(entry);
        _toolTip.SetToolTip(copyButton, "复制到系统剪贴板");
        card.Controls.Add(copyButton);

        if (entry.Kind == ClipboardEntryKind.Image)
        {
            AddImagePreview(card, entry, cardBackground, muted);
        }
        else
        {
            var preview = new PreviewLabel
            {
                Text = BuildPreview(entry),
                Font = _bodyFont,
                ForeColor = ink,
                BackColor = cardBackground,
                Tag = entry,
            };
            preview.SetBounds(
                Scale(8),
                Scale(21),
                card.Width - Scale(16),
                Scale(31));
            preview.Anchor = AnchorStyles.Top | AnchorStyles.Left
                | AnchorStyles.Right | AnchorStyles.Bottom;
            WireCardControl(preview, entry);
            card.Controls.Add(preview);
            _toolTip.SetToolTip(preview, BuildToolTip(entry));
        }

        WireCardControl(card, entry);
        WireCardControl(meta, entry);
        _toolTip.SetToolTip(meta, "双击复制 · 右键可删除");
        return card;
    }

    private void AddImagePreview(
        Panel card,
        ClipboardHistoryEntry entry,
        Color cardBackground,
        Color muted)
    {
        var unit = DeviceDpi / 96f;
        int Scale(int value) => (int)Math.Round(value * unit);

        var picture = new PictureBox
        {
            BackColor = _dark ? Color.FromArgb(23, 23, 27) : Color.FromArgb(241, 240, 235),
            SizeMode = PictureBoxSizeMode.Zoom,
            Tag = entry,
        };
        picture.SetBounds(Scale(8), Scale(19), Scale(34), Scale(34));
        var imagePath = _store.GetImagePath(entry);
        LoadThumbnail(picture, imagePath);
        WireCardControl(picture, entry);
        card.Controls.Add(picture);

        var detail = new Label
        {
            Text = imagePath is null
                ? "图片文件已丢失"
                : entry.ImageWidth + " × " + entry.ImageHeight + "\r\n双击复制图片",
            Font = _bodyFont,
            BackColor = cardBackground,
            ForeColor = imagePath is null ? ErrorColor : muted,
            Tag = entry,
            UseMnemonic = false,
        };
        detail.SetBounds(
            Scale(48),
            Scale(21),
            card.Width - Scale(56),
            Scale(31));
        detail.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        WireCardControl(detail, entry);
        card.Controls.Add(detail);
        _toolTip.SetToolTip(detail, "双击复制图片 · 右键可删除");
    }

    private void WireCardControl(Control control, ClipboardHistoryEntry entry)
    {
        control.Tag = entry;
        control.ContextMenuStrip = _entryMenu;
        control.DoubleClick += (_, _) => CopyRequested?.Invoke(entry);
    }

    private void LoadThumbnail(PictureBox picture, string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            using var stream = File.OpenRead(path);
            using var source = Image.FromStream(stream);
            var image = new Bitmap(source);
            picture.Image = image;
            picture.Disposed += (_, _) => image.Dispose();
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            picture.Image = null;
        }
    }

    private void ClearWithConfirmation()
    {
        var message = "确定清空全部剪贴板历史吗？\r\n图片记录也会一并删除。";
        if (MessageBox.Show(
                FindForm(),
                message,
                "清空剪贴板历史",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        var count = _store.ClearAll();
        RefreshHistory();
        StatusChanged?.Invoke(
            string.IsNullOrEmpty(_store.LastError)
                ? count > 0
                    ? "已清空 " + count + " 条剪贴板记录"
                    : "剪贴板历史已经是空的"
                : _store.LastError,
            !string.IsNullOrEmpty(_store.LastError));
    }

    private void CopyContextEntry()
    {
        if (_contextEntry is not null)
        {
            CopyRequested?.Invoke(_contextEntry);
        }
    }

    private void DeleteContextEntry()
    {
        if (_contextEntry is null)
        {
            return;
        }

        var removed = _store.Remove(_contextEntry.Id);
        _contextEntry = null;
        if (!removed)
        {
            return;
        }

        RefreshHistory();
        StatusChanged?.Invoke(
            string.IsNullOrEmpty(_store.LastError)
                ? "已删除一条剪贴板记录"
                : _store.LastError,
            !string.IsNullOrEmpty(_store.LastError));
    }

    private void ResizeCards()
    {
        if (IsDisposed || Disposing || _list.Controls.Count == 0)
        {
            return;
        }

        var width = GetCardWidth();
        foreach (Control card in _list.Controls)
        {
            if (card.Width != width)
            {
                card.Width = width;
            }
        }
    }

    private int GetCardWidth()
    {
        var width = _list.ClientSize.Width
            - _list.Padding.Horizontal
            - SystemInformation.VerticalScrollBarWidth
            - LogicalToDeviceUnits(6);
        return Math.Max(LogicalToDeviceUnits(160), width);
    }

    private static bool Matches(ClipboardHistoryEntry entry, string query)
    {
        if (entry.Kind == ClipboardEntryKind.Text)
        {
            return entry.Text?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true;
        }

        if (entry.Kind == ClipboardEntryKind.Files)
        {
            return entry.Files.Any(path =>
                path.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        }

        return "图片".Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || (entry.ImageWidth + "×" + entry.ImageHeight).Contains(query, StringComparison.Ordinal);
    }

    private static string DescribeKind(ClipboardHistoryEntry entry) =>
        entry.Kind switch
        {
            ClipboardEntryKind.Text => "文本 · " + (entry.Text?.Length ?? 0) + " 字",
            ClipboardEntryKind.Image => "图片 · "
                + entry.ImageWidth + " × " + entry.ImageHeight,
            ClipboardEntryKind.Files => entry.Files.Count + " 个文件",
            _ => "剪贴板",
        };

    private static string BuildPreview(ClipboardHistoryEntry entry)
    {
        if (entry.Kind == ClipboardEntryKind.Files)
        {
            var builder = new StringBuilder();
            foreach (var path in entry.Files.Take(5))
            {
                if (builder.Length > 0)
                {
                    builder.Append('\n');
                }

                builder.Append(Path.GetFileName(path));
            }

            if (entry.Files.Count > 5)
            {
                builder.Append("\n…还有 ").Append(entry.Files.Count - 5).Append(" 个文件");
            }

            return builder.ToString();
        }

        const int previewLimit = 1200;
        var text = (entry.Text ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .TrimEnd();
        if (text.Length == 0)
        {
            return "（空白文本）";
        }

        return text.Length <= previewLimit
            ? text
            : text[..previewLimit] + "\n…";
    }

    private static string BuildToolTip(ClipboardHistoryEntry entry)
    {
        if (entry.Kind == ClipboardEntryKind.Files)
        {
            return string.Join("\r\n", entry.Files);
        }

        var text = entry.Text ?? string.Empty;
        return text.Length <= 1400 ? text : text[..1400] + "…";
    }

    private sealed class PreviewLabel : Control
    {
        public PreviewLabel()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                ClientRectangle,
                ForeColor,
                TextFormatFlags.Left
                | TextFormatFlags.Top
                | TextFormatFlags.WordBreak
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPrefix
                | TextFormatFlags.TextBoxControl);
        }
    }
}
