using System.Collections.Generic;
using System.Windows.Input;

namespace KeyRemap.Models
{
    public enum KeyCapKind
    {
        Alpha,
        Modifier,
        Function,
        Nav,
        Space,
        Extended,
        Media
    }

    public sealed record KeyCapSpec(
        Key Key,
        string Legend,
        double X,
        double Y,
        double Width = 1.0,
        double Height = 1.0,
        KeyCapKind Kind = KeyCapKind.Alpha,
        bool AllKeysOnly = false,
        bool HasHomingBar = false,
        bool IsSecondaryInstance = false);

    public sealed record PlateWellSpec(
        double X,
        double Y,
        double Width,
        double Height,
        bool AllKeysOnly = false);

    public sealed record DeckLabelSpec(
        string Text,
        double X,
        double Y,
        bool AllKeysOnly = true);

    /// <summary>
    /// Precision ANSI physical keyboard layout geometry in key-unit (1u) coordinates.
    /// Standard mode renders an 84-key ANSI TKL (18.5u x 6.22u); All Keys mode smoothly
    /// expands to a full 104-key layout plus the Extended &amp; Media hardware deck (23.0u x 8.62u),
    /// covering all 134 keys in <see cref="KeyDisplay.AllKeys"/>.
    /// </summary>
    public static class KeyboardLayoutData
    {
        public const double UnitSize = 54.0;
        public const double KeyGap = 5.0;
        public const double WellPad = 3.5;
        public const double ChassisPaddingX = 20.0;
        public const double ChassisPaddingTop = 20.0;
        public const double ChassisPaddingBottom = 20.0;

        public const double StandardWidthUnits = 18.5;
        public const double StandardHeightUnits = 6.22;

        public const double AllKeysWidthUnits = 23.0;
        public const double AllKeysHeightUnits = 9.00;

        public const double ExtendedDividerYUnits = 6.38;

        public const double Row0Y = 0.00;
        public const double Row0H = 0.88;
        private const double Row1Y = 1.22;
        private const double Row2Y = 2.22;
        private const double Row3Y = 3.22;
        public const double Row4Y = 4.22;
        public const double Row5Y = 5.22;

        private const double ExtRow1Y = 6.90;
        private const double ExtRow2Y = 8.18;
        private const double ExtRowH = 0.82;

        public static System.Windows.Size GetStageSize(bool showAllKeys)
        {
            double widthUnits = showAllKeys ? AllKeysWidthUnits : StandardWidthUnits;
            double heightUnits = showAllKeys ? AllKeysHeightUnits : StandardHeightUnits;
            return new System.Windows.Size(
                widthUnits * UnitSize - KeyGap + ChassisPaddingX * 2,
                heightUnits * UnitSize - KeyGap + ChassisPaddingTop + ChassisPaddingBottom);
        }

        public static System.Windows.Rect GetKeyRect(KeyCapSpec spec)
        {
            return new System.Windows.Rect(
                ChassisPaddingX + spec.X * UnitSize,
                ChassisPaddingTop + spec.Y * UnitSize,
                spec.Width * UnitSize - KeyGap,
                spec.Height * UnitSize - KeyGap);
        }

        public static System.Windows.Rect GetWellRect(double xUnits, double yUnits, double widthUnits, double heightUnits)
        {
            return new System.Windows.Rect(
                ChassisPaddingX + xUnits * UnitSize - WellPad,
                ChassisPaddingTop + yUnits * UnitSize - WellPad,
                widthUnits * UnitSize - KeyGap + WellPad * 2,
                heightUnits * UnitSize - KeyGap + WellPad * 2);
        }

        public static IReadOnlyList<KeyCapSpec> Keys { get; } = BuildKeys();

