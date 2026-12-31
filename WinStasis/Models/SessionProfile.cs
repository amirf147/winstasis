using System;
using System.Text.Json.Serialization;

namespace WinStasis.Models
{
    /// <summary>
    /// Captures non-personal geometric and DPI display topology metadata for a monitor.
    /// </summary>
    public class DisplayInfo
    {
        public WindowRect MonitorArea { get; set; }
        public WindowRect WorkArea { get; set; }
        public int DpiX { get; set; } = 96;
        public int DpiY { get; set; } = 96;
        public bool IsPrimary { get; set; }
    }

    /// <summary>
    /// Represents the entire snapshot of the workspace at a specific point in time.
    /// </summary>
    public class SessionProfile
    {
        public int SchemaVersion { get; set; } = 1;
        public string ProfileName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DisplayInfo[] Displays { get; set; } = Array.Empty<DisplayInfo>();
        public WindowRecord[] Windows { get; set; } = Array.Empty<WindowRecord>();
    }

    /// <summary>
    /// Represents a single window captured in the snapshot.
    /// </summary>
    public class WindowRecord
    {
        // 1. IDENTIFIERS
        public int TargetId { get; set; }               // Stable ID for CLI targeting (e.g., --target 1)
        public long Hwnd { get; set; }                  // Volatile OS handle (saved as long because IntPtr isn't easily JSON serializable)
        public long InstanceToken { get; set; }         // 64-bit token stamped onto live HWND via SetPropW
        public string ProcessName { get; set; } = "";   // Executable stem (never full path)
        public string ClassName { get; set; } = "";     // Win32 window class name (non-personal structural type)
        public string WindowTitle { get; set; } = "";   // Window caption used for matching and list output
        public string[] Tabs { get; set; } = Array.Empty<string>(); // Shallow UIA TabItem captions

        // 2. GEOMETRY
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int ShowCmd { get; set; }                // 1=Normal, 2=Minimized, 3=Maximized

        // 3. WORKSPACE
        public Guid DesktopId { get; set; }             // The unique GUID of the Virtual Desktop this window was on
        public bool IsPinned { get; set; }              // True if the window is pinned to all workspaces
    }
}
