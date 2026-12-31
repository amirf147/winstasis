using System;
using System.IO;
using System.Linq;
using WinStasis;
using WinStasis.Cli;
using WinStasis.Matching;
using WinStasis.Models;
using WinStasis.Restore;
using Xunit;

namespace WinStasis.Tests
{
    public class WindowRestorerTests
    {
        [Fact]
        public void Pass1_ExactMatch_RestoresSavedWindow()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[1001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 1001,
                ProcessName = "chrome",
                Title = "GitHub - Google Chrome",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(50, 50, 1050, 850) }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 1001,
                        ProcessName = "chrome",
                        WindowTitle = "GitHub - Google Chrome",
                        X = 50,
                        Y = 50,
                        Width = 1000,
                        Height = 800,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(1001));
            Assert.Equal(1, env.AppliedPlacements[1001].ShowCmd);
            Assert.Equal(50, env.AppliedPlacements[1001].NormalPosition.Left);
            Assert.Equal(1050, env.AppliedPlacements[1001].NormalPosition.Right);
        }

        [Fact]
        public void Pass2_TitleDrift_MatchesByProcessName()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[2002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 2002,
                ProcessName = "obsidian",
                Title = "Daily Note 2026-10-10 - Obsidian",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(100, 100, 900, 700) }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9999,
                        ProcessName = "obsidian",
                        WindowTitle = "Welcome - Obsidian",
                        X = 150,
                        Y = 150,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(2002));
            Assert.Equal(150, env.AppliedPlacements[2002].NormalPosition.Left);
            Assert.Equal(950, env.AppliedPlacements[2002].NormalPosition.Right);
        }

        [Fact]
        public void Pass2_IgnoresFloatingToolWindows_AndBindsToMainApplicationWindow()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[3001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 3001,
                ProcessName = "RemoteDesktopManager",
                Title = "Floating Window",
                IsApp = false
            };
            env.Windows[3002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 3002,
                ProcessName = "RemoteDesktopManager",
                Title = "Remote Desktop Manager 2026.2",
                IsApp = true
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 8888,
                        ProcessName = "RemoteDesktopManager",
                        WindowTitle = "Remote Desktop Manager 2026.1",
                        X = 0,
                        Y = 0,
                        Width = 1600,
                        Height = 900,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.False(env.AppliedPlacements.ContainsKey(3001));
            Assert.True(env.AppliedPlacements.ContainsKey(3002));
            Assert.Equal(1600, env.AppliedPlacements[3002].NormalPosition.Width);
        }

        [Fact]
        public void Restore_MinimizedWindow_WithCleanRestoredBounds_SetsNormalPosition()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[4001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 4001,
                ProcessName = "discord",
                Title = "Discord",
                Placement = new WindowPlacement
                {
                    ShowCmd = 2,
                    NormalPosition = new WindowRect(200, 200, 1400, 1000)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 4001,
                        ProcessName = "discord",
                        WindowTitle = "Discord",
                        X = 200,
                        Y = 200,
                        Width = 1200,
                        Height = 800,
                        ShowCmd = 2
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(4001));
            Assert.Equal(2, env.AppliedPlacements[4001].ShowCmd);
            Assert.Equal(200, env.AppliedPlacements[4001].NormalPosition.Left);
            Assert.Equal(1200, env.AppliedPlacements[4001].NormalPosition.Width);
            Assert.Equal(800, env.AppliedPlacements[4001].NormalPosition.Height);
        }

        [Fact]
        public void Restore_LegacyCorruptedMinimizedRecord_PreservesLiveNormalPosition()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[5001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 5001,
                ProcessName = "xyplorer",
                Title = "XYplorer 28.40",
                Placement = new WindowPlacement
                {
                    ShowCmd = 2,
                    NormalPosition = new WindowRect(100, 100, 1300, 900)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 5001,
                        ProcessName = "xyplorer",
                        WindowTitle = "XYplorer 28.40",
                        X = -32000,
                        Y = -32000,
                        Width = 160,
                        Height = 28,
                        ShowCmd = 2
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(5001));
            Assert.Equal(2, env.AppliedPlacements[5001].ShowCmd);
            Assert.Equal(1200, env.AppliedPlacements[5001].NormalPosition.Width);
            Assert.Equal(800, env.AppliedPlacements[5001].NormalPosition.Height);
        }

        [Fact]
        public void Restore_TargetFlag_ContextuallyUnminimizesWindow()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[6001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 6001,
                ProcessName = "terminal",
                Title = "Windows Terminal",
                Placement = new WindowPlacement
                {
                    ShowCmd = 2,
                    NormalPosition = new WindowRect(100, 100, 1100, 800)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 6001,
                        ProcessName = "terminal",
                        WindowTitle = "Windows Terminal",
                        X = 100,
                        Y = 100,
                        Width = 1000,
                        Height = 700,
                        ShowCmd = 2
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile, new RestoreOptions(TargetId: 1));

            Assert.True(env.AppliedPlacements.ContainsKey(6001));
            Assert.Equal(1, env.AppliedPlacements[6001].ShowCmd);
        }

        [Fact]
        public void Pass1_RejectsHwnd_WhenWindowIsNotAppWindow()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[7001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 7001,
                ProcessName = "max",
                Title = "Floating Window",
                IsApp = false
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 7001,
                        ProcessName = "max",
                        WindowTitle = "Brain MAX",
                        X = 100,
                        Y = 100,
                        Width = 1000,
                        Height = 700,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.False(env.AppliedPlacements.ContainsKey(7001));
        }

        [Fact]
        public void Restore_IgnoresLegacyAuxiliaryWidgetRecords()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[7002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 7002,
                ProcessName = "max",
                Title = "Brain MAX",
                IsApp = true
            };
            env.Windows[7001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 7001,
                ProcessName = "max",
                Title = "Floating Window",
                IsApp = false
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 7002,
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
                        Hwnd = 7001,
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

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(7002));
            Assert.False(env.AppliedPlacements.ContainsKey(7001));
        }

        [Fact]
        public void Pass2_ExclusiveAllocation_EnforcesOneToOneHandleAssignment()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[8001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 8001,
                ProcessName = "code",
                Title = "File1.cs - VS Code",
                IsApp = true
            };
            env.Windows[8002] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 8002,
                ProcessName = "code",
                Title = "File2.cs - VS Code",
                IsApp = true
            };

            var profile = new SessionProfile
            {
                ProfileName = "test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9001,
                        ProcessName = "code",
                        WindowTitle = "OldTitle1 - VS Code",
                        X = 0,
                        Y = 0,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 9002,
                        ProcessName = "code",
                        WindowTitle = "OldTitle2 - VS Code",
                        X = 800,
                        Y = 0,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);

            // Best-effort opt-in assigns distinct handles 1-to-1 even without title/tab/desktop signals.
            restorer.Restore(profile, new RestoreOptions(BestEffort: true));

            Assert.True(env.AppliedPlacements.ContainsKey(8001));
            Assert.True(env.AppliedPlacements.ContainsKey(8002));
            Assert.Equal(2, env.AppliedPlacements.Count);
        }

        [Fact]
        public void Restore_SnappedWindow_AppliesDwmFrameMarginCompensation_ViaSetWindowPosition()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[9101] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9101,
                ProcessName = "notepad",
                Title = "Untitled - Notepad",
                FrameMargins = new WindowFrameMargins(7, 0, 7, 7),
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(100, 100, 800, 600)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test-snapped",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9101,
                        ProcessName = "notepad",
                        WindowTitle = "Untitled - Notepad",
                        X = 0,
                        Y = 0,
                        Width = 960,
                        Height = 1040,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(9101));
            Assert.Equal(0, env.AppliedPlacements[9101].NormalPosition.Left);
            Assert.Equal(0, env.AppliedPlacements[9101].NormalPosition.Top);
            Assert.Equal(960, env.AppliedPlacements[9101].NormalPosition.Right);
            Assert.Equal(1040, env.AppliedPlacements[9101].NormalPosition.Bottom);

            Assert.True(env.AppliedPositions.ContainsKey(9101));
            Assert.Equal(-7, env.AppliedPositions[9101].Left);
            Assert.Equal(0, env.AppliedPositions[9101].Top);
            Assert.Equal(967, env.AppliedPositions[9101].Right);
            Assert.Equal(1047, env.AppliedPositions[9101].Bottom);
            Assert.Equal(974, env.AppliedPositions[9101].Width);
            Assert.Equal(1047, env.AppliedPositions[9101].Height);
        }

        [Fact]
        public void Restore_AdjacentSnappedWindows_AlignVisibleBordersFlush_WithZeroOverlap()
        {
            var env = new FakeWindowingEnvironment { WorkArea = new WindowRect(0, 0, 1920, 1040) };

            env.Windows[9201] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9201,
                ProcessName = "code",
                Title = "VS Code",
                FrameMargins = new WindowFrameMargins(7, 0, 7, 7),
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(50, 50, 800, 600) }
            };

            env.Windows[9202] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9202,
                ProcessName = "terminal",
                Title = "Terminal",
                FrameMargins = new WindowFrameMargins(7, 0, 7, 7),
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(50, 50, 800, 600) }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test-adjacent",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9201,
                        ProcessName = "code",
                        WindowTitle = "VS Code",
                        X = 0,
                        Y = 0,
                        Width = 960,
                        Height = 1040,
                        ShowCmd = 1
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 9202,
                        ProcessName = "terminal",
                        WindowTitle = "Terminal",
                        X = 960,
                        Y = 0,
                        Width = 960,
                        Height = 1040,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPositions.ContainsKey(9201));
            Assert.True(env.AppliedPositions.ContainsKey(9202));

            var win1 = env.AppliedPositions[9201];
            var win2 = env.AppliedPositions[9202];

            Assert.Equal(new WindowRect(-7, 0, 967, 1047), win1);
            Assert.Equal(new WindowRect(953, 0, 1927, 1047), win2);

            int win1VisibleRight = win1.Right - 7;
            int win2VisibleLeft = win2.Left + 7;
            Assert.Equal(960, win1VisibleRight);
            Assert.Equal(960, win2VisibleLeft);
            Assert.Equal(0, win1VisibleRight - win2VisibleLeft);
        }

        [Fact]
        public void Restore_EndToEnd_SnappedUltrawideWindow_RestoresActiveColumn_NotStaleNormalPosition()
        {
            var env = new FakeWindowingEnvironment { WorkArea = new WindowRect(0, 0, 5120, 1400) };

            env.Windows[9301] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9301,
                ProcessName = "browser",
                Title = "Browser - Ultrawide",
                VisibleBounds = new WindowRect(1706, 0, 3413, 1400),
                WindowBounds = new WindowRect(1699, 0, 3420, 1407),
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(200, 200, 1400, 1000)
                }
            };

            var capturer = new WindowCapturer(env);
            var profile = capturer.Capture("ultrawide").Profile;

            env.Windows[9301].VisibleBounds = new WindowRect(100, 100, 900, 700);
            env.Windows[9301].WindowBounds = new WindowRect(93, 100, 907, 707);

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(9301));
            Assert.Equal(1706, env.AppliedPlacements[9301].NormalPosition.Left);
            Assert.Equal(1707, env.AppliedPlacements[9301].NormalPosition.Width);
            Assert.Equal(1400, env.AppliedPlacements[9301].NormalPosition.Height);

            Assert.True(env.AppliedPositions.ContainsKey(9301));
            Assert.Equal(new WindowRect(1699, 0, 3420, 1407), env.AppliedPositions[9301]);
        }

        [Fact]
        public void Restore_UltrawideScreenCoordinates_ClampsWithinSmallerMonitorWorkArea()
        {
            var env = new FakeWindowingEnvironment { WorkArea = new WindowRect(0, 0, 1920, 1040) };

            env.Windows[9401] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9401,
                ProcessName = "slack",
                Title = "Slack",
                FrameMargins = new WindowFrameMargins(7, 0, 7, 7),
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(50, 50, 800, 600)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test-clamp",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9401,
                        ProcessName = "slack",
                        WindowTitle = "Slack",
                        X = 3000,
                        Y = 100,
                        Width = 2400,
                        Height = 1200,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.True(env.AppliedPlacements.ContainsKey(9401));
            Assert.Equal(new WindowRect(0, 0, 1920, 1040), env.AppliedPlacements[9401].NormalPosition);

            Assert.True(env.AppliedPositions.ContainsKey(9401));
            Assert.Equal(new WindowRect(-7, 0, 1927, 1047), env.AppliedPositions[9401]);
        }

        [Fact]
        public void Restore_VerboseFlag_OutputsDiagnosticTraces()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[9501] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9501,
                ProcessName = "wpfapp",
                Title = "WPF Application",
                ClassName = "WpfWindowClass",
                FrameMargins = new WindowFrameMargins(7, 0, 7, 7),
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(50, 50, 850, 650)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test-verbose",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9501,
                        ProcessName = "wpfapp",
                        WindowTitle = "WPF Application",
                        X = 50,
                        Y = 50,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            RestoreReport report = restorer.Restore(profile, new RestoreOptions(Verbose: true));

            using var sw = new StringWriter();
            new CliRenderer(sw).RenderRestoreReport(report, verbose: true);

            string output = sw.ToString();
            Assert.Contains("Match: Pass 1", output);
            Assert.Contains("WpfWindowClass", output);
            Assert.Contains("Pre-Restore Bounds:", output);
            Assert.Contains("Target Clamping:", output);
            Assert.Contains("DWM Compensation:", output);
            Assert.Contains("Post-Restore Bounds:", output);
        }

        [Fact]
        public void Restore_TargetFlag_ContextuallyUnminimizesWindow_AppliesDwmFrameMarginCompensation()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[9601] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9601,
                ProcessName = "terminal",
                Title = "Windows Terminal",
                FrameMargins = new WindowFrameMargins(7, 0, 7, 7),
                Placement = new WindowPlacement
                {
                    ShowCmd = 2,
                    NormalPosition = new WindowRect(100, 100, 1100, 800)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test-target-dwm",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9601,
                        ProcessName = "terminal",
                        WindowTitle = "Windows Terminal",
                        X = 0,
                        Y = 0,
                        Width = 960,
                        Height = 1040,
                        ShowCmd = 2
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile, new RestoreOptions(TargetId: 1));

            Assert.True(env.AppliedPlacements.ContainsKey(9601));
            Assert.Equal(1, env.AppliedPlacements[9601].ShowCmd);
            Assert.True(env.AppliedPositions.ContainsKey(9601));
            Assert.Equal(new WindowRect(-7, 0, 967, 1047), env.AppliedPositions[9601]);
        }

        [Fact]
        public void Restore_WhenSetWindowPositionFails_ReportsFailedAndLogsWin32Error()
        {
            var env = new FakeWindowingEnvironment
            {
                FailSetWindowPosition = true,
                LastOsError = 5
            };

            env.Windows[9701] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9701,
                ProcessName = "elevatedapp",
                Title = "Elevated App",
                FrameMargins = new WindowFrameMargins(7, 0, 7, 7),
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(100, 100, 900, 700)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "test-uipi",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9701,
                        ProcessName = "elevatedapp",
                        WindowTitle = "Elevated App",
                        X = 100,
                        Y = 100,
                        Width = 800,
                        Height = 600,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            RestoreReport report = restorer.Restore(profile, new RestoreOptions(Verbose: true));

            using var sw = new StringWriter();
            new CliRenderer(sw).RenderRestoreReport(report, verbose: true);

            string output = sw.ToString();
            Assert.Equal(1, report.FailedCount);
            Assert.Contains("[Failed]    [01] elevatedapp.exe", output);
            Assert.Contains("SetWindowPosition failed (Win32Error=5)", output);
            Assert.Contains("Post-Restore Bounds:", output);
        }

        [Fact]
        public void Restore_LegacyProfileContainingClickThroughOverlay_SkipsOverlayWithoutMutation()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[9801] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 9801,
                InstanceToken = 0x2465723D925F8647L,
                ProcessName = "Superwhisper",
                Title = "Superwhisper",
                IsApp = false,
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(13, -433, 238, 539)
                }
            };

            var profile = new SessionProfile
            {
                ProfileName = "legacy-superwhisper",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 9801,
                        InstanceToken = 0x2465723D925F8647L,
                        ProcessName = "Superwhisper",
                        WindowTitle = "Superwhisper",
                        X = 1632,
                        Y = 682,
                        Width = 225,
                        Height = 972,
                        ShowCmd = 1
                    }
                }
            };

            var restorer = new WindowRestorer(env);
            restorer.Restore(profile);

            Assert.False(env.AppliedPlacements.ContainsKey(9801));
            Assert.False(env.AppliedPositions.ContainsKey(9801));
        }

        [Fact]
        public void RestorePlanner_TargetFlag_MatchesFullCohortBeforeFilteringTarget_PreventsSiblingTheft()
        {
            var env = new FakeWindowingEnvironment();
            Guid desk1 = Guid.NewGuid();
            Guid desk2 = Guid.NewGuid();

            // Target 1 (ProjectA) is closed; Target 2 (ProjectB) is open on Desk 2.
            // Without full-cohort matching before --target 1 filtering, --target 1 sees only ProjectB and steals it onto Desk 1!
            var profile = new SessionProfile
            {
                ProfileName = "target-cohort",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 101,
                        InstanceToken = 1001,
                        ProcessName = "Antigravity",
                        WindowTitle = "README.md - ProjectA - Antigravity",
                        DesktopId = desk1,
                        X = 0,
                        Y = 0,
                        Width = 1000,
                        Height = 800,
                        ShowCmd = 1
                    },
                    new WindowRecord
                    {
                        TargetId = 2,
                        Hwnd = 102,
                        InstanceToken = 1002,
                        ProcessName = "Antigravity",
                        WindowTitle = "Program.cs - ProjectB - Antigravity",
                        DesktopId = desk2,
                        X = 100,
                        Y = 100,
                        Width = 1000,
                        Height = 800,
                        ShowCmd = 1
                    }
                }
            };

            env.Windows[202] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 202,
                InstanceToken = 1002,
                ProcessName = "Antigravity",
                Title = "Program.cs - ProjectB - Antigravity",
                DesktopId = desk2
            };

            var restorer = new WindowRestorer(env);
            RestorePlan plan = restorer.Plan(profile, new RestoreOptions(TargetId: 1, BestEffort: true));

            Assert.Single(plan.Items);
            Assert.Equal(1, plan.Items[0].Record.TargetId);
            Assert.Null(plan.Items[0].MatchedWindow);
            Assert.Equal(MatchTier.Unmatched, plan.Items[0].Decision.Tier);
        }

        [Fact]
        public void RestoreExecutor_DryRun_PerformsZeroOsMutationsAndZeroTokenStamps()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[5001] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 5001,
                ProcessName = "Antigravity",
                Title = "Program.cs - WinStasis - Antigravity",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) }
            };

            var profile = new SessionProfile
            {
                ProfileName = "dry-run-test",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        InstanceToken = 777777,
                        ProcessName = "Antigravity",
                        WindowTitle = "Program.cs - WinStasis - Antigravity",
                        X = 100,
                        Y = 100,
                        Width = 1200,
                        Height = 900,
                        ShowCmd = 1
                    }
                }
            };

            var options = new RestoreOptions(DryRun: true, IgnoreTokens: true, Verbose: true);
            var restorer = new WindowRestorer(env);
            RestorePlan plan = restorer.Plan(profile, options);
            RestoreReport report = new RestoreExecutor(env).Execute(plan, options);

            using var sw = new StringWriter();
            new CliRenderer(sw).RenderDryRunPlan(plan, verbose: true);
            string output = sw.ToString();

            Assert.Empty(env.ApplyCommands);
            Assert.Empty(env.AppliedPlacements);
            Assert.Empty(env.AppliedPositions);
            Assert.Empty(env.StampedTokens);
            Assert.Equal(0L, env.Windows[5001].InstanceToken);
            Assert.False(report.Outcomes.Single().Executed);
            Assert.Contains("[Dry-Run]", output);
            Assert.Contains("[Would Restore]", output);
            Assert.Contains("Zero windows modified", output);
        }

        [Fact]
        public void RestorePlanner_DetectsDisplayTopologyDriftAndRecordsMonitorWorkArea()
        {
            var env = new FakeWindowingEnvironment { WorkArea = new WindowRect(0, 0, 1920, 1040) };
            env.Displays.Add(new DisplayInfo
            {
                MonitorArea = new WindowRect(0, 0, 1920, 1080),
                WorkArea = new WindowRect(0, 0, 1920, 1040),
                DpiX = 96,
                DpiY = 96,
                IsPrimary = true
            });
            env.Windows[6101] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 6101,
                ProcessName = "notepad",
                Title = "Notes - Notepad",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) }
            };

            var profile = new SessionProfile
            {
                SchemaVersion = 3,
                ProfileName = "dock-drift",
                Displays = new[]
                {
                    new DisplayInfo { MonitorArea = new WindowRect(0, 0, 1920, 1080), WorkArea = new WindowRect(0, 0, 1920, 1040), DpiX = 96, DpiY = 96, IsPrimary = true },
                    new DisplayInfo { MonitorArea = new WindowRect(1920, 0, 4480, 1440), WorkArea = new WindowRect(1920, 0, 4480, 1400), DpiX = 120, DpiY = 120, IsPrimary = false }
                },
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, Hwnd = 6101, ProcessName = "notepad", WindowTitle = "Notes - Notepad", X = 2100, Y = 100, Width = 1000, Height = 800, ShowCmd = 1 }
                }
            };

            var plan = new WindowRestorer(env).Plan(profile, new RestoreOptions(DryRun: true));

            Assert.True(plan.DisplayTopologyChanged);
            Assert.Contains("saved 2 display(s), live 1 display(s)", plan.DisplayTopologyNote);
            Assert.Equal(new WindowRect(0, 0, 1920, 1040), plan.Items[0].MonitorWorkArea);
        }
    }
}