        public static IReadOnlyList<PlateWellSpec> PlateWells { get; } = new PlateWellSpec[]
        {
            // Main block: discrete CNC F-row clusters & main typing plate
            new(0.0, Row0Y, 1.0, Row0H, AllKeysOnly: false),
            new(2.0, Row0Y, 4.0, Row0H, AllKeysOnly: false),
            new(6.5, Row0Y, 4.0, Row0H, AllKeysOnly: false),
            new(11.0, Row0Y, 4.0, Row0H, AllKeysOnly: false),
            new(0.0, Row1Y, 15.0, 5.0, AllKeysOnly: false),

            // Navigation cluster (Row 0 hosts PrintScreen/Scroll/Pause in All Keys, or Helix plate in TKL)
            new(15.5, Row0Y, 3.0, Row0H, AllKeysOnly: false),
            new(15.5, Row1Y, 3.0, 2.0, AllKeysOnly: false),

            // Numpad cluster (All Keys)
            new(19.0, Row0Y, 4.0, Row0H, AllKeysOnly: true),
            new(19.0, Row1Y, 4.0, 5.0, AllKeysOnly: true),

            // Extended & Media hardware deck (All Keys)
            new(0.0, ExtRow1Y, 4.8, ExtRowH, AllKeysOnly: true),
            new(5.1, ExtRow1Y, 4.8, ExtRowH, AllKeysOnly: true),
            new(10.2, ExtRow1Y, 4.8, ExtRowH, AllKeysOnly: true),
            new(15.5, ExtRow1Y, 3.0, ExtRowH, AllKeysOnly: true),
            new(19.0, ExtRow1Y, 4.0, ExtRowH, AllKeysOnly: true),

            new(0.0, ExtRow2Y, 12.6, ExtRowH, AllKeysOnly: true),
            new(13.2, ExtRow2Y, 1.8, ExtRowH, AllKeysOnly: true),
            new(15.5, ExtRow2Y, 3.0, ExtRowH, AllKeysOnly: true),
            new(19.0, ExtRow2Y, 4.0, ExtRowH, AllKeysOnly: true),
        };

        public static IReadOnlyList<DeckLabelSpec> DeckLabels { get; } = new DeckLabelSpec[]
        {
            new("EXTENDED F13–F24", 0.0, 6.50, AllKeysOnly: true),
            new("AUDIO", 15.5, 6.50, AllKeysOnly: true),
            new("MEDIA", 19.0, 6.50, AllKeysOnly: true),

            new("BROWSER", 0.0, 7.80, AllKeysOnly: true),
            new("ISO", 13.2, 7.80, AllKeysOnly: true),
            new("LAUNCH", 15.5, 7.80, AllKeysOnly: true),
            new("APP KEYS", 19.0, 7.80, AllKeysOnly: true),
        };

        /// <summary>
        /// Compact, high-contrast legend used inside remapped dual-legend keycaps
        /// so even narrow 1u keys display both original and target outputs without truncation.
        /// </summary>
        public static string ShortLegend(Key key)
        {
            return key switch
            {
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

                Key.Escape => "Esc",
                Key.Tab => "Tab",
                Key.CapsLock => "Caps",
                Key.Back => "Bksp",
                Key.Return => "Ent",
                Key.Space => "Spc",

                Key.LeftShift => "LShf",
                Key.RightShift => "RShf",
                Key.LeftCtrl => "LCtl",
                Key.RightCtrl => "RCtl",
                Key.LeftAlt => "LAlt",
                Key.RightAlt => "RAlt",
                Key.LWin => "LWin",
                Key.RWin => "RWin",
                Key.Apps => "Menu",

                Key.Up => "↑",
                Key.Down => "↓",
                Key.Left => "←",
                Key.Right => "→",

                Key.Insert => "Ins",
                Key.Delete => "Del",
                Key.Home => "Home",
                Key.End => "End",
                Key.PageUp => "PgUp",
                Key.PageDown => "PgDn",
                Key.PrintScreen => "PrtSc",
                Key.Scroll => "ScrLk",
                Key.Pause => "Pause",
                Key.NumLock => "NumLk",

                Key.OemTilde => "`",
                Key.OemMinus => "-",
                Key.OemPlus => "=",
                Key.OemOpenBrackets => "[",
                Key.OemCloseBrackets => "]",
                Key.OemPipe => "\\",
                Key.OemSemicolon => ";",
                Key.OemQuotes => "'",
                Key.OemComma => ",",
                Key.OemPeriod => ".",
                Key.OemQuestion => "/",
                Key.OemBackslash => "ISO\\",

                Key.NumPad0 => "N0",
                Key.NumPad1 => "N1",
                Key.NumPad2 => "N2",
                Key.NumPad3 => "N3",
                Key.NumPad4 => "N4",
                Key.NumPad5 => "N5",
                Key.NumPad6 => "N6",
                Key.NumPad7 => "N7",
                Key.NumPad8 => "N8",
                Key.NumPad9 => "N9",
                Key.Divide => "N/",
                Key.Multiply => "N*",
                Key.Subtract => "N-",
                Key.Add => "N+",
                Key.Decimal => "N.",

                Key.VolumeMute => "Mute",
                Key.VolumeDown => "Vol-",
                Key.VolumeUp => "Vol+",
                Key.MediaPlayPause => "Play",
                Key.MediaStop => "MStp",
                Key.MediaPreviousTrack => "Prev",
                Key.MediaNextTrack => "Next",

                Key.BrowserBack => "Bck",
                Key.BrowserForward => "Fwd",
                Key.BrowserRefresh => "Refr",
                Key.BrowserStop => "WStp",
                Key.BrowserSearch => "Srch",
                Key.BrowserFavorites => "Favs",
                Key.BrowserHome => "WebH",
                Key.LaunchMail => "Mail",
                Key.SelectMedia => "Med",
                Key.LaunchApplication1 => "App1",
                Key.LaunchApplication2 => "App2",

                _ => KeyDisplay.Format(key)
            };
        }

