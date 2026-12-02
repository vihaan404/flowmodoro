using System.Windows.Input;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class HotkeyParserTests
{
    [Theory]
    [InlineData("Alt+X", "Alt+X", HotkeyParser.MOD_ALT | HotkeyParser.MOD_NOREPEAT, 0x58u)]
    [InlineData("Ctrl+Alt+P", "Ctrl+Alt+P", HotkeyParser.MOD_CONTROL | HotkeyParser.MOD_ALT | HotkeyParser.MOD_NOREPEAT, 0x50u)]
    [InlineData("ctrl + shift + space", "Ctrl+Shift+Space", HotkeyParser.MOD_CONTROL | HotkeyParser.MOD_SHIFT | HotkeyParser.MOD_NOREPEAT, 0x20u)]
    [InlineData("Ctrl+Alt+1", "Ctrl+Alt+1", HotkeyParser.MOD_CONTROL | HotkeyParser.MOD_ALT | HotkeyParser.MOD_NOREPEAT, 0x31u)]
    [InlineData("Alt+F8", "Alt+F8", HotkeyParser.MOD_ALT | HotkeyParser.MOD_NOREPEAT, 0x77u)]
    public void TryParse_ValidShortcuts_NormalizesAndMapsWin32Codes(string input, string expectedNormalized, uint expectedMods, uint expectedVk)
    {
        Assert.True(HotkeyParser.TryParse(input, out var parsed));
        Assert.Equal(expectedNormalized, parsed.Normalized);
        Assert.Equal(expectedMods, parsed.Modifiers);
        Assert.Equal(expectedVk, parsed.VirtualKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("X")]
    [InlineData("Space")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Alt+X+Y")]
    [InlineData("Alt+NotAKey")]
    public void TryParse_InvalidOrUnsafeShortcuts_ReturnsFalse(string input)
    {
        Assert.False(HotkeyParser.TryParse(input, out _));
    }

    [Fact]
    public void TryBuildFromKeyInput_RequiresModifierAndNonModifierKey()
    {
        Assert.False(HotkeyParser.TryBuildFromKeyInput(ModifierKeys.None, Key.X, out _));
        Assert.False(HotkeyParser.TryBuildFromKeyInput(ModifierKeys.Control, Key.LeftCtrl, out _));

        Assert.True(HotkeyParser.TryBuildFromKeyInput(ModifierKeys.Control | ModifierKeys.Shift, Key.F, out var parsed));
        Assert.Equal("Ctrl+Shift+F", parsed.Normalized);
    }
}
