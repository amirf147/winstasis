using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinStasis.Interfaces;
using WinStasis.Matching;
using WinStasis.Models;
using WinStasis.Restore;

namespace WinStasis.Cli
{
    /// <summary>
    /// Formats capture, list, delete, dry-run plan, and restore report output to an injected TextWriter.
    /// Supports deterministic per-run redaction via <see cref="OutputRedactor"/>.
    /// </summary>
    public sealed class CliRenderer
    {
        private readonly TextWriter _out;

        public CliRenderer(TextWriter output)
        {
            _out = output;
        }

        public void RenderCapture(
            CaptureResult result,
            string filePath,
            bool verbose,
            OutputRedactor? redactor = null)
        {
            if (verbose)
            {
                if (result.Profile.Displays.Length > 0)
                {
                    _out.WriteLine($"  [Displays] {result.Profile.Displays.Length} active display(s):");
                    for (int i = 0; i < result.Profile.Displays.Length; i++)
                    {
                        var d = result.Profile.Displays[i];
                        string primaryTag = d.IsPrimary ? " [Primary]" : string.Empty;
                        _out.WriteLine($"    Display {i + 1}{primaryTag}: WorkArea=({d.WorkArea.Left},{d.WorkArea.Top} {d.WorkArea.Width}x{d.WorkArea.Height}), DPI={d.DpiX}x{d.DpiY}");
                    }
                }

                foreach (var item in result.Items)
                {
                    var win = item.Record;
                    var diag = item.Diagnostics;
                    string className = !string.IsNullOrEmpty(win.ClassName) ? win.ClassName : (diag?.ClassName ?? string.Empty);
                    string title = FormatTitle(win.WindowTitle, redactor);
                    _out.WriteLine($"  [Capture] [{win.TargetId:D2}] {win.ProcessName}.exe (HWND: 0x{win.Hwnd:X}, Token: 0x{win.InstanceToken:X}, Tabs: {win.Tabs.Length}, Class: \"{className}\", ShowCmd: {win.ShowCmd}) - \"{title}\"");
                    if (win.Tabs.Length > 0)
                    {
                        _out.WriteLine($"    Tabs: [{string.Join(", ", win.Tabs.Select(t => $"\"{FormatTab(t, redactor)}\""))}]");
                    }
                    if (diag != null)
                    {
                        _out.WriteLine($"    Styles: Style=0x{diag.Style:X8}, ExStyle=0x{diag.ExStyle:X8}");
                        _out.WriteLine($"    Bounds: Win32=({diag.RawWin32Rect.Left},{diag.RawWin32Rect.Top} {diag.RawWin32Rect.Width}x{diag.RawWin32Rect.Height}) | DWM=({diag.VisibleDwmRect.Left},{diag.VisibleDwmRect.Top} {diag.VisibleDwmRect.Width}x{diag.VisibleDwmRect.Height}) | NormalPos=({diag.NormalPositionRect.Left},{diag.NormalPositionRect.Top} {diag.NormalPositionRect.Width}x{diag.NormalPositionRect.Height})");
                        _out.WriteLine($"    Margins: L={diag.FrameMargins.Left}, T={diag.FrameMargins.Top}, R={diag.FrameMargins.Right}, B={diag.FrameMargins.Bottom} -> Saved=({win.X},{win.Y} {win.Width}x{win.Height})");
                    }
                }

