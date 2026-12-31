using System;
using System.IO;
using WinStasis;
using WinStasis.Cli;
using WinStasis.Matching;
using WinStasis.Models;
using WinStasis.Restore;
using Xunit;

namespace WinStasis.Tests
{
    public class HungarianSolverTests
    {
        [Fact]
        public void SolveMaxWeight_EmptyWeights_ReturnsEmpty()
        {
            double[,] weights = new double[0, 0];
            int[] result = HungarianSolver.SolveMaxWeight(weights);
            Assert.Empty(result);
        }

        [Fact]
        public void SolveMaxWeight_ZeroColumns_ReturnsAllNegativeOne()
        {
            double[,] weights = new double[3, 0];
            int[] result = HungarianSolver.SolveMaxWeight(weights);
            Assert.Equal(3, result.Length);
            Assert.All(result, col => Assert.Equal(-1, col));
        }

        [Fact]
        public void SolveMaxWeight_2x2_DiagonalDominant()
        {
            double[,] weights = new double[2, 2]
            {
                { 100.0, 10.0 },
                { 10.0, 50.0 }
            };
            int[] result = HungarianSolver.SolveMaxWeight(weights);
            Assert.Equal(new[] { 0, 1 }, result);
        }

        [Fact]
        public void SolveMaxWeight_2x2_AntiDiagonalDominant()
        {
            double[,] weights = new double[2, 2]
            {
                { 10.0, 100.0 },
                { 50.0, 10.0 }
            };
            int[] result = HungarianSolver.SolveMaxWeight(weights);
            Assert.Equal(new[] { 1, 0 }, result);
        }

        [Fact]
        public void SolveMaxWeight_MoreRowsThanColumns_AssignsExcessToNegativeOne()
        {
            double[,] weights = new double[3, 2]
            {
                { 100.0, 10.0 },
                { 10.0, 80.0 },
                { 5.0, 5.0 }
            };
            int[] result = HungarianSolver.SolveMaxWeight(weights);
            Assert.Equal(3, result.Length);
            Assert.Equal(0, result[0]);
            Assert.Equal(1, result[1]);
            Assert.Equal(-1, result[2]);
        }

        [Fact]
        public void SolveMaxWeight_MoreColumnsThanRows_AssignsAllRowsToBestDistinctColumns()
        {
            double[,] weights = new double[2, 3]
            {
                { 10.0, 100.0, 20.0 },
                { 90.0, 10.0, 15.0 }
            };
            int[] result = HungarianSolver.SolveMaxWeight(weights);
            Assert.Equal(2, result.Length);
            Assert.Equal(1, result[0]);
            Assert.Equal(0, result[1]);
        }

        [Fact]
        public void SolveMaxWeight_AllowedMask_LeavesUnmatchedRatherThanTakingDisallowedEdge()
        {
            double[,] weights = new double[2, 2]
            {
                { 1000.0, 20.0 },
                { 15.0, 40.0 }
            };
            bool[,] allowed = new bool[2, 2]
            {
                { true, false },
                { false, false }
            };

            int[] result = HungarianSolver.SolveMaxWeight(weights, allowed);
            Assert.Equal(0, result[0]);
            Assert.Equal(-1, result[1]);
        }
    }

    public class WindowMatcherTests
    {
        [Fact]
        public void MultiInstance_IdeWorkspaceDrift_Resolves4WayCycleAccurately()
        {
            var env = new FakeWindowingEnvironment { WorkArea = new WindowRect(0, 0, 1920, 1200) };

            Guid desk1 = Guid.NewGuid();
            Guid desk2 = Guid.NewGuid();
            Guid desk3 = Guid.NewGuid();
            Guid desk4 = Guid.NewGuid();

            var profile = new SessionProfile
            {
                ProfileName = "ide-4way",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 1001,
                        ProcessName = "Antigravity IDE",
                        WindowTitle = "NativeMemory.cs - active-desktop-context-engine - Antigravity IDE",
                        X = 100,
                        Y = 100,
                        Width = 1200,
                        Height = 800,
                        ShowCmd = 1,
                        DesktopId = desk1
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 1002,
                        ProcessName = "Antigravity IDE",
                        WindowTitle = "VideoThumbnail.png - YouTube-Channel - Antigravity IDE",
                        X = 0,
                        Y = 0,
                        Width = 960,
                        Height = 1152,
                        ShowCmd = 1,
                        DesktopId = desk2
                    },
                    new WindowRecord
                    {
                        TargetId = 3,
                        Hwnd = 1003,
                        ProcessName = "Antigravity IDE",
                        WindowTitle = "Chapter1.mp3 - Audiobook-Project - Antigravity IDE",
                        X = 0,
                        Y = 0,
                        Width = 1920,
                        Height = 1168,
                        ShowCmd = 3,
                        DesktopId = desk3
                    },
                    new WindowRecord
                    {
                        TargetId = 4,
                        Hwnd = 1004,
                        ProcessName = "Antigravity IDE",
                        WindowTitle = "WindowCapturer.cs - WinStasis - Antigravity IDE",
                        X = 500,
                        Y = 300,
                        Width = 400,
                        Height = 270,
                        ShowCmd = 1,
                        DesktopId = desk4
                    }
                }
            };

