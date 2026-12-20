using Microsoft.Win32;

// Colors of the tray panel, which follows the taskbar. Windows keeps a separate theme for apps.
internal sealed record PanelTheme(Color Back, Color Line, Color Edge, Color Text, Color Muted, Color Hover,
    Color Accent, Color AccentOff, Color Rail, Color RailOff, Color Field, Color FieldLine, Color FieldBase, Color Thumb, Color ThumbLine)
{
    public static readonly PanelTheme Light = new(Hex(0xF9F9F9), Hex(0xE3E3E3), Hex(0xD2D2D4), Hex(0x1B1B1B), Hex(0x5C5C5C),
        Hex(0xEDEDED), Hex(0x5B50D6), Hex(0x6B6B6B), Hex(0xC3BEEE), Hex(0xC3C3C3), Hex(0xFFFFFF), Hex(0xDCDCDC), Hex(0x808080), Hex(0xFFFFFF), Hex(0xC8C8C8));

    // The accent is lighter here, since the one in the tray icon has little contrast on a dark background.
    public static readonly PanelTheme Dark = new(Hex(0x2C2C2C), Hex(0x444444), Hex(0x191919), Hex(0xFFFFFF), Hex(0xC8C8C8),
        Hex(0x3D3D3D), Hex(0x9A92F5), Hex(0xA0A0A0), Hex(0x5F5A94), Hex(0x5F5F5F), Hex(0x373737), Hex(0x4A4A4A), Hex(0xA0A0A0), Hex(0x454545), Hex(0x5C5C5C));

    public static PanelTheme Current()
    {
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        return Registry.GetValue(key, "SystemUsesLightTheme", 1) is 0 ? Dark : Light;
    }

    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
}
