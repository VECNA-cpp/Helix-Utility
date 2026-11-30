using System;
using System.Runtime.InteropServices;
using System.Threading;
using KeyRemap.ViewModels;

namespace KeyRemap.Core
{
    /// <summary>
    /// Dedicated-thread Win32 low-level mouse hook engine for Hold-to-Scroll.
    ///
    /// Key design guarantees:
    /// - Runs WH_MOUSE_LL + native Win32 timers on its own AboveNormal message-loop thread
    ///   (0% CPU when idle, never stalled by WPF layout/rendering, modal dialogs, or GC).
    /// - HookCallback never performs SendInput or GDI+ cursor calls inline; all replay and
    ///   cursor updates dispatch immediately via thread messages so the hook never stalls.
    /// - When Scroll Mode is OFF: zero interference with normal Left/Right clicks, double-clicks,
    ///   context menus, or dragging; only watches for an intentional in-place triple-click.
    /// - When Scroll Mode is ON:
    ///   * Quick clicks (< HoldDelayMs) replay cleanly as separated DOWN + 12ms + UP inputs
    ///     (never dropped 0ms fused clicks) so single-clicks, double-clicks, and context menus
    ///     work on the very first try.
    ///   * Dragging (>= drag deadzone before HoldDelayMs) immediately replays DOWN at the exact
    ///     press pixel and passes all movement + real UP natively, so window dragging, scrollbar
    ///     dragging, and text selection work normally even in Scroll Mode.
    ///   * Holding stationary >= HoldDelayMs scrolls smoothly up (Left) or down (Right) using
    ///     hardware-clean MOUSEEVENTF_WHEEL events with zero stray clicks on release.
    /// - Restores the normal Windows cursor immediately via SPI_SETCURSORS on toggle-off or Stop().
    /// </summary>
    public static class MouseHookManager
    {
        private static readonly object LifecycleLock = new();
        private static Thread? _hookThread;
        private static ManualResetEventSlim? _threadReady;
        private static uint _hookThreadId;
        private static IntPtr _hookId = IntPtr.Zero;

        // Keep delegate alive for the lifetime of the hook
        private static readonly NativeMethods.LowLevelKeyboardProc HookProcDelegate = HookCallback;

        // Magic tag on synthetic click/drag replay so our own hook passes them straight through.
        // Note: MOUSEEVENTF_WHEEL intentionally uses IntPtr.Zero so apps see a pure hardware wheel.
        private static readonly IntPtr InjectionMagicNumber = (IntPtr)0x77654321;

        // Custom thread messages processed on the dedicated hook thread
        private const uint WM_APP_CLICK = NativeMethods.WM_APP + 1;
        private const uint WM_APP_DRAG_START = NativeMethods.WM_APP + 2;
        private const uint WM_APP_RESET = NativeMethods.WM_APP + 3;
        private const uint WM_APP_APPLY_CURSOR = NativeMethods.WM_APP + 4;

        // Tuned interaction thresholds
        private const long TripleClickTimeframeMs = 500;
        private const int TripleClickMaxRadiusPx = 18;
        private const int LeftDragThresholdPx = 12;   // Absorbs high-DPI click tremor while keeping dragging instant
        private const int RightDragThresholdPx = 22;  // Extra stability for holding Right Click to scroll down
        private const uint ClickReleaseGapMs = 12;    // Realistic press->release gap so Chromium/WinUI/WPF never drop clicks
        private const int WheelDelta = 120;

        // Cached volatile settings — zero cross-thread WPF/AppState dependency in hook loop
        private static volatile bool _isScrollModeActive;
        private static volatile int _holdDelayMs = 200;
        private static volatile int _scrollIntervalMs = 80;

        private enum HookState : byte { Idle, PendingHold, Scrolling, PassThroughDrag }
        private enum MouseBtn : byte { None, Left, Right }

        // Hook-thread-only state (strictly single-threaded inside the hook thread)
        private static HookState _state = HookState.Idle;
        private static MouseBtn _activeBtn = MouseBtn.None;
        private static NativeMethods.POINT _pressPt;
        private static bool _suppressNextLeftUp;
        private static bool _suppressNextRightUp;
        private static bool _dragStartPending;

