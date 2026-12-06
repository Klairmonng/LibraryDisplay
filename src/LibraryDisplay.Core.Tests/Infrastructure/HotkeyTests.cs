using LibraryDisplay.Core.Infrastructure;

namespace LibraryDisplay.Core.Tests.Infrastructure;

public sealed class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+F", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x46, "Ctrl+Alt+F")]
    [InlineData(" alt + ctrl + f ", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x46, "Ctrl+Alt+F")]
    [InlineData("Control+Shift+F2", HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x71, "Ctrl+Shift+F2")]
    [InlineData("Win+Space", HotkeyModifiers.Win, 0x20, "Win+Space")]
    [InlineData("Ctrl+Alt+7", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x37, "Ctrl+Alt+7")]
    [InlineData("Shift+F24", HotkeyModifiers.Shift, 0x87, "Shift+F24")]
    public void TryParse_Valid_ModifiersKeyAndText(string text, HotkeyModifiers modifiers, int vk, string normalised)
    {
        Assert.True(Hotkey.TryParse(text, out var hotkey));
        Assert.Equal(new Hotkey(modifiers, vk, normalised), hotkey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("F")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+F+G")]
    [InlineData("Ctrl++F")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Esc")]
    [InlineData("Ctrl+Alt+Ф")] // Cyrillic letter: no layout-independent virtual key
    public void TryParse_Invalid_False(string? text) => Assert.False(Hotkey.TryParse(text, out _));
}
