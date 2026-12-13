using System;

namespace WinStasis.Interfaces
{
    public interface IContainerTabProvider : IDisposable
    {
        string[] ReadWindowTabs(IntPtr hWnd);
    }
}
