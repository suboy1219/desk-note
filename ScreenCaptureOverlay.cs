using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeskNote;

internal enum SnipAction
{
    Cancel,
    Copy,
    Note,
    Pin,
    Save,
    Rectangle,
    Line,
}

internal sealed class SnipResult
{
    public SnipResult(
        SnipAction action,
        Rectangle screenBounds,
        Bitmap? image = null,
        string? savedPath = null)
    {
        Action = action;
        ScreenBounds = screenBounds;
        Image = image;
        SavedPath = savedPath;
    }

    public SnipAction Action { get; }

    public Rectangle ScreenBounds { get; }

    public Bitmap? Image { get; private set; }

    public string? SavedPath { get; }

    public Bitmap? TakeImage()
    {
        var image = Image;
        Image = null;
        return image;
    }
}

internal sealed class ScreenCaptureOverlay : Form
{
    private const int MinimumSelectionSize = 6;
    private const int SelectionHandleSize = 7;
    private const int ResizeTolerance = 7;
    private const int OutsideClickDragThreshold = 4;
    private const int ToolbarHeight = 36;
    private const int WsExToolWindow = 0x00000080;

    private static readonly Color AccentColor = Color.FromArgb(238, 174, 76);
    private static readonly Color ToolbarColor = Color.FromArgb(242, 27, 27, 31);
    private static readonly Color ToolbarHoverColor = Color.FromArgb(70, 255, 255, 255);
    private static readonly Color AnnotationColor = Color.FromArgb(235, 64, 52);

    private readonly Bitmap _screen;
    private readonly Rectangle _screenBounds;
    private readonly string? _saveDirectory;
    private readonly Font _hintFont = new("Microsoft YaHei UI", 10f);
    private readonly Font _labelFont = new("Microsoft YaHei UI", 9f);
    private readonly Font _toolbarFont = new("Microsoft YaHei UI", 9f);
    private readonly List<(Rectangle Bounds, SnipAction Action, string Text)> _toolbarButtons = [];
    private readonly List<AnnotationShape> _annotations = [];

    private Rectangle _selection;
    private Rectangle _dragStartBounds;
    private Rectangle _toolbarBounds;
    private Point _dragStart;
    private DragKind _dragKind;
    private bool _hasSelection;
    private bool _isDrawingAnnotation;
    private AnnotationKind _activeTool;
    private Point _annotationStart;
    private Point _annotationCurrent;
    private bool _pendingOutsideClick;
    private Point _outsideClickStart;
    private int _pressedButton = -1;
    private int _hoverButton = -1;
    private SnipResult? _result;

