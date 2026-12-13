# 15. Confidence-Gated Matching, Snapshot Seam, and Plan/Apply Restoration

Date: 2026-12-13

## Status

Accepted

**Amends:** [ADR-0008](0008-ports-and-adapters-for-os-seam.md), [ADR-0013](0013-multi-signal-bipartite-window-matching.md)

## Context

Empirical trace analysis against live multi-desktop sessions identified four defects across matching, OS boundary coupling, and restoration orchestration:

1. **Cross-Workspace Window Hijacking:** When a saved multi-instance workspace (`Antigravity IDE` `Target [08]`) was closed while an unrelated project remained open, `HungarianSolver` assigned the pair with zero identity, anchor, tab, or desktop signal because all non-negative scores beat the `-1.0` dummy weight.
2. **Unconditional `InstanceToken` Poisoning:** `WindowRestorer` stamped `WinStasis.InstanceToken` via `SetPropW` after every placement call, including low-confidence fallback matches. Subsequent restores bound to the poisoned kernel token via Stage 1.
3. **Matching and Cohort Defects:** Pass 1 Step 3 checked saved-side title ambiguity without checking live-side duplicate exact titles; Stage 2 lazy tab fetching checked `m > 1 && k > 1` instead of `m > 1 || k > 1`; `WindowRestorer` filtered `--target X` before running `WindowMatcher`, allowing a single-target restore to steal a sibling window; `UiAutomationTabReader` did not strip shortcut suffixes (`"Problems (Ctrl+Shift+M)"`) and leaked COM RCWs per window.
4. **Entangled Plan, Apply, and Win32 Calls:** `WindowRestorer.Restore` returned `void` while mixing matching, Win32 mutations, and `Console.WriteLine`. `IWindowingEnvironment` exposed 22 fine-grained Win32 wrappers with an ambient `GetLastOsError()` side-channel.

## Decision

### 1. Multi-Instance Confidence Cutoff and Typed `MatchDecision`
* `WindowMatcher` computes pre-Stage-1 process cohort cardinality (`isMultiInstance = totalSaved > 1 || totalLive > 1`) across the full profile and live snapshot.
* In multi-instance cohorts under default safe mode, Stage 2 edges require at least one positive identity or desktop signal (`titleScore > 0 || anchorScore > 0 || tabScore > 0 || desktopScore > 0`). Closed workspaces report `[Not Found]` instead of hijacking unrelated windows.
* Single-instance cohorts (`!isMultiInstance`) retain zero-threshold fallback (`MatchTier.SingleInstanceFallback`, `MatchConfidence.High`) to preserve title-drift restoration ([Issue #2](https://github.com/amirf147/winstasis/issues/2)).
* Opting into `--best-effort` permits geometry and order fallback in multi-instance cohorts (`MatchConfidence.Low`).
* `SetPropW("WinStasis.InstanceToken")` executes only when `MatchConfidence == High` (`VerifiedToken`, `LegacyHwnd`, `ExactTitle`, `WorkspaceAnchor`, `TabOverlap`, `SingleInstanceFallback`).
* Pass 1 Step 3 requires both `savedExactCount == 1` and `liveExactCount == 1`; Stage 2 lazy tab queries execute whenever `isMultiInstance` is true; `tabScore` requires at least one real UIA tab intersection.

### 2. Deepened Ports (`IWindowingEnvironment`, `IContainerTabProvider`, `IProfileStore`)
* `IWindowingEnvironment` collapses from 22 per-property Win32 wrappers to 6 snapshot/command operations (`CaptureDesktop`, `ReadWindowTabs`, `GetWorkAreaForRect`, `ApplyWindowState`, `StampInstanceToken`, `GetDesktopNumbers`), returning typed `DesktopSnapshot` and `ApplyWindowResult` records without `GetLastOsError()`.
* `WindowsEnvironmentAdapter` skips `Environment.ProcessId`, caches PID-to-process lookups and `VirtualDesktop.GetDesktops()` per pass, and uses `GetWindowTextLength` for full captions.
* `UiAutomationTabReader` implements `IContainerTabProvider`, shares one STA `CUIAutomation` session per pass, explicitly releases COM RCWs, strips trailing shortcut parentheticals from IDE bottom panels, and removes the 50ms Mozilla `Thread.Sleep`. Read-only Gecko `recovery.jsonlz4` parsing remains deferred under the **Opaque Window Rule**.
* `IProfileStore` (`FileProfileStore`) centralizes `SchemaVersion` upcasting, strict traversal validation, and atomic `.tmp` + `File.Move` writes.

### 3. Plan/Apply Separation and CLI Rendering
* `RestorePlanner` matches the full profile cohort before filtering to `--target X` and emits an immutable `RestorePlan`.
* `RestoreExecutor` applies `RestorePlan` cleanly or skips all OS mutations under `--dry-run` (`-n`).
* `CliRenderer` owns all formatted stdout output in `Program.cs`, which also supports `--ignore-tokens` for cold-start validation and returns standard exit codes (`0` / `1`).

## Consequences
* **Positive:** Closed multi-instance workspaces report `[Not Found]` safely instead of hijacking open windows or poisoning kernel tokens.
* **Positive:** `--dry-run --ignore-tokens` enables non-destructive cold-start matching inspection on live desktops.
* **Positive:** Domain logic (`WindowGeometryExtractor`, `WindowMatcher`, `RestorePlanner`, `RestoreExecutor`, `WindowCapturer`) has zero `Console.Out` dependencies, eliminating parallel test races.
* **Negative:** Multi-instance windows with completely mutated titles, zero tab overlap, and lost virtual desktop assignments require `--best-effort` if the user wants geometry/order guessing.
