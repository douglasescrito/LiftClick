# LiftClick

**Glide, lift, click.** Instant `0 ms` release-to-click, 1-finger hold gestures, and smooth pointer speed for Windows 11 Precision Touchpads.

[![Windows 11](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D4?style=flat-square&logo=windows)](https://apps.microsoft.com/detail/9NCNN6SRMRC0)
[![Build & Verify](https://github.com/douglasescrito/LiftClick/actions/workflows/release.yml/badge.svg)](https://github.com/douglasescrito/LiftClick/actions/workflows/release.yml)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-34D399?style=flat-square)](LICENSE)
[![Latest Release](https://img.shields.io/github/v/release/douglasescrito/LiftClick?style=flat-square&color=38BDF8)](https://github.com/douglasescrito/LiftClick/releases/latest)

<p align="center">
  <img src="Assets/screenshot.png" alt="LiftClick UI" width="420" />
</p>

## Why LiftClick?

Most laptop touchpads make you glide to a target, stop, and then tap separately or press down physically. **LiftClick** adapts the classic *lift-off* interaction straight to Windows Precision Touchpads with minimal overhead:

- **Instant Release-to-Click (`0 ms`)** — Touch with one finger, glide to your target, and lift to left-click immediately (stationary quick taps work too).
- **1-Finger Hold Gestures (optional)** — Pause briefly without leaving a single finger:
  - **Pause `320–950 ms` and lift** (`120 ms` on window resize borders) → **Double-click** at the exact anchor.
  - **Pause `320–950 ms` and pull** → **Drag or select text** with no prior click; lifting while stopped drops immediately, lifting while moving fast holds a `380 ms` clutch window so you can keep dragging across screens, and `Esc` cancels.
  - **Rest `> 950 ms` and lift** → **Safe cancel** (no accidental click); moving away returns cleanly to normal gliding.
  - **Aim Lock** — Rapid double-taps within `380 ms` and `20 px` snap the second click to the exact first-click coordinates.
- **Zero Blocking Hooks** — Built 100% on Windows **Raw Input HID** (no `WH_MOUSE_LL` or `WH_KEYBOARD_LL` hooks), so it can never lag or freeze the Windows cursor.
- **Pre-Lift Anchor Compensation** — When your finger glides `>= 3 px`, LiftClick clicks at the stable position just before lift-off to counter micro finger-roll drift.
- **Smart Gesture & Palm Guards** — Automatically ignores multi-finger gestures (scroll, pinch, swipe) with a `100 ms` post-gesture cooldown, respects physical clicks, and filters unconfident palm touches (`> 60 ms`, `< 6 px`) on touchpads that expose HID Confidence.
- **Smooth Pointer Speed Boost** — Adjustable `1.0×` to `3.0×` multiplier with quick presets (`1.0×`, `1.5×`, `2.0×`, `2.5×`).

## Quick Start (Download)

- **Microsoft Store** *(recommended — Microsoft-signed, no SmartScreen warning)*: [LiftClick on Microsoft Store](https://apps.microsoft.com/detail/9NCNN6SRMRC0)
- **Standalone ZIP (GitHub Releases)**:
  1. Download **`LiftClick-win-x64.zip`** from the [latest Release](https://github.com/douglasescrito/LiftClick/releases/latest) (and optionally verify it against `SHA256SUMS.txt`).
  2. Extract and run **`LiftClick.exe`** — no installation or .NET runtime required.
     > **Note about Windows SmartScreen:** The standalone GitHub binary is unsigned, so Windows may show *"Windows protected your PC"* on first launch. Click **More info → Run anyway** (or install from the Microsoft Store once published).
- *(Recommended)* Open **Windows Settings → Bluetooth & devices → Touchpad → Taps** and turn off **"Tap with a single finger to single-click"** to avoid duplicate clicks.
- Use **`Ctrl + Alt + P`** anywhere to pause or resume instantly. Closing the window keeps LiftClick running quietly in the system tray.

## Requirements

- **Windows 10 or Windows 11 (64-bit)**
- A **Windows Precision Touchpad** (supports both **Parallel** and **Hybrid multi-packet** HID touchpads — Synaptics, ELAN, PixArt, Surface, Dell, Lenovo, HP)

## Build from Source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows:

```powershell
git clone https://github.com/douglasescrito/LiftClick.git
cd LiftClick

dotnet publish LiftClick.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -o dist
```

The standalone executable will be generated at `dist\LiftClick.exe`.

## Privacy & Security

- **100% offline** — no network calls, no accounts, no telemetry, no analytics. Read the full [Privacy Policy](PRIVACY.md).
- **Minimal local storage** — only saves your preferences (`ReleaseToClickEnabled`, `HoldGesturesEnabled`, and `PointerSpeed`) in `%LOCALAPPDATA%\LiftClick\settings.json`.
- **Transparent cloud builds** — official releases are compiled directly from this repository via [GitHub Actions](.github/workflows/release.yml) and published with `SHA-256` checksums.

## License

Released under the [MIT License](LICENSE).
