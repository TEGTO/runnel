using Windows.Win32;

namespace Runnel.Window;

// Windows' numbers for keys, and shortcuts the way menus write them.
internal static class Keyboard
{
    public const int Backspace = 0x08;
    public const int Delete = 0x2E;
    public const int Tab = 0x09;
    public const int Enter = 0x0D;
    public const int Shift = 0x10;
    public const int Control = 0x11;
    public const int Alt = 0x12;
    public const int Escape = 0x1B;
    public const int Space = 0x20;
    public const int PageUp = 0x21;
    public const int PageDown = 0x22;
    public const int End = 0x23;
    public const int Home = 0x24;
    public const int Left = 0x25;
    public const int Up = 0x26;
    public const int Right = 0x27;
    public const int Down = 0x28;
    // The one beside the right Ctrl key.
    public const int Menu = 0x5D;
    public const int F10 = 0x79;
    private const int F1 = 0x70;
    private const int Comma = 0xBC;
    private const int Backtick = 0xC0;

    public static bool IsForMenu(int key) => key == Menu || (key == F10 && IsDown(Shift));

    // Tests replace it: Windows can put what is really held down over what they pretend.
    public static Func<int, bool> IsDown { get; set; } = key => PInvoke.GetKeyState(key) < 0;

    // Whether "Ctrl+Shift+O" is what is held down now.
    public static bool IsPressed(string shortcut, int key) =>
        Parse(shortcut) is { } wanted && wanted == (key, IsDown(Control), IsDown(Shift), IsDown(Alt));

    public static (int Key, bool Control, bool Shift, bool Alt)? Parse(string shortcut)
    {
        var parts = shortcut.Split('+');
        int? key = parts[^1] switch
        {
            "Backspace" => Backspace,
            "Enter" => Enter,
            "," => Comma,
            "`" => Backtick,
            ['F', .. var number] when int.TryParse(number, out var n) => F1 + n - 1,
            [var letter] => letter,
            _ => null,
        };
        return key == null ? null : (key.Value, parts.Contains("Ctrl"), parts.Contains("Shift"), parts.Contains("Alt"));
    }
}