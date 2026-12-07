using System.Reflection;
using System.IO;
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
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static T Field<T>(Form form, string name) => (T)NoteType.GetField(name, Private)!.GetValue(form)!;
    private static void Call(Form form, string name, params object[] args) => NoteType.GetMethod(name, Private)!.Invoke(form, args);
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

    private sealed class FakeSource : PresentationSource
    {
        public override System.Windows.Media.Visual RootVisual { get; set; } = null!;
        public override bool IsDisposed => false;
        protected override System.Windows.Media.CompositionTarget GetCompositionTargetCore() => null!;
    }
}