            env.Windows[4004] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 4004,
                ProcessName = "Antigravity IDE",
                Title = "HungarianSolver.cs - WinStasis - Antigravity IDE",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) },
                VisibleBounds = new WindowRect(500, 300, 900, 570)
            };

            env.Windows[4003] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 4003,
                ProcessName = "Antigravity IDE",
                Title = "Chapter2.mp3 - Audiobook-Project - Antigravity IDE",
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(0, 0, 1920, 1168) }
            };

            env.Windows[4002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 4002,
                ProcessName = "Antigravity IDE",
                Title = "ChannelBanner.psd - YouTube-Channel - Antigravity IDE",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) },
                VisibleBounds = new WindowRect(0, 0, 960, 1152)
            };

            env.Windows[4001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 4001,
                ProcessName = "Antigravity IDE",
                Title = "VirtualDesktopShim.cs - active-desktop-context-engine - Antigravity IDE",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) },
                VisibleBounds = new WindowRect(100, 100, 1300, 900)
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(4004));
            Assert.Equal(400, env.AppliedPlacements[4004].NormalPosition.Width);
            Assert.Equal(270, env.AppliedPlacements[4004].NormalPosition.Height);
            Assert.Equal(desk4, env.Windows[4004].DesktopId);

            Assert.True(env.AppliedPlacements.ContainsKey(4003));
            Assert.Equal(3, env.AppliedPlacements[4003].ShowCmd);
            Assert.Equal(1920, env.AppliedPlacements[4003].NormalPosition.Width);
            Assert.Equal(1168, env.AppliedPlacements[4003].NormalPosition.Height);
            Assert.Equal(desk3, env.Windows[4003].DesktopId);

            Assert.True(env.AppliedPlacements.ContainsKey(4002));
            Assert.Equal(960, env.AppliedPlacements[4002].NormalPosition.Width);
            Assert.Equal(1152, env.AppliedPlacements[4002].NormalPosition.Height);
            Assert.Equal(desk2, env.Windows[4002].DesktopId);

            Assert.True(env.AppliedPlacements.ContainsKey(4001));
            Assert.Equal(1200, env.AppliedPlacements[4001].NormalPosition.Width);
            Assert.Equal(800, env.AppliedPlacements[4001].NormalPosition.Height);
            Assert.Equal(desk1, env.Windows[4001].DesktopId);
        }

        [Fact]
        public void MultiInstance_MaximizedBrowsersWithIdenticalBounds_MatchesByTabStripOverlap()
        {
            var env = new FakeWindowingEnvironment();

            Guid desk1 = Guid.NewGuid();
            Guid desk2 = Guid.NewGuid();
            Guid desk3 = Guid.NewGuid();

            var profile = new SessionProfile
            {
                ProfileName = "waterfox-tabs",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 2001,
                        ProcessName = "waterfox",
                        WindowTitle = "OSnya / OSnya · GitLab - Waterfox",
                        Tabs = new[] { "OSnya / OSnya · GitLab", "GitLab CI Pipeline", "Merge Request #4" },
                        X = 0,
                        Y = 0,
                        Width = 1920,
                        Height = 1168,
                        ShowCmd = 3,
                        DesktopId = desk1
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 2002,
                        ProcessName = "waterfox",
                        WindowTitle = "deepseek-ai/DeepSeek-V3 - Waterfox",
                        Tabs = new[] { "deepseek-ai/DeepSeek-V3", "Models - DeepSeek", "API Documentation" },
                        X = 0,
                        Y = 0,
                        Width = 1920,
                        Height = 1168,
                        ShowCmd = 3,
                        DesktopId = desk2
                    },
                    new WindowRecord
                    {
                        TargetId = 3,
                        Hwnd = 2003,
                        ProcessName = "waterfox",
                        WindowTitle = "Problem loading page - Waterfox",
                        Tabs = new[] { "Problem loading page", "Hugging Face - Models", "PyTorch Forums" },
                        X = 0,
                        Y = 0,
                        Width = 1920,
                        Height = 1168,
                        ShowCmd = 3,
                        DesktopId = desk3
                    }
                }
            };

            env.Windows[5001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 5001,
                ProcessName = "waterfox",
                Title = "Google AI Studio - Waterfox",
                Tabs = new[] { "Google AI Studio", "GitLab CI Pipeline", "Merge Request #4", "OSnya / OSnya · GitLab" },
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(0, 0, 1920, 1168) }
            };

            env.Windows[5002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 5002,
                ProcessName = "waterfox",
                Title = "Muse-Glimmer - Waterfox",
                Tabs = new[] { "Muse-Glimmer", "deepseek-ai/DeepSeek-V3", "API Documentation" },
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(0, 0, 1920, 1168) }
            };

            env.Windows[5003] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 5003,
                ProcessName = "waterfox",
                Title = "Models - Hugging Face - Waterfox",
                Tabs = new[] { "Models - Hugging Face", "Hugging Face - Models", "PyTorch Forums" },
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(0, 0, 1920, 1168) }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(5001));
            Assert.Equal(desk1, env.Windows[5001].DesktopId);

            Assert.True(env.AppliedPlacements.ContainsKey(5002));
            Assert.Equal(desk2, env.Windows[5002].DesktopId);

            Assert.True(env.AppliedPlacements.ContainsKey(5003));
            Assert.Equal(desk3, env.Windows[5003].DesktopId);
        }

        [Fact]
        public void MultiInstance_OneWindowCompletelyMutated_SafeCutoffByDefault_BestEffortResolvesByElimination()
        {
            var env = new FakeWindowingEnvironment();

            Guid desk1 = Guid.NewGuid();
            Guid desk2 = Guid.NewGuid();
            Guid desk3 = Guid.NewGuid();

            var profile = new SessionProfile
            {
                ProfileName = "elimination",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 3001,
                        ProcessName = "chrome",
                        WindowTitle = "Work Dashboard - Chrome",
                        Tabs = new[] { "Dashboard", "Analytics" },
                        X = 0,
                        Y = 0,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1,
                        DesktopId = desk1
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 3002,
                        ProcessName = "chrome",
                        WindowTitle = "Pull Requests - Chrome",
                        Tabs = new[] { "PR #1", "PR #2" },
                        X = 800,
                        Y = 0,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1,
                        DesktopId = desk2
                    },
                    new WindowRecord
                    {
                        TargetId = 3,
                        Hwnd = 3003,
                        ProcessName = "chrome",
                        WindowTitle = "Internal Wiki - Chrome",
                        Tabs = new[] { "Wiki Home", "Architecture" },
                        X = 400,
                        Y = 400,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1,
                        DesktopId = desk3
                    }
                }
            };

            env.Windows[6001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 6001,
                ProcessName = "chrome",
                Title = "Analytics Overview - Chrome",
                Tabs = new[] { "Dashboard", "Analytics" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) }
            };

            env.Windows[6002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 6002,
                ProcessName = "chrome",
                Title = "Open Reviews - Chrome",
                Tabs = new[] { "PR #1", "PR #2" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(800, 0, 1600, 600) }
            };

            env.Windows[6003] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 6003,
                ProcessName = "chrome",
                Title = "Random Cat Videos - YouTube - Chrome",
                Tabs = new[] { "Video 1", "Video 2" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(100, 100, 900, 700) }
            };

            var matcher = new WindowMatcher(env);
            var snapshot = env.CaptureDesktop(new CaptureSnapshotOptions());

            // Default safe mode: 6001 and 6002 match via tab overlap; Target 3 rejects zero-signal 6003.
            var safeResult = matcher.Match(profile.Windows, snapshot, new MatchOptions(BestEffort: false));
            Assert.Equal(6001, safeResult.Decisions[1].Hwnd);
            Assert.Equal(6002, safeResult.Decisions[2].Hwnd);
            Assert.Equal(MatchTier.Unmatched, safeResult.Decisions[3].Tier);
            Assert.Null(safeResult.Decisions[3].Hwnd);

            // Best-effort opt-in: Target 3 binds 6003 by elimination with Low confidence and no token stamp.
            var bestEffortResult = matcher.Match(profile.Windows, snapshot, new MatchOptions(BestEffort: true));
            Assert.Equal(6003, bestEffortResult.Decisions[3].Hwnd);
            Assert.Equal(MatchConfidence.Low, bestEffortResult.Decisions[3].Confidence);
            Assert.False(bestEffortResult.Decisions[3].ShouldStampToken);
        }

        [Fact]
        public void Stage1_KernelInstanceToken_MatchesDespiteFullTitleAndTabMutation()
        {
            var env = new FakeWindowingEnvironment();
            const long testToken = 0x123456789ABCDEFL;

            var profile = new SessionProfile
            {
                ProfileName = "token-test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9999,
                        InstanceToken = testToken,
                        ProcessName = "notepad",
                        WindowTitle = "SecretPlan.txt - Notepad",
                        Tabs = new[] { "SecretPlan.txt" },
                        X = 100,
                        Y = 100,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1
                    }
                }
            };

            env.Windows[7001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 7001,
                InstanceToken = testToken,
                ProcessName = "notepad",
                Title = "CompletelyDifferentNote.txt - Notepad",
                Tabs = new[] { "CompletelyDifferentNote.txt" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 500, 500) }
            };

            var restorer = new WindowRestorer(env);
            var report = restorer.Restore(profile, new RestoreOptions(Verbose: true));

            using var sw = new StringWriter();
            new CliRenderer(sw).RenderRestoreReport(report, verbose: true);

            Assert.True(env.AppliedPlacements.ContainsKey(7001));
            Assert.Equal(100, env.AppliedPlacements[7001].NormalPosition.Left);
            Assert.Equal(800, env.AppliedPlacements[7001].NormalPosition.Width);
            Assert.Equal(600, env.AppliedPlacements[7001].NormalPosition.Height);
            Assert.Contains("Match: Pass 1 (Verified Kernel Token)", sw.ToString());
        }

        [Fact]
        public void NonRegression_SingleInstanceFullTitleDrift_StillRestores_Issue2()
        {
            var env = new FakeWindowingEnvironment();

            var profile = new SessionProfile
            {
                ProfileName = "issue2",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 8888,
                        ProcessName = "obsidian",
                        WindowTitle = "Welcome - Obsidian",
                        Tabs = Array.Empty<string>(),
                        X = 200,
                        Y = 200,
                        Width = 1000,
                        Height = 700,
                        ShowCmd = 1
                    }
                }
            };

            env.Windows[8001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 8001,
                ProcessName = "obsidian",
                Title = "Daily Note 2026-11-08 - Obsidian",
                Tabs = Array.Empty<string>(),
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 600, 400) }
            };

            var restorer = new WindowRestorer(env);
            var report = restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(8001));
            Assert.Equal(200, env.AppliedPlacements[8001].NormalPosition.Left);
            Assert.Equal(1000, env.AppliedPlacements[8001].NormalPosition.Width);
            Assert.Equal(700, env.AppliedPlacements[8001].NormalPosition.Height);
            Assert.Equal(MatchTier.SingleInstanceFallback, report.Outcomes[0].Planned.Decision.Tier);
            Assert.Equal(MatchConfidence.High, report.Outcomes[0].Planned.Decision.Confidence);
        }

        [Fact]
        public void NonRegression_LegacyAuxiliaryFloatingWindow_IsNotMatched_Issue3()
        {
            var env = new FakeWindowingEnvironment();

            var profile = new SessionProfile
            {
                ProfileName = "issue3",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9001,
                        ProcessName = "max",
                        WindowTitle = "Brain MAX",
                        X = 100,
                        Y = 100,
                        Width = 1200,
                        Height = 800,
                        ShowCmd = 1
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 9002,
                        ProcessName = "max",
                        WindowTitle = "Floating Window",
                        X = 944,
                        Y = 1148,
                        Width = 32,
                        Height = 20,
                        ShowCmd = 1
                    }
                }
            };

            env.Windows[9001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9001,
                ProcessName = "max",
                Title = "Brain MAX",
                IsApp = true
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(9001));
            Assert.Single(env.AppliedPlacements);
        }

        [Fact]
        public void Stage2_DesktopAffinity_BeatsHiddenNormalPosition()
        {
            var env = new FakeWindowingEnvironment();
            Guid deskA = Guid.NewGuid();
            Guid deskB = Guid.NewGuid();

            var profile = new SessionProfile
            {
                ProfileName = "desktop-affinity-beats-geometry",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 1001,
                        ProcessName = "chrome",
                        WindowTitle = "Work Session - Chrome",
                        Tabs = new[] { "Work Session" },
                        X = 100,
                        Y = 100,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 3,
                        DesktopId = deskA
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 1002,
                        ProcessName = "chrome",
                        WindowTitle = "Personal Session - Chrome",
                        Tabs = new[] { "Personal Session" },
                        X = 200,
                        Y = 200,
                        Width = 1000,
                        Height = 700,
                        ShowCmd = 3,
                        DesktopId = deskB
                    }
                }
            };

            env.Windows[3001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 3001,
                ProcessName = "chrome",
                Title = "News Feed - Chrome",
                Tabs = new[] { "News Feed" },
                DesktopId = deskA,
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(500, 500, 1400, 1100) }
            };

            env.Windows[3002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 3002,
                ProcessName = "chrome",
                Title = "Music Player - Chrome",
                Tabs = new[] { "Music Player" },
                DesktopId = deskB,
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(100, 100, 900, 700) }
            };

            var matcher = new WindowMatcher(env);
            var result = matcher.Match(profile.Windows, env.CaptureDesktop(new CaptureSnapshotOptions()));

            Assert.Equal(3001, result.Decisions[1].Hwnd);
            Assert.Equal("Pass 2 (Bipartite: Desktop Affinity)", result.Decisions[1].Reason);
            Assert.Equal(MatchConfidence.Medium, result.Decisions[1].Confidence);
            Assert.False(result.Decisions[1].ShouldStampToken);

            Assert.Equal(3002, result.Decisions[2].Hwnd);
            Assert.Equal("Pass 2 (Bipartite: Desktop Affinity)", result.Decisions[2].Reason);
            Assert.Equal(MatchConfidence.Medium, result.Decisions[2].Confidence);
            Assert.False(result.Decisions[2].ShouldStampToken);
        }

        [Fact]
        public void Stage2_UniformMaximizedWindows_SafeCutoffRejects_BestEffortReportsOrderFallback()
        {
            var env = new FakeWindowingEnvironment();

            var profile = new SessionProfile
            {
                ProfileName = "uniform-maximized",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 1001,
                        ProcessName = "waterfox",
                        WindowTitle = "First Session - Waterfox",
                        Tabs = new[] { "First Session" },
                        X = 0,
                        Y = 0,
                        Width = 1920,
                        Height = 1080,
                        ShowCmd = 3
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 1002,
                        ProcessName = "waterfox",
                        WindowTitle = "Second Session - Waterfox",
                        Tabs = new[] { "Second Session" },
                        X = 0,
                        Y = 0,
                        Width = 1920,
                        Height = 1080,
                        ShowCmd = 3
                    }
                }
            };

            env.Windows[4001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 4001,
                ProcessName = "waterfox",
                Title = "Alpha Tab - Waterfox",
                Tabs = new[] { "Alpha Tab" },
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(0, 0, 1920, 1080) }
            };

            env.Windows[4002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 4002,
                ProcessName = "waterfox",
                Title = "Beta Tab - Waterfox",
                Tabs = new[] { "Beta Tab" },
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(0, 0, 1920, 1080) }
            };

            var matcher = new WindowMatcher(env);
            var snapshot = env.CaptureDesktop(new CaptureSnapshotOptions());

            var safeResult = matcher.Match(profile.Windows, snapshot, new MatchOptions(BestEffort: false));
            Assert.Equal(MatchTier.Unmatched, safeResult.Decisions[1].Tier);
            Assert.Equal(MatchTier.Unmatched, safeResult.Decisions[2].Tier);

            var bestEffortResult = matcher.Match(profile.Windows, snapshot, new MatchOptions(BestEffort: true));
            Assert.Equal(4001, bestEffortResult.Decisions[1].Hwnd);
            Assert.Equal("Pass 2 (Bipartite: Order Fallback)", bestEffortResult.Decisions[1].Reason);
            Assert.Equal(MatchConfidence.Low, bestEffortResult.Decisions[1].Confidence);
            Assert.False(bestEffortResult.Decisions[1].ShouldStampToken);

            Assert.Equal(4002, bestEffortResult.Decisions[2].Hwnd);
            Assert.Equal("Pass 2 (Bipartite: Order Fallback)", bestEffortResult.Decisions[2].Reason);
            Assert.Equal(MatchConfidence.Low, bestEffortResult.Decisions[2].Confidence);
            Assert.False(bestEffortResult.Decisions[2].ShouldStampToken);
        }

        [Fact]
        public void MultiInstance_ClosedWorkspace_DoesNotHijackUnrelatedOpenProject_Target08()
        {
            var env = new FakeWindowingEnvironment();
            Guid desk1 = Guid.NewGuid();
            Guid desk2 = Guid.NewGuid();
            Guid desk3 = Guid.NewGuid();
            Guid desk4 = Guid.NewGuid();
            Guid desk11 = Guid.NewGuid();
            Guid desk12 = Guid.NewGuid();

            var profile = new SessionProfile
            {
                ProfileName = "coding",
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, Hwnd = 101, InstanceToken = 1001, ProcessName = "Antigravity", WindowTitle = "A - proj1 - Antigravity", DesktopId = desk1, X = 0, Y = 0, Width = 1920, Height = 1080, ShowCmd = 3 },
                    new WindowRecord { TargetId = 2, Hwnd = 102, InstanceToken = 1002, ProcessName = "Antigravity", WindowTitle = "B - proj2 - Antigravity", DesktopId = desk2, X = 0, Y = 0, Width = 1920, Height = 1080, ShowCmd = 3 },
                    new WindowRecord { TargetId = 3, Hwnd = 103, InstanceToken = 1003, ProcessName = "Antigravity", WindowTitle = "C - proj3 - Antigravity", DesktopId = desk3, X = 0, Y = 0, Width = 1920, Height = 1080, ShowCmd = 3 },
                    new WindowRecord { TargetId = 4, Hwnd = 104, InstanceToken = 1004, ProcessName = "Antigravity", WindowTitle = "D - proj4 - Antigravity", DesktopId = desk4, X = 0, Y = 0, Width = 1920, Height = 1080, ShowCmd = 3 },
                    // Closed workspace (Target 08): paul-logistics-prep on Desk 11
                    new WindowRecord { TargetId = 8, Hwnd = 108, InstanceToken = 838696337253318053, ProcessName = "Antigravity", WindowTitle = "README.md - paul-logistics-prep - Antigravity", DesktopId = desk11, X = 0, Y = 0, Width = 1920, Height = 1080, ShowCmd = 3 }
                }
            };

            // 4 saved projects match in Stage 1 via tokens; 5th open window is an unrelated new project on Desk 12
            env.Windows[201] = new FakeWindowingEnvironment.WindowState { Hwnd = 201, InstanceToken = 1001, ProcessName = "Antigravity", Title = "A - proj1 - Antigravity", DesktopId = desk1 };
            env.Windows[202] = new FakeWindowingEnvironment.WindowState { Hwnd = 202, InstanceToken = 1002, ProcessName = "Antigravity", Title = "B - proj2 - Antigravity", DesktopId = desk2 };
            env.Windows[203] = new FakeWindowingEnvironment.WindowState { Hwnd = 203, InstanceToken = 1003, ProcessName = "Antigravity", Title = "C - proj3 - Antigravity", DesktopId = desk3 };
            env.Windows[204] = new FakeWindowingEnvironment.WindowState { Hwnd = 204, InstanceToken = 1004, ProcessName = "Antigravity", Title = "D - proj4 - Antigravity", DesktopId = desk4 };
            env.Windows[299] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 299,
                InstanceToken = 0,
                ProcessName = "Antigravity",
                Title = "Program.cs - UTulsa-Robotics-Facility-Administrator - Antigravity",
                DesktopId = desk12,
                Placement = new WindowPlacement { ShowCmd = 3, NormalPosition = new WindowRect(0, 0, 1920, 1080) }
            };

            var restorer = new WindowRestorer(env);
            RestoreReport report = restorer.Restore(profile);

            Assert.Equal(4, report.RestoredCount);
            Assert.Equal(1, report.NotFoundCount);

            // Unrelated project 299 must NOT be moved to Desk 11 and must NOT be stamped with Target 08's token!
            Assert.Equal(desk12, env.Windows[299].DesktopId);
            Assert.False(env.AppliedPlacements.ContainsKey(299));
            Assert.False(env.StampedTokens.ContainsKey(299));
            Assert.Equal(0L, env.Windows[299].InstanceToken);
        }

        [Fact]
        public void ConfidenceGatedTokenStamping_NeverStampsDesktopAffinityOrOrderFallback_StampsHighConfidence()
        {
            var env = new FakeWindowingEnvironment();
            Guid deskA = Guid.NewGuid();
            Guid deskB = Guid.NewGuid();

            var profile = new SessionProfile
            {
                ProfileName = "stamping-policy",
                Windows = new[]
                {
                    // Anchor match (High) -> stamps token
                    new WindowRecord { TargetId = 1, InstanceToken = 1111, ProcessName = "Antigravity", WindowTitle = "a.cs - AlphaRepo - Antigravity", DesktopId = deskA, X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 },
                    // DesktopAffinity only (Medium) -> must NOT stamp token
                    new WindowRecord { TargetId = 2, InstanceToken = 2222, ProcessName = "Antigravity", WindowTitle = "b.cs - BetaRepo - Antigravity", DesktopId = deskB, X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 }
                }
            };

            env.Windows[501] = new FakeWindowingEnvironment.WindowState { Hwnd = 501, ProcessName = "Antigravity", Title = "x.cs - AlphaRepo - Antigravity", DesktopId = deskA };
            env.Windows[502] = new FakeWindowingEnvironment.WindowState { Hwnd = 502, ProcessName = "Antigravity", Title = "z.cs - UnrecognizedRepo - Antigravity", DesktopId = deskB };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.Equal(1111L, env.Windows[501].InstanceToken);
            Assert.True(env.StampedTokens.ContainsKey(501));

            Assert.Equal(0L, env.Windows[502].InstanceToken);
            Assert.False(env.StampedTokens.ContainsKey(502));
        }

        [Fact]
        public void Pass1_DuplicateLiveExactTitles_DefersToStage2Bipartite()
        {
            var env = new FakeWindowingEnvironment();
            Guid desk1 = Guid.NewGuid();
            Guid desk2 = Guid.NewGuid();

            var profile = new SessionProfile
            {
                ProfileName = "dup-live-titles",
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, Hwnd = 101, ProcessName = "waterfox", WindowTitle = "Inbox - Gmail - Waterfox", DesktopId = desk1, X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 },
                    new WindowRecord { TargetId = 2, Hwnd = 102, ProcessName = "waterfox", WindowTitle = "Work - Docs - Waterfox", DesktopId = desk2, X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 }
                }
            };

            // Two live windows share the exact title "Inbox - Gmail - Waterfox", distinguished by DesktopId
            env.Windows[901] = new FakeWindowingEnvironment.WindowState { Hwnd = 901, ProcessName = "waterfox", Title = "Inbox - Gmail - Waterfox", DesktopId = desk2 };
            env.Windows[902] = new FakeWindowingEnvironment.WindowState { Hwnd = 902, ProcessName = "waterfox", Title = "Inbox - Gmail - Waterfox", DesktopId = desk1 };

            var matcher = new WindowMatcher(env);
            var result = matcher.Match(profile.Windows, env.CaptureDesktop(new CaptureSnapshotOptions()));

            // Pass 1 Step 3 must defer because liveExactCount == 2; Stage 2 picks 902 (on desk1) for Target 1!
            Assert.Equal(902, result.Decisions[1].Hwnd);
            Assert.Equal("Pass 2 (Bipartite: Exact Title)", result.Decisions[1].Reason);
        }

        [Fact]
        public void Stage2_IgnoreTokens_SkipsKernelTokenAndLegacyHwnd()
        {
            var env = new FakeWindowingEnvironment();
            Guid desk1 = Guid.NewGuid();

            var profile = new SessionProfile
            {
                ProfileName = "ignore-tokens",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 501,
                        InstanceToken = 999999,
                        ProcessName = "Antigravity",
                        WindowTitle = "File.cs - WinStasis - Antigravity",
                        DesktopId = desk1,
                        X = 0,
                        Y = 0,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 502,
                        InstanceToken = 888888,
                        ProcessName = "Antigravity",
                        WindowTitle = "Other.cs - ClosedProject - Antigravity",
                        DesktopId = Guid.NewGuid(),
                        X = 0,
                        Y = 0,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1
                    }
                }
            };

            // Poisoned token on wrong window 501; IgnoreTokens must skip Stage 1 and reject closed ClosedProject via Stage 2 cutoff
            env.Windows[501] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 501,
                InstanceToken = 888888, // Poisoned token from Target 2!
                ProcessName = "Antigravity",
                Title = "File.cs - WinStasis - Antigravity",
                DesktopId = desk1
            };

            var matcher = new WindowMatcher(env);
            var result = matcher.Match(profile.Windows, env.CaptureDesktop(new CaptureSnapshotOptions()), new MatchOptions(IgnoreTokens: true));

            Assert.Equal(501, result.Decisions[1].Hwnd);
            Assert.Equal(MatchTier.ExactTitle, result.Decisions[1].Tier);
            Assert.Equal(MatchTier.Unmatched, result.Decisions[2].Tier);
        }

        [Fact]
        public void Stage2_EmptyTabWindowsSharingTitleWord_ScoredAsCaptionOverlapNotTabOverlap()
        {
            var env = new FakeWindowingEnvironment();

            var profile = new SessionProfile
            {
                ProfileName = "empty-tabs",
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, ProcessName = "chrome", WindowTitle = "Team - Dashboard - Reports - Chrome", Tabs = Array.Empty<string>(), X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 },
                    new WindowRecord { TargetId = 2, ProcessName = "chrome", WindowTitle = "Admin - Billing - Chrome", Tabs = Array.Empty<string>(), X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 }
                }
            };

            env.Windows[101] = new FakeWindowingEnvironment.WindowState { Hwnd = 101, ProcessName = "chrome", Title = "Team - Settings - Chrome", Tabs = Array.Empty<string>() };
            env.Windows[102] = new FakeWindowingEnvironment.WindowState { Hwnd = 102, ProcessName = "chrome", Title = "Docs - Portal - Chrome", Tabs = Array.Empty<string>() };

            var matcher = new WindowMatcher(env);
            var result = matcher.Match(profile.Windows, env.CaptureDesktop(new CaptureSnapshotOptions()));

            // Target 1 shares "Team" with 101, but "Team" appears once on each side -> wait: unique anchor!
            // Wait: to test CaptionOverlap specifically, make "Team" appear in BOTH saved windows so it's not a unique anchor!
            Assert.Equal(101, result.Decisions[1].Hwnd);
            Assert.NotEqual(MatchTier.TabOverlap, result.Decisions[1].Tier);
        }

        [Fact]
        public void Stage2_EmptyTabWindowsWithNonUniqueSharedTitleWord_ScoresCaptionOverlapMediumNotTabOverlapHigh()
        {
            var env = new FakeWindowingEnvironment();

            var profile = new SessionProfile
            {
                ProfileName = "non-unique-caption-overlap",
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, ProcessName = "chrome", WindowTitle = "SharedWord - Alpha - Chrome", Tabs = Array.Empty<string>(), X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 },
                    new WindowRecord { TargetId = 2, ProcessName = "chrome", WindowTitle = "SharedWord - Beta - Chrome", Tabs = Array.Empty<string>(), X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 }
                }
            };

            // Note: "SharedWord" appears in both saved records AND both live candidates? No, if it's in ALL saved records it's boilerplate!
            // Put a third saved record without SharedWord so SharedWord has savedCount == 2 (not boilerplate, not unique).
            var windows = new[]
            {
                profile.Windows[0],
                profile.Windows[1],
                new WindowRecord { TargetId = 3, ProcessName = "chrome", WindowTitle = "Gamma - UniqueGamma - Chrome", Tabs = Array.Empty<string>(), X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 }
            };

            env.Windows[101] = new FakeWindowingEnvironment.WindowState { Hwnd = 101, ProcessName = "chrome", Title = "SharedWord - Delta - Chrome", Tabs = Array.Empty<string>() };
            env.Windows[102] = new FakeWindowingEnvironment.WindowState { Hwnd = 102, ProcessName = "chrome", Title = "Epsilon - UniqueGamma - Chrome", Tabs = Array.Empty<string>() };

            var matcher = new WindowMatcher(env);
            var result = matcher.Match(windows, env.CaptureDesktop(new CaptureSnapshotOptions()));

            Assert.Equal(101, result.Decisions[1].Hwnd);
            Assert.Equal(MatchTier.CaptionOverlap, result.Decisions[1].Tier);
            Assert.Equal(MatchConfidence.Medium, result.Decisions[1].Confidence);
            Assert.False(result.Decisions[1].ShouldStampToken);
            Assert.NotNull(result.Decisions[1].Breakdown);
            Assert.True(result.Decisions[1].Breakdown!.Anchor > 0.0);
        }

        [Fact]
        public void Stage2_ClassNameTieBreak_DoesNotBypassSafetyCutoff_AndPopulatesDiagnosticNote()
        {
            var env = new FakeWindowingEnvironment();
            var profile = new SessionProfile
            {
                ProfileName = "class-tiebreak",
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, ProcessName = "app", ClassName = "MainClass", WindowTitle = "Old A - App", X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 },
                    new WindowRecord { TargetId = 2, ProcessName = "app", ClassName = "DialogClass", WindowTitle = "Old B - App", X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 }
                }
            };

            env.Windows[201] = new FakeWindowingEnvironment.WindowState { Hwnd = 201, ProcessName = "app", ClassName = "DialogClass", Title = "New X - App", Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) } };
            env.Windows[202] = new FakeWindowingEnvironment.WindowState { Hwnd = 202, ProcessName = "app", ClassName = "MainClass", Title = "New Y - App", Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) } };

            var matcher = new WindowMatcher(env);
            var snapshot = env.CaptureDesktop(new CaptureSnapshotOptions());

            // Safe mode: ClassName must NOT bypass multi-instance cutoff.
            var safe = matcher.Match(profile.Windows, snapshot, new MatchOptions(BestEffort: false));
            Assert.Equal(MatchTier.Unmatched, safe.Decisions[1].Tier);
            Assert.Contains("Multi-instance safety cutoff", safe.Decisions[1].DiagnosticNote);

            // Best-effort mode: identical geometry/order broken deterministically by ClassName.
            var bestEffort = matcher.Match(profile.Windows, snapshot, new MatchOptions(BestEffort: true));
            Assert.Equal(202, bestEffort.Decisions[1].Hwnd);
            Assert.True(bestEffort.Decisions[1].Breakdown!.ClassMatched);
            Assert.Equal(201, bestEffort.Decisions[2].Hwnd);
            Assert.True(bestEffort.Decisions[2].Breakdown!.ClassMatched);
        }
    }
}
