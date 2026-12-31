using System;
using System.Collections.Generic;
using System.Linq;
using WinStasis.Classification;
using WinStasis.Geometry;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis.Tests
{
    public class FakeWindowingEnvironment : IWindowingEnvironment
    {
        public class WindowState
        {
            public long Hwnd { get; set; }
            public long InstanceToken { get; set; }
            public string[] Tabs { get; set; } = Array.Empty<string>();
            public bool IsAlive { get; set; } = true;
            public bool IsVisible { get; set; } = true;
            public bool IsApp { get; set; } = true;
            public string Title { get; set; } = string.Empty;
            public string ProcessName { get; set; } = string.Empty;
            public string ClassName { get; set; } = "TestWindow";
            public long Style { get; set; } = 0;
            public long ExStyle { get; set; } = 0;
            public bool IsPinned { get; set; }
            public Guid DesktopId { get; set; } = Guid.Empty;
            public WindowPlacement Placement { get; set; } = new()
            {
                ShowCmd = 1,
                NormalPosition = new WindowRect(100, 100, 1100, 900)
            };
            public WindowRect? WindowBounds { get; set; }
            public WindowRect? VisibleBounds { get; set; }
            public WindowFrameMargins? FrameMargins { get; set; }
        }

        public Dictionary<long, WindowState> Windows { get; } = new();
        public List<DisplayInfo> Displays { get; } = new();
        public List<FilteredWindow> FilteredWindows { get; } = new();
        public WindowRect WorkArea { get; set; } = new(0, 0, 1920, 1080);
        public Func<WindowRect, WindowRect>? WorkAreaLookup { get; set; }
        public Dictionary<long, WindowPlacement> AppliedPlacements { get; } = new();
        public Dictionary<long, WindowRect> AppliedPositions { get; } = new();
        public Dictionary<long, long> StampedTokens { get; } = new();
        public List<WindowApplyCommand> ApplyCommands { get; } = new();
        public List<IReadOnlyList<long>> TabReadCalls { get; } = new();
        public Dictionary<Guid, int> DesktopNumbers { get; } = new();
        public int LastOsError { get; set; }
        public bool FailSetWindowPlacement { get; set; }
        public bool FailSetWindowPosition { get; set; }
        public bool FailMoveWindowToDesktop { get; set; }

        public DesktopSnapshot CaptureDesktop(CaptureSnapshotOptions options)
        {
            var liveWindows = new List<LiveWindow>();
            var filtered = options.IncludeFiltered ? new List<FilteredWindow>(FilteredWindows) : null;

            foreach (var w in Windows.Values)
            {
                if (!w.IsAlive || !w.IsVisible || !w.IsApp || string.IsNullOrWhiteSpace(w.Title))
                {
                    if (options.IncludeFiltered && w.IsAlive && w.IsVisible && !w.IsApp && !string.IsNullOrWhiteSpace(w.Title))
                    {
                        filtered!.Add(new FilteredWindow(w.Hwnd, w.ProcessName, w.Title, w.ClassName, "Non-app window"));
                    }
                    continue;
                }

                WindowRect raw = GetWindowBounds(w);
                WindowRect visible = GetVisibleWindowBounds(w, raw);
                WindowRect contextual = WindowGeometryExtractor.ExtractContextualBounds(
                    w.Placement,
                    raw,
                    visible,
                    GetWorkAreaForRect);

                WindowDiagnostics? diag = options.IncludeDiagnostics
                    ? BuildDiagnostics(w, raw, visible)
                    : null;

                liveWindows.Add(new LiveWindow(
                    Hwnd: w.Hwnd,
                    ProcessName: w.ProcessName,
                    Title: w.Title,
                    Placement: ClonePlacement(w.Placement),
                    ContextualBounds: contextual,
                    DesktopId: w.DesktopId,
                    IsPinned: w.IsPinned,
                    InstanceToken: w.InstanceToken,
                    Tabs: options.IncludeTabs ? w.Tabs : Array.Empty<string>(),
                    Diagnostics: diag,
                    ClassName: w.ClassName));
            }

            IReadOnlyList<DisplayInfo> displays = Displays.Count > 0
                ? new List<DisplayInfo>(Displays)
                : new[]
                {
                    new DisplayInfo
                    {
                        MonitorArea = WorkArea,
                        WorkArea = WorkArea,
                        DpiX = 96,
                        DpiY = 96,
                        IsPrimary = true
                    }
                };

            return new DesktopSnapshot(liveWindows, new Dictionary<Guid, int>(DesktopNumbers), displays, filtered);
        }

        public IReadOnlyDictionary<long, string[]> ReadWindowTabs(IEnumerable<long> hwnds)
        {
            var list = hwnds.ToList();
            TabReadCalls.Add(list);
            var result = new Dictionary<long, string[]>();
            foreach (long hwnd in list)
            {
                result[hwnd] = Windows.TryGetValue(hwnd, out var w) ? w.Tabs : Array.Empty<string>();
            }
            return result;
        }

        public WindowRect GetWorkAreaForRect(WindowRect targetRect) =>
            WorkAreaLookup?.Invoke(targetRect) ?? WorkArea;

        public ApplyWindowResult ApplyWindowState(WindowApplyCommand command)
        {
            ApplyCommands.Add(command);

            if (!Windows.TryGetValue(command.Hwnd, out var w) || !w.IsAlive)
            {
                return new ApplyWindowResult(false, LastOsError, false, 0, false, default, default, null, string.Empty);
            }

            bool desktopMoveFailed = false;
            if (command.IsPinned)
            {
                w.IsPinned = true;
            }
            else
            {
                w.IsPinned = false;
                if (command.TargetDesktopId != Guid.Empty)
                {
                    if (FailMoveWindowToDesktop)
                    {
                        desktopMoveFailed = true;
                    }
                    else
                    {
                        w.DesktopId = command.TargetDesktopId;
                    }
                }
            }

            if (FailSetWindowPlacement)
            {
                return new ApplyWindowResult(false, LastOsError, false, 0, desktopMoveFailed, default, default, null, w.Title);
            }

            w.Placement = ClonePlacement(command.TargetPlacement);
            AppliedPlacements[command.Hwnd] = ClonePlacement(command.TargetPlacement);

            if (command.TokenToStamp != 0)
            {
                w.InstanceToken = command.TokenToStamp;
                StampedTokens[command.Hwnd] = command.TokenToStamp;
            }

            WindowFrameMargins margins = default;
            WindowRect compensated = default;
            bool positionOk = true;
            int positionError = 0;

            if (command.NeedsDwmCompensation)
            {
                margins = GetFrameMargins(w);
                compensated = new WindowRect(
                    command.ClampedTargetRect.Left - margins.Left,
                    command.ClampedTargetRect.Top - margins.Top,
                    command.ClampedTargetRect.Right + margins.Right,
                    command.ClampedTargetRect.Bottom + margins.Bottom);

                if (FailSetWindowPosition)
                {
                    positionOk = false;
                    positionError = LastOsError;
                }
                else
                {
                    w.WindowBounds = compensated;
                    AppliedPositions[command.Hwnd] = compensated;
                }
            }

            WindowDiagnostics? postDiag = null;
            if (command.CapturePostDiagnostics)
            {
                WindowRect raw = GetWindowBounds(w);
                WindowRect visible = GetVisibleWindowBounds(w, raw);
                postDiag = BuildDiagnostics(w, raw, visible);
            }

            return new ApplyWindowResult(
                PlacementSucceeded: true,
                PlacementWin32Error: 0,
                PositionSucceeded: positionOk,
                PositionWin32Error: positionError,
                DesktopMoveFailed: desktopMoveFailed,
                AppliedMargins: margins,
                CompensatedWin32Rect: compensated,
                PostDiagnostics: postDiag,
                PostTitle: w.Title);
        }

        public void StampInstanceToken(long hwnd, long token)
        {
            if (Windows.TryGetValue(hwnd, out var w))
            {
                w.InstanceToken = token;
                StampedTokens[hwnd] = token;
            }
        }

        public IReadOnlyDictionary<Guid, int> GetDesktopNumbers() => new Dictionary<Guid, int>(DesktopNumbers);

        private static WindowPlacement ClonePlacement(WindowPlacement p) => new()
        {
            ShowCmd = p.ShowCmd,
            NormalPosition = new WindowRect(p.NormalPosition.Left, p.NormalPosition.Top, p.NormalPosition.Right, p.NormalPosition.Bottom)
        };

        private static WindowRect GetWindowBounds(WindowState w) => w.WindowBounds ?? w.Placement.NormalPosition;

        private static WindowRect GetVisibleWindowBounds(WindowState w, WindowRect raw) => w.VisibleBounds ?? raw;

        private static WindowFrameMargins GetFrameMargins(WindowState w)
        {
            if (w.FrameMargins.HasValue)
            {
                return w.FrameMargins.Value;
            }

            if (w.WindowBounds.HasValue && w.VisibleBounds.HasValue)
            {
                WindowRect win = w.WindowBounds.Value;
                WindowRect dwm = w.VisibleBounds.Value;
                return new WindowFrameMargins(
                    dwm.Left - win.Left,
                    dwm.Top - win.Top,
                    win.Right - dwm.Right,
                    win.Bottom - dwm.Bottom);
            }

            return default;
        }

        private static WindowDiagnostics BuildDiagnostics(WindowState w, WindowRect raw, WindowRect visible) => new()
        {
            ClassName = w.ClassName,
            Style = w.Style,
            ExStyle = w.ExStyle,
            RawWin32Rect = raw,
            VisibleDwmRect = visible,
            NormalPositionRect = w.Placement.NormalPosition,
            FrameMargins = GetFrameMargins(w)
        };
    }
}