    public ScreenCaptureOverlay(
        Bitmap screen,
        Rectangle screenBounds,
        string? saveDirectory = null)
    {
        _screen = screen;
        _screenBounds = screenBounds;
        _saveDirectory = saveDirectory;

        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        Bounds = screenBounds;
        Cursor = Cursors.Cross;
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None;
        KeyPreview = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "DeskNote 截图";
        TopMost = true;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint,
            true);
    }

    public SnipResult? Result => _result;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= WsExToolWindow;
            return parameters;
        }
    }

    private bool IsDragging => _dragKind != DragKind.None;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var graphics = e.Graphics;
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.DrawImageUnscaled(_screen, 0, 0);

        using var dimBrush = new SolidBrush(Color.FromArgb(118, 0, 0, 0));
        if (_hasSelection)
        {
            using var dimRegion = new Region(ClientRectangle);
            dimRegion.Exclude(_selection);
            graphics.FillRegion(dimBrush, dimRegion);
            DrawAnnotations(graphics);
            DrawSelection(graphics);
        }
        else
        {
            graphics.FillRectangle(dimBrush, ClientRectangle);
        }

        DrawInstruction(graphics);

        if (!_hasSelection)
        {
            return;
        }

        DrawSizeBadge(graphics);
        if (IsDragging)
        {
            return;
        }

        DrawHandles(graphics);
        DrawToolbar(graphics);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (e.Button == MouseButtons.Right)
        {
            Cancel();
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        _pendingOutsideClick = false;

        if (_hasSelection
            && !IsDragging
            && _toolbarBounds.Contains(e.Location))
        {
            _pressedButton = HitTestToolbar(e.Location);
            Invalidate(_toolbarBounds);
            return;
        }

        if (e.Clicks >= 2 && !_hasSelection)
        {
            SelectScreenAt(e.Location);
            return;
        }

        if (_hasSelection && _activeTool != AnnotationKind.None)
        {
            if (!IsDragging && _selection.Contains(e.Location))
            {
                _isDrawingAnnotation = true;
                _annotationStart = ClampToSelection(e.Location);
                _annotationCurrent = _annotationStart;
                Cursor = Cursors.Cross;
                Invalidate(_selection);
                return;
            }

            BeginPendingOutsideClick(e.Location);
            return;
        }

        _dragStart = e.Location;
        _dragStartBounds = _selection;

        var handle = HitTestSelectionEdge(e.Location);
        if (_hasSelection && handle != DragKind.None)
        {
            _dragKind = handle;
            Cursor = CursorFor(handle);
        }
        else if (_hasSelection && _selection.Contains(e.Location))
        {
            _dragKind = DragKind.Move;
            Cursor = Cursors.SizeAll;
        }
        else if (_hasSelection)
        {
            BeginPendingOutsideClick(e.Location);
            return;
        }
        else
        {
            _dragKind = DragKind.Create;
            _hasSelection = true;
            _selection = new Rectangle(e.Location, Size.Empty);
            _annotations.Clear();
            _activeTool = AnnotationKind.None;
            _toolbarButtons.Clear();
            Cursor = Cursors.Cross;
        }

        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_pendingOutsideClick)
        {
            if (HasMovedOutsideClickThreshold(e.Location))
            {
                BeginSelectionFromPendingClick(e.Location);
            }

            return;
        }

        if (_isDrawingAnnotation)
        {
            _annotationCurrent = ClampToSelection(e.Location);
            Invalidate(_selection);
            return;
        }

        if (IsDragging)
        {
            UpdateDrag(e.Location);
            Invalidate();
            return;
        }

        var hover = _hasSelection ? HitTestToolbar(e.Location) : -1;
        if (hover != _hoverButton)
        {
            _hoverButton = hover;
            Invalidate(_toolbarBounds);
        }

        Cursor = CursorForSelection(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (_pendingOutsideClick)
        {
            var moved = HasMovedOutsideClickThreshold(e.Location);
            _pendingOutsideClick = false;
            if (moved)
            {
                BeginSelectionFromPendingClick(e.Location);
            }
            else
            {
                ExecuteAction(SnipAction.Copy);
                return;
            }
        }

        if (_isDrawingAnnotation)
        {
            _isDrawingAnnotation = false;
            var start = ToSelectionPoint(_annotationStart);
            var end = ToSelectionPoint(_annotationCurrent);
            if (start != end)
            {
                _annotations.Add(new AnnotationShape(_activeTool, start, end));
            }

            Invalidate(_selection);
            return;
        }

        if (_pressedButton >= 0)
        {
            var action = HitTestToolbar(e.Location);
            var pressedButton = _pressedButton;
            _pressedButton = -1;
            if (action == pressedButton && action >= 0)
            {
                ExecuteAction(_toolbarButtons[action].Action);
            }
            else
            {
                Invalidate(_toolbarBounds);
            }

            return;
        }

        if (!IsDragging)
        {
            return;
        }

        var wasCreating = _dragKind == DragKind.Create;
        _dragKind = DragKind.None;

        if (wasCreating
            && (_selection.Width < MinimumSelectionSize
                || _selection.Height < MinimumSelectionSize))
        {
            _hasSelection = false;
            _selection = Rectangle.Empty;
        }

        if (_hasSelection)
        {
            UpdateToolbarLayout();
        }

        Cursor = CursorForSelection(e.Location);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!IsDragging && _hoverButton >= 0)
        {
            _hoverButton = -1;
            Invalidate(_toolbarBounds);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (_isDrawingAnnotation || _activeTool != AnnotationKind.None)
            {
                _isDrawingAnnotation = false;
                _activeTool = AnnotationKind.None;
                Cursor = Cursors.Cross;
                Invalidate();
            }
            else
            {
                Cancel();
            }

            return true;
        }

        if (keyData == (Keys.Control | Keys.Z))
        {
            if (_annotations.Count > 0)
            {
                _annotations.RemoveAt(_annotations.Count - 1);
                Invalidate(_selection);
            }

            return true;
        }

        if (keyData == Keys.Enter)
        {
            if (!_hasSelection)
            {
                SelectScreenAt(PointToClient(Cursor.Position));
            }

            ExecuteAction(SnipAction.Pin);
            return true;
        }

        if (keyData == (Keys.Control | Keys.C))
        {
            if (!_hasSelection)
            {
                SelectScreenAt(PointToClient(Cursor.Position));
            }

            ExecuteAction(SnipAction.Copy);
            return true;
        }

        if (keyData == (Keys.Control | Keys.Enter))
        {
            if (!_hasSelection)
            {
                SelectScreenAt(PointToClient(Cursor.Position));
            }

            ExecuteAction(SnipAction.Note);
            return true;
        }

        if (keyData == (Keys.Control | Keys.S))
        {
            if (!_hasSelection)
            {
                SelectScreenAt(PointToClient(Cursor.Position));
            }

            ExecuteAction(SnipAction.Save);
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hintFont.Dispose();
            _labelFont.Dispose();
            _toolbarFont.Dispose();
            _screen.Dispose();
        }

        base.Dispose(disposing);
    }

    private void UpdateDrag(Point location)
    {
        if (_dragKind == DragKind.Create)
        {
            _selection = Normalize(Rectangle.FromLTRB(
                _dragStart.X,
                _dragStart.Y,
                location.X,
                location.Y));
            _selection = ClampToClient(_selection);
            return;
        }

        if (_dragKind == DragKind.Move)
        {
            var offsetX = location.X - _dragStart.X;
            var offsetY = location.Y - _dragStart.Y;
            var x = Math.Clamp(
                _dragStartBounds.X + offsetX,
                0,
                Math.Max(0, ClientSize.Width - _dragStartBounds.Width));
            var y = Math.Clamp(
                _dragStartBounds.Y + offsetY,
                0,
                Math.Max(0, ClientSize.Height - _dragStartBounds.Height));
            _selection = new Rectangle(x, y, _dragStartBounds.Width, _dragStartBounds.Height);
            return;
        }

        _selection = ResizeSelection(
            _dragStartBounds,
            _dragKind,
            location.X - _dragStart.X,
            location.Y - _dragStart.Y);
    }

    private void ExecuteAction(SnipAction action)
    {
        if (action == SnipAction.Cancel)
        {
            Cancel();
            return;
        }

        if (!_hasSelection)
        {
            return;
        }

        if (action is SnipAction.Rectangle or SnipAction.Line)
        {
            var tool = action == SnipAction.Line
                ? AnnotationKind.Line
                : AnnotationKind.Rectangle;
            _activeTool = _activeTool == tool ? AnnotationKind.None : tool;
            _isDrawingAnnotation = false;
            Cursor = Cursors.Cross;
            Invalidate();
            return;
        }

        if (action == SnipAction.Save)
        {
            SaveSelection();
            return;
        }

        try
        {
            var image = CreateResultImage();
            _result = new SnipResult(action, GetScreenSelectionBounds(), image);
            Close();
        }
        catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException)
        {
            ShowError("无法生成截图：" + ex.Message);
        }
    }

    private void SaveSelection()
    {
        var path = SnipService.PickPngPath(this, "保存截图", "截图", _saveDirectory);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            using var image = CreateResultImage();
            if (!SnipService.TrySavePng(image, path, out var error))
            {
                ShowError("保存截图失败：" + error);
                return;
            }

            _result = new SnipResult(SnipAction.Save, GetScreenSelectionBounds(), savedPath: path);
            Close();
        }
        catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException)
        {
            ShowError("保存截图失败：" + ex.Message);
        }
    }

    private void Cancel()
    {
        _result = new SnipResult(SnipAction.Cancel, GetScreenSelectionBounds());
        Close();
    }

    private void SelectScreenAt(Point localPoint)
    {
        var screenPoint = new Point(
            _screenBounds.X + localPoint.X,
            _screenBounds.Y + localPoint.Y);
        var screen = Screen.FromPoint(screenPoint);
        var selection = new Rectangle(
            screen.Bounds.X - _screenBounds.X,
            screen.Bounds.Y - _screenBounds.Y,
            screen.Bounds.Width,
            screen.Bounds.Height);

        _selection = ClampToClient(selection);
        if (_selection.Width < MinimumSelectionSize
            || _selection.Height < MinimumSelectionSize)
        {
            return;
        }

        _hasSelection = true;
        _dragKind = DragKind.None;
        _pressedButton = -1;
        UpdateToolbarLayout();
        Invalidate();
    }

    private void UpdateToolbarLayout()
    {
        _toolbarButtons.Clear();
        if (!_hasSelection)
        {
            return;
        }

        var definitions = new[]
        {
            (Action: SnipAction.Rectangle, Text: "方框"),
            (Action: SnipAction.Line, Text: "直线"),
            (Action: SnipAction.Note, Text: "加入便签"),
            (Action: SnipAction.Pin, Text: "贴图"),
            (Action: SnipAction.Copy, Text: "复制"),
            (Action: SnipAction.Save, Text: "保存"),
            (Action: SnipAction.Cancel, Text: "取消"),
        };

        var buttonWidths = definitions
            .Select(definition => Math.Max(
                54,
                TextRenderer.MeasureText(
                    definition.Text,
                    _toolbarFont,
                    Size.Empty,
                    TextFormatFlags.SingleLine).Width + 26))
            .ToArray();
        var totalWidth = buttonWidths.Sum() + 8;
        var x = Math.Clamp(
            _selection.Right - totalWidth,
            8,
            Math.Max(8, ClientSize.Width - totalWidth - 8));
        var y = _selection.Bottom + 10;
        if (y + ToolbarHeight > ClientSize.Height - 8)
        {
            y = _selection.Top - ToolbarHeight - 10;
        }

        if (y < 8)
        {
            y = Math.Max(8, _selection.Bottom - ToolbarHeight - 8);
        }

        y = Math.Clamp(y, 8, Math.Max(8, ClientSize.Height - ToolbarHeight - 8));
        _toolbarBounds = new Rectangle(x, y, totalWidth, ToolbarHeight);

        var buttonX = x + 4;
        for (var index = 0; index < definitions.Length; index++)
        {
            var width = buttonWidths[index];
            _toolbarButtons.Add((
                new Rectangle(buttonX, y + 4, width, ToolbarHeight - 8),
                definitions[index].Action,
                definitions[index].Text));
            buttonX += width;
        }
    }

    private void DrawSelection(Graphics graphics)
    {
        using var border = new Pen(AccentColor, 1);
        graphics.DrawRectangle(
            border,
            _selection.X,
            _selection.Y,
            Math.Max(0, _selection.Width - 1),
            Math.Max(0, _selection.Height - 1));
    }

    private void DrawHandles(Graphics graphics)
    {
        using var fill = new SolidBrush(Color.White);
        using var border = new Pen(AccentColor, 1);
        foreach (var handle in GetHandleBounds(_selection))
        {
            graphics.FillRectangle(fill, handle);
            graphics.DrawRectangle(border, handle.X, handle.Y, handle.Width - 1, handle.Height - 1);
        }
    }

    private void DrawToolbar(Graphics graphics)
    {
        if (_toolbarButtons.Count == 0)
        {
            return;
        }

        using var path = CreateRoundedPath(_toolbarBounds, 7);
        using var background = new SolidBrush(ToolbarColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.FillPath(background, path);

        for (var index = 0; index < _toolbarButtons.Count; index++)
        {
            var button = _toolbarButtons[index];
            var isActiveTool = IsActiveToolButton(button.Action);
            if (isActiveTool)
            {
                using var activePath = CreateRoundedPath(button.Bounds, 5);
                using var activeBrush = new SolidBrush(Color.FromArgb(58, AccentColor));
                graphics.FillPath(activeBrush, activePath);
            }
            else if (index == _hoverButton || index == _pressedButton)
            {
                using var hoverPath = CreateRoundedPath(button.Bounds, 5);
                using var hoverBrush = new SolidBrush(ToolbarHoverColor);
                graphics.FillPath(hoverBrush, hoverPath);
            }

            var color = isActiveTool
                || button.Action is SnipAction.Note or SnipAction.Pin
                ? AccentColor
                : Color.White;
            TextRenderer.DrawText(
                graphics,
                button.Text,
                _toolbarFont,
                button.Bounds,
                color,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine);
        }
    }

    private void DrawInstruction(Graphics graphics)
    {
        var text = _hasSelection
            ? _activeTool == AnnotationKind.None
                ? "拖动边缘调整 · 点选区外复制并关闭 · 方框/直线标注 · Enter 贴图 · Esc 取消"
                : "选区内拖动绘制 · Ctrl+Z 撤销 · 点选区外复制并关闭 · Esc 退出标注"
            : "拖动选择区域 · 双击整屏 · Enter 贴图 · Esc 取消";
        var textSize = TextRenderer.MeasureText(
            text,
            _hintFont,
            Size.Empty,
            TextFormatFlags.SingleLine);
        var width = textSize.Width + 28;
        var height = textSize.Height + 12;
        var screen = Screen.FromPoint(Cursor.Position);
        var bounds = new Rectangle(
            screen.Bounds.X - _screenBounds.X,
            screen.Bounds.Y - _screenBounds.Y,
            screen.Bounds.Width,
            screen.Bounds.Height);
        var x = bounds.Left + Math.Max(8, (bounds.Width - width) / 2);
        var y = bounds.Top + 18;
        var pill = new Rectangle(x, y, width, height);

        using var path = CreateRoundedPath(pill, height / 2);
        using var background = new SolidBrush(ToolbarColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.FillPath(background, path);
        TextRenderer.DrawText(
            graphics,
            text,
            _hintFont,
            pill,
            Color.White,
            TextFormatFlags.HorizontalCenter
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine);
    }

    private void DrawSizeBadge(Graphics graphics)
    {
        var text = _selection.Width + " × " + _selection.Height;
        var textSize = TextRenderer.MeasureText(
            text,
            _labelFont,
            Size.Empty,
            TextFormatFlags.SingleLine);
        var badgeWidth = textSize.Width + 14;
        var badgeHeight = textSize.Height + 8;
        var x = _selection.Left;
        var y = _selection.Top - badgeHeight - 5;
        if (y < 6)
        {
            y = _selection.Top + 6;
        }

        x = Math.Clamp(x, 6, Math.Max(6, ClientSize.Width - badgeWidth - 6));
        var badge = new Rectangle(x, y, badgeWidth, badgeHeight);

        using var path = CreateRoundedPath(badge, 4);
        using var background = new SolidBrush(ToolbarColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.FillPath(background, path);
        TextRenderer.DrawText(
            graphics,
            text,
            _labelFont,
            badge,
            Color.White,
            TextFormatFlags.HorizontalCenter
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine);
    }

    private Cursor CursorForSelection(Point location)
    {
        if (!_hasSelection)
        {
            return Cursors.Cross;
        }

        if (_toolbarBounds.Contains(location))
        {
            return HitTestToolbar(location) >= 0 ? Cursors.Hand : Cursors.Default;
        }

        if (_activeTool != AnnotationKind.None)
        {
            return _selection.Contains(location) ? Cursors.Cross : Cursors.Default;
        }

        var edge = HitTestSelectionEdge(location);
        if (edge != DragKind.None)
        {
            return CursorFor(edge);
        }

        return _selection.Contains(location) ? Cursors.SizeAll : Cursors.Cross;
    }

    private static Cursor CursorFor(DragKind kind) =>
        kind switch
        {
            DragKind.NorthWest or DragKind.SouthEast => Cursors.SizeNWSE,
            DragKind.NorthEast or DragKind.SouthWest => Cursors.SizeNESW,
            DragKind.North or DragKind.South => Cursors.SizeNS,
            DragKind.West or DragKind.East => Cursors.SizeWE,
            DragKind.Move => Cursors.SizeAll,
            _ => Cursors.Cross,
        };

    private DragKind HitTestSelectionEdge(Point location)
    {
        if (!_hasSelection)
        {
            return DragKind.None;
        }

        var left = Math.Abs(location.X - _selection.Left) <= ResizeTolerance;
        var right = Math.Abs(location.X - _selection.Right) <= ResizeTolerance;
        var top = Math.Abs(location.Y - _selection.Top) <= ResizeTolerance;
        var bottom = Math.Abs(location.Y - _selection.Bottom) <= ResizeTolerance;
        var withinX = location.X >= _selection.Left - ResizeTolerance
            && location.X <= _selection.Right + ResizeTolerance;
        var withinY = location.Y >= _selection.Top - ResizeTolerance
            && location.Y <= _selection.Bottom + ResizeTolerance;

        if (top && left)
        {
            return DragKind.NorthWest;
        }

        if (top && right)
        {
            return DragKind.NorthEast;
        }

        if (bottom && left)
        {
            return DragKind.SouthWest;
        }

        if (bottom && right)
        {
            return DragKind.SouthEast;
        }

        if (top && withinX)
        {
            return DragKind.North;
        }

        if (bottom && withinX)
        {
            return DragKind.South;
        }

        if (left && withinY)
        {
            return DragKind.West;
        }

        return right && withinY ? DragKind.East : DragKind.None;
    }

    private int HitTestToolbar(Point location)
    {
        if (!_hasSelection || !_toolbarBounds.Contains(location))
        {
            return -1;
        }

        for (var index = 0; index < _toolbarButtons.Count; index++)
        {
            if (_toolbarButtons[index].Bounds.Contains(location))
            {
                return index;
            }
        }

        return -1;
    }

    private Rectangle ResizeSelection(
        Rectangle start,
        DragKind kind,
        int offsetX,
        int offsetY)
    {
        var left = start.Left;
        var top = start.Top;
        var right = start.Right;
        var bottom = start.Bottom;

        if (kind is DragKind.West or DragKind.NorthWest or DragKind.SouthWest)
        {
            left = Math.Clamp(start.Left + offsetX, 0, right - MinimumSelectionSize);
        }

        if (kind is DragKind.East or DragKind.NorthEast or DragKind.SouthEast)
        {
            right = Math.Clamp(
                start.Right + offsetX,
                left + MinimumSelectionSize,
                ClientSize.Width);
        }

        if (kind is DragKind.North or DragKind.NorthWest or DragKind.NorthEast)
        {
            top = Math.Clamp(start.Top + offsetY, 0, bottom - MinimumSelectionSize);
        }

        if (kind is DragKind.South or DragKind.SouthWest or DragKind.SouthEast)
        {
            bottom = Math.Clamp(
                start.Bottom + offsetY,
                top + MinimumSelectionSize,
                ClientSize.Height);
        }

        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private Rectangle GetScreenSelectionBounds()
    {
        if (!_hasSelection)
        {
            return Rectangle.Empty;
        }

        return new Rectangle(
            _screenBounds.X + _selection.X,
            _screenBounds.Y + _selection.Y,
            _selection.Width,
            _selection.Height);
    }

    private Rectangle ClampToClient(Rectangle rectangle)
    {
        var clamped = Rectangle.Intersect(rectangle, new Rectangle(Point.Empty, ClientSize));
        return Normalize(clamped);
    }

    private static Rectangle Normalize(Rectangle rectangle) =>
        Rectangle.FromLTRB(
            Math.Min(rectangle.Left, rectangle.Right),
            Math.Min(rectangle.Top, rectangle.Bottom),
            Math.Max(rectangle.Left, rectangle.Right),
            Math.Max(rectangle.Top, rectangle.Bottom));

    private Point ClampToSelection(Point point) =>
        new(
            Math.Clamp(point.X, _selection.Left, Math.Max(_selection.Left, _selection.Right - 1)),
            Math.Clamp(point.Y, _selection.Top, Math.Max(_selection.Top, _selection.Bottom - 1)));

    private bool HasMovedOutsideClickThreshold(Point point) =>
        Math.Abs(point.X - _outsideClickStart.X) >= OutsideClickDragThreshold
        || Math.Abs(point.Y - _outsideClickStart.Y) >= OutsideClickDragThreshold;

    private void BeginPendingOutsideClick(Point location)
    {
        _dragStart = location;
        _outsideClickStart = location;
        _dragStartBounds = _selection;
        _pendingOutsideClick = true;
        Cursor = Cursors.Cross;
    }

    private void BeginSelectionFromPendingClick(Point location)
    {
        _pendingOutsideClick = false;
        _dragKind = DragKind.Create;
        _hasSelection = true;
        _selection = ClampToClient(Normalize(Rectangle.FromLTRB(
            _dragStart.X,
            _dragStart.Y,
            location.X,
            location.Y)));
        _annotations.Clear();
        _activeTool = AnnotationKind.None;
        _toolbarButtons.Clear();
        Cursor = Cursors.Cross;
        Invalidate();
    }

    private Point ToSelectionPoint(Point clientPoint) =>
        new(clientPoint.X - _selection.X, clientPoint.Y - _selection.Y);

    private bool IsActiveToolButton(SnipAction action) =>
        (_activeTool == AnnotationKind.Rectangle && action == SnipAction.Rectangle)
        || (_activeTool == AnnotationKind.Line && action == SnipAction.Line);

    private void DrawAnnotations(Graphics graphics)
    {
        if (_annotations.Count == 0 && !_isDrawingAnnotation)
        {
            return;
        }

        var state = graphics.Save();
        graphics.SetClip(_selection);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;

        foreach (var annotation in _annotations)
        {
            DrawAnnotation(
                graphics,
                annotation.Kind,
                annotation.Start,
                annotation.End,
                _selection.Location);
        }

        if (_isDrawingAnnotation)
        {
            DrawAnnotation(
                graphics,
                _activeTool,
                ToSelectionPoint(_annotationStart),
                ToSelectionPoint(_annotationCurrent),
                _selection.Location);
        }

        graphics.Restore(state);
    }

    private static void DrawAnnotation(
        Graphics graphics,
        AnnotationKind kind,
        Point start,
        Point end,
        Point offset)
    {
        using var pen = new Pen(AnnotationColor, 2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        var from = new Point(start.X + offset.X, start.Y + offset.Y);
        var to = new Point(end.X + offset.X, end.Y + offset.Y);
        if (kind == AnnotationKind.Line)
        {
            graphics.DrawLine(pen, from, to);
            return;
        }

        var rectangle = Normalize(Rectangle.FromLTRB(from.X, from.Y, to.X, to.Y));
        graphics.DrawRectangle(pen, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
    }

    private Bitmap CreateResultImage()
    {
        var image = SnipService.Crop(_screen, _selection);
        if (_annotations.Count == 0)
        {
            return image;
        }

        try
        {
            using var graphics = Graphics.FromImage(image);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            foreach (var annotation in _annotations)
            {
                DrawAnnotation(
                    graphics,
                    annotation.Kind,
                    annotation.Start,
                    annotation.End,
                    Point.Empty);
            }

            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static Rectangle[] GetHandleBounds(Rectangle selection)
    {
        var half = SelectionHandleSize / 2;
        var centerX = selection.Left + selection.Width / 2;
        var centerY = selection.Top + selection.Height / 2;
        return
        [
            new Rectangle(selection.Left - half, selection.Top - half, SelectionHandleSize, SelectionHandleSize),
            new Rectangle(centerX - half, selection.Top - half, SelectionHandleSize, SelectionHandleSize),
            new Rectangle(selection.Right - half, selection.Top - half, SelectionHandleSize, SelectionHandleSize),
            new Rectangle(selection.Left - half, centerY - half, SelectionHandleSize, SelectionHandleSize),
            new Rectangle(selection.Right - half, centerY - half, SelectionHandleSize, SelectionHandleSize),
            new Rectangle(selection.Left - half, selection.Bottom - half, SelectionHandleSize, SelectionHandleSize),
            new Rectangle(centerX - half, selection.Bottom - half, SelectionHandleSize, SelectionHandleSize),
            new Rectangle(selection.Right - half, selection.Bottom - half, SelectionHandleSize, SelectionHandleSize),
        ];
    }

    private static GraphicsPath CreateRoundedPath(Rectangle bounds, int radius)
    {
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        if (diameter <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    private void ShowError(string text)
    {
        MessageBox.Show(
            this,
            text,
            "DeskNote 截图",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }

    private enum DragKind
    {
        None,
        Create,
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

    private enum AnnotationKind
    {
        None,
        Rectangle,
        Line,
    }

    private readonly record struct AnnotationShape(
        AnnotationKind Kind,
        Point Start,
        Point End);
}
