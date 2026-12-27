namespace CouchKeys.Core;

/// <summary>
/// Keys are identified by physical position (set 1 scan code, plus 0x100 for extended keys),
/// so layouts keep their shape on AZERTY, QWERTZ and non-Latin keyboards.
/// </summary>
public static class Keys
{
    public const int Extended = 0x100;

    public const int Esc = 0x01, Backspace = 0x0E, Tab = 0x0F, Enter = 0x1C, LeftShift = 0x2A, Space = 0x39, NumEnter = 0x11C;
    public const int LeftAlt = 0x38, RightAlt = 0x138, F1 = 0x3B, F10 = 0x44, F11 = 0x57, F12 = 0x58;
    public const int Q = 0x10, W = 0x11, E = 0x12, R = 0x13, T = 0x14, U = 0x16, I = 0x17, O = 0x18;
    public const int A = 0x1E, S = 0x1F, D = 0x20, F = 0x21, G = 0x22, H = 0x23, J = 0x24, K = 0x25, L = 0x26;
    public const int Z = 0x2C, X = 0x2D, C = 0x2E, V = 0x2F, B = 0x30, N = 0x31, M = 0x32;
    public const int Y = 0x15, P = 0x19, LeftBracket = 0x1A, Semicolon = 0x27, EqualsSign = 0x0D;
    public const int Digit5 = 0x06, Digit6 = 0x07, Digit7 = 0x08, Digit8 = 0x09, Digit9 = 0x0A, Digit0 = 0x0B;
    public const int Up = 0x148, Left = 0x14B, Right = 0x14D, Down = 0x150, Home = 0x147;

    /// <summary>Mouse buttons share the key number space, above every scan code.</summary>
    public const int MouseLeft = 0x200, MouseRight = 0x201, MouseMiddle = 0x202, MouseBack = 0x203, MouseForward = 0x204;

    public static bool IsMouse(int key) => key >= MouseLeft;

    private static readonly Dictionary<int, string> Names = BuildNames();

    /// <summary>The key's name on a US keyboard.</summary>
    public static string Name(int key) =>
        Names.TryGetValue(key, out var name) ? name : $"Key {key:X}";

    /// <summary>True for keys whose printed character depends on the keyboard language.</summary>
    public static bool IsCharacter(int key) => key < Extended && Name(key).Length == 1;

    private static Dictionary<int, string> BuildNames()
    {
        var names = new Dictionary<int, string>
        {
            [Esc] = "Esc", [Backspace] = "Backspace", [Tab] = "Tab", [Enter] = "Enter",
            [LeftShift] = "Left Shift", [Space] = "Space", [0x36] = "Right Shift", [0x1D] = "Left Ctrl",
            [0x11D] = "Right Ctrl", [0x38] = "Left Alt", [0x138] = "Right Alt", [0x3A] = "Caps Lock",
            [0x45] = "Num Lock", [0x46] = "Scroll Lock", [0x57] = "F11", [0x58] = "F12", [0x15D] = "Menu",
            [Up] = "↑", [Down] = "↓", [Left] = "←", [Right] = "→",
            [Home] = "Home", [0x14F] = "End", [0x149] = "Page Up", [0x151] = "Page Down",
            [0x152] = "Insert", [0x153] = "Delete", [0x137] = "Print Screen",
            [NumEnter] = "Num Enter", [0x135] = "Num /", [0x37] = "Num *", [0x4A] = "Num -", [0x4E] = "Num +",
            [0x47] = "Num 7", [0x48] = "Num 8", [0x49] = "Num 9", [0x4B] = "Num 4", [0x4C] = "Num 5",
            [0x4D] = "Num 6", [0x4F] = "Num 1", [0x50] = "Num 2", [0x51] = "Num 3", [0x52] = "Num 0",
            [0x53] = "Num .", [0x56] = "\\",
            [MouseLeft] = "Left click", [MouseRight] = "Right click", [MouseMiddle] = "Middle click",
            [MouseBack] = "Side back", [MouseForward] = "Side forward",
        };
        Row(0x02, "1234567890-=");
        Row(0x10, "QWERTYUIOP[]");
        Row(0x1E, "ASDFGHJKL;'`");
        Row(0x2B, "\\ZXCVBNM,./");
        for (var i = 0; i < 10; i++) names[0x3B + i] = $"F{i + 1}";
        return names;

        void Row(int first, string characters)
        {
            // 0x2A (Left Shift) sits between ` and \, so rows never overlap it.
            for (var i = 0; i < characters.Length; i++) names[first + i] = characters[i].ToString();
        }
    }
}