        // Native Win32 thread timer IDs (returned by SetTimer(IntPtr.Zero, ...))
        private static IntPtr _holdTimerId = IntPtr.Zero;
        private static IntPtr _scrollTimerId = IntPtr.Zero;
        private static IntPtr _clickUpTimerId = IntPtr.Zero;
        private static MouseBtn _pendingClickUpBtn = MouseBtn.None;

        // Zero-allocation spatial triple-click tracker (only counts genuine quick left clicks in-place)
        private static long _click1Tick;
        private static int _click1X;
        private static int _click1Y;
        private static long _click2Tick;
        private static int _click2X;
        private static int _click2Y;

        // Pre-allocated SendInput buffers — zero GC during clicks, drags, or scrolling
        private static readonly NativeMethods.INPUT[] _wheelBuf = new NativeMethods.INPUT[1];
        private static readonly NativeMethods.INPUT[] _btnDownBuf = new NativeMethods.INPUT[1];
        private static readonly NativeMethods.INPUT[] _btnUpBuf = new NativeMethods.INPUT[1];
        private static readonly int _inputSize = NativeMethods.INPUT.Size;

        // Cached UI dispatch actions — zero closure allocation on toggle
        private static readonly Action NotifyScrollModeOnAction = static () => AppState.Instance.IsScrollModeActive = true;
        private static readonly Action NotifyScrollModeOffAction = static () => AppState.Instance.IsScrollModeActive = false;

        static MouseHookManager()
        {
            _wheelBuf[0].type = NativeMethods.INPUT_MOUSE;
            _wheelBuf[0].U.mi.dwFlags = NativeMethods.MOUSEEVENTF_WHEEL;
            _wheelBuf[0].U.mi.dwExtraInfo = IntPtr.Zero; // Indistinguishable from physical mouse wheel

            _btnDownBuf[0].type = NativeMethods.INPUT_MOUSE;
            _btnDownBuf[0].U.mi.dwExtraInfo = InjectionMagicNumber;

            _btnUpBuf[0].type = NativeMethods.INPUT_MOUSE;
            _btnUpBuf[0].U.mi.dwExtraInfo = InjectionMagicNumber;
        }

        public static bool IsActive
        {
            get { lock (LifecycleLock) return _hookThread != null && _hookId != IntPtr.Zero; }
        }

        public static bool IsScrollModeActive
        {
            get => _isScrollModeActive;
            set
            {
                bool prev = _isScrollModeActive;
                _isScrollModeActive = value;

                if (value)
                {
                    CursorManager.SetRedCursor();
                }
                else
                {
                    CursorManager.RestoreCursor();
                    if (prev)
                    {
                        uint tid = _hookThreadId;
                        if (tid != 0)
                            NativeMethods.PostThreadMessage(tid, WM_APP_RESET, IntPtr.Zero, IntPtr.Zero);
                    }
                }
            }
        }

        public static int HoldDelayMs
        {
            get => _holdDelayMs;
            set => _holdDelayMs = Math.Clamp(value, 50, 2000);
        }

        public static int ScrollIntervalMs
        {
            get => _scrollIntervalMs;
            set => _scrollIntervalMs = Math.Clamp(value, 15, 1000);
        }

        public static void Start()
        {
            lock (LifecycleLock)
            {
                if (_hookThread != null) return;

                _threadReady = new ManualResetEventSlim(false);
                var thread = new Thread(HookThreadMain)
                {
                    Name = "HelixMouseHookThread",
                    IsBackground = true,
                    Priority = ThreadPriority.AboveNormal
                };
                _hookThread = thread;
                thread.Start();
                _threadReady.Wait(TimeSpan.FromSeconds(2));
                _threadReady.Dispose();
                _threadReady = null;
            }
        }

