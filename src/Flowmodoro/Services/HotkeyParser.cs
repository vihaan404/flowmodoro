using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace Flowmodoro.Services;

public readonly record struct ParsedHotkey(uint Modifiers, uint VirtualKey, string Normalized);

public static class HotkeyParser
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    public static bool TryParse(string? shortcutText, out ParsedHotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(shortcutText))
            return false;

        string[] parts = shortcutText.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
            return false; // Require at least one modifier + key for safe global hotkeys

        ModifierKeys modifiers = ModifierKeys.None;
        Key? key = null;

        foreach (string rawPart in parts)
        {
            string token = rawPart.Trim();
            if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModifierKeys.Control;
            }
            else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModifierKeys.Alt;
            }
            else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModifierKeys.Shift;
            }
            else if (token.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("Windows", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModifierKeys.Windows;
            }
            else
            {
                if (key.HasValue) return false; // Multiple non-modifier keys
                if (!TryParseKeyToken(token, out Key parsedKey))
                    return false;
                key = parsedKey;
            }
        }

        if (modifiers == ModifierKeys.None || !key.HasValue || IsModifierKey(key.Value))
            return false;

        int vk = KeyInterop.VirtualKeyFromKey(key.Value);
        if (vk <= 0)
            return false;

        uint win32Mods = ToWin32Modifiers(modifiers) | MOD_NOREPEAT;
        string normalized = Format(modifiers, key.Value);
        hotkey = new ParsedHotkey(win32Mods, (uint)vk, normalized);
        return true;
    }

    public static bool TryBuildFromKeyInput(ModifierKeys modifiers, Key rawKey, out ParsedHotkey hotkey)
    {
        hotkey = default;
        Key key = rawKey == Key.System ? Key.None : rawKey;
        if (key == Key.None || IsModifierKey(key) || modifiers == ModifierKeys.None)
            return false;

        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk <= 0)
            return false;

        uint win32Mods = ToWin32Modifiers(modifiers) | MOD_NOREPEAT;
        string normalized = Format(modifiers, key);
        hotkey = new ParsedHotkey(win32Mods, (uint)vk, normalized);
        return true;
    }

    public static string Format(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>(4);
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(FormatKeyName(key));
        return string.Join("+", parts);
    }

    public static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or
        Key.LWin or Key.RWin or
        Key.System or Key.DeadCharProcessed;

    private static uint ToWin32Modifiers(ModifierKeys modifiers)
    {
        uint result = 0;
        if (modifiers.HasFlag(ModifierKeys.Alt)) result |= MOD_ALT;
        if (modifiers.HasFlag(ModifierKeys.Control)) result |= MOD_CONTROL;
        if (modifiers.HasFlag(ModifierKeys.Shift)) result |= MOD_SHIFT;
        if (modifiers.HasFlag(ModifierKeys.Windows)) result |= MOD_WIN;
        return result;
    }

    private static bool TryParseKeyToken(string token, out Key key)
    {
        if (token.Length == 1 && token[0] >= '0' && token[0] <= '9')
        {
            key = Key.D0 + (token[0] - '0');
            return true;
        }

        if (token.Equals("Space", StringComparison.OrdinalIgnoreCase) || token.Equals("Spacebar", StringComparison.OrdinalIgnoreCase))
        {
            key = Key.Space;
            return true;
        }

        if (token.Equals("Enter", StringComparison.OrdinalIgnoreCase))
        {
            key = Key.Return;
            return true;
        }

        return Enum.TryParse(token, ignoreCase: true, out key) && key != Key.None && !IsModifierKey(key);
    }

    private static string FormatKeyName(Key key)
    {
        if (key >= Key.D0 && key <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();
        if (key == Key.Return)
            return "Enter";
        return key.ToString();
    }
}
