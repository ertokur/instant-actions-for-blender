namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Collections.Generic;

    // Keyboard shortcuts of the catalog.
    //  * "Ctrl+Shift+S" -> (VirtualKeyCode.KeyS, ModifierKey.Control | ModifierKey.Shift)
    //  * Version-dependent spec: "Up;5.0=Down" = Up before Blender 5.0, Down from 5.0 on;
    //    "-" = no default shortcut (then the action needs the Blender add-on).
    internal static class Shortcut
    {
        private static readonly Dictionary<String, VirtualKeyCode> NamedKeys = new Dictionary<String, VirtualKeyCode>(StringComparer.OrdinalIgnoreCase)
        {
            ["Esc"] = VirtualKeyCode.Escape,
            ["Space"] = VirtualKeyCode.Space,
            ["Tab"] = VirtualKeyCode.Tab,
            ["Delete"] = VirtualKeyCode.Delete,
            ["Home"] = VirtualKeyCode.Home,
            ["End"] = VirtualKeyCode.End,
            ["PageUp"] = VirtualKeyCode.PageUp,
            ["PageDown"] = VirtualKeyCode.PageDown,
            ["Left"] = VirtualKeyCode.ArrowLeft,
            ["Right"] = VirtualKeyCode.ArrowRight,
            ["Up"] = VirtualKeyCode.ArrowUp,
            ["Down"] = VirtualKeyCode.ArrowDown,
            ["`"] = VirtualKeyCode.Oem3,
            ["."] = VirtualKeyCode.Period,
            [","] = VirtualKeyCode.Comma,
            ["Num0"] = VirtualKeyCode.NumPad0,
            ["Num1"] = VirtualKeyCode.NumPad1,
            ["Num2"] = VirtualKeyCode.NumPad2,
            ["Num3"] = VirtualKeyCode.NumPad3,
            ["Num4"] = VirtualKeyCode.NumPad4,
            ["Num5"] = VirtualKeyCode.NumPad5,
            ["Num6"] = VirtualKeyCode.NumPad6,
            ["Num7"] = VirtualKeyCode.NumPad7,
            ["Num8"] = VirtualKeyCode.NumPad8,
            ["Num9"] = VirtualKeyCode.NumPad9,
            ["Num."] = VirtualKeyCode.Decimal,
            ["Num/"] = VirtualKeyCode.Divide,
            ["NumPlus"] = VirtualKeyCode.Add,
            ["NumMinus"] = VirtualKeyCode.Subtract,
            ["["] = VirtualKeyCode.Oem4,
            ["]"] = VirtualKeyCode.Oem6,
            ["/"] = VirtualKeyCode.Oem2,
            ["="] = VirtualKeyCode.Equals,
            ["Minus"] = VirtualKeyCode.Minus, // "-" alone means "no shortcut"
        };

        // Picks the shortcut of a spec for a Blender version (null = none).
        public static String ForVersion(String spec, BlenderVersion version)
        {
            if (String.IsNullOrWhiteSpace(spec))
            {
                return null;
            }

            var parts = spec.Split(';');
            var chosen = parts[0];
            for (var i = 1; i < parts.Length; i++)
            {
                var eq = parts[i].IndexOf('=');
                if (eq > 0 && BlenderVersion.Parse(parts[i][..eq]) is BlenderVersion from && version.IsAtLeast(from))
                {
                    chosen = parts[i][(eq + 1)..];
                }
            }

            chosen = chosen.Trim();
            return chosen.Length == 0 || chosen == "-" ? null : chosen;
        }

        public static Boolean TryParse(String text, out VirtualKeyCode key, out ModifierKey modifiers)
        {
            key = default;
            modifiers = ModifierKey.None;
            if (String.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            var tokens = text.Split('+');
            for (var i = 0; i < tokens.Length - 1; i++)
            {
                switch (tokens[i].Trim().ToLowerInvariant())
                {
                    case "ctrl":
                        modifiers |= ModifierKey.Control;
                        break;
                    case "alt":
                        modifiers |= ModifierKey.Alt;
                        break;
                    case "shift":
                        modifiers |= ModifierKey.Shift;
                        break;
                    default:
                        return false;
                }
            }

            var name = tokens[^1].Trim();
            if (NamedKeys.TryGetValue(name, out key))
            {
                return true;
            }

            if (name.Length == 1 && Char.IsLetter(name[0]))
            {
                return Enum.TryParse("Key" + Char.ToUpperInvariant(name[0]), out key);
            }

            if (name.Length == 1 && Char.IsDigit(name[0]))
            {
                return Enum.TryParse("Key" + name, out key);
            }

            return Enum.TryParse(name, ignoreCase: true, out key); // F1..F24
        }
    }
}