        public static void Stop()
        {
            Thread? threadToJoin;
            uint tid;

            lock (LifecycleLock)
            {
                threadToJoin = _hookThread;
                tid = _hookThreadId;
                _hookThread = null;
                _hookThreadId = 0;
            }

            _isScrollModeActive = false;
            CursorManager.RestoreCursor();

            if (tid != 0)
            {
                NativeMethods.PostThreadMessage(tid, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            }

            if (threadToJoin != null && threadToJoin != Thread.CurrentThread)
            {
                threadToJoin.Join(TimeSpan.FromMilliseconds(500));
            }
        }

        private static void HookThreadMain()
        {
            _hookThreadId = NativeMethods.GetCurrentThreadId();
            ResetHookStateOnThread();
            _suppressNextLeftUp = false;
            _suppressNextRightUp = false;
            ResetTripleClick();

            _hookId = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_MOUSE_LL,
                HookProcDelegate,
                NativeMethods.GetModuleHandle(null),
                0);

            _threadReady?.Set();

            if (_hookId == IntPtr.Zero)
                return;

            try
            {
                while (NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
                {
                    if (msg.hwnd == IntPtr.Zero)
                    {
                        if (msg.message == NativeMethods.WM_TIMER)
                        {
                            HandleTimer(msg.wParam);
                            continue;
                        }
                        if (msg.message == WM_APP_CLICK)
                        {
                            HandleReplayClick(msg.wParam != IntPtr.Zero ? MouseBtn.Left : MouseBtn.Right);
                            continue;
                        }
                        if (msg.message == WM_APP_DRAG_START)
                        {
                            HandleReplayDragStart(msg.wParam != IntPtr.Zero ? MouseBtn.Left : MouseBtn.Right);
                            continue;
                        }
                        if (msg.message == WM_APP_APPLY_CURSOR)
                        {
                            if (msg.wParam != IntPtr.Zero)
                                CursorManager.SetRedCursor();
                            else
                                CursorManager.RestoreCursor();
                            continue;
                        }
                        if (msg.message == WM_APP_RESET)
                        {
                            ResetHookStateOnThread();
                            _suppressNextLeftUp = false;
                            _suppressNextRightUp = false;
                            ResetTripleClick();
                            continue;
                        }
                    }

                    NativeMethods.TranslateMessage(ref msg);
                    NativeMethods.DispatchMessage(ref msg);
                }
            }
            finally
            {
                // Always release any pending synthetic button-up before unhooking
                FlushPendingClickUp();
                ResetHookStateOnThread();

                if (_hookId != IntPtr.Zero)
                {
                    NativeMethods.UnhookWindowsHookEx(_hookId);
                    _hookId = IntPtr.Zero;
                }
            }
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode < 0)
                return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);

            int msg = (int)wParam;

            // Ultra-fast pass-through for mouse movement unless checking drag deadzone during PendingHold
            if (msg == NativeMethods.WM_MOUSEMOVE)
            {
                if (_state != HookState.PendingHold)
                    return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);

                var moveHs = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                int threshold = _activeBtn == MouseBtn.Left ? LeftDragThresholdPx : RightDragThresholdPx;
                int dx = Math.Abs(moveHs.pt.x - _pressPt.x);
                int dy = Math.Abs(moveHs.pt.y - _pressPt.y);

                if (dx >= threshold || dy >= threshold)
                {
                    // User intentionally moved before hold delay expired -> seamless native drag!
                    KillHoldTimer();
                    ResetTripleClick();
                    MouseBtn btn = _activeBtn;
                    _state = HookState.PassThroughDrag;
                    _dragStartPending = true;
                    NativeMethods.PostThreadMessage(
                        _hookThreadId,
                        WM_APP_DRAG_START,
                        btn == MouseBtn.Left ? (IntPtr)1 : IntPtr.Zero,
                        IntPtr.Zero);
                }

                return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            }

            // Fast-path pass-through for wheel, middle button, X buttons, etc.
            if (msg != NativeMethods.WM_LBUTTONDOWN &&
                msg != NativeMethods.WM_LBUTTONUP &&
                msg != NativeMethods.WM_RBUTTONDOWN &&
                msg != NativeMethods.WM_RBUTTONUP)
            {
                return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            }

            // When Scroll Mode is OFF and idle, only LMB down (for triple-click) needs inspection
            if (!_isScrollModeActive &&
                _state == HookState.Idle &&
                !_suppressNextLeftUp &&
                !_suppressNextRightUp &&
                msg != NativeMethods.WM_LBUTTONDOWN)
            {
                return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
            }

