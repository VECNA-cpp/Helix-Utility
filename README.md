<div align="center">
  <img src="Assets/Icons/helix_icon.png" alt="Helix Utility Logo" width="160" />

  # Helix Utility

  **A lightweight, open-source Windows utility for keyboard key remapping and mouse hold-to-scroll control.**

  [![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?style=flat-square)](#)
  [![Framework](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square)](#)
  [![UI](https://img.shields.io/badge/UI-WPF%20%2B%20WPF--UI-D7193C?style=flat-square)](#)

</div>

---

## Overview

**Helix Utility** is a fast, minimal Windows desktop tool built in C# and WPF (.NET 8) that replaces bloated peripheral suites with focused low-level input tools and near-zero background resource usage.

## Features

- **Keyboard Manager**
  - Remap keys globally using a low-level Win32 keyboard hook (`WH_KEYBOARD_LL`).
  - Switch between an interactive **Visual Keyboard** view and a **Simple List** view.
  - Create, switch, import, and export multiple remap **Layouts** as JSON profiles.
- **Mouse Scroll Mode**
  - Hold left or right click to scroll vertically smoothly without needing a scroll wheel.
  - Native drag-through support so normal clicks and drags stay responsive.
  - Optional red cursor indicator that automatically restores your exact Windows cursor scheme on toggle, exit, or crash recovery.
  - Quick in-place triple-click toggle.
- **Near-Zero Background CPU**
  - Automatic UI sleep pauses animations and visual loops whenever Helix loses focus, is covered by another window, is minimized, or sits in the system tray.
- **System Tray Integration**
  - Runs quietly in the Windows tray with instant show/hide and status feedback.

## Download

Grab the latest build from the **[Releases](https://github.com/VECNA-cpp/Helix-Utility/releases/latest)** page:

### Option 1: Windows Installer (`Helix_Installer.exe`) — *Recommended*
- Standard per-user installation (no administrator prompt required).
- Creates Desktop and Start Menu shortcuts and registers clean uninstall in Windows Apps.
- Self-contained—no separate .NET runtime download needed.

### Option 2: Portable Version (`Helix_Portable.zip`)
- Extract and run `helix.exe` from any folder or USB drive.
- Fully self-contained single executable with the .NET 8 runtime bundled inside.

## Build from Source

### Prerequisites
- Windows 10 / 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build & Run
```powershell
git clone https://github.com/VECNA-cpp/Helix-Utility.git
cd Helix-Utility
dotnet run -c Release
```

### Publish Self-Contained Single-File Build
```powershell
dotnet publish HelixUtility.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false
```

## Tech Stack

- **C# / .NET 8** (`net8.0-windows`)
- **WPF** + **[WPF-UI](https://github.com/lepoco/wpfui)**
- **[H.NotifyIcon.Wpf](https://github.com/HavenDV/H.NotifyIcon)** for system tray integration
- **Win32 API** (`SetWindowsHookEx`, `SendInput`, `SystemParametersInfo`)

---

<div align="center">
  <sub>Built by <a href="https://github.com/VECNA-cpp">VECNA-cpp</a></sub>
</div>
