using System.Collections.Generic;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis.Restore
{
    /// <summary>
    /// Applies a <see cref="RestorePlan"/> against the OS environment seam without console I/O.
    /// </summary>
    public sealed class RestoreExecutor
    {
        private readonly IWindowingEnvironment _env;

        public RestoreExecutor(IWindowingEnvironment env)
        {
            _env = env;
        }

        public RestoreReport Execute(RestorePlan plan, RestoreOptions? options = null)
        {
            options ??= new RestoreOptions();

            if (plan.TargetNotFoundError)
            {
                return new RestoreReport(plan, new List<WindowRestoreOutcome>(), 0, 0, 0);
            }

            var outcomes = new List<WindowRestoreOutcome>(plan.Items.Count);
            int restoredCount = 0;
            int notFoundCount = 0;
            int failedCount = 0;

            foreach (var item in plan.Items)
            {
                if (options.DryRun)
                {
                    if (item.MatchedWindow == null)
                    {
                        notFoundCount++;
                    }
                    outcomes.Add(new WindowRestoreOutcome(item, Executed: false, Succeeded: item.MatchedWindow != null, ApplyResult: null));
                    continue;
                }

                if (item.MatchedWindow == null)
                {
                    notFoundCount++;
                    outcomes.Add(new WindowRestoreOutcome(item, Executed: false, Succeeded: false, ApplyResult: null));
                    continue;
                }

                WindowPlacement placement = item.MatchedWindow.Placement;
                if (!item.IsCorruptedMinimizedRect)
                {
                    placement.NormalPosition = item.ClampedTargetRect;
                }
                else if (placement.NormalPosition.Width < 200 || placement.NormalPosition.Height < 100)
                {
                    placement.NormalPosition = item.ClampedTargetRect;
                }

                placement.ShowCmd = item.TargetShowCmd;

                var cmd = new WindowApplyCommand(
                    Hwnd: item.MatchedWindow.Hwnd,
                    TargetDesktopId: item.Record.DesktopId,
                    IsPinned: item.Record.IsPinned,
                    TargetPlacement: placement,
                    ClampedTargetRect: item.ClampedTargetRect,
                    NeedsDwmCompensation: item.NeedsDwmCompensation,
                    TokenToStamp: item.ShouldStampToken ? item.Record.InstanceToken : 0,
                    CapturePostDiagnostics: options.Verbose);

                ApplyWindowResult applyResult = _env.ApplyWindowState(cmd);
                bool succeeded = applyResult.Succeeded;

                if (succeeded)
                {
                    restoredCount++;
                }
                else
                {
                    failedCount++;
                }

                outcomes.Add(new WindowRestoreOutcome(item, Executed: true, Succeeded: succeeded, ApplyResult: applyResult));
            }

            return new RestoreReport(plan, outcomes, restoredCount, notFoundCount, failedCount);
        }
    }
}
