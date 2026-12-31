using System;
using System.Collections.Generic;
using WinStasis.Matching;
using WinStasis.Models;

namespace WinStasis.Restore
{
    public sealed record RestoreOptions(
        int? TargetId = null,
        bool DryRun = false,
        bool IgnoreTokens = false,
        bool BestEffort = false,
        bool Verbose = false);

    public sealed record PlannedWindowRestore(
        WindowRecord Record,
        LiveWindow? MatchedWindow,
        MatchDecision Decision,
        WindowRect RawTargetRect,
        WindowRect ClampedTargetRect,
        int TargetShowCmd,
        bool IsCorruptedMinimizedRect,
        bool NeedsDwmCompensation,
        bool ShouldStampToken,
        WindowRect MonitorWorkArea = default);

    public sealed record RestorePlan(
        string ProfileName,
        int? RequestedTargetId,
        bool TargetNotFoundError,
        IReadOnlyList<PlannedWindowRestore> Items,
        IReadOnlyDictionary<Guid, int> DesktopNumbers,
        bool DisplayTopologyChanged = false,
        string? DisplayTopologyNote = null,
        IReadOnlyList<DisplayInfo>? LiveDisplays = null);

    public sealed record WindowRestoreOutcome(
        PlannedWindowRestore Planned,
        bool Executed,
        bool Succeeded,
        ApplyWindowResult? ApplyResult);

    public sealed record RestoreReport(
        RestorePlan Plan,
        IReadOnlyList<WindowRestoreOutcome> Outcomes,
        int RestoredCount,
        int NotFoundCount,
        int FailedCount);
}
