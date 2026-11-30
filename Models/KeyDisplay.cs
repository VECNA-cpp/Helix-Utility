using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace KeyRemap.Models
{
    public class KeyDisplay : IEquatable<KeyDisplay>
    {
        public Key Key { get; set; }
        public string DisplayName { get; set; }

        public KeyDisplay(Key key)
        {
            Key = key;
            DisplayName = Format(key);
        }

        public override string ToString() => DisplayName;

        public bool Equals(KeyDisplay? other) => other is not null && Key == other.Key;
        public override bool Equals(object? obj) => obj is KeyDisplay other && Equals(other);
        public override int GetHashCode() => Key.GetHashCode();

        /// <summary>
        /// Core, everyday keyboard keys only (letters, numbers, modifiers, arrows, core nav, F1-F12).
        /// Symbols, numpad, system lock keys, F13-F24, and media/browser keys live in AllKeys.
        /// </summary>
        public static IReadOnlyList<Key> StandardKeys { get; } = new[]
        {
            // Letters (A-Z)
            Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J,
            Key.K, Key.L, Key.M, Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T,
            Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z,

            // Top number row (0-9)
            Key.D0, Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.D7, Key.D8, Key.D9,

            // Core editing & control keys
            Key.Space, Key.Enter, Key.Tab, Key.Back, Key.Escape, Key.CapsLock,

            // Modifiers
            Key.LeftShift, Key.RightShift,
            Key.LeftCtrl, Key.RightCtrl,
            Key.LeftAlt, Key.RightAlt,
            Key.LWin, Key.RWin,

            // Arrow keys
            Key.Up, Key.Down, Key.Left, Key.Right,

            // Essential navigation
            Key.Delete, Key.Home, Key.End, Key.PageUp, Key.PageDown,

            // Function keys (F1-F12)
            Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6,
            Key.F7, Key.F8, Key.F9, Key.F10, Key.F11, Key.F12
        };

        /// <summary>
        /// Additional real hardware keys shown under "All Keys" (symbols, numpad, extra system/nav, F13-F24, media & browser).
        /// Still excludes legacy IBM/IME/ABNT/dead-key enum entries.
        /// </summary>
        public static IReadOnlyList<Key> ExtraKeys { get; } = new[]
        {
            // Punctuation & symbols
            Key.OemTilde, Key.OemMinus, Key.OemPlus,
            Key.OemOpenBrackets, Key.OemCloseBrackets, Key.OemPipe,
            Key.OemSemicolon, Key.OemQuotes,
            Key.OemComma, Key.OemPeriod, Key.OemQuestion,
            Key.OemBackslash,

            // Numpad
            Key.NumPad0, Key.NumPad1, Key.NumPad2, Key.NumPad3, Key.NumPad4,
            Key.NumPad5, Key.NumPad6, Key.NumPad7, Key.NumPad8, Key.NumPad9,
            Key.Add, Key.Subtract, Key.Multiply, Key.Divide, Key.Decimal,
            Key.NumLock,

            // Extra navigation & system keys
            Key.Insert, Key.PrintScreen, Key.Scroll, Key.Pause, Key.Apps,

            // Extended function keys
            Key.F13, Key.F14, Key.F15, Key.F16, Key.F17, Key.F18,
            Key.F19, Key.F20, Key.F21, Key.F22, Key.F23, Key.F24,

            // Volume & media
            Key.VolumeMute, Key.VolumeDown, Key.VolumeUp,
            Key.MediaPlayPause, Key.MediaStop, Key.MediaPreviousTrack, Key.MediaNextTrack,

            // Browser & app launch
            Key.BrowserBack, Key.BrowserForward, Key.BrowserRefresh, Key.BrowserStop,
            Key.BrowserSearch, Key.BrowserFavorites, Key.BrowserHome,
            Key.LaunchMail, Key.SelectMedia, Key.LaunchApplication1, Key.LaunchApplication2
        };

        /// <summary>
        /// Full curated list: Standard keys followed by symbols, numpad, system, extended function, media, and browser keys.
        /// </summary>
        public static IReadOnlyList<Key> AllKeys { get; } = StandardKeys.Concat(ExtraKeys).ToArray();

        public static string Format(Key key)
        {
            if (key == Key.None) return "Select";

            return key switch
            {
                // Top row numbers
                Key.D0 => "0",
                Key.D1 => "1",
                Key.D2 => "2",
                Key.D3 => "3",
                Key.D4 => "4",
                Key.D5 => "5",
                Key.D6 => "6",
                Key.D7 => "7",
                Key.D8 => "8",
                Key.D9 => "9",

                // Modifiers & system
                Key.LeftShift => "L-Shift",
                Key.RightShift => "R-Shift",
                Key.LeftCtrl => "L-Ctrl",
                Key.RightCtrl => "R-Ctrl",
                Key.LeftAlt => "L-Alt",
                Key.RightAlt => "R-Alt",
                Key.LWin => "L-Win",
                Key.RWin => "R-Win",
                Key.Apps => "Menu",
                Key.System => "Alt",

                // Arrow keys
                Key.Up => "Up",
                Key.Down => "Down",
                Key.Left => "Left",
                Key.Right => "Right",

                // Editing, navigation & locks
                Key.Return => "Enter",
                Key.Back => "Backspace",
                Key.Capital => "Caps Lock",
                Key.Prior => "Page Up",
                Key.Next => "Page Down",
                Key.Snapshot => "Print Screen",
                Key.Scroll => "Scroll Lock",
                Key.NumLock => "Num Lock",

                // Numpad
                Key.NumPad0 => "Num 0",
                Key.NumPad1 => "Num 1",
                Key.NumPad2 => "Num 2",
                Key.NumPad3 => "Num 3",
                Key.NumPad4 => "Num 4",
                Key.NumPad5 => "Num 5",
                Key.NumPad6 => "Num 6",
                Key.NumPad7 => "Num 7",
                Key.NumPad8 => "Num 8",
                Key.NumPad9 => "Num 9",
                Key.Divide => "Num /",
                Key.Multiply => "Num *",
                Key.Subtract => "Num -",
                Key.Add => "Num +",
                Key.Decimal => "Num .",

                // Punctuation & symbols
                Key.Oem3 => "` (Tilde)",
                Key.OemMinus => "- (Minus)",
                Key.OemPlus => "= (Plus)",
                Key.Oem4 => "[ (L-Bracket)",
                Key.Oem6 => "] (R-Bracket)",
                Key.Oem5 => "\\ (Backslash)",
                Key.Oem1 => "; (Semicolon)",
                Key.Oem7 => "' (Quote)",
                Key.OemComma => ", (Comma)",
                Key.OemPeriod => ". (Period)",
                Key.Oem2 => "/ (Slash)",
                Key.Oem102 => "ISO Backslash",

                // Volume & media
                Key.VolumeMute => "Mute",
                Key.VolumeDown => "Volume Down",
                Key.VolumeUp => "Volume Up",
                Key.MediaPlayPause => "Play / Pause",
                Key.MediaStop => "Media Stop",
                Key.MediaPreviousTrack => "Prev Track",
                Key.MediaNextTrack => "Next Track",

                // Browser & launch
                Key.BrowserBack => "Browser Back",
                Key.BrowserForward => "Browser Forward",
                Key.BrowserRefresh => "Browser Refresh",
                Key.BrowserStop => "Browser Stop",
                Key.BrowserSearch => "Browser Search",
                Key.BrowserFavorites => "Browser Favorites",
                Key.BrowserHome => "Browser Home",
                Key.LaunchMail => "Mail",
                Key.SelectMedia => "Media",
                Key.LaunchApplication1 => "App 1",
                Key.LaunchApplication2 => "App 2",

                _ => FallbackFormat(key)
            };
        }

        private static string FallbackFormat(Key key)
        {
            string s = key.ToString();
            if (s.StartsWith("Oem", StringComparison.Ordinal) && s.Length > 3) return s.Replace("Oem", "Key ");
            if (s.StartsWith("Left", StringComparison.Ordinal) && s.Length > 4) return s.Replace("Left", "L-");
            if (s.StartsWith("Right", StringComparison.Ordinal) && s.Length > 5) return s.Replace("Right", "R-");
            if (s.StartsWith("NumPad", StringComparison.Ordinal) && s.Length > 6) return s.Replace("NumPad", "Num ");
            return s;
        }
    }
}
