using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Form = System.Windows.Forms.Form;
using RichTextBox = System.Windows.Controls.RichTextBox;

internal static class Program
{
    private static readonly Type NoteType = Assembly.Load("DeskNote").GetType("DeskNote.NoteForm")!;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static void Main()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DeskNote.EditorTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var form = (Form)Activator.CreateInstance(NoteType, new object[] { true, directory })!;
            var editor = Field<RichTextBox>(form, "_editor");
            var paragraph = (Paragraph)editor.Document.Blocks.FirstBlock;
            var document = editor.Document;

            editor.AppendText("hello");
            Check(paragraph.Background is null, "typing does not synchronously rewrite paragraph styles");
            RaiseComposition(editor, TextCompositionManager.PreviewTextInputStartEvent);
            editor.AppendText("ni");
            Call(form, "ApplyEntryColors");
            var width = document.PageWidth;
            Call(form, "UpdateDocumentWidth");
            Call(form, "SaveNote");
            Check(paragraph.Background is null && Same(width, document.PageWidth), "composition blocks styling and layout changes");
            Check(!File.Exists(Path.Combine(directory, "note.txt")), "provisional text is not saved");

            RaiseComposition(editor, TextCompositionManager.PreviewTextInputUpdateEvent);
            Pump();
            Check(Field<bool>(form, "_isComposing"), "composition survives queued dispatcher work");
            var key = new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, Key.Escape)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            };
            Call(form, "OnEditorPreviewKeyDown", editor, key);
            Check(!key.Handled, "Escape remains available to cancel the IME candidate");

            RaiseComposition(editor, TextCompositionManager.PreviewTextInputEvent);
            Check(Field<bool>(form, "_isComposing"), "commit remains protected until WPF finishes dispatching");
            new TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text = "hello你";
            Pump();
            Check(!Field<bool>(form, "_isComposing"), "composition completion resumes editor maintenance");
            editor.CaretPosition = paragraph.ContentEnd;
            var caret = editor.CaretPosition;
            Call(form, "SaveNote");
            Call(form, "ApplyEntryColors");
            Check(File.ReadAllText(Path.Combine(directory, "note.txt")) == "hello你", "only committed text is saved");
            Check(ReferenceEquals(editor.Document, document) && caret.CompareTo(editor.CaretPosition) == 0,
                "idle formatting keeps the document and caret");
            Check(paragraph.Background is not null && !Field<bool>(form, "_dirty"), "formatting does not create another unsaved edit");

            RaiseComposition(editor, TextCompositionManager.PreviewTextInputStartEvent);
            RaiseComposition(editor, TextCompositionManager.PreviewTextInputEvent);
            RaiseComposition(editor, TextCompositionManager.PreviewTextInputStartEvent);
            Pump();
            Check(Field<bool>(form, "_isComposing"), "an old completion cannot clear a newer composition");
            Call(form, "ScheduleCompositionCompletion");
            Pump();
            Check(!Field<bool>(form, "_isComposing"), "focus loss or cancellation releases the composition guard");

            editor.AppendText("!");
            Call(form, "SaveNote");
            Check(File.ReadAllText(Path.Combine(directory, "note.txt")) == "hello你!", "ordinary typing continues saving after cancellation");

            var styledBackground = paragraph.Background;
            editor.AppendText(" more");
            Call(form, "SaveNote");
            Call(form, "ApplyEntryColors");
            Check(ReferenceEquals(paragraph.Background, styledBackground),
                "typing within an existing entry does not rebuild paragraph styles");

            Call(form, "SetEditorText", "replacement");
            var replacementParagraph = (Paragraph)editor.Document.Blocks.FirstBlock;
            Call(form, "ApplyEntryColors");
            Check(replacementParagraph.Background is not null,
                "replacing the document reapplies entry styles");

            var attachmentDirectory = Path.Combine(
                Path.GetTempPath(),
                "DeskNote.AttachmentTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(attachmentDirectory);
            try
            {
                using var attachmentForm = (Form)Activator.CreateInstance(
                    NoteType,
                    new object[] { true, attachmentDirectory })!;
                var attachmentType = Assembly.Load("DeskNote").GetType("DeskNote.AttachmentRef")!;
                var attachment = attachmentType.GetMethod(
                    "Create",
                    BindingFlags.Static | BindingFlags.Public)!
                    .Invoke(null, new object[] { new string('a', 64), 1L, "file.txt" })!;
                var attachmentParagraph = (Paragraph)NoteType
                    .GetMethod("CreateAttachmentParagraph", Private)!
                    .Invoke(attachmentForm, new[] { attachment })!;
                var attachmentEditor = new RichTextBox
                {
                    Document = new FlowDocument(new Paragraph(new Run("before"))),
                };
                var attachmentWindow = new System.Windows.Window
                {
                    Width = 320,
                    Height = 240,
                    Content = attachmentEditor,
                };
                attachmentWindow.Show();
                attachmentWindow.Activate();
                attachmentEditor.Focus();
                Keyboard.Focus(attachmentEditor);
                Pump();
                attachmentEditor.Document.Blocks.Add(attachmentParagraph);
                attachmentEditor.CaretPosition = attachmentParagraph.ContentStart;
                attachmentEditor.Focus();
                Keyboard.Focus(attachmentEditor);
                Pump();
                attachmentEditor.Document.Blocks.Remove(attachmentParagraph);

                Check(attachmentEditor.CanUndo, "deleting an attachment paragraph survives undo serialization");
                attachmentEditor.Undo();
                Pump();
                var restoredParagraph = attachmentEditor.Document.Blocks.OfType<Paragraph>().Last();
                var restoredButton = (System.Windows.Controls.Button)
                    ((InlineUIContainer)restoredParagraph.Inlines.FirstInline).Child;
                Check(restoredButton.Tag is string, "undo restores the attachment marker");
                attachmentWindow.Close();
            }
            finally
            {
                Directory.Delete(attachmentDirectory, recursive: true);
            }

            RunSnipChecks();
            RunScreenshotAnnotationChecks();
            RunPinnedTopMostChecks();
            RunSettingsChecks();
            RunStartupRegistrationChecks();
            RunClipboardHistoryChecks();
            RunClipboardHistoryLimitChecks();
            RunClipboardHistoryDeduplicationChecks();
            RunImageImportChecks();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static T Field<T>(Form form, string name) => (T)NoteType.GetField(name, Private)!.GetValue(form)!;
    private static void Call(Form form, string name, params object[] args) => NoteType.GetMethod(name, Private)!.Invoke(form, args);
    private static object? CallStatic(Type type, string name, params object[] args) =>
        type.GetMethod(name, BindingFlags.Static | BindingFlags.Public)!.Invoke(null, args);
    private static bool Same(double a, double b) => a.Equals(b);
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }

    private static void RaiseComposition(RichTextBox editor, RoutedEvent routedEvent) => editor.RaiseEvent(
        new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, editor, ""))
        {
            RoutedEvent = routedEvent,
            Handled = true, // Also verify the listener observes events consumed by WPF/IME.
        });

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void RunSnipChecks()
    {
        var assembly = Assembly.Load("DeskNote");
        var rules = assembly.GetType("DeskNote.SnipHotkeyRules")!;
        bool Valid(uint modifiers, uint key) =>
            (bool)CallStatic(rules, "IsValid", modifiers, key)!;

        Check(Valid(0, (uint)System.Windows.Forms.Keys.F1), "F1 is a valid single-key snip shortcut");
        Check(!Valid(0, (uint)System.Windows.Forms.Keys.A),
            "plain letters are rejected as snip shortcuts");
        Check(Valid(2, (uint)System.Windows.Forms.Keys.A),
            "Ctrl plus a letter is a valid snip shortcut");
        Check(!Valid(1, (uint)System.Windows.Forms.Keys.F4),
            "Alt+F4 remains reserved");

        var service = assembly.GetType("DeskNote.SnipService")!;
        var crop = service.GetMethod("Crop", BindingFlags.Static | BindingFlags.Public)!;
        using var source = new Bitmap(48, 32);
        using (var graphics = Graphics.FromImage(source))
        {
            graphics.Clear(Color.CornflowerBlue);
        }

        source.SetPixel(7, 9, Color.Red);
        using var cropped = (Bitmap)crop.Invoke(
            null,
            new object[] { source, new Rectangle(6, 8, 12, 10) })!;
        Check(cropped.Width == 12 && cropped.Height == 10,
            "screenshot crop preserves the requested size");
        Check(cropped.GetPixel(1, 1).ToArgb() == Color.Red.ToArgb(),
            "screenshot crop reads pixels from the selection");
    }

    private static void RunScreenshotAnnotationChecks()
    {
        var assembly = Assembly.Load("DeskNote");
        var overlayType = assembly.GetType("DeskNote.ScreenCaptureOverlay")!;
        var actionType = assembly.GetType("DeskNote.SnipAction")!;
        var mouseDown = overlayType.GetMethod("OnMouseDown", Private)!;
        var mouseMove = overlayType.GetMethod("OnMouseMove", Private)!;
        var mouseUp = overlayType.GetMethod("OnMouseUp", Private)!;
        var executeAction = overlayType.GetMethod("ExecuteAction", Private)!;
        var createResultImage = overlayType.GetMethod("CreateResultImage", Private)!;
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

        using (var source = new Bitmap(240, 180))
        using (var graphics = Graphics.FromImage(source))
        {
            graphics.Clear(Color.CornflowerBlue);

            using var overlay = (Form)Activator.CreateInstance(
                overlayType,
                new object?[] { source, new Rectangle(0, 0, 240, 180), null })!;
            overlayType.GetField("_hasSelection", Instance)!.SetValue(overlay, true);
            overlayType.GetField("_selection", Instance)!
                .SetValue(overlay, new Rectangle(20, 20, 160, 100));
            executeAction.Invoke(overlay, new[] { Enum.Parse(actionType, "Rectangle") });

            Drag(
                overlay,
                mouseDown,
                mouseMove,
                mouseUp,
                new System.Drawing.Point(40, 40),
                new System.Drawing.Point(120, 80));
            using var result = (Bitmap)createResultImage.Invoke(overlay, null)!;
            Check(result.Width == 160 && result.Height == 100,
                "annotated screenshot keeps the selected size");
            Check(HasAnnotationColor(result, new System.Drawing.Point(20, 40)),
                "rectangle annotation is rendered into the result image");
        }

        using (var source = new Bitmap(240, 180))
        using (var graphics = Graphics.FromImage(source))
        {
            graphics.Clear(Color.CornflowerBlue);

            using var overlay = (Form)Activator.CreateInstance(
                overlayType,
                new object?[] { source, new Rectangle(0, 0, 240, 180), null })!;
            overlayType.GetField("_hasSelection", Instance)!.SetValue(overlay, true);
            overlayType.GetField("_selection", Instance)!
                .SetValue(overlay, new Rectangle(20, 20, 160, 100));
            executeAction.Invoke(overlay, new[] { Enum.Parse(actionType, "Line") });

            Drag(
                overlay,
                mouseDown,
                mouseMove,
                mouseUp,
                new System.Drawing.Point(40, 40),
                new System.Drawing.Point(130, 90));
            using var result = (Bitmap)createResultImage.Invoke(overlay, null)!;
            Check(HasAnnotationColor(result, new System.Drawing.Point(65, 45)),
                "line annotation is rendered into the result image");
        }

        using (var source = new Bitmap(240, 180))
        using (var graphics = Graphics.FromImage(source))
        {
            graphics.Clear(Color.CornflowerBlue);
            source.SetPixel(30, 30, Color.Red);

            using var overlay = (Form)Activator.CreateInstance(
                overlayType,
                new object?[] { source, new Rectangle(0, 0, 240, 180), null })!;
            overlayType.GetField("_hasSelection", Instance)!.SetValue(overlay, true);
            overlayType.GetField("_selection", Instance)!
                .SetValue(overlay, new Rectangle(20, 20, 160, 100));

            var outside = new System.Drawing.Point(5, 5);
            mouseDown.Invoke(
                overlay,
                new object[]
                {
                    new System.Windows.Forms.MouseEventArgs(
                        System.Windows.Forms.MouseButtons.Left, 1, outside.X, outside.Y, 0),
                });
            mouseUp.Invoke(
                overlay,
                new object[]
                {
                    new System.Windows.Forms.MouseEventArgs(
                        System.Windows.Forms.MouseButtons.Left, 1, outside.X, outside.Y, 0),
                });

            var result = overlayType.GetField("_result", Instance)!.GetValue(overlay);
            Check(result is not null && result.GetType().GetProperty("Action")!.GetValue(result)!.ToString() == "Copy",
                "clicking outside the selection copies and closes the screenshot");
            using var copied = (Bitmap)result!.GetType().GetMethod("TakeImage")!.Invoke(result, null)!;
            Check(copied.Width == 160 && copied.Height == 100,
                "outside-click copy keeps the selected size");
            Check(copied.GetPixel(10, 10).ToArgb() == Color.Red.ToArgb(),
                "outside-click copy keeps the selected pixels");
        }

        using (var source = new Bitmap(240, 180))
        using (var graphics = Graphics.FromImage(source))
        {
            graphics.Clear(Color.CornflowerBlue);

            using var overlay = (Form)Activator.CreateInstance(
                overlayType,
                new object?[] { source, new Rectangle(0, 0, 240, 180), null })!;
            overlayType.GetField("_hasSelection", Instance)!.SetValue(overlay, true);
            overlayType.GetField("_selection", Instance)!
                .SetValue(overlay, new Rectangle(20, 20, 160, 100));

            Drag(
                overlay,
                mouseDown,
                mouseMove,
                mouseUp,
                new System.Drawing.Point(5, 5),
                new System.Drawing.Point(100, 100));
            var result = overlayType.GetField("_result", Instance)!.GetValue(overlay);
            var selection = (Rectangle)overlayType.GetField("_selection", Instance)!.GetValue(overlay)!;
            Check(result is null && selection == new Rectangle(5, 5, 95, 95),
                "dragging outside the selection starts a new selection instead of copying");
        }
    }

    private static void Drag(
        Form overlay,
        MethodInfo mouseDown,
        MethodInfo mouseMove,
        MethodInfo mouseUp,
        System.Drawing.Point from,
        System.Drawing.Point to)
    {
        mouseDown.Invoke(
            overlay,
            new object[]
            {
                new System.Windows.Forms.MouseEventArgs(
                    System.Windows.Forms.MouseButtons.Left,
                    1,
                    from.X,
                    from.Y,
                    0),
            });
        mouseMove.Invoke(
            overlay,
            new object[]
            {
                new System.Windows.Forms.MouseEventArgs(
                    System.Windows.Forms.MouseButtons.Left,
                    0,
                    to.X,
                    to.Y,
                    0),
            });
        mouseUp.Invoke(
            overlay,
            new object[]
            {
                new System.Windows.Forms.MouseEventArgs(
                    System.Windows.Forms.MouseButtons.Left,
                    1,
                    to.X,
                    to.Y,
                    0),
            });
    }

    private static bool HasAnnotationColor(Bitmap image, System.Drawing.Point center)
    {
        for (var y = Math.Max(0, center.Y - 2); y <= Math.Min(image.Height - 1, center.Y + 2); y++)
        {
            for (var x = Math.Max(0, center.X - 2); x <= Math.Min(image.Width - 1, center.X + 2); x++)
            {
                var color = image.GetPixel(x, y);
                if (color.R > 180 && color.G < 120 && color.B < 120)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void RunPinnedTopMostChecks()
    {
        var assembly = Assembly.Load("DeskNote");
        var pinnedType = assembly.GetType("DeskNote.PinnedImageForm")!;
        var ensureTopMost = pinnedType.GetMethod("EnsureTopMost", Private)!;
        var topMostTick = pinnedType.GetMethod("OnTopMostTimerTick", Private)!;

        using var source = new Bitmap(120, 80);
        using var pinned = (Form)Activator.CreateInstance(
            pinnedType,
            new object[] { source, false, new Rectangle(20, 20, 120, 80) })!;
        pinned.Show();
        System.Windows.Forms.Application.DoEvents();

        var timer = (System.Windows.Forms.Timer)pinnedType
            .GetField("_topMostTimer", Private)!
            .GetValue(pinned)!;
        Check(timer.Enabled && timer.Interval == 100,
            "pinned image starts a fast topmost watchdog after showing");

        for (var index = 0; index < 6; index++)
        {
            topMostTick.Invoke(pinned, null);
        }

        Check(timer.Interval == 1000,
            "pinned image settles into a low-frequency topmost watchdog");

        pinned.TopMost = false;
        System.Windows.Forms.Application.DoEvents();
        ensureTopMost.Invoke(pinned, null);
        System.Windows.Forms.Application.DoEvents();
        var style = GetWindowLong(pinned.Handle, GwlExStyle);
        Check(pinned.TopMost && (style & WsExTopMost) != 0,
            "pinned image can reassert its always-on-top window style");

        pinned.Close();
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    private const int GwlExStyle = -20;
    private const int WsExTopMost = 0x00000008;

    private static void RunSettingsChecks()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "DeskNote.SettingsTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var pictures = Path.Combine(directory, "pictures");
        Directory.CreateDirectory(pictures);

        try
        {
            using (var form = (Form)Activator.CreateInstance(
                NoteType,
                new object[] { true, directory })!)
            {
                Check(Field<bool>(form, "_snipHideNote"),
                    "screenshots hide the note by default");
                NoteType.GetField("_snipHideNote", Private)!.SetValue(form, false);
                NoteType.GetField("_snipSaveDirectory", Private)!.SetValue(form, pictures);
                Call(form, "SaveSettings");
            }

            using var loaded = (Form)Activator.CreateInstance(
                NoteType,
                new object[] { true, directory })!;
            Check(!Field<bool>(loaded, "_snipHideNote"),
                "hide-note screenshot option persists");
            Check(Field<string>(loaded, "_snipSaveDirectory") == pictures,
                "screenshot save directory persists");

            var dialogType = Assembly.Load("DeskNote").GetType("DeskNote.SettingsDialog")!;
            using var dialog = (Form)Activator.CreateInstance(
                dialogType,
                new object[]
                {
                    NativeModAlt,
                    0x73u,
                    0u,
                    0x70u,
                    0u,
                    0x72u,
                    false,
                    pictures,
                    true,
                    true,
                })!;
            Check(!(bool)dialogType.GetProperty("HideNoteSetting")!.GetValue(dialog)!,
                "settings panel receives the hide-note option");
            Check((string)dialogType.GetProperty("SaveDirectorySetting")!.GetValue(dialog)!
                == pictures,
                "settings panel receives the save directory");
            Check((bool)dialogType.GetProperty("StartAtLoginSetting")!.GetValue(dialog)!,
                "settings panel displays the current startup registration");
            var startupSwitch = (System.Windows.Forms.CheckBox)dialogType
                .GetField("_startAtLogin", Private)!.GetValue(dialog)!;
            startupSwitch.Checked = false;
            Check(!(bool)dialogType.GetProperty("StartAtLoginSetting")!.GetValue(dialog)!,
                "settings panel exposes changes to the startup switch");
            RunSettingsLayoutChecks(dialogType);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void RunSettingsLayoutChecks(Type dialogType)
    {
        static IEnumerable<System.Windows.Forms.Control> Descendants(System.Windows.Forms.Control parent)
        {
            foreach (System.Windows.Forms.Control child in parent.Controls)
            {
                yield return child;
                foreach (var descendant in Descendants(child)) yield return descendant;
            }
        }

        foreach (var scale in new[] { 1f, 1.5f, 2f, 3f })
        {
            using var dialog = (Form)Activator.CreateInstance(dialogType, new object[]
            {
                NativeModAlt, 0x72u, 0u, 0x70u, 0u, 0x72u, true, string.Empty, true, false,
            })!;
            dialog.TopMost = false;
            dialog.Show();
            Pump();

            // Simulate DPI-scaled controls and fonts, then a smaller monitor's work area.
            // The real monitor's DPI is kept unchanged during the regression run.
            var controls = Descendants(dialog).Prepend(dialog).ToArray();
            var fonts = controls.Select(control => control.Font).ToArray();
            var factor = scale * 96f / dialog.DeviceDpi;
            dialog.AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;
            dialog.Scale(new SizeF(factor, factor));
            for (var i = 0; i < controls.Length; i++)
            {
                controls[i].Font = new Font(fonts[i].FontFamily, fonts[i].Size * factor, fonts[i].Style);
            }

            var workArea = new Rectangle(-1280, 30, 1280, 690);
            dialogType.GetMethod("FitToWorkingArea", Private)!
                .Invoke(dialog, new object[] { workArea, true });
            Pump();
            Check(workArea.Contains(dialog.Bounds),
                $"settings fit a monitor with a negative origin at {scale * 100}% scaling");

            var scroll = controls.OfType<System.Windows.Forms.Panel>()
                .Single(panel => panel.AutoScroll);
            var save = (System.Windows.Forms.Button)dialog.AcceptButton!;
            var cancel = (System.Windows.Forms.Button)dialog.CancelButton!;
            var restore = controls.OfType<System.Windows.Forms.Button>()
                .Single(button => button.Text == "恢复默认");
            Rectangle InDialog(System.Windows.Forms.Control control) =>
                dialog.RectangleToClient(control.Parent!.RectangleToScreen(control.Bounds));
            Check(new[] { save, cancel, restore }.All(button =>
                    dialog.ClientRectangle.Contains(InDialog(button))
                    && InDialog(button).Top >= InDialog(scroll).Bottom),
                $"settings actions remain visible outside the scroll area at {scale * 100}% scaling");
            Check(!scroll.HorizontalScroll.Visible,
                $"settings content fits the viewport width at {scale * 100}% scaling");

            if (scale >= 2f)
            {
                Check(scroll.VerticalScroll.Visible,
                    $"settings overflow can be scrolled at {scale * 100}% scaling");
            }

            var directoryHint = controls.OfType<System.Windows.Forms.Label>()
                .Single(label => label.Text == "「保存」截图时会优先打开这个文件夹。");
            scroll.ScrollControlIntoView(directoryHint);
            Pump();
            Check(InDialog(scroll).Contains(InDialog(directoryHint)),
                $"the last settings row can be reached at {scale * 100}% scaling");
            Check(controls.OfType<System.Windows.Forms.Label>().All(label =>
                    label.Height >= label.GetPreferredSize(new System.Drawing.Size(label.Width, 0)).Height),
                $"settings labels wrap without vertical clipping at {scale * 100}% scaling");
            Check(new[] { save, cancel, restore }.All(button =>
                    dialog.ClientRectangle.Contains(InDialog(button))),
                $"scrolling keeps settings actions visible at {scale * 100}% scaling");

            dialog.ClientSize = new System.Drawing.Size((int)(360 * scale), (int)(260 * scale));
            dialogType.GetMethod("FitToWorkingArea", Private)!
                .Invoke(dialog, new object[] { workArea, false });
            Pump();
            Check(!scroll.HorizontalScroll.Visible
                && controls.OfType<System.Windows.Forms.Label>().All(label =>
                    label.Height >= label.GetPreferredSize(new System.Drawing.Size(label.Width, 0)).Height)
                && new[] { save, cancel, restore }.All(button =>
                    dialog.ClientRectangle.Contains(InDialog(button))),
                $"a narrower settings window wraps text and keeps actions visible at {scale * 100}% scaling");

            var saveDirectory = (System.Windows.Forms.TextBox)dialogType
                .GetField("_saveDirectory", Private)!.GetValue(dialog)!;
            saveDirectory.Text = Path.Combine(Path.GetTempPath(), "DeskNote-missing-" + Guid.NewGuid().ToString("N"));
            save.PerformClick();
            Pump();
            var message = (System.Windows.Forms.Label)dialogType
                .GetField("_message", Private)!.GetValue(dialog)!;
            Check(dialog.DialogResult != System.Windows.Forms.DialogResult.OK
                && message.Text == "保存位置不存在，请重新选择。"
                && dialog.ClientRectangle.Contains(InDialog(message)),
                $"settings validation stays visible at {scale * 100}% scaling");
            restore.PerformClick();
            Check(!(bool)dialogType.GetProperty("StartAtLoginSetting")!.GetValue(dialog)!,
                "restore defaults disables startup before saving");
            save.PerformClick();
            Check(dialog.DialogResult == System.Windows.Forms.DialogResult.OK,
                $"settings can still be restored and saved at {scale * 100}% scaling");
            dialog.Close();
        }
    }

    private static void RunStartupRegistrationChecks()
    {
        // Exercise real registry operations in a disposable key, never the user's Run key.
        var registryPath = @"Software\DeskNote.Tests\Startup-" + Guid.NewGuid().ToString("N");
        var startupType = Assembly.Load("DeskNote").GetType("DeskNote.StartupRegistration")!;
        var executable = @"C:\测试 Apps\DeskNote\DeskNote.exe";
        object Create(string path) => Activator.CreateInstance(startupType,
            new object[] { path, registryPath })!;
        bool Enabled(object registration) =>
            (bool)startupType.GetProperty("Enabled")!.GetValue(registration)!;
        void SetEnabled(object registration, bool enabled) =>
            startupType.GetMethod("SetEnabled")!.Invoke(registration, new object[] { enabled });

        try
        {
            var startup = Create(executable);
            Check(!Enabled(startup), "startup defaults to disabled when no Windows entry exists");
            SetEnabled(startup, false);
            Check(!Enabled(startup), "disabling an absent startup entry is safe");
            SetEnabled(startup, true);
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(registryPath, writable: true)!)
            {
                Check((string?)key.GetValue("DeskNote") == "\"" + executable + "\" --startup",
                    "startup quotes executable paths and launches hidden");
                key.SetValue("OtherApp", "keep");
            }
            Check(Enabled(Create(executable)), "startup state survives a new application session");
            var moved = @"D:\New Folder\DeskNote.exe";
            SetEnabled(Create(moved), true);
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(registryPath)!)
            {
                Check((string?)key.GetValue("DeskNote") == "\"" + moved + "\" --startup",
                    "saving enabled startup refreshes the executable location");
            }
            SetEnabled(startup, false);
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(registryPath, writable: true)!)
            {
                Check(!Enabled(startup) && (string?)key.GetValue("OtherApp") == "keep",
                    "disabling startup removes only DeskNote's entry");
                key.SetValue("DeskNote", "\"" + executable + "\" --startup");
                Check(Enabled(startup), "startup reflects external Windows entry changes");
            }
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(registryPath, throwOnMissingSubKey: false);
        }
    }

    private static void RunImageImportChecks()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "DeskNote.ImageImportTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var assembly = Assembly.Load("DeskNote");
            var storeType = assembly.GetType("DeskNote.AttachmentStore")!;
            var store = Activator.CreateInstance(storeType, new object[] { directory })!;
            using var image = new Bitmap(16, 12);
            using (var graphics = Graphics.FromImage(image))
            {
                graphics.Clear(Color.SeaGreen);
            }

            var task = (Task)storeType.GetMethod("ImportImageAsync")!.Invoke(
                store,
                new object[] { image, "截图测试.png", CancellationToken.None })!;
            task.GetAwaiter().GetResult();
            var attachment = task.GetType().GetProperty("Result")!.GetValue(task)!;
            var fileName = (string)attachment.GetType().GetProperty("FileName")!
                .GetValue(attachment)!;
            Check(fileName == "截图测试.png", "image import keeps the requested filename");

            var path = (string)storeType.GetMethod("GetLocalPath")!
                .Invoke(store, new[] { attachment })!;
            Check(File.Exists(path) && new FileInfo(path).Length > 0,
                "image import writes an attachment file");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void RunClipboardHistoryChecks()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "DeskNote.ClipboardTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var assembly = Assembly.Load("DeskNote");
            var storeType = assembly.GetType("DeskNote.ClipboardHistoryStore")!;
            var store = Activator.CreateInstance(storeType, new object[] { directory })!;
            var addText = storeType.GetMethod("AddText")!;
            var entriesProperty = storeType.GetProperty("Entries")!;

            System.Collections.IList Entries(object target) =>
                (System.Collections.IList)entriesProperty.GetValue(target)!;

            var now = DateTime.Now;
            var boundary = (DateTime)CallStatic(
                storeType,
                "GetLatestResetBoundary",
                now)!;
            var current = now.AddMinutes(1);
            addText.Invoke(store, new object?[] { "过期记录", boundary.AddMinutes(-1) });
            addText.Invoke(store, new object?[] { "第一段内容", current });
            addText.Invoke(store, new object?[] { "第二段内容", current });
            Check(Entries(store).Count == 3, "different clipboard copies are kept");

            var removed = (int)storeType.GetMethod("ClearDue")!.Invoke(store, new object[] { now })!;
            Check(removed == 1 && Entries(store).Count == 2,
                "daily cutoff only clears records before the latest 23:00 boundary");

            var reloaded = Activator.CreateInstance(storeType, new object[] { directory })!;
            var reloadedEntries = Entries(reloaded);
            Check(reloadedEntries.Count == 2,
                "clipboard history survives an app restart");

            using (var image = new Bitmap(16, 12))
            {
                storeType.GetMethod("AddImage")!.Invoke(store, new object?[] { image, current });
            }

            var imageEntry = Entries(store)[0]!;
            var imagePath = (string?)storeType.GetMethod("GetImagePath")!
                .Invoke(store, new[] { imageEntry });
            Check(imagePath is not null && File.Exists(imagePath),
                "copied images are stored outside the history index");

            storeType.GetMethod("AddFiles")!.Invoke(
                store,
                new object?[]
                {
                    new[] { @"C:\Temp\desk-note-a.txt", @"C:\Temp\desk-note-b.pdf" },
                    current,
                });
            Check(Entries(store).Count == 4,
                "copied file lists are added to clipboard history");

            var cleared = (int)storeType.GetMethod("ClearAll")!.Invoke(store, null)!;
            Check(cleared == 4 && Entries(store).Count == 0 && !File.Exists(imagePath),
                "clearing clipboard history also removes copied image files");

            addText.Invoke(store, new object?[] { "启动前遗留", boundary.AddMinutes(-1) });
            var startupStore = Activator.CreateInstance(storeType, new object[] { directory })!;
            Check(Entries(startupStore).Count == 0,
                "startup cleanup removes records older than the latest 23:00 boundary");

            const string boundaryMessage = "23:00 boundary selects the expected day";
            var beforeReset = new DateTime(2026, 12, 9, 22, 59, 0);
            var afterReset = new DateTime(2026, 12, 9, 23, 0, 0);
            Check((DateTime)CallStatic(storeType, "GetLatestResetBoundary", beforeReset)!
                == new DateTime(2026, 12, 8, 23, 0, 0), boundaryMessage);
            Check((DateTime)CallStatic(storeType, "GetLatestResetBoundary", afterReset)!
                == new DateTime(2026, 12, 9, 23, 0, 0), boundaryMessage);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void RunClipboardHistoryLimitChecks()
    {
        const int maxEntries = 100;
        var directory = Path.Combine(
            Path.GetTempPath(),
            "DeskNote.ClipboardLimitTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var assembly = Assembly.Load("DeskNote");
            var storeType = assembly.GetType("DeskNote.ClipboardHistoryStore")!;
            var entriesProperty = storeType.GetProperty("Entries")!;
            System.Collections.IList Entries(object target) =>
                (System.Collections.IList)entriesProperty.GetValue(target)!;
            string? EntryText(object entry) =>
                (string?)entry.GetType().GetProperty("Text")!.GetValue(entry);

            var store = Activator.CreateInstance(storeType, new object[] { directory })!;
            var addText = storeType.GetMethod("AddText")!;
            var getImagePath = storeType.GetMethod("GetImagePath")!;

            using (var image = new Bitmap(16, 12))
            {
                storeType.GetMethod("AddImage")!.Invoke(
                    store,
                    new object?[] { image, DateTime.Now });
            }

            var imagePath = (string?)getImagePath.Invoke(store, new[] { Entries(store)[0]! });
            for (var index = 0; index < maxEntries; index++)
            {
                addText.Invoke(store, new object?[] { "记录" + index, DateTime.Now });
            }

            Check(Entries(store).Count == maxEntries,
                "clipboard history keeps only the newest 100 entries");
            Check(EntryText(Entries(store)[0]!) == "记录99"
                && EntryText(Entries(store)[maxEntries - 1]!) == "记录0",
                "clipboard history drops the oldest entry after reaching the limit");
            Check(imagePath is not null && !File.Exists(imagePath),
                "trimming clipboard history removes the dropped image file");

            addText.Invoke(store, new object?[] { "第 101 条", DateTime.Now });
            Check(Entries(store).Count == maxEntries
                && EntryText(Entries(store)[0]!) == "第 101 条"
                && EntryText(Entries(store)[maxEntries - 1]!) == "记录1",
                "adding another copy keeps the 100 most recent entries");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        var startupDirectory = Path.Combine(
            Path.GetTempPath(),
            "DeskNote.ClipboardStartupLimitTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(startupDirectory);
        try
        {
            var now = DateTime.Now;
            var json = new StringBuilder("[");
            for (var index = 0; index < 105; index++)
            {
                if (index > 0)
                {
                    json.Append(',');
                }

                json.Append("{\"Id\":\"startup-").Append(index)
                    .Append("\",\"CopiedAt\":\"").Append(now.AddSeconds(-index).ToString("O"))
                    .Append("\",\"Kind\":0,\"Text\":\"旧记录").Append(index)
                    .Append("\",\"Files\":[]}");
            }

            json.Append(']');
            File.WriteAllText(
                Path.Combine(startupDirectory, "clipboard-history.json"),
                json.ToString(),
                new UTF8Encoding(false));

            var storeType = Assembly.Load("DeskNote").GetType("DeskNote.ClipboardHistoryStore")!;
            var startupStore = Activator.CreateInstance(storeType, new object[] { startupDirectory })!;
            var startupEntries = (System.Collections.IList)storeType.GetProperty("Entries")!
                .GetValue(startupStore)!;
            string? StartupText(object entry) =>
                (string?)entry.GetType().GetProperty("Text")!.GetValue(entry);
            Check(startupEntries.Count == maxEntries
                && StartupText(startupEntries[0]!) == "旧记录0"
                && StartupText(startupEntries[maxEntries - 1]!) == "旧记录99",
                "startup trims existing clipboard history to the newest 100 entries");
        }
        finally
        {
            Directory.Delete(startupDirectory, recursive: true);
        }
    }

    private static void RunClipboardHistoryDeduplicationChecks()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "DeskNote.ClipboardDedupTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            var assembly = Assembly.Load("DeskNote");
            var storeType = assembly.GetType("DeskNote.ClipboardHistoryStore")!;
            var entriesProperty = storeType.GetProperty("Entries")!;
            System.Collections.IList Entries(object target) =>
                (System.Collections.IList)entriesProperty.GetValue(target)!;
            T EntryValue<T>(object entry, string property) =>
                (T)entry.GetType().GetProperty(property)!.GetValue(entry)!;

            var store = Activator.CreateInstance(storeType, new object[] { directory })!;
            var addText = storeType.GetMethod("AddText")!;
            var addFiles = storeType.GetMethod("AddFiles")!;
            var addImage = storeType.GetMethod("AddImage")!;
            var now = DateTime.Now;

            var firstText = addText.Invoke(
                store,
                new object?[] { "相同文本", now.AddMinutes(-2) })!;
            var duplicateText = addText.Invoke(
                store,
                new object?[] { "相同文本", now })!;
            Check(ReferenceEquals(firstText, duplicateText),
                "duplicate text reuses the existing entry");
            Check(Entries(store).Count == 1
                && EntryValue<DateTime>(Entries(store)[0]!, "CopiedAt") == now,
                "duplicate text updates the existing entry instead of adding a row");

            addText.Invoke(store, new object?[] { "另一段文本", now.AddSeconds(1) });
            addText.Invoke(store, new object?[] { "相同文本", now.AddSeconds(2) });
            Check(Entries(store).Count == 2
                && EntryValue<string>(Entries(store)[0]!, "Text") == "相同文本",
                "reusing duplicate text moves it back to the top");

            var files = new[] { @"C:\Temp\desk-note-a.txt", @"C:\Temp\desk-note-b.pdf" };
            var firstFiles = addFiles.Invoke(
                store,
                new object?[] { files, now.AddSeconds(3) })!;
            var duplicateFiles = addFiles.Invoke(
                store,
                new object?[] { files, now.AddSeconds(4) })!;
            Check(ReferenceEquals(firstFiles, duplicateFiles)
                && Entries(store).Count == 3,
                "duplicate file lists reuse the existing entry");

            using var image = new Bitmap(16, 12);
            using (var graphics = Graphics.FromImage(image))
            {
                graphics.Clear(Color.CornflowerBlue);
            }

            var firstImage = addImage.Invoke(
                store,
                new object?[] { image, now.AddSeconds(5) })!;
            var imageDirectory = Path.Combine(directory, "clipboard-images");
            var imageFileCount = Directory.GetFiles(imageDirectory, "*.png").Length;
            var duplicateImage = addImage.Invoke(
                store,
                new object?[] { image, now.AddSeconds(6) })!;
            Check(ReferenceEquals(firstImage, duplicateImage)
                && Entries(store).Count == 4,
                "duplicate images reuse the existing entry");
            Check(Directory.GetFiles(imageDirectory, "*.png").Length == imageFileCount,
                "duplicate images do not write another PNG file");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        var startupDirectory = Path.Combine(
            Path.GetTempPath(),
            "DeskNote.ClipboardDedupStartupTests-" + Guid.NewGuid().ToString("N"));
        var startupImageDirectory = Path.Combine(startupDirectory, "clipboard-images");
        Directory.CreateDirectory(startupImageDirectory);
        try
        {
            var now = DateTime.Now;
            var oldImagePath = Path.Combine(startupImageDirectory, "old.png");
            var newImagePath = Path.Combine(startupImageDirectory, "new.png");
            using (var image = new Bitmap(16, 12))
            using (var graphics = Graphics.FromImage(image))
            using (var stream = new MemoryStream())
            {
                graphics.Clear(Color.SeaGreen);
                image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                var bytes = stream.ToArray();
                File.WriteAllBytes(oldImagePath, bytes);
                File.WriteAllBytes(newImagePath, bytes);
            }

            var json = new StringBuilder("[")
                .Append("{\"Id\":\"text-old\",\"CopiedAt\":\"")
                .Append(now.AddMinutes(-4).ToString("O"))
                .Append("\",\"Kind\":0,\"Text\":\"历史重复文本\",\"Files\":[]},")
                .Append("{\"Id\":\"image-old\",\"CopiedAt\":\"")
                .Append(now.AddMinutes(-3).ToString("O"))
                .Append("\",\"Kind\":1,\"ImageFile\":\"old.png\",")
                .Append("\"ImageWidth\":16,\"ImageHeight\":12,\"Files\":[]},")
                .Append("{\"Id\":\"image-new\",\"CopiedAt\":\"")
                .Append(now.AddMinutes(-2).ToString("O"))
                .Append("\",\"Kind\":1,\"ImageFile\":\"new.png\",")
                .Append("\"ImageWidth\":16,\"ImageHeight\":12,\"Files\":[]},")
                .Append("{\"Id\":\"text-new\",\"CopiedAt\":\"")
                .Append(now.AddMinutes(-1).ToString("O"))
                .Append("\",\"Kind\":0,\"Text\":\"历史重复文本\",\"Files\":[]}]");
            File.WriteAllText(
                Path.Combine(startupDirectory, "clipboard-history.json"),
                json.ToString(),
                new UTF8Encoding(false));

            var storeType = Assembly.Load("DeskNote").GetType("DeskNote.ClipboardHistoryStore")!;
            var startupStore = Activator.CreateInstance(storeType, new object[] { startupDirectory })!;
            var startupEntries = (System.Collections.IList)storeType.GetProperty("Entries")!
                .GetValue(startupStore)!;
            Check(startupEntries.Count == 2,
                "startup removes existing duplicate text and image entries");
            Check(!File.Exists(oldImagePath) && File.Exists(newImagePath),
                "startup keeps only the newest duplicate image file");

            var reloaded = Activator.CreateInstance(storeType, new object[] { startupDirectory })!;
            Check(((System.Collections.IList)storeType.GetProperty("Entries")!
                    .GetValue(reloaded)!).Count == 2,
                "deduplicated history stays deduplicated after another restart");
        }
        finally
        {
            Directory.Delete(startupDirectory, recursive: true);
        }
    }

    private const uint NativeModAlt = 0x0001;

    private sealed class FakeSource : PresentationSource
    {
        public override System.Windows.Media.Visual RootVisual { get; set; } = null!;
        public override bool IsDisposed => false;
        protected override System.Windows.Media.CompositionTarget GetCompositionTargetCore() => null!;
    }
}
