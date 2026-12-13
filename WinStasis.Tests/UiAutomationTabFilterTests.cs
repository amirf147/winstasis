using WinStasis.Adapters;
using Xunit;

namespace WinStasis.Tests
{
    public class UiAutomationTabFilterTests
    {
        [Theory]
        [InlineData("Problems", true)]
        [InlineData("Problems (Ctrl+Shift+M)", true)]
        [InlineData("Problems (Ctrl+Shift+M) - Total 814 Problems", true)]
        [InlineData("Output (Ctrl+Shift+U)", true)]
        [InlineData("Debug Console (Ctrl+Shift+Y)", true)]
        [InlineData("Terminal (Ctrl+`)", true)]
        [InlineData("Terminal (Ctrl+`) - pwsh", true)]
        [InlineData("Ports", true)]
        [InlineData("Ports (2)", true)]
        [InlineData("Comments", true)]
        [InlineData("  terminal (ctrl+`)  ", true)]
        [InlineData("", true)]
        [InlineData("   ", true)]
        [InlineData("Program.cs", false)]
        [InlineData("Report (Final)", false)]
        [InlineData("Terminal Notes", false)]
        [InlineData("Problems in Physics (2026)", false)]
        public void IsExcludedTabName_FiltersIdeBottomPanelsAndShortcutSuffixes(string tabName, bool expectedExcluded)
        {
            Assert.Equal(expectedExcluded, UiAutomationTabReader.IsExcludedTabName(tabName));
        }
    }
}
