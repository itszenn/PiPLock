# PiP Lock (Windows)

English | [한국어](README.ko.md)

A small, standalone tray app that finds the separate Picture-in-Picture (PiP) window of Google Chrome or Microsoft Edge and **locks it in place**: it keeps the window at the same position and size, and makes it **click-through** where possible, so you can watch a video while working with the windows behind it or play games without hassle.

It does not install a browser extension and does not inject code into the browser process. It only changes public Win32 properties of the PiP window.

## Usage

- `Ctrl` + `Alt` + `L`: lock or unlock the detected PiP window. If a window is already locked, this unlocks it.
- Double-click the tray icon: same as above.
- Tray menu → **Choose detected PiP**: pick the exact window when more than one PiP window is open.
- Tray menu → **PiP opacity**: choose 10–100% in 10% steps. It applies to a locked window right away, or to the next lock otherwise. The choice is remembered across restarts. The original look is restored on unlock.
- Tray menu → **Start with Windows**: start PiP Lock automatically when you sign in. Click again to turn it off. No admin rights are needed. If you move the `.exe`, turn this option on again from the new location. Starting the app does not lock a PiP window by itself.
- Tray menu → **Exit (restore window)**: restores the window's original extended styles and exits.

The app shows no window, only a tray icon. If the hotkey conflicts with another app, everything is also available from the tray menu.

## Download

Get `PiPLock.exe` from the [Releases](../../releases) page and run it. It is a self-contained build, so no .NET install is required.

Windows SmartScreen may warn about an unsigned app from an unknown publisher. Choose **More info → Run anyway** if you trust the download, or build it yourself from source (below).

## How it works

1. It enumerates top-level windows and treats a window as a PiP candidate when its process is `chrome` or `msedge` and its title is `Picture-in-Picture`, `Picture in Picture` or `PiP`.
2. When locking, it saves the window's rectangle and re-applies it with `SetWindowPos` every 125 ms.
3. It applies `WS_EX_LAYERED` together with `WS_EX_TRANSPARENT` so mouse input passes through to the windows behind, and disables input to the window itself. On unlock or exit it restores the styles and enabled state it changed.

## Limitations

- This is a helper that changes public Win32 window properties, **not** a way of controlling the browser's internal implementation. Detection may stop working if Chrome/Edge updates, the Windows version, the PiP type (video PiP vs. Document PiP) or the display language changes the window title or structure.
- Click-through relies on the documented behavior of [layered windows](https://learn.microsoft.com/windows/win32/winmsg/window-features). Depending on how Chromium renders, video display issues are possible.
- Opacity is only changed on windows whose original state can be safely restored. If the existing layered attributes cannot be read, the window is left alone.
- "Lock" does not block moving or resizing at the OS level; it quickly snaps the window back to the saved position. You may briefly see it move while dragging.
- If the app is killed, the restore routine does not run. Closing and reopening the PiP window gives you a fresh window; alternatively, run the app again and lock/unlock the same window, or restart the browser.
- Browser windows running as administrator may not be controllable from a non-elevated app. In that case, run PiP Lock with the same privileges.
- The global hotkey uses Win32 [`RegisterHotKey`](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey), so it cannot be registered if another app already owns that key combination.

## Build from source

Requires Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or later.

```powershell
dotnet publish .\PiPLock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\publish
```

Then run `publish\PiPLock.exe`, open a PiP window in Chrome or Edge, and press `Ctrl+Alt+L`.

## Manual test checklist

1. Open a video PiP window in both Chrome and Edge.
2. Check that the app detects it under **Choose detected PiP** in the tray menu.
3. Lock it, then try to drag and resize the window; it should snap back.
4. Click on the PiP window; the click should go through to the window behind it.
5. Unlock with `Ctrl+Alt+L` and via **Exit**; normal interaction should return.

## Disclaimer

PiP Lock is an independent project and is not affiliated with, endorsed by, or sponsored by Google or Microsoft. Chrome is a trademark of Google LLC; Microsoft Edge and Windows are trademarks of Microsoft Corporation. They are mentioned only to describe compatibility.

## License

[MIT](LICENSE)
