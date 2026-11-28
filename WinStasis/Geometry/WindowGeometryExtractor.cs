using System;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis.Geometry
{
    /// <summary>
    /// Shared 3-way contextual geometry extraction (ADR-0010, ADR-0012, ADR-0014).
    /// Ensures snapshot capture and bipartite matching compare windows in identical coordinate space.
    /// </summary>
    public static class WindowGeometryExtractor
    {
        public static WindowRect ExtractContextualBounds(
            IWindowingEnvironment env,
            long hwnd,
            WindowPlacement placement)
        {
            if (placement.ShowCmd == 2) // Minimized
            {
                return placement.NormalPosition;
            }

            if (placement.ShowCmd == 3) // Maximized
            {
                WindowRect normalPos = placement.NormalPosition;
                WindowRect normWorkArea = env.GetWorkAreaForRect(normalPos);
                WindowRect activeWorkArea = env.GetWorkAreaForRect(env.GetWindowBounds(hwnd));

                if (normWorkArea.Left != activeWorkArea.Left || normWorkArea.Top != activeWorkArea.Top)
                {
                    int width = normalPos.Width;
                    int height = normalPos.Height;
                    int offsetX = normalPos.Left - normWorkArea.Left;
                    int offsetY = normalPos.Top - normWorkArea.Top;
                    int maxLeft = Math.Max(activeWorkArea.Left, activeWorkArea.Right - width);
                    int maxTop = Math.Max(activeWorkArea.Top, activeWorkArea.Bottom - height);
                    int x = Math.Clamp(activeWorkArea.Left + offsetX, activeWorkArea.Left, maxLeft);
                    int y = Math.Clamp(activeWorkArea.Top + offsetY, activeWorkArea.Top, maxTop);
                    return new WindowRect(x, y, x + width, y + height);
                }

                return normalPos;
            }

            // ShowCmd == 1 (Normal / Snapped, or default)
            return env.GetVisibleWindowBounds(hwnd);
        }
    }
}
