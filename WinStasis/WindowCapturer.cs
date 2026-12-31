using System;
using System.Collections.Generic;
using System.Linq;
using WinStasis.Classification;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis
{
    public enum TabCaptureMode
    {
        Auto,
        All,
        None
    }

    public sealed record CaptureOptions(
        TabCaptureMode TabMode = TabCaptureMode.Auto,
        bool IncludePrivateWindows = false,
        bool Verbose = false);

    public sealed record CapturedWindowItem(WindowRecord Record, WindowDiagnostics? Diagnostics);

    public sealed record CaptureResult(
        SessionProfile Profile,
        IReadOnlyList<CapturedWindowItem> Items,
        IReadOnlyList<FilteredWindow> FilteredWindows,
        IReadOnlyList<FilteredWindow> SkippedPrivateWindows,
        TabCaptureMode TabMode,
        int TabCapturedWindowCount);

    public sealed class WindowCapturer
    {
        private readonly IWindowingEnvironment _env;

        public WindowCapturer(IWindowingEnvironment env)
        {
            _env = env;
        }

        public CaptureResult Capture(string profileName, bool verbose = false) =>
            Capture(profileName, new CaptureOptions(Verbose: verbose));

        public CaptureResult Capture(string profileName, CaptureOptions options)
        {
            options ??= new CaptureOptions();

            DesktopSnapshot snapshot = _env.CaptureDesktop(new CaptureSnapshotOptions(
                IncludeTabs: false,
                IncludeDiagnostics: options.Verbose,
                IncludeFiltered: options.Verbose));

            var qualified = new List<(LiveWindow Window, string ProcessName, string Title)>();
            var skippedPrivate = new List<FilteredWindow>();

            foreach (LiveWindow win in snapshot.Windows)
            {
                string windowTitle = win.Title.Trim();
                if (string.IsNullOrEmpty(windowTitle))
                {
                    continue;
                }

                int width = win.ContextualBounds.Width;
                int height = win.ContextualBounds.Height;
                if (width <= 0 || height <= 0)
                {
                    continue;
                }

                string processName = string.IsNullOrEmpty(win.ProcessName) ? "Unknown" : win.ProcessName;

                if (!options.IncludePrivateWindows &&
                    PrivateWindowDetector.IsPrivateBrowserWindow(processName, windowTitle, out string privateReason))
                {
                    skippedPrivate.Add(new FilteredWindow(
                        Hwnd: win.Hwnd,
                        ProcessName: processName,
                        Title: windowTitle,
                        ClassName: win.ClassName,
                        Reason: privateReason));
                    continue;
                }

                qualified.Add((win, processName, windowTitle));
            }

            var processCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in qualified)
            {
                processCounts[entry.ProcessName] = processCounts.GetValueOrDefault(entry.ProcessName, 0) + 1;
            }

            var hwndsForTabs = new List<long>();
            if (options.TabMode == TabCaptureMode.All)
            {
                hwndsForTabs.AddRange(qualified.Select(q => q.Window.Hwnd));
            }
            else if (options.TabMode == TabCaptureMode.Auto)
            {
                foreach (var entry in qualified)
                {
                    if (processCounts.GetValueOrDefault(entry.ProcessName, 0) > 1)
                    {
                        hwndsForTabs.Add(entry.Window.Hwnd);
                    }
                }
            }

            IReadOnlyDictionary<long, string[]> fetchedTabs = hwndsForTabs.Count > 0
                ? _env.ReadWindowTabs(hwndsForTabs)
                : new Dictionary<long, string[]>();

            var records = new List<WindowRecord>(qualified.Count);
            var items = new List<CapturedWindowItem>(qualified.Count);
            int currentTargetId = 1;
            int tabCapturedWindowCount = 0;

            foreach (var (win, processName, windowTitle) in qualified)
            {
                int targetId = currentTargetId++;

                long token = win.InstanceToken;
                if (token == 0)
                {
                    token = Random.Shared.NextInt64(1, long.MaxValue);
                    _env.StampInstanceToken(win.Hwnd, token);
                }

                string[] tabs = fetchedTabs.TryGetValue(win.Hwnd, out string[]? readTabs) && readTabs != null
                    ? readTabs
                    : Array.Empty<string>();

                if (tabs.Length > 0)
                {
                    tabCapturedWindowCount++;
                }

                var record = new WindowRecord
                {
                    TargetId = targetId,
                    Hwnd = win.Hwnd,
                    InstanceToken = token,
                    ProcessName = processName,
                    ClassName = win.ClassName ?? string.Empty,
                    WindowTitle = windowTitle,
                    Tabs = tabs,
                    X = win.ContextualBounds.Left,
                    Y = win.ContextualBounds.Top,
                    Width = win.ContextualBounds.Width,
                    Height = win.ContextualBounds.Height,
                    ShowCmd = win.Placement.ShowCmd,
                    DesktopId = win.DesktopId,
                    IsPinned = win.IsPinned
                };

                records.Add(record);
                items.Add(new CapturedWindowItem(record, win.Diagnostics));
            }

            var profile = new SessionProfile
            {
                SchemaVersion = 3,
                ProfileName = profileName,
                CreatedAt = DateTime.Now,
                Displays = snapshot.DisplayList.ToArray(),
                Windows = records.ToArray()
            };

            return new CaptureResult(
                Profile: profile,
                Items: items,
                FilteredWindows: snapshot.FilteredList,
                SkippedPrivateWindows: skippedPrivate,
                TabMode: options.TabMode,
                TabCapturedWindowCount: tabCapturedWindowCount);
        }
    }
}
