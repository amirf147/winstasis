# 14. Click-Through Overlay Exclusion and Pure Window Classifier Extraction

**Status:** Accepted

**Amends:** [ADR-0008](0008-ports-and-adapters-for-os-seam.md), [ADR-0011](0011-structural-application-window-filtering.md), [ADR-0012](0012-snapped-window-geometry-and-dwm-frame-alignment.md)

## Context
In [Issue #11](https://github.com/amirf147/winstasis/issues/11), users reported that restoring a layout containing SuperWhisper's floating mini-recorder bar caused the mini-bar to jump away from its user-placed location or disappear against the taskbar.

Empirical Win32, DWM, and configuration traces captured on a live Windows 11 session identified two structural root causes:

1. **Click-Through Overlay Bypass in `IsAppWindow`:**
   SuperWhisper renders its compact dictation pill (`69x21` idle, `152x54` active) inside a fixed `225x972` transparent, always-on-top Tauri/WebView2 canvas (`Class="Tauri Window"`, `Style=0x14C80000`, `ExStyle=0x000C0138`). Its extended style bits include `WS_EX_LAYERED` (`0x00080000`), `WS_EX_TRANSPARENT` (`0x00000020`), `WS_EX_TOPMOST` (`0x00000008`), and `WS_EX_APPWINDOW` (`0x00040000`). In Win32, the combination `WS_EX_LAYERED | WS_EX_TRANSPARENT` designates a click-through HUD overlay surface that passes pointer hit-tests to underlying applications. Because `WindowsEnvironmentAdapter.IsAppWindow` treated `WS_EX_APPWINDOW` as an unconditional bypass and did not test for `WS_EX_LAYERED | WS_EX_TRANSPARENT`, WinStasis captured and mutated the overlay despite [ADR-0011](0011-structural-application-window-filtering.md). Meanwhile, SuperWhisper's standard application window (`Preferences`, `Style=0x04CF0000`, `ExStyle=0x00040110`) sets neither `WS_EX_LAYERED` nor `WS_EX_TRANSPARENT`.

2. **Unobservable App-Owned Overlay Geometry and Self-Persistence:**
   SuperWhisper embeds its visible pill inside a `972px`-tall transparent canvas and toggles an internal DOM anchor (`"pin": "top"` vs. `"pin": "bottom"`) in its private `preferences.json` (`miniRecordingViewPosition`) depending on screen vertical position. Because the transparent canvas intentionally extends hundreds of pixels outside monitor bounds (`Top = -433` when bottom-pinned; `Bottom = 1654` when top-pinned), `ClampToNearestMonitor` shifted the window by 400 to 500 pixels during `restore`. Even without clamping, Win32 exposes no signal for the internal `"pin"` anchor; moving the HWND externally when live and saved anchors disagree places the visible pill over 400 pixels off-screen. SuperWhisper already persists its own mini-bar coordinates across restarts, and mutating its private configuration would violate the Opaque Window Rule in `CONTEXT.md`.

3. **Architectural Coupling and Diagnostic Blind Spots:**
   Auditing the surrounding pipeline revealed three structural gaps:
   * `IsAppWindow` rules were embedded directly inside `WindowsEnvironmentAdapter.cs` alongside native P/Invoke calls, leaving window classification with zero unit test coverage.
   * Contextual 3-way `ShowCmd` geometry extraction was duplicated verbatim between `WindowCapturer.cs` and `WindowMatcher.cs`.
   * `WindowRestorer.cs` discarded the boolean return value of `SetWindowPosition`, omitted post-restore bounds and Win32 error codes from `--verbose` output, and checked `win.ShowCmd == 1` instead of `placement.ShowCmd == 1` after the `--target` contextual override ([ADR-0004](0004-contextual-state-override.md)), skipping DWM frame compensation when un-minimizing a single target.

## Decision
We apply four coordinated architectural updates across classification, geometry, and restoration:

1. **Unconditional Click-Through Overlay Exclusion (`WS_EX_LAYERED | WS_EX_TRANSPARENT`):**
   Any window carrying both `WS_EX_LAYERED` (`0x00080000`) and `WS_EX_TRANSPARENT` (`0x00000020`) is excluded as a non-application HUD overlay regardless of whether `WS_EX_APPWINDOW` is set. Requiring both flags preserves interactive semi-transparent windows (`WS_EX_LAYERED` alone) and legacy GDI paint-order windows (`WS_EX_TRANSPARENT` alone) while deterministically excluding click-through overlays across Tauri, Electron, Flutter, and native frameworks without hardcoded process names or title strings. Legacy profiles that previously captured such overlays safely skip them during restore because candidate qualification rejects the handle.

2. **Pure Domain `WindowClassifier` Service:**
   Extract all `IsAppWindow` qualification policy out of `WindowsEnvironmentAdapter` into `WinStasis/Classification/WindowClassifier.cs` operating on an immutable `WindowMetadata` record (`WinStasis/Models/WindowMetadata.cs`). `WindowsEnvironmentAdapter` performs cheap visibility and title short-circuits, reads native Win32/DWM attributes, and delegates classification to `WindowClassifier`.

3. **Shared `WindowGeometryExtractor` Domain Helper:**
   Consolidate the 3-way `ShowCmd` (`1` Normal/Snapped, `2` Minimized, `3` Maximized with cross-monitor work-area translation) geometry extraction logic into `WinStasis/Geometry/WindowGeometryExtractor.cs` so `WindowCapturer` and `WindowMatcher` execute identical geometry resolution.

4. **Restoration Verification, Error Propagation, and Override Fix:**
   * Extend `IWindowingEnvironment` with `GetLastOsError()` backed by `Marshal.GetLastWin32Error()` captured immediately after failed `SetWindowPlacement` (`SetLastError = true`) or `SetWindowPos` calls.
   * Evaluate `placement.ShowCmd == 1` (post-override) rather than `win.ShowCmd == 1` when deciding whether to run DWM frame margin compensation.
   * Check `SetWindowPosition`'s return value in `WindowRestorer` and report `Post-Restore Bounds`, desktop-move fallback notices, and Win32 error codes in `--verbose` telemetry.

## Consequences
* **Positive:** Click-through dictation HUDs and screen overlays (including SuperWhisper's mini-bar) are excluded from capture and left untouched during restore, while genuine application windows (such as SuperWhisper's `Preferences` window) remain managed.
* **Positive:** Window classification policy is decoupled from Win32 P/Invoke and verified directly via unit tests in `WindowClassifierTests.cs`.
* **Positive:** Geometry extraction has a single source of truth across capture and bipartite matching.
* **Positive:** `--verbose` restore output surfaces post-restore verification bounds and OS error codes directly, removing silent failure modes in `SetWindowPosition`.
