using WinStasis.Classification;
using Xunit;

namespace WinStasis.Tests
{
    public class PrivateWindowDetectorTests
    {
        [Theory]
        [InlineData("msedge", "New tab - InPrivate - Microsoft\u200B Edge")]
        [InlineData("msedge", "Bank Portal - [InPrivate] - Microsoft Edge")]
        [InlineData("chrome", "GitHub - Google Chrome (Incognito)")]
        [InlineData("chrome", "New Incognito Tab - Google Chrome")]
        [InlineData("firefox", "Start Page \u2014 Mozilla Firefox Private Browsing")]
        [InlineData("waterfox", "Docs \u2014 Waterfox Private Browsing")]
        [InlineData("brave", "Search - Brave (Private)")]
        [InlineData("brave", "New Private Tab - Brave")]
        [InlineData("vivaldi", "Mail - Vivaldi (Private Window)")]
        [InlineData("opera", "Speed Dial - Opera Private")]
        [InlineData("librewolf.exe", "Private Browsing - LibreWolf")]
        public void IsPrivateBrowserWindow_DetectsStandardPrivateSessions(string processName, string title)
        {
            bool detected = PrivateWindowDetector.IsPrivateBrowserWindow(processName, title, out string reason);
            Assert.True(detected);
            Assert.False(string.IsNullOrWhiteSpace(reason));
        }

        [Theory]
        [InlineData("chrome", "My Private Repository - GitHub - Google Chrome")]
        [InlineData("chrome", "Incognito mode - Wikipedia - Google Chrome")]
        [InlineData("msedge", "Microsoft Edge InPrivate Docs - Learn - Microsoft\u200B Edge")]
        [InlineData("waterfox", "WinStasis - GitHub - Waterfox")]
        [InlineData("Code", "PrivateWindowDetector.cs - WinStasis - Visual Studio Code")]
        [InlineData("Code", "Incognito.md - Notes (Private) - Visual Studio Code")]
        [InlineData("WindowsTerminal", "PowerShell - InPrivate")]
        [InlineData("notepad", "Private Browsing Notes.txt - Notepad")]
        [InlineData("", "New Incognito Tab - Google Chrome")]
        [InlineData("chrome", "")]
        public void IsPrivateBrowserWindow_DoesNotFlagNormalBrowsersOrNonBrowsers(string processName, string title)
        {
            bool detected = PrivateWindowDetector.IsPrivateBrowserWindow(processName, title, out string reason);
            Assert.False(detected);
            Assert.Equal(string.Empty, reason);
        }
    }
}