        private static IReadOnlyList<KeyCapSpec> BuildKeys()
        {
            var keys = new List<KeyCapSpec>(136)
            {
                // ================= Row 0: Esc & F1-F12 =================
                new(Key.Escape, "Esc", 0.0, Row0Y, 1.0, Row0H, KeyCapKind.Modifier),
                new(Key.F1, "F1", 2.0, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F2, "F2", 3.0, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F3, "F3", 4.0, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F4, "F4", 5.0, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F5, "F5", 6.5, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F6, "F6", 7.5, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F7, "F7", 8.5, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F8, "F8", 9.5, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F9, "F9", 11.0, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F10, "F10", 12.0, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F11, "F11", 13.0, Row0Y, 1.0, Row0H, KeyCapKind.Function),
                new(Key.F12, "F12", 14.0, Row0Y, 1.0, Row0H, KeyCapKind.Function),

                // ================= Row 1: Numbers & Backspace =================
                new(Key.OemTilde, "`", 0.0, Row1Y),
                new(Key.D1, "1", 1.0, Row1Y),
                new(Key.D2, "2", 2.0, Row1Y),
                new(Key.D3, "3", 3.0, Row1Y),
                new(Key.D4, "4", 4.0, Row1Y),
                new(Key.D5, "5", 5.0, Row1Y),
                new(Key.D6, "6", 6.0, Row1Y),
                new(Key.D7, "7", 7.0, Row1Y),
                new(Key.D8, "8", 8.0, Row1Y),
                new(Key.D9, "9", 9.0, Row1Y),
                new(Key.D0, "0", 10.0, Row1Y),
                new(Key.OemMinus, "-", 11.0, Row1Y),
                new(Key.OemPlus, "=", 12.0, Row1Y),
                new(Key.Back, "Bksp", 13.0, Row1Y, 2.0, 1.0, KeyCapKind.Modifier),

                // ================= Row 2: QWERTY =================
                new(Key.Tab, "Tab", 0.0, Row2Y, 1.5, 1.0, KeyCapKind.Modifier),
                new(Key.Q, "Q", 1.5, Row2Y),
                new(Key.W, "W", 2.5, Row2Y),
                new(Key.E, "E", 3.5, Row2Y),
                new(Key.R, "R", 4.5, Row2Y),
                new(Key.T, "T", 5.5, Row2Y),
                new(Key.Y, "Y", 6.5, Row2Y),
                new(Key.U, "U", 7.5, Row2Y),
                new(Key.I, "I", 8.5, Row2Y),
                new(Key.O, "O", 9.5, Row2Y),
                new(Key.P, "P", 10.5, Row2Y),
                new(Key.OemOpenBrackets, "[", 11.5, Row2Y),
                new(Key.OemCloseBrackets, "]", 12.5, Row2Y),
                new(Key.OemPipe, "\\", 13.5, Row2Y, 1.5, 1.0, KeyCapKind.Alpha),

                // ================= Row 3: Home Row =================
                new(Key.CapsLock, "Caps", 0.0, Row3Y, 1.75, 1.0, KeyCapKind.Modifier),
                new(Key.A, "A", 1.75, Row3Y),
                new(Key.S, "S", 2.75, Row3Y),
                new(Key.D, "D", 3.75, Row3Y),
                new(Key.F, "F", 4.75, Row3Y, HasHomingBar: true),
                new(Key.G, "G", 5.75, Row3Y),
                new(Key.H, "H", 6.75, Row3Y),
                new(Key.J, "J", 7.75, Row3Y, HasHomingBar: true),
                new(Key.K, "K", 8.75, Row3Y),
                new(Key.L, "L", 9.75, Row3Y),
                new(Key.OemSemicolon, ";", 10.75, Row3Y),
                new(Key.OemQuotes, "'", 11.75, Row3Y),
                new(Key.Enter, "Enter", 12.75, Row3Y, 2.25, 1.0, KeyCapKind.Modifier),

                // ================= Row 4: Shift Row =================
                new(Key.LeftShift, "Shift", 0.0, Row4Y, 2.25, 1.0, KeyCapKind.Modifier),
                new(Key.Z, "Z", 2.25, Row4Y),
                new(Key.X, "X", 3.25, Row4Y),
                new(Key.C, "C", 4.25, Row4Y),
                new(Key.V, "V", 5.25, Row4Y),
                new(Key.B, "B", 6.25, Row4Y),
                new(Key.N, "N", 7.25, Row4Y),
                new(Key.M, "M", 8.25, Row4Y),
                new(Key.OemComma, ",", 9.25, Row4Y),
                new(Key.OemPeriod, ".", 10.25, Row4Y),
                new(Key.OemQuestion, "/", 11.25, Row4Y),
                new(Key.RightShift, "Shift", 12.25, Row4Y, 2.75, 1.0, KeyCapKind.Modifier),

                // ================= Row 5: Modifiers & Space =================
                new(Key.LeftCtrl, "Ctrl", 0.0, Row5Y, 1.25, 1.0, KeyCapKind.Modifier),
                new(Key.LWin, "Win", 1.25, Row5Y, 1.25, 1.0, KeyCapKind.Modifier),
                new(Key.LeftAlt, "Alt", 2.5, Row5Y, 1.25, 1.0, KeyCapKind.Modifier),
                new(Key.Space, "Space", 3.75, Row5Y, 6.25, 1.0, KeyCapKind.Space),
                new(Key.RightAlt, "Alt", 10.0, Row5Y, 1.25, 1.0, KeyCapKind.Modifier),
                new(Key.RWin, "Win", 11.25, Row5Y, 1.25, 1.0, KeyCapKind.Modifier),
                new(Key.Apps, "Menu", 12.5, Row5Y, 1.25, 1.0, KeyCapKind.Modifier),
                new(Key.RightCtrl, "Ctrl", 13.75, Row5Y, 1.25, 1.0, KeyCapKind.Modifier),

                // ================= Nav & System Locks =================
                new(Key.PrintScreen, "PrtSc", 15.5, Row0Y, 1.0, Row0H, KeyCapKind.Function, AllKeysOnly: true),
                new(Key.Scroll, "ScrLk", 16.5, Row0Y, 1.0, Row0H, KeyCapKind.Function, AllKeysOnly: true),
                new(Key.Pause, "Pause", 17.5, Row0Y, 1.0, Row0H, KeyCapKind.Function, AllKeysOnly: true),

                new(Key.Insert, "Ins", 15.5, Row1Y, 1.0, 1.0, KeyCapKind.Nav),
                new(Key.Home, "Home", 16.5, Row1Y, 1.0, 1.0, KeyCapKind.Nav),
                new(Key.PageUp, "PgUp", 17.5, Row1Y, 1.0, 1.0, KeyCapKind.Nav),
                new(Key.Delete, "Del", 15.5, Row2Y, 1.0, 1.0, KeyCapKind.Nav),
                new(Key.End, "End", 16.5, Row2Y, 1.0, 1.0, KeyCapKind.Nav),
                new(Key.PageDown, "PgDn", 17.5, Row2Y, 1.0, 1.0, KeyCapKind.Nav),

                // ================= Inverted-T Arrows =================
                new(Key.Up, "↑", 16.5, Row4Y, 1.0, 1.0, KeyCapKind.Nav),
                new(Key.Left, "←", 15.5, Row5Y, 1.0, 1.0, KeyCapKind.Nav),
                new(Key.Down, "↓", 16.5, Row5Y, 1.0, 1.0, KeyCapKind.Nav),
                new(Key.Right, "→", 17.5, Row5Y, 1.0, 1.0, KeyCapKind.Nav),

                // ================= Numpad (All Keys) =================
                new(Key.NumLock, "Num", 19.0, Row1Y, 1.0, 1.0, KeyCapKind.Modifier, AllKeysOnly: true),
                new(Key.Divide, "/", 20.0, Row1Y, 1.0, 1.0, KeyCapKind.Modifier, AllKeysOnly: true),
                new(Key.Multiply, "*", 21.0, Row1Y, 1.0, 1.0, KeyCapKind.Modifier, AllKeysOnly: true),
                new(Key.Subtract, "-", 22.0, Row1Y, 1.0, 1.0, KeyCapKind.Modifier, AllKeysOnly: true),

                new(Key.NumPad7, "7", 19.0, Row2Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),
                new(Key.NumPad8, "8", 20.0, Row2Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),
                new(Key.NumPad9, "9", 21.0, Row2Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),
                new(Key.Add, "+", 22.0, Row2Y, 1.0, 2.0, KeyCapKind.Modifier, AllKeysOnly: true),

                new(Key.NumPad4, "4", 19.0, Row3Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),
                new(Key.NumPad5, "5", 20.0, Row3Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true, HasHomingBar: true),
                new(Key.NumPad6, "6", 21.0, Row3Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),

                new(Key.NumPad1, "1", 19.0, Row4Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),
                new(Key.NumPad2, "2", 20.0, Row4Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),
                new(Key.NumPad3, "3", 21.0, Row4Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),
                new(Key.Enter, "Ent", 22.0, Row4Y, 1.0, 2.0, KeyCapKind.Modifier, AllKeysOnly: true, IsSecondaryInstance: true),

                new(Key.NumPad0, "0", 19.0, Row5Y, 2.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),
                new(Key.Decimal, ".", 21.0, Row5Y, 1.0, 1.0, KeyCapKind.Alpha, AllKeysOnly: true),

                // ================= Extended Deck Row 1: F13-F24 + Audio + Media =================
                new(Key.F13, "F13", 0.0, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F14, "F14", 1.2, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F15, "F15", 2.4, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F16, "F16", 3.6, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),

                new(Key.F17, "F17", 5.1, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F18, "F18", 6.3, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F19, "F19", 7.5, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F20, "F20", 8.7, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),

                new(Key.F21, "F21", 10.2, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F22, "F22", 11.4, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F23, "F23", 12.6, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.F24, "F24", 13.8, ExtRow1Y, 1.2, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),

                new(Key.VolumeMute, "Mute", 15.5, ExtRow1Y, 1.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),
                new(Key.VolumeDown, "Vol−", 16.5, ExtRow1Y, 1.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),
                new(Key.VolumeUp, "Vol+", 17.5, ExtRow1Y, 1.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),

                new(Key.MediaPreviousTrack, "Prev", 19.0, ExtRow1Y, 1.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),
                new(Key.MediaPlayPause, "Play", 20.0, ExtRow1Y, 1.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),
                new(Key.MediaNextTrack, "Next", 21.0, ExtRow1Y, 1.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),
                new(Key.MediaStop, "Stop", 22.0, ExtRow1Y, 1.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),

                // ================= Extended Deck Row 2: Browser + ISO + Launch + Apps =================
                new(Key.BrowserBack, "Back", 0.0, ExtRow2Y, 1.8, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.BrowserForward, "Fwd", 1.8, ExtRow2Y, 1.8, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.BrowserRefresh, "Refresh", 3.6, ExtRow2Y, 1.8, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.BrowserStop, "Stop", 5.4, ExtRow2Y, 1.8, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.BrowserSearch, "Search", 7.2, ExtRow2Y, 1.8, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.BrowserFavorites, "Favs", 9.0, ExtRow2Y, 1.8, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),
                new(Key.BrowserHome, "Home", 10.8, ExtRow2Y, 1.8, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),

                new(Key.OemBackslash, "ISO \\", 13.2, ExtRow2Y, 1.8, ExtRowH, KeyCapKind.Extended, AllKeysOnly: true),

                new(Key.LaunchMail, "Mail", 15.5, ExtRow2Y, 1.5, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),
                new(Key.SelectMedia, "Media", 17.0, ExtRow2Y, 1.5, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),

                new(Key.LaunchApplication1, "App 1", 19.0, ExtRow2Y, 2.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),
                new(Key.LaunchApplication2, "App 2", 21.0, ExtRow2Y, 2.0, ExtRowH, KeyCapKind.Media, AllKeysOnly: true),
            };

            return keys;
        }
    }
}
