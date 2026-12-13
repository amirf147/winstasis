# WinStasis

[![GitHub Downloads](https://img.shields.io/github/downloads/amirf147/winstasis/total?label=GitHub%20Downloads)](https://github.com/amirf147/winstasis/releases)
[![Latest Release](https://img.shields.io/github/v/release/amirf147/winstasis)](https://github.com/amirf147/winstasis/releases/latest)

**A native C# Window Session Manager for Windows 10 and 11.**

![WinStasis Window Session Management Overview](docs/assets/winstasis-image.jpg)

`winst` saves and restores window positions, sizes, show states, and **Virtual Desktop** assignments across application restarts and reboots.

## Key Capabilities

* **Exact Geometry & DPI Alignment:** Captures normal, snapped, minimized, and maximized bounds using Per-Monitor V2 DPI awareness and DWM frame margin compensation so adjacent snapped windows align flush with zero overlap.
* **Virtual Desktop Tracking:** Saves and restores desktop assignments and pinned states across all Windows Virtual Desktops.
* **Confidence-Gated Matching:** Uses kernel `InstanceToken` properties (`SetPropW`/`GetPropW`) inside a live session and multi-signal bipartite matching (exact title, workspace anchors, UIA tabs, desktop affinity) after restarts. Closed multi-instance workspaces report `[Not Found]` instead of hijacking unrelated open windows.
* **Structural Window Filtering:** Ignores click-through overlays, tool windows, non-activating popups, and app-cloaked frames without hardcoded process blacklists.
* **Safe Dry-Run Planning:** Preview match decisions, target desktops, and clamped coordinates with `--dry-run` before modifying any window.

For architectural internals and design rationale, see [CONTEXT.md](CONTEXT.md) and [docs/adr/](docs/adr/).

## Installation

### Requirements
* **Users:** Windows 10 or 11 (64-bit). Published releases are self-contained and require no separate .NET runtime.
* **Developers:** [.NET 10.0 SDK](https://dotnet.microsoft.com/download).

### Install via WinGet
```powershell
winget install amirf147.WinStasis
```
*(You can also download `winst.exe` directly from [GitHub Releases](https://github.com/amirf147/winstasis/releases/latest).)*

### Build from Source
```powershell
# Publish a standalone single-file executable to ./publish/winst.exe
dotnet publish WinStasis/WinStasis.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./publish

# Run unit tests
dotnet test WinStasis.Tests/WinStasis.Tests.csproj -c Release
```
Add `./publish/` to your `%PATH%` to invoke `winst` from any terminal.

## Usage

![WinStasis Demo](docs/assets/winstasis-demo.gif)

```powershell
# Save current layout across all Virtual Desktops
winst save coding

# Overwrite an existing profile with verbose diagnostic output
winst save coding --force --verbose
winst save coding -f -v

# List windows and Target IDs in a saved profile
winst list coding

# Preview restore plan without moving any windows
winst restore coding --dry-run
winst restore coding -n -v

# Simulate cold-start matching by ignoring live kernel InstanceTokens
winst restore coding --dry-run --ignore-tokens -v

# Restore all windows in a profile
winst restore coding

# Restore a single window by Target ID (unminimizes if saved minimized)
winst restore coding --target 5
winst restore coding -t 5 -v

# Allow geometry/order fallback when multi-instance titles and desktops changed
winst restore coding --best-effort
```

> **Note on Elevated Windows:** Windows UIPI prevents a standard process from moving windows owned by an Administrator process. Run `winst` from an elevated prompt to restore Administrator windows.

## Profile Storage & Format

Profiles are stored atomically as JSON files in `%LOCALAPPDATA%\WinStasis\sessions\`.

```json
{
  "SchemaVersion": 2,
  "ProfileName": "coding",
  "CreatedAt": "2026-10-26T22:00:00",
  "Windows": [
    {
      "TargetId": 1,
      "Hwnd": 462104,
      "InstanceToken": 7491028374910283,
      "ProcessName": "WindowsTerminal",
      "WindowTitle": "PowerShell",
      "Tabs": [
        "PowerShell"
      ],
      "X": 0,
      "Y": 0,
      "Width": 960,
      "Height": 1040,
      "ShowCmd": 1,
      "DesktopId": "cb9b56f8-276a-405f-b560-b4d97c759c98",
      "IsPinned": false
    }
  ]
}
```
* `ShowCmd`: `1` (Normal / Snapped), `2` (Minimized), `3` (Maximized).
* `DesktopId`: Virtual Desktop GUID (`00000000-0000-0000-0000-000000000000` for unassigned/global).
* `IsPinned`: `true` if the window appears across all Virtual Desktops.

## Related Projects
* **[vdtree](https://github.com/amirf147/vdtree):** Read-only CLI inspector for the Windows desktop window tree.
