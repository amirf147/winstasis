using System;
using System.Collections.Generic;

namespace WinStasis.Models
{
    public sealed record CaptureSnapshotOptions(bool IncludeTabs = false, bool IncludeDiagnostics = false);

    public sealed record LiveWindow(
        long Hwnd,
        string ProcessName,
        string Title,
        WindowPlacement Placement,
        WindowRect ContextualBounds,
        Guid DesktopId,
        bool IsPinned,
        long InstanceToken,
        string[] Tabs,
        WindowDiagnostics? Diagnostics);

    public sealed record DesktopSnapshot(
        IReadOnlyList<LiveWindow> Windows,
        IReadOnlyDictionary<Guid, int> DesktopNumbers);

    public sealed record WindowApplyCommand(
        long Hwnd,
        Guid TargetDesktopId,
        bool IsPinned,
        WindowPlacement TargetPlacement,
        WindowRect ClampedTargetRect,
        bool NeedsDwmCompensation,
        long TokenToStamp,
        bool CapturePostDiagnostics);

    public sealed record ApplyWindowResult(
        bool PlacementSucceeded,
        int PlacementWin32Error,
        bool PositionSucceeded,
        int PositionWin32Error,
        bool DesktopMoveFailed,
        WindowFrameMargins AppliedMargins,
        WindowRect CompensatedWin32Rect,
        WindowDiagnostics? PostDiagnostics,
        string PostTitle)
    {
        public bool Succeeded => PlacementSucceeded && PositionSucceeded;
    }
}
