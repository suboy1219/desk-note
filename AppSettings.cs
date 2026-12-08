namespace DeskNote;

internal sealed class AppSettings
{
    public string Theme { get; set; } = "light";

    public uint HotkeyModifiers { get; set; } = NativeMethods.ModAlt;

    public uint HotkeyKey { get; set; } = NativeMethods.VkF3;

    public uint CaptureHotkeyModifiers { get; set; }

    public uint CaptureHotkeyKey { get; set; } = NativeMethods.VkF1;

    public uint PinHotkeyModifiers { get; set; }

    public uint PinHotkeyKey { get; set; } = NativeMethods.VkF3;

    public bool SnipHideNote { get; set; } = true;

    public string SnipSaveDirectory { get; set; } = string.Empty;

    public WebDavSettings WebDav { get; set; } = new();
}
