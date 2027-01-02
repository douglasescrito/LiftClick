# Privacy Policy — LiftClick

**Last updated** January 2, 2027

**LiftClick** is designed to run completely offline on your Windows PC.

## Data Collection
- **No personal data collected:** LiftClick does not collect, store, transmit, or sell any personal information.
- **No telemetry or analytics:** LiftClick contains no tracking SDKs, crash reporters, advertisements, or network requests.
- **No third-party sharing:** Nothing ever leaves your device.

## Touchpad & Pointer Processing
- All Precision Touchpad input is processed **strictly in memory** via Windows Raw Input HID solely to perform your configured release-to-click, hold gesture, and pointer speed actions.
- LiftClick does not record, log, or persist cursor paths, clicks, or keystrokes.
- When adaptive precision is in use, LiftClick uses Windows UI Automation to check the type, size, position and availability of nearby controls. It requests no text or field values. The results are used briefly in memory to adjust speed. If a control cannot be identified, the adjustment uses movement speed alone.
- LiftClick checks a local Windows session signal to avoid applying extra pointer speed twice when MyTools is also running. The signal carries no settings, cursor coordinates or personal data.

## Local Settings
- LiftClick stores only your app preferences (`ReleaseToClickEnabled`, `HoldGesturesEnabled`, `HoldArmMs`, `HoldCancelMs`, `DragGraceMs`, `PointerSpeed` and `AdaptivePrecision`) locally in `%LOCALAPPDATA%\LiftClick\settings.json`.
- You can remove them at any time by deleting that file or uninstalling LiftClick.

## Contact
If you have any questions about this Privacy Policy, please open an issue at:
https://github.com/douglasescrito/LiftClick/issues
