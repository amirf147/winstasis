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
            var raw = new WindowRect(-7, 0, 967, 1047);
            var visible = new WindowRect(0, 0, 960, 1040);
            var placement = new WindowPlacement
            {
                ShowCmd = 1,
                NormalPosition = new WindowRect(100, 100, 900, 700)
            };

            WindowRect bounds = WindowGeometryExtractor.ExtractContextualBounds(
                placement,
                raw,
                visible,
                _ => new WindowRect(0, 0, 1920, 1080));

            Assert.Equal(new WindowRect(0, 0, 960, 1040), bounds);
        }

        [Fact]
        public void ExtractContextualBounds_MinimizedWindow_ReturnsNormalPosition()
        {
            var raw = new WindowRect(-32000, -32000, -31840, -31972);
            var placement = new WindowPlacement
            {
                ShowCmd = 2,
                NormalPosition = new WindowRect(150, 120, 1150, 820)
            };

            WindowRect bounds = WindowGeometryExtractor.ExtractContextualBounds(
                placement,
                raw,
                raw,
                _ => new WindowRect(0, 0, 1920, 1080));

            Assert.Equal(new WindowRect(150, 120, 1150, 820), bounds);
        }

        [Fact]
        public void ExtractContextualBounds_MaximizedCrossMonitor_TranslatesNormalPositionToActiveWorkArea()
        {
            var mon1 = new WindowRect(0, 0, 1920, 1080);
            var mon2 = new WindowRect(1920, 0, 3840, 1080);

            var raw = new WindowRect(-8, -8, 1928, 1088); // Maximized on Mon 1
            var placement = new WindowPlacement
            {
                ShowCmd = 3,
                NormalPosition = new WindowRect(2120, 150, 2920, 750) // Saved on Mon 2, offset (200, 150)
            };

            WindowRect bounds = WindowGeometryExtractor.ExtractContextualBounds(
                placement,
                raw,
                raw,
                rect => rect.Left >= 1920 ? mon2 : mon1);

            Assert.Equal(new WindowRect(200, 150, 1000, 750), bounds);
        }
    }
}
