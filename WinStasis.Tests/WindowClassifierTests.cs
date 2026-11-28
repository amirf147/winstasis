using WinStasis.Classification;
using WinStasis.Models;
using Xunit;

namespace WinStasis.Tests
{
    public class WindowClassifierTests
    {
        private static WindowMetadata CreateStandardWindow() => new(
            IsAlive: true,
            IsVisible: true,
            Title: "Document - Editor",
            ProcessName: "Code",
            Style: 0x14CF0000L, // WS_VISIBLE | WS_CLIPSIBLINGS | WS_CAPTION | WS_SYSMENU | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX
            ExStyle: 0x00000100L, // WS_EX_WINDOWEDGE
            HasOwner: false,
            HasExternalRootOwner: false,
            CloakedFlags: 0,
            Width: 1200,
            Height: 800
        );

        [Fact]
        public void Classify_StandardApplicationWindow_Qualifies()
        {
            var result = WindowClassifier.Classify(CreateStandardWindow());
            Assert.True(result.IsAppWindow);
        }

        [Fact]
        public void Classify_SuperWhisperMiniBarClickThroughOverlay_WithAppWindowFlag_IsExcluded()
        {
            // Empirical trace from Issue #11 (sw_guided.log):
            // HWND=0x350C6E, Class="Tauri Window", Style=0x14C80000, ExStyle=0x000C0138
            // (WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_APPWINDOW | WS_EX_LAYERED | WS_EX_WINDOWEDGE | WS_EX_ACCEPTFILES)
            var miniBar = new WindowMetadata(
                IsAlive: true,
                IsVisible: true,
                Title: "Superwhisper",
                ProcessName: "Superwhisper",
                Style: 0x14C80000L,
                ExStyle: 0x000C0138L,
                HasOwner: false,
                HasExternalRootOwner: false,
                CloakedFlags: 0,
                Width: 225,
                Height: 972
            );

            var result = WindowClassifier.Classify(miniBar);
            Assert.False(result.IsAppWindow);
            Assert.Contains("WS_EX_LAYERED | WS_EX_TRANSPARENT", result.Reason);
        }

        [Fact]
        public void Classify_SuperWhisperPreferencesWindow_Qualifies()
        {
            // Empirical trace from Issue #11 (sw_guided.log):
            // HWND=0x2102C, Class="Tauri Window", Title="Preferences", Style=0x04CF0000, ExStyle=0x00040110
            var preferences = new WindowMetadata(
                IsAlive: true,
                IsVisible: true,
                Title: "Preferences",
                ProcessName: "Superwhisper",
                Style: 0x14CF0000L,
                ExStyle: 0x00040110L,
                HasOwner: false,
                HasExternalRootOwner: false,
                CloakedFlags: 0,
                Width: 766,
                Height: 609
            );

            Assert.True(WindowClassifier.IsAppWindow(preferences));
        }

        [Fact]
        public void Classify_LayeredSemiTransparentWindow_WithoutTransparentFlag_StillQualifies()
        {
            var meta = CreateStandardWindow() with
            {
                ExStyle = WindowClassifier.WS_EX_LAYERED
            };

            Assert.True(WindowClassifier.IsAppWindow(meta));
        }

        [Fact]
        public void Classify_LegacyGdiTransparentWindow_WithoutLayeredFlag_StillQualifies()
        {
            var meta = CreateStandardWindow() with
            {
                ExStyle = WindowClassifier.WS_EX_TRANSPARENT
            };

            Assert.True(WindowClassifier.IsAppWindow(meta));
        }

        [Fact]
        public void Classify_ClickThroughOverlay_WithoutAppWindowFlag_IsExcluded()
        {
            var meta = CreateStandardWindow() with
            {
                ExStyle = WindowClassifier.WS_EX_LAYERED | WindowClassifier.WS_EX_TRANSPARENT
            };

            Assert.False(WindowClassifier.IsAppWindow(meta));
        }

        [Theory]
        [InlineData(WindowClassifier.WS_EX_TOOLWINDOW)]
        [InlineData(WindowClassifier.WS_EX_NOACTIVATE)]
        public void Classify_AuxiliaryExStyles_WithoutAppWindow_AreExcluded(long exStyle)
        {
            var meta = CreateStandardWindow() with { ExStyle = exStyle };
            Assert.False(WindowClassifier.IsAppWindow(meta));
        }

        [Fact]
        public void Classify_OwnedOrChildOrUnframedPopup_AreExcluded()
        {
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { HasOwner = true }));
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { HasExternalRootOwner = true }));
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { Style = WindowClassifier.WS_CHILD }));
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { Style = WindowClassifier.WS_POPUP }));
        }

        [Fact]
        public void Classify_FramedPopupWithThickFrame_Qualifies()
        {
            var meta = CreateStandardWindow() with
            {
                Style = WindowClassifier.WS_POPUP | WindowClassifier.WS_THICKFRAME
            };

            Assert.True(WindowClassifier.IsAppWindow(meta));
        }

        [Fact]
        public void Classify_DwmCloaking_RejectsAppAndInherited_PreservesShellForVirtualDesktops()
        {
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { CloakedFlags = WindowClassifier.DWM_CLOAKED_APP }));
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { CloakedFlags = WindowClassifier.DWM_CLOAKED_INHERITED }));
            Assert.True(WindowClassifier.IsAppWindow(CreateStandardWindow() with { CloakedFlags = WindowClassifier.DWM_CLOAKED_SHELL }));
        }

        [Theory]
        [InlineData("TextInputHost")]
        [InlineData("ApplicationFrameHost")]
        public void Classify_ExcludedOsHostProcesses_AreRejected(string processName)
        {
            var meta = CreateStandardWindow() with { ProcessName = processName };
            Assert.False(WindowClassifier.IsAppWindow(meta));
        }

        [Fact]
        public void Classify_InvalidVisibilityTitleOrDimensions_AreRejected()
        {
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { IsAlive = false }));
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { IsVisible = false }));
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { Title = "   " }));
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { Width = 0 }));
            Assert.False(WindowClassifier.IsAppWindow(CreateStandardWindow() with { Height = -5 }));
        }
    }
}
