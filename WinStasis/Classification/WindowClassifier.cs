using System;
using WinStasis.Models;

namespace WinStasis.Classification
{
    public readonly record struct WindowClassificationResult(bool IsAppWindow, string Reason);

    /// <summary>
    /// Deterministic structural classifier for top-level application windows (ADR-0011, ADR-0014).
    /// Operates purely on <see cref="WindowMetadata"/> with zero Win32 P/Invoke dependencies.
    /// </summary>
    public static class WindowClassifier
    {
        public const long WS_CHILD = 0x40000000L;
        public const long WS_POPUP = 0x80000000L;
        public const long WS_CAPTION = 0x00C00000L;
        public const long WS_THICKFRAME = 0x00040000L;
        public const long WS_MINIMIZEBOX = 0x00020000L;
        public const long WS_MAXIMIZEBOX = 0x00010000L;

        public const long WS_EX_TRANSPARENT = 0x00000020L;
        public const long WS_EX_TOOLWINDOW = 0x00000080L;
        public const long WS_EX_APPWINDOW = 0x00040000L;
        public const long WS_EX_LAYERED = 0x00080000L;
        public const long WS_EX_NOACTIVATE = 0x08000000L;

        public const int DWM_CLOAKED_APP = 0x00000001;
        public const int DWM_CLOAKED_SHELL = 0x00000002;
        public const int DWM_CLOAKED_INHERITED = 0x00000004;

        public static bool IsAppWindow(WindowMetadata meta) => Classify(meta).IsAppWindow;

        public static WindowClassificationResult Classify(WindowMetadata meta)
        {
            if (!meta.IsAlive || !meta.IsVisible)
            {
                return new WindowClassificationResult(false, "Not alive or not visible");
            }

            if (string.IsNullOrWhiteSpace(meta.Title))
            {
                return new WindowClassificationResult(false, "Empty title");
            }

            if (string.Equals(meta.ProcessName, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(meta.ProcessName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
            {
                return new WindowClassificationResult(false, "Excluded OS host process");
            }

            // ADR-0014: Unconditionally exclude click-through transparent HUD overlays
            // (WS_EX_LAYERED | WS_EX_TRANSPARENT), even when WS_EX_APPWINDOW is set.
            bool isClickThroughOverlay =
                (meta.ExStyle & WS_EX_LAYERED) != 0 &&
                (meta.ExStyle & WS_EX_TRANSPARENT) != 0;

            if (isClickThroughOverlay)
            {
                return new WindowClassificationResult(false, "Click-through layered overlay (WS_EX_LAYERED | WS_EX_TRANSPARENT)");
            }

            bool hasAppWindowStyle = (meta.ExStyle & WS_EX_APPWINDOW) != 0;

            if (!hasAppWindowStyle)
            {
                if ((meta.ExStyle & WS_EX_TOOLWINDOW) != 0)
                {
                    return new WindowClassificationResult(false, "Tool window (WS_EX_TOOLWINDOW)");
                }

                if ((meta.ExStyle & WS_EX_NOACTIVATE) != 0)
                {
                    return new WindowClassificationResult(false, "Non-activating overlay (WS_EX_NOACTIVATE)");
                }

                if (meta.HasOwner)
                {
                    return new WindowClassificationResult(false, "Owned window (GW_OWNER != 0)");
                }

                if (meta.HasExternalRootOwner)
                {
                    return new WindowClassificationResult(false, "External root owner (GA_ROOTOWNER != hWnd)");
                }

                if ((meta.Style & WS_CHILD) != 0)
                {
                    return new WindowClassificationResult(false, "Child window (WS_CHILD)");
                }

                if ((meta.Style & WS_POPUP) != 0)
                {
                    bool hasCaption = (meta.Style & WS_CAPTION) == WS_CAPTION;
                    bool hasThickFrame = (meta.Style & WS_THICKFRAME) != 0;
                    bool hasMinMax = ((meta.Style & WS_MINIMIZEBOX) != 0) || ((meta.Style & WS_MAXIMIZEBOX) != 0);
                    if (!hasCaption && !hasThickFrame && !hasMinMax)
                    {
                        return new WindowClassificationResult(false, "Unframed popup (WS_POPUP)");
                    }
                }
            }

            // Preserve DWM_CLOAKED_SHELL (0x2) for inactive Virtual Desktops; reject app/inherited cloaking.
            if ((meta.CloakedFlags & DWM_CLOAKED_APP) != 0 || (meta.CloakedFlags & DWM_CLOAKED_INHERITED) != 0)
            {
                return new WindowClassificationResult(false, "DWM cloaked by application or owner");
            }

            if (meta.Width <= 0 || meta.Height <= 0)
            {
                return new WindowClassificationResult(false, "Non-positive dimensions");
            }

            return hasAppWindowStyle
                ? new WindowClassificationResult(true, "Qualified (WS_EX_APPWINDOW)")
                : new WindowClassificationResult(true, "Qualified (Standard)");
        }
    }
}
