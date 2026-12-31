# WinStasis Privacy Policy

**Effective Date:** December 31, 2026
**Applies To:** WinStasis (`winst.exe`, WinGet package `amirf147.WinStasis`)

WinStasis is a local, on-demand Windows command-line utility for saving and restoring window positions, states, and Virtual Desktop assignments. It runs only when explicitly invoked by the user and does not transmit data off the device.

## 1. Data Accessed and Recorded Locally

When you run `winst save <profile>`, WinStasis queries the local Windows desktop session through Win32, Desktop Window Manager (DWM), Virtual Desktop COM, and UI Automation APIs, then writes a JSON session profile containing:

| Field | Scope | Purpose |
| :--- | :--- | :--- |
| `ProfileName`, `CreatedAt`, `SchemaVersion` | Profile metadata | Identifies the saved profile, capture timestamp, and schema version (`3`). |
| `Displays` (`MonitorArea`, `WorkArea`, `DpiX`, `DpiY`, `IsPrimary`) | Active display geometry | Detects multi-monitor dock/undock topology changes during restore clamping. |
| `TargetId`, `Hwnd`, `InstanceToken` | Window identifiers | CLI targeting (`--target X`) and intra-session window handle verification (`SetPropW`/`GetPropW`). `InstanceToken` is a random 64-bit integer that expires when the window closes or Windows restarts. |
| `ProcessName` | Executable stem only (e.g., `WindowsTerminal`) | Groups windows by application without recording full filesystem paths. |
| `ClassName` | Win32 window class (e.g., `MozillaWindowClass`) | Distinguishes top-level application frames from secondary windows during restore tie-breaking. |
| `WindowTitle` | Top-level window caption | Matches windows across application restarts and displays human-readable entries in `winst list <profile>`. Window titles can reflect document filenames, project names, or page titles visible at capture time. |
| `Tabs` | Up to 64 shallow UI Automation `TabItem` names | Auxiliary disambiguation signal when multiple windows of the same application are open. Under default settings (`v1.4.0+`), captured **only** for multi-instance process cohorts; omitted for single-instance applications. |
| `X`, `Y`, `Width`, `Height`, `ShowCmd` | Window bounds and state (`1` Normal, `2` Minimized, `3` Maximized) | Restores exact window geometry. |
| `DesktopId`, `IsPinned` | Windows Virtual Desktop GUID and pin state | Restores windows to their assigned Virtual Desktops. |

### Data WinStasis Does Not Collect
WinStasis does **not** read or store:
* Full executable filesystem paths (`MainModule.FileName`) or user account names
* Process command-line arguments
* Window visual contents, screenshots, clipboard contents, or keystrokes
* Deep browser DOM content, URLs outside window/tab captions, or browser session files (`recovery.jsonlz4`)
* Background activity (WinStasis installs no service, scheduled task, or event hook)

## 2. User Controls and Privacy Defaults

* **Private browser windows excluded by default:** `winst save` skips private/incognito browser windows (such as Edge `InPrivate`, Chrome `Incognito`, and Firefox/Waterfox `Private Browsing`) unless you explicitly pass `--include-private`.
* **Scoped UI Automation tab capture:** By default, `winst save` captures `Tabs` only for processes with more than one open window. Pass `--no-tabs` to disable UIA tab capture completely, or `--all-tabs` to capture tabs for all windows.
* **Redacted console output for sharing:** `--verbose` (`-v`) output prints window titles, tab names, and local paths to console `stdout`. Pass `--redact` on `save`, `list`, or `restore` to replace title segments and tab names with per-invocation salted HMAC-SHA256 tokens (`seg#<hex>`, `tab#<hex>`) and replace local user directory prefixes with `%LOCALAPPDATA%` before sharing logs.

## 3. Storage Location, Security, and Retention

* **Storage path:** Saved profiles are stored locally as unencrypted, human-readable JSON files in `%LOCALAPPDATA%\WinStasis\sessions\<profile>.json`.
* **Access control:** Files reside inside your Windows local user profile directory and inherit standard per-user Windows NTFS permissions. Profiles are not stored in `%APPDATA%` (Roaming) and are not synced by WinStasis.
* **Retention:** Profiles remain on disk indefinitely until you overwrite them (`winst save <profile>`) or delete them. WinStasis performs no automatic expiration or background pruning.
* **Diagnostic logs:** WinStasis does not write log files to disk. All `--verbose` output is emitted solely to console `stdout`.

## 4. How to Inspect and Delete Your Data

You can inspect or remove stored profiles at any time:

```powershell
# List all saved profiles and their storage location
winst list

# Inspect all stored fields (including tabs) inside a profile
winst list <profile> --verbose

# Delete a single saved profile
winst delete <profile>

# Delete all saved profiles
winst delete --all
```

You can also delete individual files manually in `%LOCALAPPDATA%\WinStasis\sessions\` or remove the entire `%LOCALAPPDATA%\WinStasis\` directory.

**Uninstall note:** Running `winget uninstall amirf147.WinStasis` removes the portable `winst.exe` executable only. It does not automatically delete saved JSON profiles in `%LOCALAPPDATA%\WinStasis\sessions\`; run `winst delete --all` before uninstalling or remove `%LOCALAPPDATA%\WinStasis\` manually if you want all saved session files removed.

## 5. Network Traffic, Telemetry, and Third Parties

* **No data leaves your device:** WinStasis makes zero network connections, performs no automatic update checks, transmits no telemetry or crash reports, and shares no data with the author or any third party.
* **Dependencies:** WinStasis bundles the open-source `Slions.VirtualDesktop` library strictly for local Windows COM Virtual Desktop interop. No external processors or cloud services are used.

## 6. Note on Pre-1.4 Releases

Earlier releases (`v1.2.1` and `v1.3.0`) stored profiles locally in the same `%LOCALAPPDATA%\WinStasis\sessions\` directory with zero network transmission, captured UIA `Tabs` for all open windows (including single-instance applications and private browser windows), and required manual deletion of JSON files in `%LOCALAPPDATA%\WinStasis\sessions\`.

## 7. Policy Updates and Contact

Changes to how WinStasis records or handles local data are documented in this file alongside each release. Questions or privacy reports can be submitted at [github.com/amirf147/winstasis/issues](https://github.com/amirf147/winstasis/issues).
