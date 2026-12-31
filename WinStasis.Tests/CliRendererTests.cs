using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WinStasis;
using WinStasis.Cli;
using WinStasis.Interfaces;
using WinStasis.Matching;
using WinStasis.Models;
using WinStasis.Restore;
using Xunit;

namespace WinStasis.Tests
{
    public class CliRendererTests
    {
        [Fact]
        public void RenderCapture_VerboseWithRedactor_ShowsDisplaysFilteredAndNoticesWithoutLeakingPii()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[101] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 101,
                ProcessName = "waterfox",
                ClassName = "MozillaWindowClass",
                Title = "Patient Portal - Waterfox",
                Tabs = new[] { "Lab Results", "Billing" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 1000, 800) }
            };
            env.Windows[102] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 102,
                ProcessName = "waterfox",
                ClassName = "MozillaWindowClass",
                Title = "GitHub - Waterfox",
                Tabs = new[] { "Pull Requests" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(100, 0, 1100, 800) }
            };
            env.Windows[103] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 103,
                ProcessName = "msedge",
                ClassName = "Chrome_WidgetWin_1",
                Title = "Secret Search - InPrivate - Microsoft\u200B Edge",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 900, 700) }
            };
            env.Windows[104] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 104,
                ProcessName = "hud",
                ClassName = "OverlayClass",
                Title = "Private HUD Widget",
                IsApp = false
            };

            CaptureResult result = new WindowCapturer(env).Capture("work", new CaptureOptions(Verbose: true));

            var redactor = new OutputRedactor(
                salt: Encoding.UTF8.GetBytes("renderer-salt"),
                localAppDataPath: @"C:\Users\JaneDoe\AppData\Local", // allow-path
                userProfilePath: @"C:\Users\JaneDoe"); // allow-path

            using var sw = new StringWriter();
            new CliRenderer(sw).RenderCapture(
                result,
                @"C:\Users\JaneDoe\AppData\Local\WinStasis\sessions\work.json", // allow-path
                verbose: true,
                redactor: redactor);

            string output = sw.ToString();

            Assert.Contains("[Displays] 1 active display(s):", output);
            Assert.Contains("[Filtered] 2 window(s) excluded:", output);
            Assert.Contains("Skipped 1 private browser window(s)", output);
            Assert.Contains("Captured UIA tabs for 2 multi-instance window(s)", output);
            Assert.Contains("%LOCALAPPDATA%\\WinStasis\\sessions\\work.json", output);
            Assert.Contains("Console output redacted (--redact)", output);

            // Privacy regression assertions: zero plaintext titles, tabs, or local username may leak.
            Assert.DoesNotContain("Patient Portal", output);
            Assert.DoesNotContain("Lab Results", output);
            Assert.DoesNotContain("Billing", output);
            Assert.DoesNotContain("Secret Search", output);
            Assert.DoesNotContain("Private HUD Widget", output);
            Assert.DoesNotContain("JaneDoe", output);
        }

        [Fact]
        public void RenderProfileList_FormatsSummariesAndRedactsStoragePath()
        {
            var redactor = new OutputRedactor(
                salt: Encoding.UTF8.GetBytes("list-salt"),
                localAppDataPath: @"C:\Users\JaneDoe\AppData\Local"); // allow-path

            var profiles = new[]
            {
                new ProfileSummary("coding", @"C:\Users\JaneDoe\AppData\Local\WinStasis\sessions\coding.json", new DateTime(2026, 12, 31, 10, 0, 0), 5, 3, 2048, false), // allow-path
                new ProfileSummary("corrupt", @"C:\Users\JaneDoe\AppData\Local\WinStasis\sessions\corrupt.json", null, 0, 0, 32, true) // allow-path
            };

            using var sw = new StringWriter();
            new CliRenderer(sw).RenderProfileList(profiles, @"C:\Users\JaneDoe\AppData\Local\WinStasis\sessions", redactor); // allow-path
            string output = sw.ToString();

            Assert.Contains(@"%LOCALAPPDATA%\WinStasis\sessions", output);
            Assert.Contains("coding", output);
            Assert.Contains("5 windows", output);
            Assert.Contains("v3", output);
            Assert.Contains("[Corrupted]", output);
            Assert.DoesNotContain("JaneDoe", output);
        }

        [Fact]
        public void RenderDryRunPlan_VerboseWithRedactor_ShowsBreakdownWorkAreaTopologyAndCutoffReason()
        {
            var env = new FakeWindowingEnvironment { WorkArea = new WindowRect(0, 0, 1920, 1040) };
            env.Displays.Add(new DisplayInfo { MonitorArea = new WindowRect(0, 0, 1920, 1080), WorkArea = new WindowRect(0, 0, 1920, 1040), DpiX = 96, DpiY = 96, IsPrimary = true });

            env.Windows[301] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 301,
                ProcessName = "code",
                ClassName = "Chrome_WidgetWin_1",
                Title = "OtherFile.cs - ProjectAlpha - VS Code",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) }
            };
            env.Windows[302] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 302,
                ProcessName = "code",
                ClassName = "Chrome_WidgetWin_1",
                Title = "Unrelated.cs - BrandNewProject - VS Code",
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 800, 600) }
            };

            var profile = new SessionProfile
            {
                SchemaVersion = 3,
                ProfileName = "dev",
                Displays = new[]
                {
                    new DisplayInfo { MonitorArea = new WindowRect(0, 0, 2560, 1440), WorkArea = new WindowRect(0, 0, 2560, 1400), DpiX = 120, DpiY = 120, IsPrimary = true }
                },
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, ProcessName = "code", ClassName = "Chrome_WidgetWin_1", WindowTitle = "Main.cs - ProjectAlpha - VS Code", X = 0, Y = 0, Width = 800, Height = 600, ShowCmd = 1 },
                    new WindowRecord { TargetId = 2, ProcessName = "code", ClassName = "Chrome_WidgetWin_1", WindowTitle = "Closed.cs - SecretClientRepo - VS Code", X = 800, Y = 0, Width = 800, Height = 600, ShowCmd = 1 }
                }
            };

            RestorePlan plan = new WindowRestorer(env).Plan(profile, new RestoreOptions(DryRun: true, Verbose: true));
            var redactor = new OutputRedactor(Encoding.UTF8.GetBytes("dryrun-salt"));

            using var sw = new StringWriter();
            new CliRenderer(sw).RenderDryRunPlan(plan, verbose: true, redactor: redactor);
            string output = sw.ToString();

            Assert.Contains("Display topology changed since capture", output);
            Assert.Contains("Breakdown: Title=", output);
            Assert.Contains("ClassMatch=Yes", output);
            Assert.Contains("[WorkArea=(0,0 1920x1040)]", output);
            Assert.Contains("Reason: Multi-instance safety cutoff", output);

            Assert.DoesNotContain("ProjectAlpha", output);
            Assert.DoesNotContain("SecretClientRepo", output);
            Assert.DoesNotContain("BrandNewProject", output);
        }

        [Fact]
        public void RenderList_VerboseWithRedactor_ShowsDisplaysClassAndRedactedTabs()
        {
            var profile = new SessionProfile
            {
                SchemaVersion = 3,
                ProfileName = "coding",
                CreatedAt = new DateTime(2026, 12, 31, 12, 0, 0),
                Displays = new[]
                {
                    new DisplayInfo { MonitorArea = new WindowRect(0, 0, 1920, 1080), WorkArea = new WindowRect(0, 0, 1920, 1040), DpiX = 96, DpiY = 96, IsPrimary = true }
                },
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        ProcessName = "waterfox",
                        ClassName = "MozillaWindowClass",
                        WindowTitle = "HR Salary Sheet - Waterfox",
                        Tabs = new[] { "HR Salary Sheet", "Medical Claim" },
                        X = 0,
                        Y = 0,
                        Width = 1200,
                        Height = 900,
                        ShowCmd = 1
                    }
                }
            };

            var redactor = new OutputRedactor(Encoding.UTF8.GetBytes("list-detail-salt"));
            using var sw = new StringWriter();
            new CliRenderer(sw).RenderList(profile, new Dictionary<Guid, int>(), verbose: true, redactor: redactor);
            string output = sw.ToString();

            Assert.Contains("Schema: v3", output);
            Assert.Contains("Displays (1):", output);
            Assert.Contains("Class: \"MozillaWindowClass\"", output);
            Assert.Contains("Tabs: 2", output);
            Assert.Contains("tab#", output);
            Assert.DoesNotContain("Salary", output);
            Assert.DoesNotContain("Medical Claim", output);
        }
    }
}
