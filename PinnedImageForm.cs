using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskNote;

internal sealed class PinnedImageForm : Form
{
    private const int MinimumVisibleSize = 40;
    private const int ResizeTolerance = 6;
    private const int HandleSize = 7;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTopMost = 0x00000008;
    private const int CsDropShadow = 0x00020000;
    private const int TopMostBurstIntervalMs = 100;
    private const int TopMostIdleIntervalMs = 1000;
    private const int TopMostBurstTickCount = 6;

    private static readonly Color AccentColor = Color.FromArgb(238, 174, 76);

    private readonly Bitmap _image;
    private readonly bool _dark;
    private readonly ContextMenuStrip _menu;
    private readonly ToolTip _toolTip = new();
    private readonly System.Windows.Forms.Timer _topMostTimer = new();

    private Rectangle _dragStartBounds;
    private Point _dragStart;
    private DragKind _dragKind;
    private bool _active;
    private bool _topMostGuardSuspended;
    private int _topMostBurstTicksRemaining;

    public PinnedImageForm(Bitmap image, bool dark, Rectangle? initialBounds = null)
    {
        _image = image;
        _dark = dark;

        AutoScaleMode = AutoScaleMode.None;
        BackColor = dark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(251, 250, 247);
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None;
        MinimumSize = new Size(24, 24);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "DeskNote 贴图";
        TopMost = true;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint,
            true);

        Bounds = initialBounds is { Width: > 0, Height: > 0 } bounds
            ? bounds
            : CalculateClipboardBounds(image);

        _menu = CreateContextMenu();
        ContextMenuStrip = _menu;
        _toolTip.SetToolTip(this, "始终置顶 · 拖动移动 · 拖动边缘缩放 · 右键更多");
        _topMostTimer.Tick += (_, _) => OnTopMostTimerTick();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= WsExToolWindow | WsExTopMost;
            parameters.ClassStyle |= CsDropShadow;
            return parameters;
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        EnsureTopMost();
        StartTopMostGuard();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _topMostTimer.Stop();
        base.OnFormClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var graphics = e.Graphics;
        graphics.Clear(BackColor);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(_image, ClientRectangle);

        var borderWidth = _active ? 2 : 1;
        using var border = new Pen(
            _active ? AccentColor : Color.FromArgb(110, 110, 114),
            borderWidth);
        graphics.DrawRectangle(
            border,
            borderWidth / 2,
            borderWidth / 2,
            Width - borderWidth,
            Height - borderWidth);

        if (_active)
        {
            DrawHandles(graphics);
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _active = true;
        Invalidate();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        _active = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        _dragKind = HitTest(e.Location);
        if (_dragKind == DragKind.None)
        {
            _dragKind = DragKind.Move;
        }

        _dragStart = Cursor.Position;
        _dragStartBounds = Bounds;
        Capture = true;
        Cursor = CursorFor(_dragKind);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragKind != DragKind.None)
        {
            UpdateDrag();
            return;
        }

