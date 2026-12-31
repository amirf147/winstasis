using System;
using System.Collections.Generic;

namespace WinStasis.Models
{
    public sealed record CaptureSnapshotOptions(
        bool IncludeTabs = false,
        bool IncludeDiagnostics = false,
        bool IncludeFiltered = false);

    public sealed record FilteredWindow(
        long Hwnd,
        string ProcessName,
        string Title,
        string ClassName,
        string Reason);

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
        WindowDiagnostics? Diagnostics,
        string ClassName = "");

    public sealed record DesktopSnapshot(
        IReadOnlyList<LiveWindow> Windows,
        IReadOnlyDictionary<Guid, int> DesktopNumbers,
        IReadOnlyList<DisplayInfo>? Displays = null,
        IReadOnlyList<FilteredWindow>? FilteredWindows = null)
    {
        public IReadOnlyList<DisplayInfo> DisplayList => Displays ?? Array.Empty<DisplayInfo>();
        public IReadOnlyList<FilteredWindow> FilteredList => FilteredWindows ?? Array.Empty<FilteredWindow>();
    }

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
