<div align="center">
  <img src="Assets/Icons/helix_icon.png" alt="Helix Utility Logo" width="140" />

  # Helix Utility

  **A fast, lightweight, open-source Windows utility for keyboard key remapping and mouse hold-to-scroll control.**

  [![Latest Release](https://img.shields.io/github/v/release/VECNA-cpp/Helix-Utility?style=flat-square&color=F0384F&label=Release)](https://github.com/VECNA-cpp/Helix-Utility/releases/latest)
  [![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-2B2B32?style=flat-square)](#download--installation)
  [![Framework](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square)](#build-from-source)
  [![UI](https://img.shields.io/badge/UI-WPF%20%2B%20WPF--UI-2B2B32?style=flat-square)](#tech-stack)

  [Feature Tour](#feature-tour) · [Performance & Engineering](#performance--engineering) · [Download & Installation](#download--installation) · [Build from Source](#build-from-source)

  <br />

  <img src="docs/screenshots/01-dashboard.png" alt="Helix Utility Dashboard" width="100%" />
</div>

---

## Why Helix Utility?

Most peripheral suites and system utilities ship hundreds of megabytes of background services, telemetry, and constant CPU polling. **Helix Utility** is built from the ground up to stay lean and responsive:

- **Low-level Win32 input hooks** (`WH_KEYBOARD_LL` & `WH_MOUSE_LL`) for instant, system-wide remapping across apps and games.
- **Near-zero background CPU** — an automatic UI sleep controller pauses all canvas animations whenever Helix loses focus, is covered by another window, is minimized, or sits in the system tray.
- **No administrator prompt required** — runs and installs cleanly as a standard user.
- **Self-contained releases** — choose either a standard Windows installer or a standalone single-file portable executable with the .NET 8 runtime bundled inside.

---

## Feature Tour

### 1. Dashboard & Live Telemetry
The unified **Dashboard** (shown above) gives you an instant overview of your active layout, configured remap count, scroll timing, and live module toggles—paired with a hardware-accelerated dual-strand **Helix Wave** visualizer representing the keyboard and mouse hook engines.

---

### 2. Keyboard Manager
Switch keymap layouts on the fly, toggle system-wide remapping with one click, and review every active mapping at a glance. All changes take effect immediately—no restart required.

<div align="center">
  <img src="docs/screenshots/02-keyboard-manager.png" alt="Keyboard Manager Page" width="100%" />
</div>

- **System-wide remapping** across regular keys, modifiers, function keys, numpad, navigation, and media keys.
- **Instant layout switching** directly from the main hub dropdown.
- **Tray icon status awareness** — automatically reflects whether Keyboard Manager is active.

---

### 3. Remap Studio — Interactive Visual Keyboard
Click **Remap a key** or **Edit** on any layout to open **Remap Studio**. Click a source key, then click its target—or hit **Listen** to press physical keys directly on your keyboard.

<div align="center">
  <img src="docs/screenshots/03-remap-studio-visual.png" alt="Remap Studio Visual Keyboard View" width="100%" />
</div>

- **Signal trace arcs:** Hover any mapped chip or key to trace the exact `Source → Target` curve directly across the board.
- **Standard TKL & All Keys views:** Switch between a compact TKL layout and an expanded view covering Numpad, F13–F24, and Media/System keys.
- **Quick search (`Pick key`) & physical capture (`Listen`):** Find or record any key without hunting.

---

### 4. Remap Studio — Simple List View
Prefer a straightforward table over a visual keyboard? Switch to **Simple** mode anytime in the top-right toggle to add, edit, or delete mappings row by row.

<div align="center">
  <img src="docs/screenshots/04-remap-studio-simple.png" alt="Remap Studio Simple List View" width="100%" />
</div>

- Click any key slot to open the compact searchable keyboard picker or press the physical key directly.
- Automatic duplicate-source validation keeps every layout conflict-free.

---

### 5. Layout Manager & JSON Profiles
Maintain separate keymap profiles for gaming (such as ESDF → WASD), coding/Vim bindings, and everyday productivity—and share or back them up as portable `.json` files.

<div align="center">
  <img src="docs/screenshots/05-layout-manager.png" alt="Manage Layouts Dialog" width="100%" />
</div>

- **One-click profile switching** (`Use` / `In use`) with live remap preview badges on every card.
- **Full profile tools:** Inline **Rename**, **Duplicate**, **Edit remaps**, **Clear**, **Delete**, and **JSON Import / Export**.

---

### 6. Mouse Scroll Mode
Scroll smoothly through long documents, web pages, or code without touching a scroll wheel—ideal for laptops, broken scroll wheels, or relaxed one-handed browsing.

<div align="center">
  <img src="docs/screenshots/06-mouse-scroll.png" alt="Mouse Scroll Mode Page" width="100%" />
</div>

- **Triple-click toggle:** Three quick in-place left clicks (within `500 ms`) toggle Scroll Mode on or off from anywhere.
- **Hold to scroll:** Hold **Left Mouse Button** to scroll up, or **Right Mouse Button** to scroll down.
- **Native drag-through protection:** Quick clicks, double-clicks, right-click context menus, text selection, and window dragging continue working naturally thanks to built-in movement deadzones (`12 px` left / `22 px` right) and clean click replay.
- **Tunable feel:** Customize both **Hold Delay** (`ms`) and **Scroll Speed / Tick Interval** (`ms`) in real time.
- **Crash-safe red cursor indicator:** Your Windows cursor turns crimson while Scroll Mode is active and always restores your exact Windows Registry cursor scheme on toggle, exit, OS shutdown, or recovery from an unexpected force-kill.

---

## Performance & Engineering

| Component | Implementation |
| :--- | :--- |
| **Background UI Sleep** | `UiSleepController` automatically suspends WPF animations and `HelixArt` timers whenever the window is unfocused, covered, minimized, or hidden to tray (`~0%` idle CPU). |
| **Tray Memory Trim** | Minimizing to tray triggers a non-blocking Gen2 collection and OS working-set trim (`~15–25 MB` RAM in tray). |
| **Mouse Hook Thread** | Runs on a dedicated `AboveNormal` Win32 message-loop thread (`GetMessage` + native `SetTimer`) so scrolling stays stutter-free without blocking the UI thread. |
| **Keyboard Remapping** | Zero-allocation Win32 `SendInput` pipeline with hardware-clean event injection. |
| **Cursor Safety** | Restores the authentic system cursor scheme via `SystemParametersInfo(SPI_SETCURSORS)` with an automatic crash-recovery sentinel. |

---

## Download & Installation

Download the latest release from the **[Releases](https://github.com/VECNA-cpp/Helix-Utility/releases/latest)** page:

| Edition | File | Best For | Details |
| :--- | :--- | :--- | :--- |
| **Windows Installer** *(Recommended)* | `Helix_Installer.exe` | Daily use | Per-user install (no admin prompt), Desktop & Start Menu shortcuts, clean uninstall via Windows Apps, self-contained (.NET 8 bundled). |
| **Portable ZIP** | `Helix_Portable.zip` | USB / zero-install | Extract and run standalone `helix.exe` from any folder—no installation or external .NET runtime needed. |

> **System Requirements:** Windows 10 or Windows 11 (`x64`). No separate .NET Desktop Runtime installation is required for either release build.

---

## Build from Source

### Prerequisites
- Windows 10 / 11 (`x64`)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Clone & Run
```powershell
git clone https://github.com/VECNA-cpp/Helix-Utility.git
cd Helix-Utility
dotnet run -c Release
```

### Publish Standalone Single-File Release
```powershell
dotnet publish HelixUtility.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=none `
  -p:DebugSymbols=false
```

---

## Tech Stack

- **C# / .NET 8** (`net8.0-windows`)
- **WPF** + **[WPF-UI 4.3](https://github.com/lepoco/wpfui)** (Windows 11 Fluent / Mica dark interface)
- **[H.NotifyIcon.Wpf](https://github.com/HavenDV/H.NotifyIcon)** (System tray integration)
- **Win32 API** (`SetWindowsHookEx`, `SendInput`, `SystemParametersInfo`)

---

<div align="center">
  <sub>Built by <a href="https://github.com/VECNA-cpp">VECNA-cpp</a></sub>
</div>

