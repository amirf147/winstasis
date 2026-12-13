using System;
using System.Collections.Generic;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis
{
    public sealed record CapturedWindowItem(WindowRecord Record, WindowDiagnostics? Diagnostics);

    public sealed record CaptureResult(SessionProfile Profile, IReadOnlyList<CapturedWindowItem> Items);

    public sealed class WindowCapturer
    {
        private readonly IWindowingEnvironment _env;

        public WindowCapturer(IWindowingEnvironment env)
        {
            _env = env;
        }

        public CaptureResult Capture(string profileName, bool verbose = false)
        {
            DesktopSnapshot snapshot = _env.CaptureDesktop(new CaptureSnapshotOptions(
                IncludeTabs: true,
                IncludeDiagnostics: verbose));

            var records = new List<WindowRecord>();
            var items = new List<CapturedWindowItem>();
            int currentTargetId = 1;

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
                int targetId = currentTargetId++;

                long token = win.InstanceToken;
                if (token == 0)
                {
                    token = Random.Shared.NextInt64(1, long.MaxValue);
                    _env.StampInstanceToken(win.Hwnd, token);
                }

                var record = new WindowRecord
                {
                    TargetId = targetId,
                    Hwnd = win.Hwnd,
                    InstanceToken = token,
                    ProcessName = processName,
                    WindowTitle = windowTitle,
                    Tabs = win.Tabs ?? Array.Empty<string>(),
                    X = win.ContextualBounds.Left,
                    Y = win.ContextualBounds.Top,
                    Width = width,
                    Height = height,
                    ShowCmd = win.Placement.ShowCmd,
                    DesktopId = win.DesktopId,
                    IsPinned = win.IsPinned
                };

                records.Add(record);
                items.Add(new CapturedWindowItem(record, win.Diagnostics));
            }

            var profile = new SessionProfile
            {
                SchemaVersion = 2,
                ProfileName = profileName,
                CreatedAt = DateTime.Now,
                Windows = records.ToArray()
            };

            return new CaptureResult(profile, items);
        }
    }
}
