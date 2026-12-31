using System;
using System.Collections.Generic;
using System.Linq;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis.Matching
{
    /// <summary>
    /// Two-Stage Multi-Signal Bipartite Window Matching Pipeline (ADR-0013, ADR-0015).
    /// Stage 1: Verified Intra-Session Fast-Path (Kernel Token, HWND fallback, unambiguous exact title).
    /// Stage 2: Per-Process Cohort Bipartite Matching with multi-instance confidence cutoff.
    /// </summary>
    public sealed class WindowMatcher
    {
        private static readonly string[] Delimiters = new[] { " - ", " \u2014 ", " \u2013 ", " | ", " \u00b7 " };
        private readonly IWindowingEnvironment _env;

        public WindowMatcher(IWindowingEnvironment env)
        {
            _env = env;
        }

        public WindowMatchResult Match(
            IReadOnlyList<WindowRecord> windowsToRestore,
            DesktopSnapshot snapshot,
            MatchOptions? options = null)
        {
            options ??= new MatchOptions();
            var result = new WindowMatchResult();
            if (windowsToRestore == null || windowsToRestore.Count == 0)
            {
                return result;
            }

            var unallocatedCandidates = snapshot.Windows
                .Where(w => !string.IsNullOrWhiteSpace(w.Title))
                .GroupBy(w => w.Hwnd)
                .Select(g => g.First())
                .ToList();

            var unallocatedRecords = new List<WindowRecord>(windowsToRestore);

            // Pre-Stage-1 cohort cardinality per ProcessName (determines multi-instance policy).
            var totalSavedByProc = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var rec in windowsToRestore)
            {
                totalSavedByProc[rec.ProcessName] = totalSavedByProc.GetValueOrDefault(rec.ProcessName, 0) + 1;
            }

            var totalLiveByProc = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var cand in unallocatedCandidates)
            {
                totalLiveByProc[cand.ProcessName] = totalLiveByProc.GetValueOrDefault(cand.ProcessName, 0) + 1;
            }

            bool IsMultiInstance(string procName) =>
                totalSavedByProc.GetValueOrDefault(procName, 0) > 1 ||
                totalLiveByProc.GetValueOrDefault(procName, 0) > 1;

            // =====================================================================
            // STAGE 1: VERIFIED INTRA-SESSION FAST-PATH
            // =====================================================================

            if (!options.IgnoreTokens)
            {
                // 1. Kernel Token Match
                foreach (var win in unallocatedRecords.ToList())
                {
                    if (win.InstanceToken == 0)
                    {
                        continue;
                    }

                    LiveWindow? matched = unallocatedCandidates.FirstOrDefault(cand =>
                        cand.ProcessName.Equals(win.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                        cand.InstanceToken == win.InstanceToken);

                    if (matched != null)
                    {
                        result.Decisions[win.TargetId] = new MatchDecision(
                            win.TargetId,
                            matched.Hwnd,
                            MatchTier.VerifiedToken,
                            MatchConfidence.High,
                            1_000_000.0,
                            "Pass 1 (Verified Kernel Token)",
                            ShouldStampToken: true);
                        unallocatedCandidates.Remove(matched);
                        unallocatedRecords.Remove(win);
                    }
                }

                // 2. Legacy Fast-Path HWND Fallback (Token == 0)
                foreach (var win in unallocatedRecords.ToList())
                {
                    if (win.InstanceToken != 0 || win.Hwnd == 0)
                    {
                        continue;
                    }

                    LiveWindow? candidate = unallocatedCandidates.FirstOrDefault(c => c.Hwnd == win.Hwnd);
                    if (candidate != null && candidate.ProcessName.Equals(win.ProcessName, StringComparison.OrdinalIgnoreCase))
                    {
                        bool exactTitle = candidate.Title == win.WindowTitle;
                        bool stolen = !exactTitle && unallocatedRecords.Any(other =>
                            other != win &&
                            other.ProcessName.Equals(win.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                            other.WindowTitle == candidate.Title);

                        if (exactTitle || !stolen)
                        {
                            result.Decisions[win.TargetId] = new MatchDecision(
                                win.TargetId,
                                candidate.Hwnd,
                                MatchTier.LegacyHwnd,
                                MatchConfidence.High,
                                500_000.0,
                                "Pass 1 (Fast-Path HWND)",
                                ShouldStampToken: true);
                            unallocatedCandidates.Remove(candidate);
                            unallocatedRecords.Remove(win);
                        }
                    }
                }
            }

            // 3. Exact Process + Title Match (Unambiguous on both saved and live sides)
            foreach (var win in unallocatedRecords.ToList())
            {
                int savedExactCount = unallocatedRecords.Count(other =>
                    other.ProcessName.Equals(win.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                    other.WindowTitle == win.WindowTitle);

                int liveExactCount = unallocatedCandidates.Count(cand =>
                    cand.ProcessName.Equals(win.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                    cand.Title == win.WindowTitle);

                if (savedExactCount != 1 || liveExactCount != 1)
                {
                    continue;
                }

                LiveWindow? matchingCandidate = unallocatedCandidates.FirstOrDefault(cand =>
                    cand.ProcessName.Equals(win.ProcessName, StringComparison.OrdinalIgnoreCase) &&
                    cand.Title == win.WindowTitle);

                if (matchingCandidate != null)
                {
                    result.Decisions[win.TargetId] = new MatchDecision(
                        win.TargetId,
                        matchingCandidate.Hwnd,
                        MatchTier.ExactTitle,
                        MatchConfidence.High,
                        100_000.0,
                        "Pass 1 (Exact Process + Title)",
                        ShouldStampToken: true);
                    unallocatedCandidates.Remove(matchingCandidate);
                    unallocatedRecords.Remove(win);
                }
            }

            // =====================================================================
            // STAGE 2: PER-PROCESS COHORT BIPARTITE MATCHING (KUHN-MUNKRES)
            // =====================================================================
            var processCohorts = unallocatedRecords
                .GroupBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var cohort in processCohorts)
            {
                string procName = cohort.Key;
                string procBase = procName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    ? procName[..^4]
                    : procName;

                var cohortRecords = cohort.ToList();
                var cohortCandidates = unallocatedCandidates
                    .Where(c => c.ProcessName.Equals(procName, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                int m = cohortRecords.Count;
                int k = cohortCandidates.Count;
                if (m == 0 || k == 0)
                {
                    continue;
                }

                bool isMultiInstance = IsMultiInstance(procName);

                // 1. Lazy Tab Fetch (ADR-0013: multi-instance cohorts only)
                IReadOnlyDictionary<long, string[]>? fetchedTabs = null;
                if (isMultiInstance)
                {
                    var hwndsNeedingTabs = cohortCandidates
                        .Where(c => c.Tabs == null || c.Tabs.Length == 0)
                        .Select(c => c.Hwnd)
                        .ToList();

                    if (hwndsNeedingTabs.Count > 0)
                    {
                        fetchedTabs = _env.ReadWindowTabs(hwndsNeedingTabs);
                    }
                }

                var liveCandidates = new List<LiveCandidate>(k);
                foreach (var cand in cohortCandidates)
                {
                    string[] tabs = cand.Tabs is { Length: > 0 }
                        ? cand.Tabs
                        : (fetchedTabs != null && fetchedTabs.TryGetValue(cand.Hwnd, out var lazyTabs)
                            ? lazyTabs
                            : Array.Empty<string>());

                    liveCandidates.Add(new LiveCandidate(cand, tabs));
                }

                // 2. Cohort Caption Decomposition (Delimiter & Boilerplate IDF)
                var savedCandidates = cohortRecords.Select(r => new SavedCandidate(r)).ToList();

                var savedSplitSegs = savedCandidates.Select(s =>
                    s.Record.WindowTitle.Split(Delimiters, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                ).ToList();

                var liveSplitSegs = liveCandidates.Select(l =>
                    l.Live.Title.Split(Delimiters, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                ).ToList();

                var boilerplateSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    procName,
                    procBase
                };

                if (m > 1)
                {
                    var commonToAllSaved = new HashSet<string>(savedSplitSegs[0], StringComparer.OrdinalIgnoreCase);
                    for (int i = 1; i < m; i++)
                    {
                        commonToAllSaved.IntersectWith(savedSplitSegs[i]);
                    }

                    foreach (string seg in commonToAllSaved)
                    {
                        boilerplateSet.Add(seg);
                    }
                }

                for (int i = 0; i < m; i++)
                {
                    foreach (string seg in savedSplitSegs[i])
                    {
                        if (!boilerplateSet.Contains(seg) &&
                            !savedCandidates[i].NonBoilerplateSegments.Contains(seg, StringComparer.OrdinalIgnoreCase))
                        {
                            savedCandidates[i].NonBoilerplateSegments.Add(seg);
                        }
                    }
                }

                for (int j = 0; j < k; j++)
                {
                    foreach (string seg in liveSplitSegs[j])
                    {
                        if (!boilerplateSet.Contains(seg) &&
                            !liveCandidates[j].NonBoilerplateSegments.Contains(seg, StringComparer.OrdinalIgnoreCase))
                        {
                            liveCandidates[j].NonBoilerplateSegments.Add(seg);
                        }
                    }
                }

                var savedSegCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var sc in savedCandidates)
                {
                    foreach (string seg in sc.NonBoilerplateSegments)
                    {
                        savedSegCounts[seg] = savedSegCounts.GetValueOrDefault(seg, 0) + 1;
                    }
                }

                var liveSegCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var lc in liveCandidates)
                {
                    foreach (string seg in lc.NonBoilerplateSegments)
                    {
                        liveSegCounts[seg] = liveSegCounts.GetValueOrDefault(seg, 0) + 1;
                    }
                }

                // Effective Tab Sets (tracking actual UIA tabs separately from caption segments)
                for (int i = 0; i < m; i++)
                {
                    var sc = savedCandidates[i];
                    if (sc.Record.Tabs != null)
                    {
                        foreach (string tab in sc.Record.Tabs)
                        {
                            string norm = NormalizeTab(tab, procName, procBase);
                            if (!string.IsNullOrEmpty(norm))
                            {
                                sc.NormalizedTabs.Add(norm);
                                sc.EffectiveTabs.Add(norm);
                            }
                        }
                    }

                    foreach (string seg in sc.NonBoilerplateSegments)
                    {
                        sc.EffectiveTabs.Add(seg);
                    }
                }

                for (int j = 0; j < k; j++)
                {
                    var lc = liveCandidates[j];
                    foreach (string tab in lc.Tabs)
                    {
                        string norm = NormalizeTab(tab, procName, procBase);
                        if (!string.IsNullOrEmpty(norm))
                        {
                            lc.NormalizedTabs.Add(norm);
                            lc.EffectiveTabs.Add(norm);
                        }
                    }

                    foreach (string seg in lc.NonBoilerplateSegments)
                    {
                        lc.EffectiveTabs.Add(seg);
                    }
                }

                // 3. Score Matrix & Allowed Mask Construction
                double[,] scores = new double[m, k];
                bool[,] allowed = new bool[m, k];
                var candidateDecisions = new (MatchTier Tier, MatchConfidence Confidence, string Reason, MatchScoreBreakdown Breakdown)[m, k];

                for (int i = 0; i < m; i++)
                {
                    var r = savedCandidates[i];

                    double[] geomScores = new double[k];
                    for (int j = 0; j < k; j++)
                    {
                        var w = liveCandidates[j].Live;
                        double showCmd = (r.Record.ShowCmd == w.Placement.ShowCmd) ? 10.0 : 0.0;
                        double sizeDiff = Math.Abs(r.Record.Width - w.ContextualBounds.Width) + Math.Abs(r.Record.Height - w.ContextualBounds.Height);
                        double sizeSim = Math.Max(0.0, 1.0 - sizeDiff / 1000.0) * 25.0;
                        double posDiff = Math.Abs(r.Record.X - w.ContextualBounds.Left) + Math.Abs(r.Record.Y - w.ContextualBounds.Top);
                        double posSim = Math.Max(0.0, 1.0 - posDiff / 2000.0) * 15.0;
                        geomScores[j] = showCmd + sizeSim + posSim;
                    }

                    double geomMean = geomScores.Average();
                    double geomVariance = 0.0;
                    for (int j = 0; j < k; j++)
                    {
                        double diff = geomScores[j] - geomMean;
                        geomVariance += diff * diff;
                    }
                    geomVariance /= k;
                    bool geomDistinguishes = (k > 1) && (geomVariance >= 1e-4);

                    for (int j = 0; j < k; j++)
                    {
                        var w = liveCandidates[j];

                        // Tier 1: Exact Caption Match (+100000.0)
                        double titleScore = string.Equals(r.Record.WindowTitle, w.Live.Title, StringComparison.Ordinal)
                            ? 100000.0
                            : 0.0;

                        // Tier 2: Unique Cohort Workspace Anchor (+10000.0) / Caption Overlap (0..500.0)
                        double anchorScore = 0.0;
                        bool isUniqueAnchor = false;

                        var commonSegs = r.NonBoilerplateSegments
                            .Where(seg => w.NonBoilerplateSegments.Contains(seg, StringComparer.OrdinalIgnoreCase))
                            .ToList();

                        foreach (string seg in commonSegs)
                        {
                            if (savedSegCounts.GetValueOrDefault(seg, 0) == 1 &&
                                liveSegCounts.GetValueOrDefault(seg, 0) == 1)
                            {
                                isUniqueAnchor = true;
                                break;
                            }
                        }

                        if (isUniqueAnchor)
                        {
                            anchorScore = 10000.0;
                        }
                        else
                        {
                            int unionCount = r.NonBoilerplateSegments
                                .Union(w.NonBoilerplateSegments, StringComparer.OrdinalIgnoreCase)
                                .Count();

                            if (unionCount > 0)
                            {
                                double jaccard = (double)commonSegs.Count / unionCount;
                                anchorScore = jaccard * 500.0;
                            }
                        }

                        // Tier 3: Background Tab Overlap (0..1000.0), gated on actual UIA tab presence
                        double tabScore = 0.0;
                        if ((r.NormalizedTabs.Count > 0 || w.NormalizedTabs.Count > 0) &&
                            r.EffectiveTabs.Count > 0 && w.EffectiveTabs.Count > 0)
                        {
                            var commonEffective = r.EffectiveTabs
                                .Intersect(w.EffectiveTabs, StringComparer.OrdinalIgnoreCase)
                                .ToList();

                            bool hasRealTabIntersection = commonEffective.Any(t =>
                                r.NormalizedTabs.Contains(t) || w.NormalizedTabs.Contains(t));

                            if (commonEffective.Count > 0 && hasRealTabIntersection)
                            {
                                double overlap = (double)commonEffective.Count / Math.Min(r.EffectiveTabs.Count, w.EffectiveTabs.Count);
                                double jaccardTabs = (double)commonEffective.Count / r.EffectiveTabs
                                    .Union(w.EffectiveTabs, StringComparer.OrdinalIgnoreCase)
                                    .Count();

                                tabScore = (0.6 * overlap + 0.4 * jaccardTabs) * 1000.0;
                            }
                        }

                        // Tier 4: Virtual Desktop Residence (+200.0)
                        double desktopScore = (r.Record.DesktopId != Guid.Empty && r.Record.DesktopId == w.Live.DesktopId)
                            ? 200.0
                            : 0.0;

                        // Tier 5: Contextual Geometry Similarity (0..50.0)
                        double geomScore = geomScores[j];

                        // Tier 6: Relative Z-Order Alignment (0..5.0) + non-gating ClassName tie-break (+8.0)
                        double orderSim = 5.0 * (1.0 - Math.Abs((double)i / Math.Max(1, m) - (double)j / Math.Max(1, k)));
                        bool classMatched =
                            !string.IsNullOrEmpty(r.Record.ClassName) &&
                            !string.IsNullOrEmpty(w.Live.ClassName) &&
                            string.Equals(r.Record.ClassName, w.Live.ClassName, StringComparison.OrdinalIgnoreCase);
                        double classTieBreak = classMatched ? 8.0 : 0.0;

                        double totalScore = titleScore + anchorScore + tabScore + desktopScore + geomScore + orderSim + classTieBreak;
                        scores[i, j] = Math.Max(0.0, totalScore);

                        var breakdown = new MatchScoreBreakdown(
                            Title: titleScore,
                            Anchor: anchorScore,
                            Tab: tabScore,
                            Desktop: desktopScore,
                            Geometry: geomScore,
                            Order: orderSim + classTieBreak,
                            ClassMatched: classMatched);

                        bool hasIdentityOrDesktopSignal =
                            titleScore > 0.0 ||
                            anchorScore > 0.0 ||
                            tabScore > 0.0 ||
                            desktopScore > 0.0;

                        allowed[i, j] = !isMultiInstance || options.BestEffort || hasIdentityOrDesktopSignal;

                        if (titleScore >= 100000.0)
                        {
                            candidateDecisions[i, j] = (MatchTier.ExactTitle, MatchConfidence.High, "Pass 2 (Bipartite: Exact Title)", breakdown);
                        }
                        else if (isUniqueAnchor)
                        {
                            candidateDecisions[i, j] = (MatchTier.WorkspaceAnchor, MatchConfidence.High, "Pass 2 (Bipartite: Workspace Anchor)", breakdown);
                        }
                        else if (tabScore > 0.0 && tabScore >= anchorScore)
                        {
                            candidateDecisions[i, j] = (MatchTier.TabOverlap, MatchConfidence.High, "Pass 2 (Bipartite: Tab Overlap)", breakdown);
                        }
                        else if (anchorScore > 0.0)
                        {
                            candidateDecisions[i, j] = (MatchTier.CaptionOverlap, MatchConfidence.Medium, "Pass 2 (Bipartite: Caption Overlap)", breakdown);
                        }
                        else if (desktopScore > 0.0)
                        {
                            candidateDecisions[i, j] = (MatchTier.DesktopAffinity, MatchConfidence.Medium, "Pass 2 (Bipartite: Desktop Affinity)", breakdown);
                        }
                        else if (!isMultiInstance)
                        {
                            candidateDecisions[i, j] = (MatchTier.SingleInstanceFallback, MatchConfidence.High, "Pass 2 (Bipartite: Single-Instance Fallback)", breakdown);
                        }
                        else if (geomScore > 0.0 && geomDistinguishes)
                        {
                            candidateDecisions[i, j] = (MatchTier.Geometry, MatchConfidence.Low, "Pass 2 (Bipartite: Geometry)", breakdown);
                        }
                        else
                        {
                            candidateDecisions[i, j] = (MatchTier.OrderFallback, MatchConfidence.Low, "Pass 2 (Bipartite: Order Fallback)", breakdown);
                        }
                    }
                }

                // 4. Solve via Kuhn-Munkres with multi-instance gating
                int[] assignments = HungarianSolver.SolveMaxWeight(scores, allowed);

                for (int i = 0; i < m; i++)
                {
                    int col = assignments[i];
                    if (col >= 0 && col < k)
                    {
                        var matched = liveCandidates[col].Live;
                        var (tier, confidence, reason, breakdown) = candidateDecisions[i, col];
                        int targetId = savedCandidates[i].Record.TargetId;

                        result.Decisions[targetId] = new MatchDecision(
                            targetId,
                            matched.Hwnd,
                            tier,
                            confidence,
                            scores[i, col],
                            reason,
                            ShouldStampToken: confidence == MatchConfidence.High,
                            Breakdown: breakdown);

                        unallocatedCandidates.Remove(matched);
                    }
                }
            }

            foreach (var rec in windowsToRestore)
            {
                if (!result.Decisions.ContainsKey(rec.TargetId))
                {
                    int totalLiveForProc = totalLiveByProc.GetValueOrDefault(rec.ProcessName, 0);
                    int remainingLiveForProc = unallocatedCandidates.Count(c =>
                        c.ProcessName.Equals(rec.ProcessName, StringComparison.OrdinalIgnoreCase));

                    string note;
                    if (totalLiveForProc == 0)
                    {
                        note = "No open windows found for this process.";
                    }
                    else if (remainingLiveForProc == 0)
                    {
                        note = $"All {totalLiveForProc} open window(s) for this process were claimed by other targets.";
                    }
                    else if (IsMultiInstance(rec.ProcessName) && !options.BestEffort)
                    {
                        note = $"Multi-instance safety cutoff: {remainingLiveForProc} remaining window(s) had zero title, anchor, tab, or desktop signal (pass --best-effort for geometry fallback).";
                    }
                    else
                    {
                        note = "No available candidate window matched.";
                    }

                    result.Decisions[rec.TargetId] = new MatchDecision(
                        rec.TargetId,
                        null,
                        MatchTier.Unmatched,
                        MatchConfidence.None,
                        0.0,
                        "Not Found",
                        ShouldStampToken: false,
                        Breakdown: null,
                        DiagnosticNote: note);
                }
            }

            return result;
        }

        private static string NormalizeTab(string tab, string procName, string procBase)
        {
            string t = tab.Trim();
            foreach (string delim in Delimiters)
            {
                string suffix1 = delim + procName;
                if (t.EndsWith(suffix1, StringComparison.OrdinalIgnoreCase))
                {
                    t = t[..^suffix1.Length].Trim();
                }

                string suffix2 = delim + procBase;
                if (t.EndsWith(suffix2, StringComparison.OrdinalIgnoreCase))
                {
                    t = t[..^suffix2.Length].Trim();
                }
            }
            return t;
        }

        private sealed class LiveCandidate
        {
            public LiveWindow Live { get; }
            public string[] Tabs { get; }
            public List<string> NonBoilerplateSegments { get; } = new();
            public HashSet<string> NormalizedTabs { get; } = new(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> EffectiveTabs { get; } = new(StringComparer.OrdinalIgnoreCase);

            public LiveCandidate(LiveWindow live, string[] tabs)
            {
                Live = live;
                Tabs = tabs;
            }
        }

        private sealed class SavedCandidate
        {
            public WindowRecord Record { get; }
            public List<string> NonBoilerplateSegments { get; } = new();
            public HashSet<string> NormalizedTabs { get; } = new(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> EffectiveTabs { get; } = new(StringComparer.OrdinalIgnoreCase);

            public SavedCandidate(WindowRecord record)
            {
                Record = record;
            }
        }
    }
}
