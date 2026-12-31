# 16. Privacy Controls, Profile Lifecycle Commands, and Redacted Diagnostics

Date: 2026-12-31

## Status

Accepted

**Amends:** [ADR-0005](0005-profile-overwrite-protection.md), [ADR-0013](0013-multi-signal-bipartite-window-matching.md), [ADR-0015](0015-confidence-gated-matching-and-plan-apply-architecture.md)

## Context

Windows Package Manager repository policy 1.5.1 requires explicit privacy disclosures for tools that persist potentially user-identifiable local metadata such as window titles and UI Automation tab captions. Auditing `v1.3.0` identified four practical gaps:

1. **Unconditional UIA Tab Persistence:** `WindowCapturer` queried and persisted up to 64 UIA `TabItem` names for every open window during `save`, including single-instance applications where `WindowMatcher` never needs tab overlap (`SingleInstanceFallback` resolves them without tabs).
2. **Silent Capture of Private Browser Sessions:** Private/Incognito browser windows were captured into plaintext JSON profiles without any default safeguard or opt-in boundary.
3. **Missing Profile Lifecycle CLI Controls:** Users had no built-in `winst list` inventory view or `winst delete` command to inspect and purge saved JSON files in `%LOCALAPPDATA%\WinStasis\sessions\`.
4. **Unredacted Diagnostic Sharing and Missing Technical Signals:** `--verbose` printed plaintext titles, tabs, and local `C:\Users\...` paths to `stdout`, while omitting `WindowClassifier` rejection reasons, per-tier Hungarian score breakdowns, saved `ClassName`, and display topology snapshots.

## Decision

### 1. Safe-by-Default Capture Policy (Non-Blocking)
* **Private Browser Exclusion (`PrivateWindowDetector`):** Known browser processes whose titles carry standard private-mode indicators (`InPrivate`, `Incognito`, `Private Browsing`, `Private Window`, `(Private)`) are excluded by default during `save`. A one-line non-blocking console notice reports skipped count and points to `--include-private`.
* **Cohort-Scoped UIA Tab Capture (`TabCaptureMode`):** Default `Auto` mode queries `IWindowingEnvironment.ReadWindowTabs` only for processes with more than one qualified window at save time. Users can override with `--no-tabs` (zero UIA tab scraping) or `--all-tabs` (capture tabs for all qualified windows).
* Interactive `y/n` prompts remain restricted to destructive disk operations (`save` overwrite and `delete`) so scripted invocations are never blocked.

### 2. SchemaVersion 3 Non-PII Technical Enrichment
* Persist `WindowRecord.ClassName` (used as a non-gating `+8.0` tie-break above Z-order in Stage 2 without bypassing the multi-instance safety cutoff) and `SessionProfile.Displays` (`MonitorArea`, `WorkArea`, `DpiX`, `DpiY`, `IsPrimary`).
* `FileProfileStore.Load` upcasts legacy v1 and v2 profiles safely with empty defaults for `ClassName` and `Displays`.

### 3. Profile Inventory and Deletion (`IProfileStore`)
* Extend `IProfileStore` / `FileProfileStore` with `ListProfiles()`, `Delete(string profileName)`, and `DeleteAll()`.
* Support `winst list` (profile inventory), `winst list <profile> [--verbose|-v] [--redact]`, `winst delete <profile> [--force|-f]`, and `winst delete --all [--force|-f]`.

### 4. Deterministic Per-Run Output Redaction and Verbose Telemetry
* Introduce `OutputRedactor` (`--redact`) using per-invocation salted HMAC-SHA256 tokens (`seg#<6hex>`, `tab#<6hex>`) across title delimiter segments and tab names, plus `%LOCALAPPDATA%` / `%USERPROFILE%` path normalization. Matching equivalence (exact matches, shared boilerplate, workspace anchors) stays auditable in shared bug reports with zero plaintext title or username exposure.
* Surface `[Displays]` and `[Filtered]` (`WindowClassifier.Classify` rejection reasons) under `save -v`, and surface display topology drift notices, target monitor work areas, per-tier `MatchScoreBreakdown`, and unmatched `DiagnosticNote` explanations under `restore -v` and `restore --dry-run -v`.

## Consequences
* **Positive:** Reduces local personal-data persistence on single-instance apps and private browser sessions without degrading multi-instance cold-start matching accuracy.
* **Positive:** Gives users complete CLI control to inspect, redact, and delete saved local state, aligning directly with `PRIVACY.md` and WinGet Policy 1.5.1.
* **Negative:** Saving a single browser window under default `Auto` tab mode omits its `Tabs` array; users who anticipate adding a second instance of that browser later can pass `--all-tabs`.
