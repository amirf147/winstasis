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
        public void Capture_PopulatesInstanceTokenAndTabs_AndStampsLiveWindow()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[601] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 601,
                Title = "Browser Window - Waterfox",
                ProcessName = "waterfox",
                Tabs = new[] { "Tab 1", "Tab 2" },
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(0, 0, 1000, 800)
                },
                VisibleBounds = new WindowRect(0, 0, 1000, 800)
            };

            var capturer = new WindowCapturer(env);
            CaptureResult result = capturer.Capture("token-test", verbose: true);

            using var sw = new StringWriter();
            new CliRenderer(sw).RenderCapture(result, "token-test.json", verbose: true);

            var profile = result.Profile;
            Assert.Single(profile.Windows);
            var win = profile.Windows[0];

            Assert.NotEqual(0L, win.InstanceToken);
            Assert.Equal(win.InstanceToken, env.StampedTokens[601]);
            Assert.Equal(new[] { "Tab 1", "Tab 2" }, win.Tabs);

            string output = sw.ToString();
            Assert.Contains($"Token: 0x{win.InstanceToken:X}", output);
            Assert.Contains("Tabs: 2", output);
        }
    }
}
