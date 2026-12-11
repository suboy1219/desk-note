using Microsoft.Win32;

namespace DeskNote;

internal sealed class StartupRegistration
{
    private const string ValueName = "DeskNote";
    private readonly string _executablePath;
    private readonly string _registryPath;

    public StartupRegistration(
        string executablePath,
        string registryPath = @"Software\Microsoft\Windows\CurrentVersion\Run")
    {
        _executablePath = executablePath;
        _registryPath = registryPath;
    }

    // Read Windows directly so the switch also reflects changes made outside DeskNote.
    public bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(_registryPath);
            return key?.GetValue(ValueName) is string command && !string.IsNullOrWhiteSpace(command);
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(_registryPath, writable: true);
            key.SetValue(ValueName, $"\"{_executablePath}\" --startup", RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(_registryPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
