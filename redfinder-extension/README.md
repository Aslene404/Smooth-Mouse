# RedFinder Chrome Extension + Windows Native Helper

This package ports the supplied PowerShell script to a Chrome Manifest V3 extension plus a Windows native-messaging helper. The helper scans the full virtual desktop, finds the largest connected region of the target color, moves the real Windows cursor along a randomized cubic Bezier path with a variable speed profile, and clicks using the selected button.

## Requirements

- Windows 10/11 x64
- Google Chrome
- .NET 8 SDK (only needed once to build the native helper)

## Install

1. Extract this folder somewhere permanent (do not move it after installation).
2. Double-click `Setup.bat`. It builds the native helper as a self-contained Windows executable and registers the Chrome Native Messaging host for your Windows user.
3. Open `chrome://extensions` in Chrome and enable **Developer mode**.
4. Click **Load unpacked** and select the `extension` folder inside this package.
5. Pin RedFinder to the toolbar, open it, configure the options, and click **Start scanning**.

The extension has a fixed ID so the native host registration is stable. Keep the extracted folder in place because Chrome's native host registry points to the helper executable inside it.

## Behavior preserved from the supplied script

- Full virtual desktop capture (including multiple monitors)
- Target color match: default `#EFF3F6` (RGB 239, 243, 246) within ±1 per channel, both configurable
- Grid-based connected-component grouping and largest-region centroid
- 15-second search timeout by default (0 means unlimited)
- Randomized cubic Bezier cursor movement
- Random speed bursts and slowdowns integrated into a progress curve
- Randomized click press and reaction delays
- The original two consecutive `Click-Human` actions are preserved. If the optional double-click setting is enabled, each action performs two clicks, matching the original script's behavior.

## Notes

- Chrome's popup must be opened to start or stop a scan. Once started, the native messaging connection is maintained by the extension's service worker while the task runs.
- The helper does not install a background Windows service or run at startup.
- The helper controls the real mouse. Avoid using the computer while a scan is in progress. Stop the scan from the extension popup if needed.
- This first package is source/build-ready. The included installer builds the `.exe` locally because a Windows-targeted executable cannot be compiled in this Linux packaging environment.

## Uninstall

Remove the extension from `chrome://extensions`, then run `Uninstall-RedFinder.ps1` from this folder. You can then delete the extracted folder.
