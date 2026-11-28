using WinStasis.Geometry;
using WinStasis.Models;
using Xunit;

namespace WinStasis.Tests
{
    public class WindowGeometryExtractorTests
    {
        [Fact]
        public void ExtractContextualBounds_NormalWindow_ReturnsVisibleDwmBounds()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[101] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 101,
                VisibleBounds = new WindowRect(0, 0, 960, 1040),
                WindowBounds = new WindowRect(-7, 0, 967, 1047),
                Placement = new WindowPlacement
                {
                    ShowCmd = 1,
                    NormalPosition = new WindowRect(100, 100, 900, 700)
                }
            };

            WindowRect bounds = WindowGeometryExtractor.ExtractContextualBounds(env, 101, env.GetWindowPlacement(101));
            Assert.Equal(new WindowRect(0, 0, 960, 1040), bounds);
        }

        [Fact]
        public void ExtractContextualBounds_MinimizedWindow_ReturnsNormalPosition()
        {
            var env = new FakeWindowingEnvironment();
            env.Windows[102] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 102,
                WindowBounds = new WindowRect(-32000, -32000, -31840, -31972),
                Placement = new WindowPlacement
                {
                    ShowCmd = 2,
                    NormalPosition = new WindowRect(150, 120, 1150, 820)
                }
            };

            WindowRect bounds = WindowGeometryExtractor.ExtractContextualBounds(env, 102, env.GetWindowPlacement(102));
            Assert.Equal(new WindowRect(150, 120, 1150, 820), bounds);
        }

        [Fact]
        public void ExtractContextualBounds_MaximizedCrossMonitor_TranslatesNormalPositionToActiveWorkArea()
        {
            var env = new FakeWindowingEnvironment();
            var mon1 = new WindowRect(0, 0, 1920, 1080);
            var mon2 = new WindowRect(1920, 0, 3840, 1080);
            env.WorkAreaLookup = rect => rect.Left >= 1920 ? mon2 : mon1;

            env.Windows[103] = new FakeWindowingEnvironment.WindowState
            {
                Hwnd = 103,
                WindowBounds = new WindowRect(-8, -8, 1928, 1088), // Maximized on Mon 1
                Placement = new WindowPlacement
                {
                    ShowCmd = 3,
                    NormalPosition = new WindowRect(2120, 150, 2920, 750) // Saved on Mon 2, offset (200, 150)
                }
            };

            WindowRect bounds = WindowGeometryExtractor.ExtractContextualBounds(env, 103, env.GetWindowPlacement(103));
            Assert.Equal(new WindowRect(200, 150, 1000, 750), bounds);
        }
    }
}
