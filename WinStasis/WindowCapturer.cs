using System;
using System.Collections.Generic;
using WinStasis.Geometry;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis
{
    public class WindowCapturer
    {
        private readonly IWindowingEnvironment _env;

        public WindowCapturer(IWindowingEnvironment env)
        {
            _env = env;
        }

        public SessionProfile Capture(string profileName, bool verbose = false)
        {
            var capturedWindows = new List<WindowRecord>();
            int currentTargetId = 1;

            foreach (long hwnd in _env.GetVisibleWindows())
            {
                string windowTitle = _env.GetWindowTitle(hwnd).Trim();
                if (string.IsNullOrEmpty(windowTitle))
                    continue;

                string processName = _env.GetWindowProcessName(hwnd);
                if (string.IsNullOrEmpty(processName))
                    processName = "Unknown";

                WindowPlacement placement = _env.GetWindowPlacement(hwnd);
                WindowRect contextualBounds = WindowGeometryExtractor.ExtractContextualBounds(_env, hwnd, placement);

                int x = contextualBounds.Left;
                int y = contextualBounds.Top;
                int width = contextualBounds.Width;
                int height = contextualBounds.Height;

                if (width <= 0 || height <= 0)
                    continue;

                Guid desktopId = _env.GetWindowDesktopId(hwnd);
                bool isPinned = _env.IsWindowPinned(hwnd);
                int targetId = currentTargetId++;

                long token = _env.GetWindowInstanceToken(hwnd);
                if (token == 0)
                {
                    token = Random.Shared.NextInt64(1, long.MaxValue);
                    _env.SetWindowInstanceToken(hwnd, token);
                }

                string[] tabs = _env.GetWindowTabs(hwnd);

                if (verbose)
                {
                    WindowDiagnostics diag = _env.GetWindowDiagnostics(hwnd);
                    Console.WriteLine($"  [Capture] [{targetId:D2}] {processName}.exe (HWND: 0x{hwnd:X}, Token: 0x{token:X}, Tabs: {tabs.Length}, Class: \"{diag.ClassName}\", ShowCmd: {placement.ShowCmd}) - \"{windowTitle}\"");
                    if (tabs.Length > 0)
                    {
                        Console.WriteLine($"    Tabs: [{string.Join(", ", tabs.Select(t => $"\"{t}\""))}]");
                    }
                    Console.WriteLine($"    Styles: Style=0x{diag.Style:X8}, ExStyle=0x{diag.ExStyle:X8}");
                    Console.WriteLine($"    Bounds: Win32=({diag.RawWin32Rect.Left},{diag.RawWin32Rect.Top} {diag.RawWin32Rect.Width}x{diag.RawWin32Rect.Height}) | DWM=({diag.VisibleDwmRect.Left},{diag.VisibleDwmRect.Top} {diag.VisibleDwmRect.Width}x{diag.VisibleDwmRect.Height}) | NormalPos=({diag.NormalPositionRect.Left},{diag.NormalPositionRect.Top} {diag.NormalPositionRect.Width}x{diag.NormalPositionRect.Height})");
                    Console.WriteLine($"    Margins: L={diag.FrameMargins.Left}, T={diag.FrameMargins.Top}, R={diag.FrameMargins.Right}, B={diag.FrameMargins.Bottom} -> Saved=({x},{y} {width}x{height})");
                }

                capturedWindows.Add(new WindowRecord
                {
                    TargetId = targetId,
                    Hwnd = hwnd,
                    InstanceToken = token,
                    ProcessName = processName,
                    WindowTitle = windowTitle,
                    Tabs = tabs,
                    X = x,
                    Y = y,
                    Width = width,
                    Height = height,
                    ShowCmd = placement.ShowCmd,
                    DesktopId = desktopId,
                    IsPinned = isPinned
                });
            }

            return new SessionProfile
            {
                ProfileName = profileName,
                CreatedAt = DateTime.Now,
                Windows = capturedWindows.ToArray()
            };
        }
    }
}
