using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace KeyRemap.Core
{
    /// <summary>
    /// Manages the red Scroll Mode indicator cursor cleanly and safely.
    /// Always restores the user's true Windows Registry cursor scheme via SPI_SETCURSORS
    /// (never re-saving an already-red cursor) and tracks a sentinel file so even a force-kill
    /// recovers cleanly on next startup.
    /// </summary>
    public static class CursorManager
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetSystemCursor(IntPtr hcur, uint id);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

        [DllImport("user32.dll")]
        private static extern IntPtr LoadCursor(IntPtr hInstance, int lpCursorName);

        [DllImport("user32.dll")]
        private static extern IntPtr CopyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern IntPtr CreateIconIndirect(ref IconInfo icon);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetIconInfo(IntPtr hIcon, out IconInfo pIconInfo);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)]
        private struct IconInfo
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        private const uint OCR_NORMAL = 32512;
        private const int IDC_ARROW = 32512;
        private const uint SPI_SETCURSORS = 0x0057;

        private static readonly object Sync = new();
        private static readonly string SentinelPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KeyRemap",
            ".cursor_red");

        private static IntPtr _cachedRedCursor = IntPtr.Zero;
        private static bool _isRedActive;

        public static bool IsRedCursorActive
        {
            get { lock (Sync) return _isRedActive; }
        }

        /// <summary>
        /// If a prior Helix process was force-killed while the red cursor was active,
        /// immediately restores the user's true Windows cursor scheme on startup.
        /// </summary>
        public static void RecoverIfNeeded()
        {
            lock (Sync)
            {
                try
                {
                    if (File.Exists(SentinelPath))
                    {
                        SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
                        TryDeleteSentinel();
                    }
                }
                catch { }
            }
        }

        public static void SetRedCursor()
        {
            lock (Sync)
            {
                if (_isRedActive) return;

                try
                {
                    // Build and cache the crimson cursor once from the user's clean system arrow
                    if (_cachedRedCursor == IntPtr.Zero)
                    {
                        // If a leftover sentinel exists, reset OS cursors first so we never tint a red cursor
                        if (File.Exists(SentinelPath))
                        {
                            SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
                            TryDeleteSentinel();
                        }

                        IntPtr hDefault = LoadCursor(IntPtr.Zero, IDC_ARROW);
                        if (hDefault != IntPtr.Zero)
                        {
                            _cachedRedCursor = BuildRedCursor(hDefault);
                        }
                    }

                    if (_cachedRedCursor != IntPtr.Zero)
                    {
                        // SetSystemCursor takes ownership of the passed handle, so always hand it a fresh copy
                        IntPtr hCopy = CopyIcon(_cachedRedCursor);
                        if (hCopy != IntPtr.Zero && SetSystemCursor(hCopy, OCR_NORMAL))
                        {
                            _isRedActive = true;
                            TryWriteSentinel();
                        }
                    }
                }
                catch { }
            }
        }

        /// <summary>
        /// Restores the user's true Windows Registry cursor scheme via SPI_SETCURSORS.
        /// Guaranteed never to leave residual red tinting.
        /// </summary>
        public static void RestoreCursor(bool force = false)
        {
            lock (Sync)
            {
                if (!_isRedActive && !force && !File.Exists(SentinelPath))
                    return;

                try
                {
                    SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
                }
                catch { }
                finally
                {
                    _isRedActive = false;
                    TryDeleteSentinel();
                }
            }
        }

        public static void Cleanup()
        {
            lock (Sync)
            {
                if (_isRedActive || File.Exists(SentinelPath))
                {
                    try { SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0); } catch { }
                    _isRedActive = false;
                    TryDeleteSentinel();
                }

                if (_cachedRedCursor != IntPtr.Zero)
                {
                    DestroyIcon(_cachedRedCursor);
                    _cachedRedCursor = IntPtr.Zero;
                }
            }
        }

        private static void TryWriteSentinel()
        {
            try
            {
                string? dir = Path.GetDirectoryName(SentinelPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(SentinelPath, "1");
            }
            catch { }
        }

        private static void TryDeleteSentinel()
        {
            try
            {
                if (File.Exists(SentinelPath))
                    File.Delete(SentinelPath);
            }
            catch { }
        }

        private static IntPtr BuildRedCursor(IntPtr sourceCursor)
        {
            IntPtr hCopy = CopyIcon(sourceCursor);
            if (hCopy == IntPtr.Zero) return IntPtr.Zero;

            IconInfo origInfo = default;
            bool hasInfo = false;
            try
            {
                if (!GetIconInfo(hCopy, out origInfo))
                    return IntPtr.Zero;

                hasInfo = true;
                int hotX = origInfo.xHotspot;
                int hotY = origInfo.yHotspot;

                using var icon = Icon.FromHandle(hCopy);
                int w = icon.Width;
                int h = icon.Height;
                using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.DrawIcon(icon, new Rectangle(0, 0, w, h));
                }

                // Fast bulk pixel recolor via LockBits (avoids per-pixel GetPixel/SetPixel overhead)
                var rect = new Rectangle(0, 0, w, h);
                var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try
                {
                    int stride = data.Stride;
                    int byteCount = Math.Abs(stride) * h;
                    byte[] pixels = new byte[byteCount];
                    Marshal.Copy(data.Scan0, pixels, 0, byteCount);

                    for (int y = 0; y < h; y++)
                    {
                        int rowOffset = y * stride;
                        for (int x = 0; x < w; x++)
                        {
                            int idx = rowOffset + (x << 2);
                            byte a = pixels[idx + 3];
                            if (a > 0)
                            {
                                byte b = pixels[idx];
                                byte gr = pixels[idx + 1];
                                byte r = pixels[idx + 2];
                                int gray = (r * 299 + gr * 587 + b * 114) / 1000;
                                int newR = Math.Min(255, 110 + gray * 145 / 255);
                                byte newGb = (byte)(gray * 20 / 255);
                                pixels[idx] = newGb;
                                pixels[idx + 1] = newGb;
                                pixels[idx + 2] = (byte)newR;
                            }
                        }
                    }

                    Marshal.Copy(pixels, 0, data.Scan0, byteCount);
                }
                finally
                {
                    bmp.UnlockBits(data);
                }

                IntPtr hBmp = bmp.GetHbitmap(Color.Transparent);
                try
                {
                    var info = new IconInfo
                    {
                        fIcon = false,
                        xHotspot = hotX,
                        yHotspot = hotY,
                        hbmMask = origInfo.hbmMask,
                        hbmColor = hBmp
                    };
                    return CreateIconIndirect(ref info);
                }
                finally
                {
                    DeleteObject(hBmp);
                }
            }
            finally
            {
                if (hasInfo)
                {
                    if (origInfo.hbmColor != IntPtr.Zero) DeleteObject(origInfo.hbmColor);
                    if (origInfo.hbmMask != IntPtr.Zero) DeleteObject(origInfo.hbmMask);
                }
                DestroyIcon(hCopy);
            }
        }
    }
}
