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

- **Instant Release-to-Click (`0 ms`)** — Touch with one finger, glide to your target, and lift. LiftClick sends a left click at the current pointer position as soon as the lift arrives. Quick taps also work. Each tap uses its own position, including when you tap twice in a row.
- **1-Finger Hold Gestures (optional)** — Pause briefly without leaving a single finger:
  - **Pause `320–950 ms` and lift** (configurable, `120 ms` on window resize borders) → **Double-click** at the release point. The first click is immediate. A second follows 20 ms later if the target remains in place.
  - **Pause `320–950 ms` and pull** (configurable) → **Drag or select text** with no prior click; lifting while stopped drops immediately, lifting while moving fast holds a `380 ms` clutch window (configurable, or `0 ms` to drop immediately) so you can keep dragging across screens, and `Esc` cancels.
  - **Rest `> 950 ms` and lift** (configurable) → **Safe cancel** (no accidental click); moving away returns cleanly to normal gliding.
  - **Configurable Hold timing (v1.4.0)** — Pick **Fast**, **Default**, or **Relaxed**, or fine-tune **Hold delay**, **Cancel after**, and **Drag clutch** live right inside the **Hold Gestures** card.
- **Pointer stability** — LiftClick 1.2.1 uses the immediate click behavior of MyTools Lightning (Relâmpago). Clicks send only button transitions. The previous position is used only to start a drag, and the first pulling motion is preserved.
- **Raw Input HID** — Touchpad gestures use Windows Raw Input without low-level mouse or keyboard hooks. Movement and releases share one input thread.
- **Gesture and palm guards** — LiftClick ignores multi-finger gestures and trailing lifts for 150 ms, respects physical clicks and ignores unconfirmed touches with less than 10 pixels of travel on touchpads that report contact confidence.
- **Pointer Speed** — Set a speed between `1.0×` and `3.0×`. Eight presets include `2.2×`. **Adaptive precision** keeps fast moves fast and slows small corrections near buttons.

## Trying adaptive precision

In **Pointer Speed**, choose **2.2×** and leave **Adaptive precision** on. Glide across a toolbar, then slow down as you approach a small button. Fast movements keep the selected multiplier. Fine movements ease toward Windows speed and can slow to **0.8×** near a small control when its position is available. Speed up again to move away. The pointer follows your hand throughout.

Turn **Adaptive precision** off for a constant multiplier. **1.0× Default** leaves Windows movement alone. Existing speed and gesture preferences carry over. Pointer Speed works independently of Release to Click. During a drag or multi-finger gesture, adaptive precision leaves movement to Windows.

This feature came from MyTools. When MyTools 1.12.0 or later is already boosting the pointer, LiftClick displays a notice and saves your choice. Turn off the MyTools boost to use LiftClick's speed setting. Enable release-to-click in only one app at a time.

See the [pointer speed and gesture checks](tests/PointerPrecision.md) for the automated results and touchpad test steps.

## How LiftClick evolves

LiftClick began with a single gesture. Glide one finger to the target and lift it to click. **Release-to-click** remains the foundation of the app.

**MyTools** is our lab for trying new ideas in everyday use. The product owner chooses which features to bring to LiftClick and when. We adapt each selected feature for the people who use LiftClick and test it alongside release-to-click, dragging, and cancellation. The two apps have independent releases.

## Quick Start (Download)

- **Microsoft Store** *(recommended — Microsoft-signed, no SmartScreen warning)*: [LiftClick on Microsoft Store](https://apps.microsoft.com/detail/9NCNN6SRMRC0)
- **Standalone ZIP (GitHub Releases)**:
  1. Download **`LiftClick-win-x64.zip`** from the [latest Release](https://github.com/douglasescrito/LiftClick/releases/latest) (and optionally verify it against `SHA256SUMS.txt`).
  2. Extract and run **`LiftClick.exe`** — no installation or .NET runtime required.
     > **Note about Windows SmartScreen:** The standalone GitHub binary is unsigned, so Windows may show *"Windows protected your PC"* on first launch. Click **More info → Run anyway** (or install from the Microsoft Store once published).
- *(Recommended)* Open **Windows Settings → Bluetooth & devices → Touchpad → Taps** and turn off **"Tap with a single finger to single-click"** to avoid duplicate clicks.
- Use **`Ctrl + Alt + P`** anywhere to pause or resume release-to-click.

## Hide or quit

In version 1.3.0, **Minimize (`—`)**, **X**, and **Alt+F4** hide the panel straight to the system tray — LiftClick never stays in the Windows taskbar. On Windows 11, LiftClick pins its tray icon next to the clock automatically (and adds **Pin icon next to clock** in the tray menu) while showing the current version in the header and tray tooltip. Click the tray icon once — or launch LiftClick again — to reopen the panel.

To stop LiftClick entirely, choose **Quit** in the upper-right corner of the panel or right-click its tray icon and choose **Quit LiftClick**. Both paths stop the input monitor, release an active drag, remove the tray icon and close the process. Settings are retained for the next launch.

LiftClick checks that Windows has accepted the icon before hiding the panel. If the notification area is unavailable, the window stays accessible with a message and a **Quit** button. LiftClick retries registration and restores the icon when Explorer restarts.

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
- **Minimal local storage** — only saves your preferences (`ReleaseToClickEnabled`, `HoldGesturesEnabled`, `HoldArmMs`, `HoldCancelMs`, `DragGraceMs`, `PointerSpeed` and `AdaptivePrecision`) in `%LOCALAPPDATA%\LiftClick\settings.json`.
- **Transparent cloud builds** — official releases are compiled directly from this repository via [GitHub Actions](.github/workflows/release.yml) and published with `SHA-256` checksums.

## Support / Donate

LiftClick is 100% free and open source, with no locked features or ads. If you would like to support development voluntarily:

- **PayPal (International):** [Donate via PayPal](https://www.paypal.com/qrcodes/p2pqrc/LVL7S46NRSK28)
- **Pix (Brazil):** `10822582708`

*Donations are purely voluntary. Microsoft is not the fundraiser or sponsor.*

## License

Released under the [MIT License](LICENSE).
