using System.Windows.Forms;

namespace DeskNote;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var startHidden = args.Any(a =>
            string.Equals(a, "--startup", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase));

        using var instance = new SingleInstance();
        if (!instance.IsFirstInstance)
        {
            if (!startHidden)
            {
                instance.RequestActivation();
            }

            return;
        }

        ApplicationConfiguration.Initialize();

        using var form = new NoteForm(startHidden);
        using var context = new WindowsFormsSynchronizationContext();
        instance.ListenForActivation(context, form.ActivateFromLaunch);
        try
        {
            Application.Run(form);
        }
        finally
        {
            // Finish thread-pool callbacks before disposing their UI context.
            instance.StopListening();
        }
    }
}