        Cursor = CursorFor(HitTest(e.Location));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || _dragKind == DragKind.None)
        {
            return;
        }

        _dragKind = DragKind.None;
        Capture = false;
        Cursor = CursorFor(HitTest(e.Location));
        Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape || keyData == Keys.Delete)
        {
            Close();
            return true;
        }

        if (keyData == (Keys.Control | Keys.C))
        {
            CopyImage();
            return true;
        }

        if (keyData == (Keys.Control | Keys.S))
        {
            SaveImage();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _topMostTimer.Dispose();
            _menu.Dispose();
            _toolTip.Dispose();
            _image.Dispose();
        }

        base.Dispose(disposing);
    }

    private void EnsureTopMost()
    {
        if (_topMostGuardSuspended || IsDisposed || !IsHandleCreated || !Visible)
        {
            return;
        }

        if (!TopMost)
        {
            TopMost = true;
        }

        NativeMethods.SetWindowPos(
            Handle,
            NativeMethods.HwndTopMost,
            0,
            0,
            0,
            0,
            NativeMethods.SwpNoMove
            | NativeMethods.SwpNoSize
            | NativeMethods.SwpNoActivate);
    }

    private void StartTopMostGuard()
    {
        _topMostBurstTicksRemaining = TopMostBurstTickCount;
        _topMostTimer.Interval = TopMostBurstIntervalMs;
        _topMostTimer.Start();
    }

    private void OnTopMostTimerTick()
    {
        EnsureTopMost();
        if (_topMostBurstTicksRemaining <= 0)
        {
            return;
        }

        _topMostBurstTicksRemaining--;
        if (_topMostBurstTicksRemaining == 0)
        {
            _topMostTimer.Interval = TopMostIdleIntervalMs;
        }
    }

    internal void SuspendTopMostGuard()
    {
        if (IsDisposed)
        {
            return;
        }

        _topMostGuardSuspended = true;
        _topMostTimer.Stop();
    }

    internal void ResumeTopMostGuard()
    {
        if (IsDisposed)
        {
            return;
        }

        _topMostGuardSuspended = false;
        StartTopMostGuard();
        EnsureTopMost();
    }

    private void RunWithTopMostGuardSuspended(Action action)
    {
        if (_topMostGuardSuspended)
        {
            action();
            return;
        }

        SuspendTopMostGuard();
        try
        {
            action();
        }
        finally
        {
            ResumeTopMostGuard();
        }
    }

    private void UpdateDrag()
    {
        var current = Cursor.Position;
        var offsetX = current.X - _dragStart.X;
        var offsetY = current.Y - _dragStart.Y;

        if (_dragKind == DragKind.Move)
        {
            var virtualScreen = SystemInformation.VirtualScreen;
            var x = Math.Clamp(
                _dragStartBounds.X + offsetX,
                virtualScreen.Left - Width + MinimumVisibleSize,
                virtualScreen.Right - MinimumVisibleSize);
            var y = Math.Clamp(
                _dragStartBounds.Y + offsetY,
                virtualScreen.Top - Height + MinimumVisibleSize,
                virtualScreen.Bottom - MinimumVisibleSize);
            Location = new Point(x, y);
            return;
        }

        var left = _dragStartBounds.Left;
        var top = _dragStartBounds.Top;
        var right = _dragStartBounds.Right;
        var bottom = _dragStartBounds.Bottom;
        var minimumWidth = Math.Max(24, MinimumSize.Width);
        var minimumHeight = Math.Max(24, MinimumSize.Height);

        if (_dragKind is DragKind.West or DragKind.NorthWest or DragKind.SouthWest)
        {
            left = Math.Min(_dragStartBounds.Left + offsetX, right - minimumWidth);
        }

        if (_dragKind is DragKind.East or DragKind.NorthEast or DragKind.SouthEast)
        {
            right = Math.Max(_dragStartBounds.Right + offsetX, left + minimumWidth);
        }

        if (_dragKind is DragKind.North or DragKind.NorthWest or DragKind.NorthEast)
        {
            top = Math.Min(_dragStartBounds.Top + offsetY, bottom - minimumHeight);
        }

        if (_dragKind is DragKind.South or DragKind.SouthWest or DragKind.SouthEast)
        {
            bottom = Math.Max(_dragStartBounds.Bottom + offsetY, top + minimumHeight);
        }

        Bounds = Rectangle.FromLTRB(left, top, right, bottom);
    }

    private DragKind HitTest(Point location)
    {
        var nearLeft = location.X <= ResizeTolerance;
        var nearRight = location.X >= ClientSize.Width - ResizeTolerance;
        var nearTop = location.Y <= ResizeTolerance;
        var nearBottom = location.Y >= ClientSize.Height - ResizeTolerance;

        if (nearTop && nearLeft)
        {
            return DragKind.NorthWest;
        }

        if (nearTop && nearRight)
        {
            return DragKind.NorthEast;
        }

        if (nearBottom && nearLeft)
        {
            return DragKind.SouthWest;
        }

        if (nearBottom && nearRight)
        {
            return DragKind.SouthEast;
        }

        if (nearTop)
        {
            return DragKind.North;
        }

        if (nearBottom)
        {
            return DragKind.South;
        }

        if (nearLeft)
        {
            return DragKind.West;
        }

        if (nearRight)
        {
            return DragKind.East;
        }

        return DragKind.None;
    }

    private void DrawHandles(Graphics graphics)
    {
        using var fill = new SolidBrush(Color.White);
        using var border = new Pen(AccentColor, 1);
        foreach (var handle in GetHandleBounds())
        {
            graphics.FillRectangle(fill, handle);
            graphics.DrawRectangle(border, handle.X, handle.Y, handle.Width - 1, handle.Height - 1);
        }
    }

    private Rectangle[] GetHandleBounds()
    {
        var half = HandleSize / 2;
        var centerX = ClientSize.Width / 2;
        var centerY = ClientSize.Height / 2;
        return
        [
            new Rectangle(0, 0, HandleSize, HandleSize),
            new Rectangle(centerX - half, 0, HandleSize, HandleSize),
            new Rectangle(ClientSize.Width - HandleSize, 0, HandleSize, HandleSize),
            new Rectangle(0, centerY - half, HandleSize, HandleSize),
            new Rectangle(ClientSize.Width - HandleSize, centerY - half, HandleSize, HandleSize),
            new Rectangle(0, ClientSize.Height - HandleSize, HandleSize, HandleSize),
            new Rectangle(centerX - half, ClientSize.Height - HandleSize, HandleSize, HandleSize),
            new Rectangle(ClientSize.Width - HandleSize, ClientSize.Height - HandleSize, HandleSize, HandleSize),
        ];
    }

    private ContextMenuStrip CreateContextMenu()
    {
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            BackColor = _dark ? Color.FromArgb(30, 30, 34) : Color.FromArgb(251, 250, 247),
            ForeColor = _dark ? Color.FromArgb(228, 228, 232) : Color.FromArgb(33, 33, 33),
        };

        var copy = (ToolStripMenuItem)menu.Items.Add(
            "复制图片",
            null,
            (_, _) => CopyImage());
        copy.ShortcutKeyDisplayString = "Ctrl+C";
        var save = (ToolStripMenuItem)menu.Items.Add(
            "另存为 PNG…",
            null,
            (_, _) => SaveImage());
        save.ShortcutKeyDisplayString = "Ctrl+S";
        var fit = menu.Items.Add("适应屏幕", null, (_, _) => FitToScreen());
        menu.Items.Add(new ToolStripSeparator());
        var close = (ToolStripMenuItem)menu.Items.Add(
            "关闭贴图",
            null,
            (_, _) => Close());
        close.ShortcutKeyDisplayString = "Esc";

        foreach (ToolStripItem item in menu.Items)
        {
            if (item is ToolStripMenuItem menuItem)
            {
                menuItem.ForeColor = menu.ForeColor;
            }
        }

        menu.Opening += (_, _) => fit.Enabled = FitScale() < 0.999;
        menu.Opening += (_, _) => SuspendTopMostGuard();
        menu.Closed += (_, _) => ResumeTopMostGuard();
        return menu;
    }

    private void CopyImage()
    {
        if (SnipService.TryCopyToClipboard(_image, out var error))
        {
            _toolTip.Show("已复制图片", this, Width / 2, Height / 2, 1200);
            return;
        }

        ShowMessage("复制贴图失败：" + error, "复制贴图", MessageBoxIcon.Warning);
    }

    private void SaveImage()
    {
        string? path = null;
        RunWithTopMostGuardSuspended(
            () => path = SnipService.PickPngPath(this, "保存贴图", "贴图"));
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        if (SnipService.TrySavePng(_image, path, out var error))
        {
            _toolTip.Show("已保存到 " + path, this, Width / 2, Height / 2, 1800);
            return;
        }

        ShowMessage("保存贴图失败：" + error, "保存贴图", MessageBoxIcon.Warning);
    }

    private void FitToScreen()
    {
        var scale = FitScale();
        if (scale >= 0.999)
        {
            return;
        }

        var screen = Screen.FromControl(this).WorkingArea;
        var width = Math.Max(24, (int)Math.Round(Width * scale));
        var height = Math.Max(24, (int)Math.Round(Height * scale));
        var x = Math.Clamp(
            Left,
            screen.Left,
            Math.Max(screen.Left, screen.Right - width));
        var y = Math.Clamp(
            Top,
            screen.Top,
            Math.Max(screen.Top, screen.Bottom - height));
        Bounds = new Rectangle(x, y, width, height);
    }

    private double FitScale()
    {
        var screen = Screen.FromControl(this).WorkingArea;
        return Math.Min(
            1d,
            Math.Min(
                Math.Max(1, screen.Width - 24) / (double)Math.Max(1, Width),
                Math.Max(1, screen.Height - 24) / (double)Math.Max(1, Height)));
    }

    private void ShowMessage(string text, string caption, MessageBoxIcon icon)
    {
        RunWithTopMostGuardSuspended(
            () => MessageBox.Show(
                this,
                text,
                caption,
                MessageBoxButtons.OK,
                icon));
    }

    private static Rectangle CalculateClipboardBounds(Bitmap image)
    {
        var cursor = Cursor.Position;
        var screen = Screen.FromPoint(cursor).WorkingArea;
        var scale = Math.Min(
            1d,
            Math.Min(
                screen.Width * 0.88 / Math.Max(1, image.Width),
                screen.Height * 0.88 / Math.Max(1, image.Height)));
        var width = Math.Max(24, (int)Math.Round(image.Width * scale));
        var height = Math.Max(24, (int)Math.Round(image.Height * scale));
        var x = cursor.X + 16;
        var y = cursor.Y + 16;

        if (x + width > screen.Right - 12)
        {
            x = screen.Right - width - 12;
        }

        if (y + height > screen.Bottom - 12)
        {
            y = screen.Bottom - height - 12;
        }

        x = Math.Max(screen.Left + 12, x);
        y = Math.Max(screen.Top + 12, y);
        return new Rectangle(x, y, width, height);
    }

    private static Cursor CursorFor(DragKind kind) =>
        kind switch
        {
            DragKind.NorthWest or DragKind.SouthEast => Cursors.SizeNWSE,
            DragKind.NorthEast or DragKind.SouthWest => Cursors.SizeNESW,
            DragKind.North or DragKind.South => Cursors.SizeNS,
            DragKind.West or DragKind.East => Cursors.SizeWE,
            DragKind.Move => Cursors.SizeAll,
            _ => Cursors.Default,
        };

    private enum DragKind
    {
        None,
        Move,
        North,
        South,
        East,
        West,
        NorthEast,
        NorthWest,
        SouthEast,
        SouthWest,
    }
}
