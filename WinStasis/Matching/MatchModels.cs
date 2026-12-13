using System.Collections.Generic;

namespace WinStasis.Matching
{
    public enum MatchTier
    {
        Unmatched,
        VerifiedToken,
        LegacyHwnd,
        ExactTitle,
        WorkspaceAnchor,
        TabOverlap,
        CaptionOverlap,
        DesktopAffinity,
        Geometry,
        OrderFallback,
        SingleInstanceFallback
    }

    public enum MatchConfidence
    {
        None,
        Low,
        Medium,
        High
    }

    public sealed record MatchOptions(bool IgnoreTokens = false, bool BestEffort = false);

    public sealed record MatchDecision(
        int TargetId,
        long? Hwnd,
        MatchTier Tier,
        MatchConfidence Confidence,
        double Score,
        string Reason,
        bool ShouldStampToken);

    public sealed class WindowMatchResult
    {
        public Dictionary<int, MatchDecision> Decisions { get; } = new();
    }
}
