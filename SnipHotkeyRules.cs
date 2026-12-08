using System.Windows.Forms;

namespace DeskNote;

internal static class SnipHotkeyRules
{
    private const uint AllowedModifiers =
        NativeMethods.ModAlt | NativeMethods.ModControl | NativeMethods.ModShift;

    public static bool IsValid(uint modifiers, uint key)
    {
        if (key == 0 || (modifiers & ~AllowedModifiers) != 0)
        {
            return false;
        }

        var keyCode = (Keys)key;
        if (IsModifierKey(keyCode))
        {
            return false;
        }

        if (modifiers == NativeMethods.ModAlt && keyCode == Keys.F4)
        {
            return false;
        }

        return (modifiers & (NativeMethods.ModAlt | NativeMethods.ModControl)) != 0
            || IsFunctionKey(keyCode);
    }

    public static bool IsFunctionKey(Keys key) =>
        key >= Keys.F1 && key <= Keys.F24;

    private static bool IsModifierKey(Keys key) =>
        key is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
            or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
            or Keys.Menu or Keys.LMenu or Keys.RMenu
            or Keys.LWin or Keys.RWin;
}
