using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace KeyRemap.Core
{
    public static class KeyboardHookManager
    {
        private static IntPtr _hookID = IntPtr.Zero;
        // Keep a reference to prevent garbage collection
        private static readonly NativeMethods.LowLevelKeyboardProc _proc = HookCallback;

        private struct RemapTarget
        {
            public ushort VkCode;
            public ushort ScanCode;
            public uint BaseFlags;
        }

        private static readonly Dictionary<int, RemapTarget> _remaps = new();
        private static readonly IntPtr InjectionMagicNumber = (IntPtr)0x12345678;

        // Pre-allocated SendInput buffer — zero heap allocation per keystroke
        private static readonly NativeMethods.INPUT[] _keyBuf = new NativeMethods.INPUT[1];
        private static readonly int _inputSize = NativeMethods.INPUT.Size;

        static KeyboardHookManager()
        {
            _keyBuf[0].type = NativeMethods.INPUT_KEYBOARD;
            _keyBuf[0].U.ki.time = 0;
            _keyBuf[0].U.ki.dwExtraInfo = InjectionMagicNumber;
        }

        public static bool IsActive => _hookID != IntPtr.Zero;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private static bool IsExtendedKey(int vkCode)
        {
            // Standard navigation & control extended keys
            if (vkCode >= 33 && vkCode <= 46) return true; // PageUp, PageDown, End, Home, Left, Up, Right, Down, PrintScreen, Insert, Delete

            // Other common extended keys
            return vkCode == 111 || // NumPad Divide (/)
                   vkCode == 144 || // NumLock
                   vkCode == 163 || // Right Control
                   vkCode == 165 || // Right Alt
                   vkCode == 91  || // Left Windows
                   vkCode == 92  || // Right Windows
                   vkCode == 93  || // Menu / Application
                   (vkCode >= 173 && vkCode <= 183); // Media Keys (Mute, VolumeDown, VolumeUp, Next, Prev, Stop, Play, Mail, etc.)
        }

        public static void UpdateRemaps(Dictionary<Key, Key> remaps)
        {
            _remaps.Clear();
            foreach (var kvp in remaps)
            {
                int sourceVk = KeyInterop.VirtualKeyFromKey(kvp.Key);
                int targetVk = KeyInterop.VirtualKeyFromKey(kvp.Value);

                uint scanCode = NativeMethods.MapVirtualKey((uint)targetVk, 0); // MAPVK_VK_TO_VSC = 0
                uint baseFlags = 0;

                if (scanCode != 0)
                {
                    baseFlags = NativeMethods.KEYEVENTF_SCANCODE;
                    if (IsExtendedKey(targetVk))
                    {
                        baseFlags |= NativeMethods.KEYEVENTF_EXTENDEDKEY;
                    }
                }

                _remaps[sourceVk] = new RemapTarget
                {
                    VkCode = (ushort)targetVk,
                    ScanCode = (ushort)scanCode,
                    BaseFlags = baseFlags
                };
            }
        }

        public static void Start()
        {
            if (_hookID == IntPtr.Zero)
            {
                _hookID = SetHook(_proc);
            }
        }

        public static void Stop()
        {
            if (_hookID != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_hookID);
                _hookID = IntPtr.Zero;
            }
        }

        private static IntPtr SetHook(NativeMethods.LowLevelKeyboardProc proc)
        {
            return NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_KEYBOARD_LL,
                proc,
                NativeMethods.GetModuleHandle(null),
                0);
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _remaps.Count > 0)
            {
                int msg = (int)wParam;
                bool isKeyDown = msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN;
                bool isKeyUp = !isKeyDown && (msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP);

                if (isKeyDown || isKeyUp)
                {
                    var hookStruct = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

                    if (hookStruct.dwExtraInfo != InjectionMagicNumber &&
                        _remaps.TryGetValue((int)hookStruct.vkCode, out RemapTarget target))
                    {
                        InjectKey(target, isKeyUp);
                        return (IntPtr)1; // Suppress original key
                    }
                }
            }

            return NativeMethods.CallNextHookEx(_hookID, nCode, wParam, lParam);
        }

        private static void InjectKey(RemapTarget target, bool isKeyUp)
        {
            if ((target.BaseFlags & NativeMethods.KEYEVENTF_SCANCODE) != 0)
            {
                _keyBuf[0].U.ki.wVk = 0; // wVk is ignored when using KEYEVENTF_SCANCODE
                _keyBuf[0].U.ki.wScan = target.ScanCode;
                _keyBuf[0].U.ki.dwFlags = target.BaseFlags | (isKeyUp ? NativeMethods.KEYEVENTF_KEYUP : 0);
            }
            else
            {
                _keyBuf[0].U.ki.wVk = target.VkCode;
                _keyBuf[0].U.ki.wScan = 0;
                _keyBuf[0].U.ki.dwFlags = isKeyUp ? NativeMethods.KEYEVENTF_KEYUP : 0;
            }

            NativeMethods.SendInput(1, _keyBuf, _inputSize);
        }
    }
}
