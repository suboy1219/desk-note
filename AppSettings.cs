namespace DeskNote;

internal sealed class AppSettings
{
    public string Theme { get; set; } = "light";

    public uint HotkeyModifiers { get; set; } = NativeMethods.ModAlt;

    public uint HotkeyKey { get; set; } = NativeMethods.VkF3;

    public WebDavSettings WebDav { get; set; } = new();
}