                if (result.SkippedPrivateWindows.Count > 0 || result.FilteredWindows.Count > 0)
                {
                    int totalFiltered = result.SkippedPrivateWindows.Count + result.FilteredWindows.Count;
                    _out.WriteLine($"  [Filtered] {totalFiltered} window(s) excluded:");
                    foreach (var fw in result.SkippedPrivateWindows)
                    {
                        _out.WriteLine($"    {fw.ProcessName}.exe (HWND: 0x{fw.Hwnd:X}, Class: \"{fw.ClassName}\") - \"{FormatTitle(fw.Title, redactor)}\" -> {fw.Reason}");
                    }
                    foreach (var fw in result.FilteredWindows)
                    {
                        _out.WriteLine($"    {fw.ProcessName}.exe (HWND: 0x{fw.Hwnd:X}, Class: \"{fw.ClassName}\") - \"{FormatTitle(fw.Title, redactor)}\" -> {fw.Reason}");
                    }
                }
            }

            _out.WriteLine($"Successfully saved {result.Profile.Windows.Length} windows to profile '{result.Profile.ProfileName}'.");
            _out.WriteLine($"Storage Location: {FormatPath(filePath, redactor)}");

            if (result.SkippedPrivateWindows.Count > 0)
            {
                _out.WriteLine($"Note: Skipped {result.SkippedPrivateWindows.Count} private browser window(s) (pass --include-private to capture).");
            }

            if (result.TabMode == TabCaptureMode.None)
            {
                _out.WriteLine("Note: UIA tab capture disabled (--no-tabs).");
            }
            else if (result.TabCapturedWindowCount > 0)
            {
                string scope = result.TabMode == TabCaptureMode.All ? "window(s) (--all-tabs)" : "multi-instance window(s)";
                _out.WriteLine($"Note: Captured UIA tabs for {result.TabCapturedWindowCount} {scope} (pass --no-tabs to omit).");
            }

            if (redactor != null)
            {
                _out.WriteLine("Note: Console output redacted (--redact). Saved profile remains unredacted locally.");
            }
        }

        public void RenderProfileList(
            IReadOnlyList<ProfileSummary> profiles,
            string storageLocation,
            OutputRedactor? redactor = null)
        {
            _out.WriteLine($"Storage Location: {FormatPath(storageLocation, redactor)}");
            if (profiles.Count == 0)
            {
                _out.WriteLine("No saved profiles found.");
                return;
            }

            _out.WriteLine(new string('-', 80));
            foreach (var p in profiles)
            {
                if (p.IsCorrupted)
                {
                    _out.WriteLine($"  {p.ProfileName,-20} [Corrupted]   {FormatSize(p.FileSizeBytes),8}");
                }
                else
                {
                    string saved = p.CreatedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? "unknown";
                    _out.WriteLine($"  {p.ProfileName,-20} {p.WindowCount,3} windows   v{p.SchemaVersion}   {FormatSize(p.FileSizeBytes),8}   Saved: {saved}");
                }
            }
            _out.WriteLine(new string('-', 80));
            _out.WriteLine($"Total: {profiles.Count} profile(s). Run 'winst list <profile>' to inspect or 'winst delete <profile>' to remove.");
        }

        public void RenderList(
            SessionProfile profile,
            IReadOnlyDictionary<Guid, int> desktopNumbers,
            bool verbose = false,
            OutputRedactor? redactor = null)
        {
            _out.WriteLine($"Profile: {profile.ProfileName} (Saved: {profile.CreatedAt}, Schema: v{profile.SchemaVersion})");

            if (verbose && profile.Displays.Length > 0)
            {
                _out.WriteLine($"Displays ({profile.Displays.Length}):");
                for (int i = 0; i < profile.Displays.Length; i++)
                {
                    var d = profile.Displays[i];
                    string primaryTag = d.IsPrimary ? " [Primary]" : string.Empty;
                    _out.WriteLine($"  Display {i + 1}{primaryTag}: WorkArea=({d.WorkArea.Left},{d.WorkArea.Top} {d.WorkArea.Width}x{d.WorkArea.Height}), DPI={d.DpiX}x{d.DpiY}");
                }
            }

            _out.WriteLine(new string('-', 80));

            foreach (var win in profile.Windows)
            {
                string workspaceStr;
                if (win.IsPinned)
                {
                    workspaceStr = "[WS: Pinned]";
                }
                else if (win.DesktopId != Guid.Empty)
                {
                    workspaceStr = desktopNumbers.TryGetValue(win.DesktopId, out int deskNum) && deskNum > 0
                        ? $"[WS: Desk {deskNum}]"
                        : $"[WS: {win.DesktopId.ToString().Substring(0, 8)}...]";
                }
                else
                {
                    workspaceStr = "[WS: Global]";
                }

                _out.WriteLine($"[{win.TargetId:D2}] {workspaceStr,-14} {win.ProcessName}.exe - \"{FormatTitle(win.WindowTitle, redactor)}\"");

                if (verbose)
                {
                    _out.WriteLine($"     Class: \"{win.ClassName}\", Bounds: ({win.X},{win.Y} {win.Width}x{win.Height}), ShowCmd: {win.ShowCmd}, Tabs: {win.Tabs.Length}");
                    if (win.Tabs.Length > 0)
                    {
                        _out.WriteLine($"     Tabs: [{string.Join(", ", win.Tabs.Select(t => $"\"{FormatTab(t, redactor)}\""))}]");
                    }
                }
            }

            _out.WriteLine(new string('-', 80));
        }

        public void RenderDeleteResult(
            string? profileName,
            int deletedCount,
            string storageLocation,
            OutputRedactor? redactor = null)
        {
            if (profileName != null)
            {
                _out.WriteLine($"Deleted profile '{profileName}'.");
            }
            else
            {
                _out.WriteLine($"Deleted {deletedCount} profile(s) from {FormatPath(storageLocation, redactor)}.");
            }
        }

        public void RenderDryRunPlan(
            RestorePlan plan,
            bool verbose,
            OutputRedactor? redactor = null)
        {
            if (plan.TargetNotFoundError)
            {
                _out.WriteLine($"Error: No window found with Target ID {plan.RequestedTargetId}.");
                return;
            }

            _out.WriteLine($"[Dry-Run] Planning {(plan.RequestedTargetId.HasValue ? "target " + plan.RequestedTargetId : "all windows")} from profile '{plan.ProfileName}' (no changes will be applied)...");

            if (plan.DisplayTopologyChanged && !string.IsNullOrWhiteSpace(plan.DisplayTopologyNote))
            {
                _out.WriteLine($"Note: {plan.DisplayTopologyNote}");
            }

            _out.WriteLine();

            int matchedCount = 0;
            int notFoundCount = 0;

            foreach (var item in plan.Items)
            {
                var win = item.Record;
                if (item.MatchedWindow == null)
                {
                    _out.WriteLine($"[Not Found]     [{win.TargetId:D2}] {win.ProcessName}.exe - \"{FormatTitle(win.WindowTitle, redactor)}\"");
                    _out.WriteLine($"                -> Application is closed or no confident match found.");
                    if (verbose && !string.IsNullOrWhiteSpace(item.Decision.DiagnosticNote))
                    {
                        _out.WriteLine($"    Reason: {item.Decision.DiagnosticNote}");
                    }
                    notFoundCount++;
                    continue;
                }

                matchedCount++;
                string deskLabel = FormatWorkspaceLabel(win.IsPinned, win.DesktopId, plan.DesktopNumbers);
                _out.WriteLine($"[Would Restore] [{win.TargetId:D2}] {win.ProcessName}.exe -> HWND 0x{item.MatchedWindow.Hwnd:X} ({item.Decision.Reason}, Confidence={item.Decision.Confidence}, Target={deskLabel})");

                if (verbose)
                {
                    _out.WriteLine($"    Saved Title: \"{FormatTitle(win.WindowTitle, redactor)}\"");
                    _out.WriteLine($"    Live Title:  \"{FormatTitle(item.MatchedWindow.Title, redactor)}\"");
                    _out.WriteLine($"    Score={item.Decision.Score:F1}, Tier={item.Decision.Tier}, StampToken={(item.ShouldStampToken ? "Yes" : "No")}");
                    WriteScoreBreakdown(item.Decision.Breakdown);
                    string workAreaSuffix = FormatWorkAreaSuffix(item.MonitorWorkArea);
                    _out.WriteLine($"    Target Clamping: Saved=({item.RawTargetRect.Left},{item.RawTargetRect.Top} {item.RawTargetRect.Width}x{item.RawTargetRect.Height}) -> Clamped=({item.ClampedTargetRect.Left},{item.ClampedTargetRect.Top} {item.ClampedTargetRect.Width}x{item.ClampedTargetRect.Height}){workAreaSuffix}, ShowCmd={item.TargetShowCmd}");
                }
            }

            _out.WriteLine($"\nDry-run complete: {matchedCount} matched, {notFoundCount} missing. Zero windows modified.");
        }

        public void RenderRestoreReport(
            RestoreReport report,
            bool verbose,
            OutputRedactor? redactor = null)
        {
            var plan = report.Plan;
            if (plan.TargetNotFoundError)
            {
                _out.WriteLine($"Error: No window found with Target ID {plan.RequestedTargetId}.");
                return;
            }

            _out.WriteLine($"Restoring {(plan.RequestedTargetId.HasValue ? "target " + plan.RequestedTargetId : "all windows")} from profile '{plan.ProfileName}'...");

            if (plan.DisplayTopologyChanged && !string.IsNullOrWhiteSpace(plan.DisplayTopologyNote))
            {
                _out.WriteLine($"Note: {plan.DisplayTopologyNote}");
            }

            _out.WriteLine();

            foreach (var outcome in report.Outcomes)
            {
                var item = outcome.Planned;
                var win = item.Record;

                if (item.MatchedWindow == null)
                {
                    _out.WriteLine($"[Not Found] [{win.TargetId:D2}] {win.ProcessName}.exe - \"{FormatTitle(win.WindowTitle, redactor)}\"");
                    _out.WriteLine($"            -> Application is closed or no available window found.");
                    if (verbose && !string.IsNullOrWhiteSpace(item.Decision.DiagnosticNote))
                    {
                        _out.WriteLine($"    Reason: {item.Decision.DiagnosticNote}");
                    }
                    continue;
                }

                if (outcome.Succeeded)
                {
                    _out.WriteLine($"[Restored]  [{win.TargetId:D2}] {win.ProcessName}.exe");
                }
                else
                {
                    _out.WriteLine($"[Failed]    [{win.TargetId:D2}] {win.ProcessName}.exe");
                }

                if (verbose && outcome.ApplyResult != null)
                {
                    var apply = outcome.ApplyResult;
                    var preDiag = item.MatchedWindow.Diagnostics;
                    string liveTitle = string.IsNullOrEmpty(apply.PostTitle) ? item.MatchedWindow.Title : apply.PostTitle;
                    string className = preDiag?.ClassName ?? item.MatchedWindow.ClassName;

                    _out.WriteLine($"    Match: {item.Decision.Reason} [Confidence={item.Decision.Confidence}, Score={item.Decision.Score:F1}, StampToken={(item.ShouldStampToken ? "Yes" : "No")}] -> HWND 0x{item.MatchedWindow.Hwnd:X} (Class: \"{className}\", Title: \"{FormatTitle(liveTitle, redactor)}\")");
                    WriteScoreBreakdown(item.Decision.Breakdown);

                    if (preDiag != null)
                    {
                        _out.WriteLine($"    Styles: Style=0x{preDiag.Style:X8}, ExStyle=0x{preDiag.ExStyle:X8}");
                        _out.WriteLine($"    Pre-Restore Bounds: Win32=({preDiag.RawWin32Rect.Left},{preDiag.RawWin32Rect.Top} {preDiag.RawWin32Rect.Width}x{preDiag.RawWin32Rect.Height}) | DWM=({preDiag.VisibleDwmRect.Left},{preDiag.VisibleDwmRect.Top} {preDiag.VisibleDwmRect.Width}x{preDiag.VisibleDwmRect.Height})");
                    }

                    string workAreaSuffix = FormatWorkAreaSuffix(item.MonitorWorkArea);
                    _out.WriteLine($"    Target Clamping: Saved=({item.RawTargetRect.Left},{item.RawTargetRect.Top} {item.RawTargetRect.Width}x{item.RawTargetRect.Height}) -> Clamped=({item.ClampedTargetRect.Left},{item.ClampedTargetRect.Top} {item.ClampedTargetRect.Width}x{item.ClampedTargetRect.Height}){workAreaSuffix}");

                    if (item.NeedsDwmCompensation)
                    {
                        var m = apply.AppliedMargins;
                        var c = apply.CompensatedWin32Rect;
                        _out.WriteLine($"    DWM Compensation: Margins(L={m.Left}, T={m.Top}, R={m.Right}, B={m.Bottom}) -> Applied Win32=({c.Left},{c.Top} {c.Width}x{c.Height})");
                    }

                    if (apply.PostDiagnostics != null)
                    {
                        var postDiag = apply.PostDiagnostics;
                        _out.WriteLine($"    Post-Restore Bounds: Win32=({postDiag.RawWin32Rect.Left},{postDiag.RawWin32Rect.Top} {postDiag.RawWin32Rect.Width}x{postDiag.RawWin32Rect.Height}) | DWM=({postDiag.VisibleDwmRect.Left},{postDiag.VisibleDwmRect.Top} {postDiag.VisibleDwmRect.Width}x{postDiag.VisibleDwmRect.Height})");
                    }

                    if (apply.DesktopMoveFailed)
                    {
                        _out.WriteLine($"    Workspace Fallback: Could not move window to desktop {win.DesktopId}; restored on active desktop.");
                    }

                    if (!apply.PlacementSucceeded)
                    {
                        _out.WriteLine($"    Error: SetWindowPlacement failed (Win32Error={apply.PlacementWin32Error}).");
                    }
                    else if (item.NeedsDwmCompensation && !apply.PositionSucceeded)
                    {
                        _out.WriteLine($"    Error: SetWindowPosition failed (Win32Error={apply.PositionWin32Error}).");
                    }
                }
            }

            string summary = report.FailedCount > 0
                ? $"\nRestore complete: {report.RestoredCount} restored, {report.FailedCount} failed, {report.NotFoundCount} missing."
                : $"\nRestore complete: {report.RestoredCount} restored, {report.NotFoundCount} missing.";
            _out.WriteLine(summary);
        }

        private void WriteScoreBreakdown(MatchScoreBreakdown? b)
        {
            if (b == null)
            {
                return;
            }

            _out.WriteLine($"    Breakdown: Title={b.Title:F0}, Anchor={b.Anchor:F1}, Tab={b.Tab:F1}, Desktop={b.Desktop:F0}, Geom={b.Geometry:F1}, Order={b.Order:F1}, ClassMatch={(b.ClassMatched ? "Yes" : "No")}");
        }

        private static string FormatWorkAreaSuffix(WindowRect workArea) =>
            workArea.Width > 0 && workArea.Height > 0
                ? $" [WorkArea=({workArea.Left},{workArea.Top} {workArea.Width}x{workArea.Height})]"
                : string.Empty;

        private static string FormatTitle(string title, OutputRedactor? redactor) =>
            redactor != null ? redactor.RedactTitle(title) : title;

        private static string FormatTab(string tab, OutputRedactor? redactor) =>
            redactor != null ? redactor.RedactTab(tab) : tab;

        private static string FormatPath(string path, OutputRedactor? redactor) =>
            redactor != null ? redactor.RedactPath(path) : path;

        private static string FormatSize(long bytes) =>
            bytes >= 1024 ? $"{bytes / 1024.0:F1} KB" : $"{bytes} B";

        private static string FormatWorkspaceLabel(bool isPinned, Guid desktopId, IReadOnlyDictionary<Guid, int> desktopNumbers)
        {
            if (isPinned)
            {
                return "Pinned";
            }

            if (desktopId == Guid.Empty)
            {
                return "Global";
            }

            return desktopNumbers.TryGetValue(desktopId, out int deskNum) && deskNum > 0
                ? $"Desk {deskNum}"
                : desktopId.ToString()[..8];
        }
    }
}
