using System;
using System.Collections.Generic;
using System.Linq;
using WindowsDesktop;

namespace WinStasis
{
    /// <summary>
    /// Wrapper for the Windows 10/11 Virtual Desktop APIs using the Slions.VirtualDesktop library.
    /// </summary>
    internal sealed class VirtualDesktopHelper
    {
        public VirtualDesktopHelper()
        {
            try
            {
                VirtualDesktop.Configure();
            }
            catch
            {
                // Virtual desktop support degrades gracefully to active workspace fallback.
            }
        }

        public Guid GetWindowDesktopId(IntPtr hWnd)
        {
            try
            {
                var desktop = VirtualDesktop.FromHwnd(hWnd);
                return desktop?.Id ?? Guid.Empty;
            }
            catch
            {
                return Guid.Empty;
            }
        }

        public IReadOnlyDictionary<Guid, int> GetDesktopNumbers()
        {
            var map = new Dictionary<Guid, int>();
            try
            {
                var desktops = VirtualDesktop.GetDesktops();
                for (int i = 0; i < desktops.Length; i++)
                {
                    map[desktops[i].Id] = i + 1;
                }
            }
            catch
            {
                // Return partial or empty map when COM desktop enumeration is unavailable.
            }
            return map;
        }

        public bool IsWindowPinned(IntPtr hWnd)
        {
            try
            {
                return VirtualDesktop.IsPinnedWindow(hWnd);
            }
            catch
            {
                return false;
            }
        }

        public void PinWindow(IntPtr hWnd)
        {
            try
            {
                VirtualDesktop.PinWindow(hWnd);
            }
            catch
            {
            }
        }

        public void UnpinWindow(IntPtr hWnd)
        {
            try
            {
                VirtualDesktop.UnpinWindow(hWnd);
            }
            catch
            {
            }
        }

        public bool MoveWindowToDesktop(IntPtr hWnd, Guid targetDesktopId)
        {
            if (targetDesktopId == Guid.Empty)
            {
                return false;
            }

            try
            {
                var targetDesktop = VirtualDesktop.GetDesktops().FirstOrDefault(d => d.Id == targetDesktopId);
                if (targetDesktop == null)
                {
                    return false;
                }

                var currentDesktop = VirtualDesktop.FromHwnd(hWnd);
                if (currentDesktop?.Id == targetDesktopId)
                {
                    return true;
                }

                VirtualDesktop.MoveToDesktop(hWnd, targetDesktop);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