            var hs = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
            if (hs.dwExtraInfo == InjectionMagicNumber)
                return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);

            bool suppress = msg switch
            {
                NativeMethods.WM_LBUTTONDOWN => HandleLeftDown(hs.pt),
                NativeMethods.WM_LBUTTONUP => HandleLeftUp(),
                NativeMethods.WM_RBUTTONDOWN => HandleRightDown(hs.pt),
                NativeMethods.WM_RBUTTONUP => HandleRightUp(),
                _ => false
            };

            return suppress
                ? (IntPtr)1
                : NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        private static bool HandleLeftDown(NativeMethods.POINT pt)
        {
            // Recover automatically if a previous UP was ever lost (e.g. released over an elevated window)
            if (_state != HookState.Idle)
            {
                PreemptActiveButton(MouseBtn.Left);
            }

            // Intentional in-place triple-click (3 quick left clicks within 500ms & 18px radius)
            if (CheckTripleClick(pt))
            {
                ToggleScrollModeFromHook();
                _suppressNextLeftUp = true;
                return true;
            }

            if (!_isScrollModeActive)
            {
                // Scroll Mode is OFF: pass every click straight through with zero interference
                RecordClickForTripleClick(pt);
                return false;
            }

            // Scroll Mode is ON: enter PendingHold (quick release -> crisp click; drag -> native drag; hold -> scroll up)
            _suppressNextLeftUp = false;
            _state = HookState.PendingHold;
            _activeBtn = MouseBtn.Left;
            _pressPt = pt;
            _dragStartPending = false;
            StartHoldTimer();
            return true;
        }

        private static bool HandleLeftUp()
        {
            if (_suppressNextLeftUp)
            {
                _suppressNextLeftUp = false;
                return true;
            }

            if (_activeBtn != MouseBtn.Left)
                return false;

            var currentState = _state;
            if (currentState == HookState.PendingHold)
            {
                // Released before HoldDelayMs without dragging -> crisp normal click (eligible for triple-click)
                KillHoldTimer();
                var clickPt = _pressPt;
                _state = HookState.Idle;
                _activeBtn = MouseBtn.None;
                RecordClickForTripleClick(clickPt);
                NativeMethods.PostThreadMessage(_hookThreadId, WM_APP_CLICK, (IntPtr)1, IntPtr.Zero);
                return true;
            }

            if (currentState == HookState.Scrolling)
            {
                // Finished scrolling up -> stop scrolling cleanly, suppress UP so no stray click fires
                KillScrollTimer();
                _state = HookState.Idle;
                _activeBtn = MouseBtn.None;
                return true;
            }

            if (currentState == HookState.PassThroughDrag)
            {
                bool stillPendingDown = _dragStartPending;
                _dragStartPending = false;
                _state = HookState.Idle;
                _activeBtn = MouseBtn.None;

                if (stillPendingDown)
                {
                    // Released before WM_APP_DRAG_START could inject DOWN -> convert safely to a clean click
                    NativeMethods.PostThreadMessage(_hookThreadId, WM_APP_CLICK, (IntPtr)1, IntPtr.Zero);
                    return true;
                }

                // Native drag was active -> let real LBUTTONUP complete the drag
                return false;
            }

            return false;
        }

        private static bool HandleRightDown(NativeMethods.POINT pt)
        {
            if (!_isScrollModeActive)
                return false;

            if (_state != HookState.Idle)
            {
                PreemptActiveButton(MouseBtn.Right);
            }

            ResetTripleClick();
            _suppressNextRightUp = false;
            _state = HookState.PendingHold;
            _activeBtn = MouseBtn.Right;
            _pressPt = pt;
            _dragStartPending = false;
            StartHoldTimer();
            return true;
        }

        private static bool HandleRightUp()
        {
            if (_suppressNextRightUp)
            {
                _suppressNextRightUp = false;
                return true;
            }

            if (_activeBtn != MouseBtn.Right)
                return false;

            var currentState = _state;
            if (currentState == HookState.PendingHold)
            {
                // Quick right-click -> replay crisp 12ms right-click so context menus open on first try
                KillHoldTimer();
                _state = HookState.Idle;
                _activeBtn = MouseBtn.None;
                NativeMethods.PostThreadMessage(_hookThreadId, WM_APP_CLICK, IntPtr.Zero, IntPtr.Zero);
                return true;
            }

            if (currentState == HookState.Scrolling)
            {
                // Finished scrolling down -> stop scrolling cleanly, suppress UP so no stray context menu opens
                KillScrollTimer();
                _state = HookState.Idle;
                _activeBtn = MouseBtn.None;
                return true;
            }

            if (currentState == HookState.PassThroughDrag)
            {
                bool stillPendingDown = _dragStartPending;
                _dragStartPending = false;
                _state = HookState.Idle;
                _activeBtn = MouseBtn.None;

                if (stillPendingDown)
                {
                    NativeMethods.PostThreadMessage(_hookThreadId, WM_APP_CLICK, IntPtr.Zero, IntPtr.Zero);
                    return true;
                }

                return false;
            }

            return false;
        }

        private static void PreemptActiveButton(MouseBtn incomingBtn)
        {
            // If another button had its DOWN suppressed and we preempt it, suppress its eventual UP too
            if (_activeBtn != MouseBtn.None &&
                _activeBtn != incomingBtn &&
                (_state == HookState.PendingHold || _state == HookState.Scrolling))
            {
                if (_activeBtn == MouseBtn.Left)
                    _suppressNextLeftUp = true;
                else if (_activeBtn == MouseBtn.Right)
                    _suppressNextRightUp = true;
            }

            ResetHookStateOnThread();
        }

        private static bool CheckTripleClick(NativeMethods.POINT pt)
        {
            if (_click1Tick == 0)
                return false;

            long now = Environment.TickCount64;
            if ((now - _click1Tick) > TripleClickTimeframeMs)
                return false;

            return Math.Abs(pt.x - _click1X) <= TripleClickMaxRadiusPx &&
                   Math.Abs(pt.y - _click1Y) <= TripleClickMaxRadiusPx;
        }

        private static void RecordClickForTripleClick(NativeMethods.POINT pt)
        {
            long now = Environment.TickCount64;

            // If previous click was too old or too far away, start a fresh click anchor
            if (_click2Tick != 0 &&
                ((now - _click2Tick) > TripleClickTimeframeMs ||
                 Math.Abs(pt.x - _click2X) > TripleClickMaxRadiusPx ||
                 Math.Abs(pt.y - _click2Y) > TripleClickMaxRadiusPx))
            {
                _click1Tick = 0;
                _click2Tick = now;
                _click2X = pt.x;
                _click2Y = pt.y;
                return;
            }

            _click1Tick = _click2Tick;
            _click1X = _click2X;
            _click1Y = _click2Y;
            _click2Tick = now;
            _click2X = pt.x;
            _click2Y = pt.y;
        }

        private static void ResetTripleClick()
        {
            _click1Tick = 0;
            _click2Tick = 0;
        }

        private static void ToggleScrollModeFromHook()
        {
            ResetTripleClick();
            ResetHookStateOnThread();

            bool nextActive = !_isScrollModeActive;
            _isScrollModeActive = nextActive;

            // Update cursor off the hook callback path (0.02ms later on the hook thread loop)
            NativeMethods.PostThreadMessage(
                _hookThreadId,
                WM_APP_APPLY_CURSOR,
                nextActive ? (IntPtr)1 : IntPtr.Zero,
                IntPtr.Zero);

            System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                nextActive ? NotifyScrollModeOnAction : NotifyScrollModeOffAction);
        }

        private static void HandleTimer(IntPtr timerId)
        {
            if (timerId == _holdTimerId && _holdTimerId != IntPtr.Zero)
            {
                KillHoldTimer();
                if (_state == HookState.PendingHold && _isScrollModeActive)
                {
                    ResetTripleClick();
                    _state = HookState.Scrolling;
                    FireScroll(_activeBtn == MouseBtn.Left ? WheelDelta : -WheelDelta);
                    StartScrollTimer();
                }
                return;
            }

            if (timerId == _scrollTimerId && _scrollTimerId != IntPtr.Zero)
            {
                if (_state == HookState.Scrolling && _isScrollModeActive)
                {
                    FireScroll(_activeBtn == MouseBtn.Left ? WheelDelta : -WheelDelta);
                }
                else
                {
                    KillScrollTimer();
                }
                return;
            }

            if (timerId == _clickUpTimerId && _clickUpTimerId != IntPtr.Zero)
            {
                FlushPendingClickUp();
            }
        }

        private static void HandleReplayClick(MouseBtn btn)
        {
            // Ensure any previous quick-click UP completes strictly before starting the next click
            FlushPendingClickUp();

            _btnDownBuf[0].U.mi.dwFlags = btn == MouseBtn.Left
                ? NativeMethods.MOUSEEVENTF_LEFTDOWN
                : NativeMethods.MOUSEEVENTF_RIGHTDOWN;
            NativeMethods.SendInput(1, _btnDownBuf, _inputSize);

            _pendingClickUpBtn = btn;
            _clickUpTimerId = NativeMethods.SetTimer(IntPtr.Zero, _clickUpTimerId, ClickReleaseGapMs, IntPtr.Zero);
        }

        private static void FlushPendingClickUp()
        {
            if (_clickUpTimerId != IntPtr.Zero)
            {
                NativeMethods.KillTimer(IntPtr.Zero, _clickUpTimerId);
                _clickUpTimerId = IntPtr.Zero;
            }

            if (_pendingClickUpBtn != MouseBtn.None)
            {
                MouseBtn btn = _pendingClickUpBtn;
                _pendingClickUpBtn = MouseBtn.None;
                _btnUpBuf[0].U.mi.dwFlags = btn == MouseBtn.Left
                    ? NativeMethods.MOUSEEVENTF_LEFTUP
                    : NativeMethods.MOUSEEVENTF_RIGHTUP;
                NativeMethods.SendInput(1, _btnUpBuf, _inputSize);
            }
        }

        private static void HandleReplayDragStart(MouseBtn btn)
        {
            if (!_dragStartPending || _state != HookState.PassThroughDrag || _activeBtn != btn)
                return;

            _dragStartPending = false;
            FlushPendingClickUp();

            // Inject DOWN at the exact pixel where the user originally pressed, then restore cursor
            bool hasCur = NativeMethods.GetCursorPos(out var curPt);
            NativeMethods.SetCursorPos(_pressPt.x, _pressPt.y);

            _btnDownBuf[0].U.mi.dwFlags = btn == MouseBtn.Left
                ? NativeMethods.MOUSEEVENTF_LEFTDOWN
                : NativeMethods.MOUSEEVENTF_RIGHTDOWN;
            NativeMethods.SendInput(1, _btnDownBuf, _inputSize);

            if (hasCur)
            {
                NativeMethods.SetCursorPos(curPt.x, curPt.y);
            }
        }

        private static void FireScroll(int delta)
        {
            _wheelBuf[0].U.mi.mouseData = unchecked((uint)delta);
            NativeMethods.SendInput(1, _wheelBuf, _inputSize);
        }

        private static void StartHoldTimer()
        {
            uint ms = (uint)Math.Clamp(_holdDelayMs, 50, 2000);
            _holdTimerId = NativeMethods.SetTimer(IntPtr.Zero, _holdTimerId, ms, IntPtr.Zero);
        }

        private static void KillHoldTimer()
        {
            if (_holdTimerId != IntPtr.Zero)
            {
                NativeMethods.KillTimer(IntPtr.Zero, _holdTimerId);
                _holdTimerId = IntPtr.Zero;
            }
        }

        private static void StartScrollTimer()
        {
            uint ms = (uint)Math.Clamp(_scrollIntervalMs, 15, 1000);
            _scrollTimerId = NativeMethods.SetTimer(IntPtr.Zero, _scrollTimerId, ms, IntPtr.Zero);
        }

        private static void KillScrollTimer()
        {
            if (_scrollTimerId != IntPtr.Zero)
            {
                NativeMethods.KillTimer(IntPtr.Zero, _scrollTimerId);
                _scrollTimerId = IntPtr.Zero;
            }
        }

        private static void ResetHookStateOnThread()
        {
            KillHoldTimer();
            KillScrollTimer();
            _state = HookState.Idle;
            _activeBtn = MouseBtn.None;
            _dragStartPending = false;
        }
    }
}
