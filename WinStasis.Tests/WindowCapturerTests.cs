using System;
using System.IO;
using WinStasis;
using WinStasis.Cli;
using WinStasis.Models;
using Xunit;

namespace WinStasis.Tests
{
    public class WindowCapturerTests
    {
        [Fact]
        public void Capture_NormalSnappedWindow_CapturesVisibleDwmBounds()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[100] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 100,
                Title = "Code Editor",
                ProcessName = "Code",
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(-7, 0, 967, 1047)
                },
                VisibleBounds = new WindowRect(0, 0, 960, 1040),
                WindowBounds = new WindowRect(-7, 0, 967, 1047)
            };

            var capturer = new WindowCapturer(env);
            var profile = capturer.Capture("test", verbose: false).Profile;

            Assert.Single(profile.Windows);
            var win = profile.Windows[0];
            Assert.Equal(1, win.TargetId);
            Assert.Equal(0, win.X);
            Assert.Equal(0, win.Y);
            Assert.Equal(960, win.Width);
            Assert.Equal(1040, win.Height);
            Assert.Equal(1, win.ShowCmd);
        }

        [Fact]
        public void Capture_MinimizedWindow_PreservesNormalPosition()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[200] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 200,
                Title = "Browser",
                ProcessName = "chrome",
                Placement = new WindowPlacement
                {
                    ShowCmd = 2,
                    NormalPosition = new WindowRect(150, 150, 1150, 850)
                },
                WindowBounds = new WindowRect(-32000, -32000, -31840, -31970)
            };

            var capturer = new WindowCapturer(env);
            var profile = capturer.Capture("test", verbose: false).Profile;

            Assert.Single(profile.Windows);
            var win = profile.Windows[0];
            Assert.Equal(150, win.X);
            Assert.Equal(150, win.Y);
            Assert.Equal(1000, win.Width);
            Assert.Equal(700, win.Height);
            Assert.Equal(2, win.ShowCmd);
        }

        [Fact]
        public void Capture_MaximizedWindow_SameMonitor_PreservesNormalPosition()
        {
            var env = new FakeWindowingEnvironment();
            env.WorkArea = new WindowRect(0, 0, 1920, 1080);
            env.Windows[300] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 300,
                Title = "Terminal",
                ProcessName = "WindowsTerminal",
                Placement = new WindowPlacement
                {
                    ShowCmd = 3,
                    NormalPosition = new WindowRect(200, 200, 1200, 800)
                },
                WindowBounds = new WindowRect(-8, -8, 1928, 1088)
            };

            var capturer = new WindowCapturer(env);
            var profile = capturer.Capture("test", verbose: false).Profile;

            Assert.Single(profile.Windows);
            var win = profile.Windows[0];
            Assert.Equal(200, win.X);
            Assert.Equal(200, win.Y);
            Assert.Equal(1000, win.Width);
            Assert.Equal(600, win.Height);
            Assert.Equal(3, win.ShowCmd);
        }

        [Fact]
        public void Capture_MaximizedWindow_DifferentMonitor_TranslatesNormalPosition()
        {
            var env = new FakeWindowingEnvironment();
            var mon1Work = new WindowRect(0, 0, 1920, 1080);
            var mon2Work = new WindowRect(1920, 0, 3840, 1080);

            env.WorkAreaLookup = rect => rect.Left >= 1920 ? mon2Work : mon1Work;

            env.Windows[400] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 400,
                Title = "Discord",
                ProcessName = "Discord",
                Placement = new WindowPlacement
                {
                    ShowCmd = 3,
                    NormalPosition = new WindowRect(2020, 100, 2820, 700)
                },
                WindowBounds = new WindowRect(-8, -8, 1928, 1088)
            };

            var capturer = new WindowCapturer(env);
            var profile = capturer.Capture("test", verbose: false).Profile;

            Assert.Single(profile.Windows);
            var win = profile.Windows[0];
            Assert.Equal(3, win.ShowCmd);
            Assert.Equal(800, win.Width);
            Assert.Equal(600, win.Height);
            Assert.Equal(100, win.X);
            Assert.Equal(100, win.Y);
        }

        [Fact]
        public void Capture_InvalidDimensionsOrEmptyTitle_Skipped()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[501] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 501,
                Title = "   ",
                ProcessName = "EmptyApp",
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(0, 0, 800, 600)
                }
            };
            env.Windows[502] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 502,
                Title = "Zero Size App",
                ProcessName = "ZeroApp",
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(100, 100, 100, 100)
                },
                VisibleBounds = new WindowRect(100, 100, 100, 100)
            };

            var capturer = new WindowCapturer(env);
            var profile = capturer.Capture("test", verbose: true).Profile;

            Assert.Empty(profile.Windows);
        }

        [Fact]
        public void Capture_AutoTabMode_SkipsSingleInstanceTabsAndCapturesMultiInstanceTabs()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[601] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 601,
                Title = "Browser Window 1 - Waterfox",
                ProcessName = "waterfox",
                ClassName = "MozillaWindowClass",
                Tabs = new[] { "Tab 1", "Tab 2" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 1000, 800) },
                VisibleBounds = new WindowRect(0, 0, 1000, 800)
            };
            env.Windows[602] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 602,
                Title = "Browser Window 2 - Waterfox",
                ProcessName = "waterfox",
                ClassName = "MozillaWindowClass",
                Tabs = new[] { "Tab 3" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(100, 0, 1100, 800) },
                VisibleBounds = new WindowRect(100, 0, 1100, 800)
            };
            env.Windows[603] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 603,
                Title = "Single Slack Window",
                ProcessName = "slack",
                ClassName = "Chrome_WidgetWin_1",
                Tabs = new[] { "Secret DM", "HR Channel" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 900, 700) },
                VisibleBounds = new WindowRect(0, 0, 900, 700)
            };

            var capturer = new WindowCapturer(env);
            CaptureResult result = capturer.Capture("auto-tabs-test", new CaptureOptions(TabMode: TabCaptureMode.Auto, Verbose: true));

            var profile = result.Profile;
            Assert.Equal(3, profile.SchemaVersion);
            Assert.Single(profile.Displays);
            Assert.Equal(3, profile.Windows.Length);
            Assert.Equal(2, result.TabCapturedWindowCount);

            var wf1 = Array.Find(profile.Windows, w => w.Hwnd == 601)!;
            var wf2 = Array.Find(profile.Windows, w => w.Hwnd == 602)!;
            var slack = Array.Find(profile.Windows, w => w.Hwnd == 603)!;

            Assert.NotEqual(0L, wf1.InstanceToken);
            Assert.Equal(wf1.InstanceToken, env.StampedTokens[601]);
            Assert.Equal("MozillaWindowClass", wf1.ClassName);
            Assert.Equal(new[] { "Tab 1", "Tab 2" }, wf1.Tabs);
            Assert.Equal(new[] { "Tab 3" }, wf2.Tabs);
            Assert.Empty(slack.Tabs);

            Assert.Single(env.TabReadCalls);
            Assert.Contains(601L, env.TabReadCalls[0]);
            Assert.Contains(602L, env.TabReadCalls[0]);
            Assert.DoesNotContain(603L, env.TabReadCalls[0]);
        }

        [Fact]
        public void Capture_TabModes_AllAndNone_OverrideDefaultPolicy()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[701] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 701,
                Title = "Solo App",
                ProcessName = "waterfox",
                Tabs = new[] { "Solo Tab" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 1000, 800) }
            };

            var capturer = new WindowCapturer(env);

            CaptureResult allResult = capturer.Capture("all-tabs", new CaptureOptions(TabMode: TabCaptureMode.All));
            Assert.Equal(new[] { "Solo Tab" }, allResult.Profile.Windows[0].Tabs);
            Assert.Equal(1, allResult.TabCapturedWindowCount);

            env.TabReadCalls.Clear();
            env.Windows[702] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 702,
                Title = "Second App",
                ProcessName = "waterfox",
                Tabs = new[] { "Second Tab" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 1000, 800) }
            };

            CaptureResult noneResult = capturer.Capture("no-tabs", new CaptureOptions(TabMode: TabCaptureMode.None));
            Assert.Empty(env.TabReadCalls);
            Assert.All(noneResult.Profile.Windows, w => Assert.Empty(w.Tabs));
            Assert.Equal(0, noneResult.TabCapturedWindowCount);
        }

        [Fact]
        public void Capture_PrivateBrowserWindows_ExcludedByDefaultAndIncludedOnOptIn()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[801] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 801,
                Title = "Docs - Google Chrome",
                ProcessName = "chrome",
                Tabs = new[] { "Docs" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(0, 0, 1000, 800) }
            };
            env.Windows[802] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 802,
                Title = "Portal - Google Chrome (Incognito)",
                ProcessName = "chrome",
                Tabs = new[] { "Secret Tab" },
                Placement = new WindowPlacement { ShowCmd = 1, NormalPosition = new WindowRect(100, 0, 1100, 800) }
            };
            env.Windows[803] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 803,
                Title = "Overlay HUD",
                ProcessName = "hud",
                IsApp = false
            };

            var capturer = new WindowCapturer(env);

            // Default: private browser skipped; remaining single chrome window does not query UIA tabs.
            CaptureResult defaultResult = capturer.Capture("privacy-default", new CaptureOptions(Verbose: true));
            Assert.Single(defaultResult.Profile.Windows);
            Assert.Equal(801, defaultResult.Profile.Windows[0].Hwnd);
            Assert.Single(defaultResult.SkippedPrivateWindows);
            Assert.Equal(802, defaultResult.SkippedPrivateWindows[0].Hwnd);
            Assert.Single(defaultResult.FilteredWindows);
            Assert.Equal(803, defaultResult.FilteredWindows[0].Hwnd);
            Assert.Empty(env.TabReadCalls);

            // Opt-in: both chrome windows captured (making chrome multi-instance -> Auto captures tabs).
            CaptureResult includeResult = capturer.Capture("privacy-optin", new CaptureOptions(IncludePrivateWindows: true));
            Assert.Equal(2, includeResult.Profile.Windows.Length);
            Assert.Empty(includeResult.SkippedPrivateWindows);
        }
    }
}
