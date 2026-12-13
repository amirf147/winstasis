using System;
using System.Collections.Generic;
using WinStasis.Models;

namespace WinStasis.Interfaces
{
    public interface IWindowingEnvironment
    {
        DesktopSnapshot CaptureDesktop(CaptureSnapshotOptions options);
        IReadOnlyDictionary<long, string[]> ReadWindowTabs(IEnumerable<long> hwnds);
        WindowRect GetWorkAreaForRect(WindowRect targetRect);
        ApplyWindowResult ApplyWindowState(WindowApplyCommand command);
        void StampInstanceToken(long hwnd, long token);
        IReadOnlyDictionary<Guid, int> GetDesktopNumbers();
    }
}
