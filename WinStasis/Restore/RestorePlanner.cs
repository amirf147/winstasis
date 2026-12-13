using System;
using System.Collections.Generic;
using System.Linq;
using WinStasis.Interfaces;
using WinStasis.Matching;
using WinStasis.Models;

namespace WinStasis.Restore
{
    /// <summary>
    /// Pure restore planner that evaluates the full profile cohort before applying target filters.
    /// Produces an immutable <see cref="RestorePlan"/> with zero OS mutations or console I/O.
    /// </summary>
    public sealed class RestorePlanner
    {
        private readonly IWindowingEnvironment _env;

        public RestorePlanner(IWindowingEnvironment env)
        {
            _env = env;
        }

        public RestorePlan Plan(SessionProfile profile, DesktopSnapshot snapshot, RestoreOptions? options = null)
        {
            options ??= new RestoreOptions();

            if (options.TargetId.HasValue && !profile.Windows.Any(w => w.TargetId == options.TargetId.Value))
            {
                return new RestorePlan(
                    profile.ProfileName,
                    options.TargetId,
                    TargetNotFoundError: true,
                    Items: Array.Empty<PlannedWindowRestore>(),
                    DesktopNumbers: snapshot.DesktopNumbers);
            }

            // Always match the full profile cohort so --target X cannot steal a sibling window.
            var matcher = new WindowMatcher(_env);
            WindowMatchResult matchResult = matcher.Match(
                profile.Windows,
                snapshot,
                new MatchOptions(options.IgnoreTokens, options.BestEffort));

            var liveByHwnd = snapshot.Windows
                .GroupBy(w => w.Hwnd)
                .ToDictionary(g => g.Key, g => g.First());

            IEnumerable<WindowRecord> recordsToPlan = options.TargetId.HasValue
                ? profile.Windows.Where(w => w.TargetId == options.TargetId.Value)
                : profile.Windows;

            var items = new List<PlannedWindowRestore>();

            foreach (var win in recordsToPlan)
            {
                MatchDecision decision = matchResult.Decisions.TryGetValue(win.TargetId, out var d)
                    ? d
                    : new MatchDecision(win.TargetId, null, MatchTier.Unmatched, MatchConfidence.None, 0.0, "Not Found", false);

                LiveWindow? matchedWindow = decision.Hwnd.HasValue && liveByHwnd.TryGetValue(decision.Hwnd.Value, out var lw)
                    ? lw
                    : null;

                var rawTargetRect = new WindowRect(win.X, win.Y, win.X + win.Width, win.Y + win.Height);
                WindowRect clampedTargetRect = ClampToNearestMonitor(rawTargetRect);

                bool isCorruptedMinimizedRect = win.X <= -10000 || win.Y <= -10000 ||
                    (win.ShowCmd == 2 && (win.Width < 200 || win.Height < 100));

                // ADR-0004: Contextual State Override for single-target restore of minimized windows.
                int targetShowCmd = (options.TargetId.HasValue && win.ShowCmd == 2) ? 1 : win.ShowCmd;
                bool needsDwmCompensation = targetShowCmd == 1 && !isCorruptedMinimizedRect;
                bool shouldStampToken = matchedWindow != null && decision.ShouldStampToken && win.InstanceToken != 0;

                items.Add(new PlannedWindowRestore(
                    Record: win,
                    MatchedWindow: matchedWindow,
                    Decision: decision,
                    RawTargetRect: rawTargetRect,
                    ClampedTargetRect: clampedTargetRect,
                    TargetShowCmd: targetShowCmd,
                    IsCorruptedMinimizedRect: isCorruptedMinimizedRect,
                    NeedsDwmCompensation: needsDwmCompensation,
                    ShouldStampToken: shouldStampToken));
            }

            return new RestorePlan(
                profile.ProfileName,
                options.TargetId,
                TargetNotFoundError: false,
                Items: items,
                DesktopNumbers: snapshot.DesktopNumbers);
        }

        private WindowRect ClampToNearestMonitor(WindowRect targetRect)
        {
            WindowRect workArea = _env.GetWorkAreaForRect(targetRect);
            if (workArea.Width <= 0 || workArea.Height <= 0)
            {
                return targetRect;
            }

            if (targetRect.Left < workArea.Left || targetRect.Right > workArea.Right ||
                targetRect.Top < workArea.Top || targetRect.Bottom > workArea.Bottom)
            {
                int width = Math.Min(targetRect.Width, workArea.Width);
                int height = Math.Min(targetRect.Height, workArea.Height);
                int newLeft = Math.Clamp(targetRect.Left, workArea.Left, workArea.Right - width);
                int newTop = Math.Clamp(targetRect.Top, workArea.Top, workArea.Bottom - height);
                return new WindowRect(newLeft, newTop, newLeft + width, newTop + height);
            }

            return targetRect;
        }
    }
}
