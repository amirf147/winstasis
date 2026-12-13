using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WinStasis.Models;
using WinStasis.Restore;

namespace WinStasis.Cli
{
    /// <summary>
    /// Formats capture, list, dry-run plan, and restore report output to an injected TextWriter.
    /// </summary>
    public sealed class CliRenderer
    {
        private readonly TextWriter _out;

        public CliRenderer(TextWriter output)
        {
            _out = output;
        }

        public void RenderCapture(CaptureResult result, string filePath, bool verbose)
        {
            if (verbose)
            {
                foreach (var item in result.Items)
                {
                    var win = item.Record;
                    var diag = item.Diagnostics;
                    string className = diag?.ClassName ?? string.Empty;
                    _out.WriteLine($"  [Capture] [{win.TargetId:D2}] {win.ProcessName}.exe (HWND: 0x{win.Hwnd:X}, Token: 0x{win.InstanceToken:X}, Tabs: {win.Tabs.Length}, Class: \"{className}\", ShowCmd: {win.ShowCmd}) - \"{win.WindowTitle}\"");
                    if (win.Tabs.Length > 0)
                    {
                        _out.WriteLine($"    Tabs: [{string.Join(", ", win.Tabs.Select(t => $"\"{t}\""))}]");
                    }
                    if (diag != null)
                    {
                        _out.WriteLine($"    Styles: Style=0x{diag.Style:X8}, ExStyle=0x{diag.ExStyle:X8}");
                        _out.WriteLine($"    Bounds: Win32=({diag.RawWin32Rect.Left},{diag.RawWin32Rect.Top} {diag.RawWin32Rect.Width}x{diag.RawWin32Rect.Height}) | DWM=({diag.VisibleDwmRect.Left},{diag.VisibleDwmRect.Top} {diag.VisibleDwmRect.Width}x{diag.VisibleDwmRect.Height}) | NormalPos=({diag.NormalPositionRect.Left},{diag.NormalPositionRect.Top} {diag.NormalPositionRect.Width}x{diag.NormalPositionRect.Height})");
                        _out.WriteLine($"    Margins: L={diag.FrameMargins.Left}, T={diag.FrameMargins.Top}, R={diag.FrameMargins.Right}, B={diag.FrameMargins.Bottom} -> Saved=({win.X},{win.Y} {win.Width}x{win.Height})");
                    }
                }
            }

            _out.WriteLine($"Successfully saved {result.Profile.Windows.Length} windows to profile '{result.Profile.ProfileName}'.");
            _out.WriteLine($"Storage Location: {filePath}");
        }

        public void RenderList(SessionProfile profile, IReadOnlyDictionary<Guid, int> desktopNumbers)
        {
            _out.WriteLine($"Profile: {profile.ProfileName} (Saved: {profile.CreatedAt})");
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

                _out.WriteLine($"[{win.TargetId:D2}] {workspaceStr,-14} {win.ProcessName}.exe - \"{win.WindowTitle}\"");
            }

            _out.WriteLine(new string('-', 80));
        }

        public void RenderDryRunPlan(RestorePlan plan, bool verbose)
        {
            if (plan.TargetNotFoundError)
            {
                _out.WriteLine($"Error: No window found with Target ID {plan.RequestedTargetId}.");
                return;
            }

            _out.WriteLine($"[Dry-Run] Planning {(plan.RequestedTargetId.HasValue ? "target " + plan.RequestedTargetId : "all windows")} from profile '{plan.ProfileName}' (no changes will be applied)...\n");

            int matchedCount = 0;
            int notFoundCount = 0;

            foreach (var item in plan.Items)
            {
                var win = item.Record;
                if (item.MatchedWindow == null)
                {
                    _out.WriteLine($"[Not Found]     [{win.TargetId:D2}] {win.ProcessName}.exe - \"{win.WindowTitle}\"");
                    _out.WriteLine($"                -> Application is closed or no confident match found.");
                    notFoundCount++;
                    continue;
                }

                matchedCount++;
                string deskLabel = FormatWorkspaceLabel(win.IsPinned, win.DesktopId, plan.DesktopNumbers);
                _out.WriteLine($"[Would Restore] [{win.TargetId:D2}] {win.ProcessName}.exe -> HWND 0x{item.MatchedWindow.Hwnd:X} ({item.Decision.Reason}, Confidence={item.Decision.Confidence}, Target={deskLabel})");

                if (verbose)
                {
                    _out.WriteLine($"    Saved Title: \"{win.WindowTitle}\"");
                    _out.WriteLine($"    Live Title:  \"{item.MatchedWindow.Title}\"");
                    _out.WriteLine($"    Score={item.Decision.Score:F1}, Tier={item.Decision.Tier}, StampToken={(item.ShouldStampToken ? "Yes" : "No")}");
                    _out.WriteLine($"    Target Clamping: Saved=({item.RawTargetRect.Left},{item.RawTargetRect.Top} {item.RawTargetRect.Width}x{item.RawTargetRect.Height}) -> Clamped=({item.ClampedTargetRect.Left},{item.ClampedTargetRect.Top} {item.ClampedTargetRect.Width}x{item.ClampedTargetRect.Height}), ShowCmd={item.TargetShowCmd}");
                }
            }

            _out.WriteLine($"\nDry-run complete: {matchedCount} matched, {notFoundCount} missing. Zero windows modified.");
        }

        public void RenderRestoreReport(RestoreReport report, bool verbose)
        {
            var plan = report.Plan;
            if (plan.TargetNotFoundError)
            {
                _out.WriteLine($"Error: No window found with Target ID {plan.RequestedTargetId}.");
                return;
            }

            _out.WriteLine($"Restoring {(plan.RequestedTargetId.HasValue ? "target " + plan.RequestedTargetId : "all windows")} from profile '{plan.ProfileName}'...\n");

            foreach (var outcome in report.Outcomes)
            {
                var item = outcome.Planned;
                var win = item.Record;

                if (item.MatchedWindow == null)
                {
                    _out.WriteLine($"[Not Found] [{win.TargetId:D2}] {win.ProcessName}.exe - \"{win.WindowTitle}\"");
                    _out.WriteLine($"            -> Application is closed or no available window found.");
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
                    string className = preDiag?.ClassName ?? string.Empty;

                    _out.WriteLine($"    Match: {item.Decision.Reason} [Confidence={item.Decision.Confidence}, Score={item.Decision.Score:F1}, StampToken={(item.ShouldStampToken ? "Yes" : "No")}] -> HWND 0x{item.MatchedWindow.Hwnd:X} (Class: \"{className}\", Title: \"{liveTitle}\")");

                    if (preDiag != null)
                    {
                        _out.WriteLine($"    Styles: Style=0x{preDiag.Style:X8}, ExStyle=0x{preDiag.ExStyle:X8}");
                        _out.WriteLine($"    Pre-Restore Bounds: Win32=({preDiag.RawWin32Rect.Left},{preDiag.RawWin32Rect.Top} {preDiag.RawWin32Rect.Width}x{preDiag.RawWin32Rect.Height}) | DWM=({preDiag.VisibleDwmRect.Left},{preDiag.VisibleDwmRect.Top} {preDiag.VisibleDwmRect.Width}x{preDiag.VisibleDwmRect.Height})");
                    }

                    _out.WriteLine($"    Target Clamping: Saved=({item.RawTargetRect.Left},{item.RawTargetRect.Top} {item.RawTargetRect.Width}x{item.RawTargetRect.Height}) -> Clamped=({item.ClampedTargetRect.Left},{item.ClampedTargetRect.Top} {item.ClampedTargetRect.Width}x{item.ClampedTargetRect.Height})");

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
