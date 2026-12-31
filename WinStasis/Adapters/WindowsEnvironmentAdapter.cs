using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WinStasis.Classification;
using WinStasis.Geometry;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis.Adapters
{
    public sealed class WindowsEnvironmentAdapter : IWindowingEnvironment
    {
        private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
        private const string InstanceTokenPropName = "WinStasis.InstanceToken";
        private readonly VirtualDesktopHelper _desktopHelper;
        private readonly int _currentProcessId;

        public WindowsEnvironmentAdapter()
        {
            _desktopHelper = new VirtualDesktopHelper();
            _currentProcessId = Environment.ProcessId;
        }

        public DesktopSnapshot CaptureDesktop(CaptureSnapshotOptions options)
        {
            var rawHandles = new List<IntPtr>();
            EnumWindows((hWnd, _) =>
            {
                if (IsWindowVisible(hWnd))
                {
                    rawHandles.Add(hWnd);
                }
                return true;
            }, IntPtr.Zero);

            var pidCache = new Dictionary<uint, string>();
            var desktopNumbers = _desktopHelper.GetDesktopNumbers();
            var displays = EnumerateDisplays();
            var windows = new List<LiveWindow>();
            var filteredWindows = options.IncludeFiltered ? new List<FilteredWindow>() : null;

            using IContainerTabProvider? tabProvider = options.IncludeTabs
                ? new UiAutomationTabReader()
                : null;

            foreach (IntPtr hWnd in rawHandles)
            {
                if (!IsWindow(hWnd) || !IsWindowVisible(hWnd))
                {
                    continue;
                }

                _ = GetWindowThreadProcessId(hWnd, out uint pid);
                if (pid == 0 || pid == (uint)_currentProcessId)
                {
                    continue;
                }

                string title = GetWindowTitle(hWnd);
                if (string.IsNullOrEmpty(title))
                {
                    continue;
                }

                string processName = ResolveProcessName(pid, pidCache);
                string className = GetWindowClassName(hWnd);
                long style = GetWindowLongPtr(hWnd, GWL_STYLE).ToInt64();
                long exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
                IntPtr owner = GetWindow(hWnd, GW_OWNER);
                IntPtr rootOwner = GetAncestor(hWnd, GA_ROOTOWNER);

                int cloaked = 0;
                int hr = DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out cloaked, sizeof(int));
                int cloakedFlags = hr == 0 ? cloaked : 0;

                WindowPlacement placement = GetWindowPlacement(hWnd);
                WindowRect rawBounds = GetWindowBounds(hWnd);

                int classWidth = placement.ShowCmd == 2 ? placement.NormalPosition.Width : rawBounds.Width;
                int classHeight = placement.ShowCmd == 2 ? placement.NormalPosition.Height : rawBounds.Height;

                var metadata = new WindowMetadata(
                    IsAlive: true,
                    IsVisible: true,
                    Title: title,
                    ProcessName: processName,
                    Style: style,
                    ExStyle: exStyle,
                    HasOwner: owner != IntPtr.Zero,
                    HasExternalRootOwner: rootOwner != IntPtr.Zero && rootOwner != hWnd,
                    CloakedFlags: cloakedFlags,
                    Width: classWidth,
                    Height: classHeight);

                WindowClassificationResult classification = WindowClassifier.Classify(metadata);
                if (!classification.IsAppWindow)
                {
                    filteredWindows?.Add(new FilteredWindow(
                        Hwnd: hWnd.ToInt64(),
                        ProcessName: string.IsNullOrEmpty(processName) ? "Unknown" : processName,
                        Title: title,
                        ClassName: className,
                        Reason: classification.Reason));
                    continue;
                }

                WindowRect visibleBounds = GetVisibleWindowBounds(hWnd, rawBounds);
                WindowRect contextualBounds = WindowGeometryExtractor.ExtractContextualBounds(
                    placement,
                    rawBounds,
                    visibleBounds,
                    GetWorkAreaForRect);

                Guid desktopId = _desktopHelper.GetWindowDesktopId(hWnd);
                bool isPinned = _desktopHelper.IsWindowPinned(hWnd);
                long token = GetPropW(hWnd, InstanceTokenPropName).ToInt64();
                string[] tabs = tabProvider?.ReadWindowTabs(hWnd) ?? Array.Empty<string>();

                WindowDiagnostics? diag = options.IncludeDiagnostics
                    ? BuildDiagnostics(className, style, exStyle, rawBounds, visibleBounds, placement)
                    : null;

                windows.Add(new LiveWindow(
                    Hwnd: hWnd.ToInt64(),
                    ProcessName: processName,
                    Title: title,
                    Placement: placement,
                    ContextualBounds: contextualBounds,
                    DesktopId: desktopId,
                    IsPinned: isPinned,
                    InstanceToken: token,
                    Tabs: tabs,
                    Diagnostics: diag,
                    ClassName: className));
            }

            return new DesktopSnapshot(windows, desktopNumbers, displays, filteredWindows);
        }

        public IReadOnlyDictionary<long, string[]> ReadWindowTabs(IEnumerable<long> hwnds)
        {
            var result = new Dictionary<long, string[]>();
            using var tabProvider = new UiAutomationTabReader();

            foreach (long hwnd in hwnds)
            {
                if (hwnd == 0 || result.ContainsKey(hwnd))
                {
                    continue;
                }

                IntPtr hWnd = (IntPtr)hwnd;
                result[hwnd] = IsWindow(hWnd)
                    ? tabProvider.ReadWindowTabs(hWnd)
                    : Array.Empty<string>();
            }

            return result;
        }

        public WindowRect GetWorkAreaForRect(WindowRect targetRect)
        {
            var nativeTarget = new NativeRect
            {
                Left = targetRect.Left,
                Top = targetRect.Top,
                Right = targetRect.Right,
                Bottom = targetRect.Bottom
            };

            IntPtr hMonitor = MonitorFromRect(ref nativeTarget, MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero)
            {
                return targetRect;
            }

            var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(hMonitor, ref monitorInfo))
            {
                return new WindowRect(
                    monitorInfo.rcWork.Left,
                    monitorInfo.rcWork.Top,
                    monitorInfo.rcWork.Right,
                    monitorInfo.rcWork.Bottom);
            }

            return targetRect;
        }

        public ApplyWindowResult ApplyWindowState(WindowApplyCommand command)
        {
            IntPtr hWnd = (IntPtr)command.Hwnd;
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd))
            {
                return new ApplyWindowResult(
                    PlacementSucceeded: false,
                    PlacementWin32Error: 1400, // ERROR_INVALID_WINDOW_HANDLE
                    PositionSucceeded: false,
                    PositionWin32Error: 0,
                    DesktopMoveFailed: false,
                    AppliedMargins: default,
                    CompensatedWin32Rect: default,
                    PostDiagnostics: null,
                    PostTitle: string.Empty);
            }

            bool desktopMoveFailed = false;
            if (command.IsPinned)
            {
                _desktopHelper.PinWindow(hWnd);
            }
            else
            {
                if (_desktopHelper.IsWindowPinned(hWnd))
                {
                    _desktopHelper.UnpinWindow(hWnd);
                }

                if (command.TargetDesktopId != Guid.Empty)
                {
                    desktopMoveFailed = !_desktopHelper.MoveWindowToDesktop(hWnd, command.TargetDesktopId);
                }
            }

            // Preserve existing flags, ptMinPosition, and ptMaxPosition from live placement.
            var nativePlacement = new NATIVE_WINDOWPLACEMENT { length = Marshal.SizeOf<NATIVE_WINDOWPLACEMENT>() };
            GetWindowPlacement(hWnd, ref nativePlacement);
            nativePlacement.showCmd = command.TargetPlacement.ShowCmd;
            nativePlacement.rcNormalPosition = new NativeRect
            {
                Left = command.TargetPlacement.NormalPosition.Left,
                Top = command.TargetPlacement.NormalPosition.Top,
                Right = command.TargetPlacement.NormalPosition.Right,
                Bottom = command.TargetPlacement.NormalPosition.Bottom
            };

            bool placementOk = SetWindowPlacement(hWnd, ref nativePlacement);
            int placementError = placementOk ? 0 : Marshal.GetLastWin32Error();

            if (placementOk && command.TokenToStamp != 0)
            {
                _ = SetPropW(hWnd, InstanceTokenPropName, (IntPtr)command.TokenToStamp);
            }

            WindowFrameMargins margins = default;
            WindowRect compensatedRect = default;
            bool positionOk = true;
            int positionError = 0;

            if (placementOk && command.NeedsDwmCompensation)
            {
                WindowRect raw = GetWindowBounds(hWnd);
                WindowRect visible = GetVisibleWindowBounds(hWnd, raw);
                margins = ComputeFrameMargins(raw, visible);
                compensatedRect = new WindowRect(
                    command.ClampedTargetRect.Left - margins.Left,
                    command.ClampedTargetRect.Top - margins.Top,
                    command.ClampedTargetRect.Right + margins.Right,
                    command.ClampedTargetRect.Bottom + margins.Bottom);

                positionOk = SetWindowPos(
                    hWnd,
                    IntPtr.Zero,
                    compensatedRect.Left,
                    compensatedRect.Top,
                    compensatedRect.Width,
                    compensatedRect.Height,
                    SWP_NOZORDER | SWP_NOACTIVATE);

                if (!positionOk)
                {
                    positionError = Marshal.GetLastWin32Error();
                }
            }

            WindowDiagnostics? postDiag = null;
            string postTitle = string.Empty;
            if (command.CapturePostDiagnostics)
            {
                postDiag = GetWindowDiagnostics(hWnd);
                postTitle = GetWindowTitle(hWnd);
            }

            return new ApplyWindowResult(
                PlacementSucceeded: placementOk,
                PlacementWin32Error: placementError,
                PositionSucceeded: positionOk,
                PositionWin32Error: positionError,
                DesktopMoveFailed: desktopMoveFailed,
                AppliedMargins: margins,
                CompensatedWin32Rect: compensatedRect,
                PostDiagnostics: postDiag,
                PostTitle: postTitle);
        }

        public void StampInstanceToken(long hwnd, long token)
        {
            if (hwnd == 0 || token == 0 || !IsWindow((IntPtr)hwnd))
            {
                return;
            }

            _ = SetPropW((IntPtr)hwnd, InstanceTokenPropName, (IntPtr)token);
        }

        public IReadOnlyDictionary<Guid, int> GetDesktopNumbers() => _desktopHelper.GetDesktopNumbers();

        private static string ResolveProcessName(uint pid, Dictionary<uint, string> cache)
        {
            if (cache.TryGetValue(pid, out string? cached))
            {
                return cached;
            }

            string name = string.Empty;
            try
            {
                using Process proc = Process.GetProcessById((int)pid);
                name = proc.ProcessName;
            }
            catch
            {
            }

            cache[pid] = name;
            return name;
        }

        private static string GetWindowTitle(IntPtr hWnd)
        {
            int len = GetWindowTextLength(hWnd);
            if (len <= 0)
            {
                return string.Empty;
            }

            var titleBuilder = new StringBuilder(len + 1);
            _ = GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity);
            return titleBuilder.ToString().Trim();
        }

        private static WindowPlacement GetWindowPlacement(IntPtr hWnd)
        {
            var nativePlacement = new NATIVE_WINDOWPLACEMENT { length = Marshal.SizeOf<NATIVE_WINDOWPLACEMENT>() };
            GetWindowPlacement(hWnd, ref nativePlacement);

            return new WindowPlacement
            {
                ShowCmd = nativePlacement.showCmd,
                NormalPosition = new WindowRect(
                    nativePlacement.rcNormalPosition.Left,
                    nativePlacement.rcNormalPosition.Top,
                    nativePlacement.rcNormalPosition.Right,
                    nativePlacement.rcNormalPosition.Bottom)
            };
        }

        private static WindowRect GetWindowBounds(IntPtr hWnd)
        {
            if (GetWindowRect(hWnd, out NativeRect rect))
            {
                return new WindowRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
            }
            return default;
        }

        private static WindowRect GetVisibleWindowBounds(IntPtr hWnd, WindowRect fallbackRawBounds)
        {
            int hr = DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out NativeRect dwmRect, Marshal.SizeOf<NativeRect>());
            if (hr == 0)
            {
                int width = dwmRect.Right - dwmRect.Left;
                int height = dwmRect.Bottom - dwmRect.Top;
                if (width > 0 && height > 0)
                {
                    return new WindowRect(dwmRect.Left, dwmRect.Top, dwmRect.Right, dwmRect.Bottom);
                }
            }
            return fallbackRawBounds;
        }

        private static WindowFrameMargins ComputeFrameMargins(WindowRect rawRect, WindowRect visibleRect) =>
            new(
                left: visibleRect.Left - rawRect.Left,
                top: visibleRect.Top - rawRect.Top,
                right: rawRect.Right - visibleRect.Right,
                bottom: rawRect.Bottom - visibleRect.Bottom);

        private static string GetWindowClassName(IntPtr hWnd)
        {
            var classBuilder = new StringBuilder(256);
            _ = GetClassName(hWnd, classBuilder, classBuilder.Capacity);
            return classBuilder.ToString();
        }

        private static IReadOnlyList<DisplayInfo> EnumerateDisplays()
        {
            var displays = new List<DisplayInfo>();
            try
            {
                _ = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr _, ref NativeRect _, IntPtr _) =>
                {
                    var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                    if (GetMonitorInfo(hMonitor, ref monitorInfo))
                    {
                        uint dpiX = 96;
                        uint dpiY = 96;
                        try
                        {
                            if (GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dx, out uint dy) == 0 && dx > 0 && dy > 0)
                            {
                                dpiX = dx;
                                dpiY = dy;
                            }
                        }
                        catch
                        {
                        }

                        displays.Add(new DisplayInfo
                        {
                            MonitorArea = new WindowRect(
                                monitorInfo.rcMonitor.Left,
                                monitorInfo.rcMonitor.Top,
                                monitorInfo.rcMonitor.Right,
                                monitorInfo.rcMonitor.Bottom),
                            WorkArea = new WindowRect(
                                monitorInfo.rcWork.Left,
                                monitorInfo.rcWork.Top,
                                monitorInfo.rcWork.Right,
                                monitorInfo.rcWork.Bottom),
                            DpiX = (int)dpiX,
                            DpiY = (int)dpiY,
                            IsPrimary = (monitorInfo.dwFlags & MONITORINFOF_PRIMARY) != 0
                        });
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }

            return displays;
        }

        private static WindowDiagnostics GetWindowDiagnostics(IntPtr hWnd)
        {
            string className = GetWindowClassName(hWnd);
            long style = GetWindowLongPtr(hWnd, GWL_STYLE).ToInt64();
            long exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
            WindowRect rawRect = GetWindowBounds(hWnd);
            WindowRect visibleRect = GetVisibleWindowBounds(hWnd, rawRect);
            WindowPlacement placement = GetWindowPlacement(hWnd);
            return BuildDiagnostics(className, style, exStyle, rawRect, visibleRect, placement);
        }

        private static WindowDiagnostics BuildDiagnostics(
            string className,
            long style,
            long exStyle,
            WindowRect rawRect,
            WindowRect visibleRect,
            WindowPlacement placement)
        {
            return new WindowDiagnostics
            {
                ClassName = className,
                Style = style,
                ExStyle = exStyle,
                RawWin32Rect = rawRect,
                VisibleDwmRect = visibleRect,
                NormalPositionRect = placement.NormalPosition,
                FrameMargins = ComputeFrameMargins(rawRect, visibleRect)
            };
        }

        // =====================================================================
        // WIN32 INTEROP (PRIVATE TO ADAPTER)
        // =====================================================================

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr GetPropW(IntPtr hWnd, string lpString);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetPropW(IntPtr hWnd, string lpString, IntPtr hData);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex) =>
            IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out NativeRect pvAttribute, int cbAttribute);

        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const uint GW_OWNER = 4;
        private const uint GA_ROOTOWNER = 3;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowPlacement(IntPtr hWnd, ref NATIVE_WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPlacement(IntPtr hWnd, [In] ref NATIVE_WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect([In] ref NativeRect lprc, uint dwFlags);

        private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref NativeRect lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        private const int MDT_EFFECTIVE_DPI = 0;
        private const uint MONITORINFOF_PRIMARY = 0x00000001;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NATIVE_WINDOWPLACEMENT
        {
            public int length;
            public int flags;
            public int showCmd;
            public NativePoint ptMinPosition;
            public NativePoint ptMaxPosition;
            public NativeRect rcNormalPosition;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public NativeRect rcMonitor;
            public NativeRect rcWork;
            public uint dwFlags;
        }
    }
}
