using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using WinStasis.Interfaces;

namespace WinStasis.Adapters
{
    /// <summary>
    /// Shallow native COM reader for UI Automation TabItem elements.
    /// Reuses a single STA COM session per pass and explicitly releases COM RCWs.
    /// </summary>
    public sealed class UiAutomationTabReader : IContainerTabProvider
    {
        private const int TreeScope_Descendants = 4;
        private const int UIA_ControlTypePropertyId = 30003;
        private const int UIA_TabItemControlTypeId = 50019;
        private const int UIA_NamePropertyId = 30005;
        private const int MaxTabsPerWindow = 64;

        private static readonly HashSet<string> ExcludedTabNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Problems",
            "Output",
            "Debug Console",
            "Terminal",
            "Ports",
            "Comments"
        };

        private IUIAutomation? _uia;
        private IUIAutomationCondition? _tabCondition;
        private IUIAutomationCacheRequest? _cacheRequest;
        private IUIAutomationCondition? _rawView;
        private bool _initFailed;
        private bool _disposed;

        /// <summary>
        /// Filters out IDE bottom-panel tabs including shortcut suffixes such as
        /// "Problems (Ctrl+Shift+M)" or "Terminal (Ctrl+`)".
        /// </summary>
        public static bool IsExcludedTabName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return true;
            }

            string trimmed = name.Trim();
            if (ExcludedTabNames.Contains(trimmed))
            {
                return true;
            }

            if (trimmed.EndsWith(')'))
            {
                int idx = trimmed.LastIndexOf(" (", StringComparison.Ordinal);
                if (idx > 0)
                {
                    string prefix = trimmed[..idx].TrimEnd();
                    if (ExcludedTabNames.Contains(prefix))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static string[] ReadWindowTabsOnce(IntPtr hWnd)
        {
            using var provider = new UiAutomationTabReader();
            return provider.ReadWindowTabs(hWnd);
        }

        public string[] ReadWindowTabs(IntPtr hWnd)
        {
            if (_disposed || _initFailed || hWnd == IntPtr.Zero)
            {
                return Array.Empty<string>();
            }

            IUIAutomationElement? rootElement = null;
            IUIAutomationElementArray? tabElements = null;

            try
            {
                if (!EnsureInitialized())
                {
                    return Array.Empty<string>();
                }

                _uia!.ElementFromHandle(hWnd, out rootElement);
                if (rootElement == null)
                {
                    return Array.Empty<string>();
                }

                rootElement.FindAllBuildCache(TreeScope_Descendants, _tabCondition!, _cacheRequest!, out tabElements);
                if (tabElements == null)
                {
                    return Array.Empty<string>();
                }

                int count = tabElements.Length;
                if (count <= 0)
                {
                    return Array.Empty<string>();
                }

                int limit = Math.Min(count, MaxTabsPerWindow);
                var tabs = new List<string>(limit);

                for (int i = 0; i < count && tabs.Count < MaxTabsPerWindow; i++)
                {
                    IUIAutomationElement? tabElement = null;
                    try
                    {
                        tabElements.GetElement(i, out tabElement);
                        if (tabElement == null)
                        {
                            continue;
                        }

                        tabElement.GetCachedPropertyValue(UIA_NamePropertyId, out object? nameObj);
                        if (nameObj is string name)
                        {
                            string trimmed = name.Trim();
                            if (!IsExcludedTabName(trimmed))
                            {
                                tabs.Add(trimmed);
                            }
                        }
                    }
                    finally
                    {
                        ReleaseCom(tabElement);
                    }
                }

                return tabs.ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
            finally
            {
                ReleaseCom(tabElements);
                ReleaseCom(rootElement);
            }
        }

        private bool EnsureInitialized()
        {
            if (_uia != null && _tabCondition != null && _cacheRequest != null)
            {
                return true;
            }

            try
            {
                _uia = (IUIAutomation)new CUIAutomation();
                _uia.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_TabItemControlTypeId, out _tabCondition);
                _uia.CreateCacheRequest(out _cacheRequest);

                if (_tabCondition == null || _cacheRequest == null)
                {
                    ReleaseSharedCom();
                    _initFailed = true;
                    return false;
                }

                _cacheRequest.AddProperty(UIA_NamePropertyId);
                _uia.get_RawViewCondition(out _rawView);
                if (_rawView != null)
                {
                    _cacheRequest.put_TreeFilter(_rawView);
                }

                return true;
            }
            catch
            {
                ReleaseSharedCom();
                _initFailed = true;
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ReleaseSharedCom();
        }

        private void ReleaseSharedCom()
        {
            ReleaseCom(_rawView);
            _rawView = null;

            ReleaseCom(_cacheRequest);
            _cacheRequest = null;

            ReleaseCom(_tabCondition);
            _tabCondition = null;

            ReleaseCom(_uia);
            _uia = null;
        }

        private static void ReleaseCom(object? obj)
        {
            if (obj != null && Marshal.IsComObject(obj))
            {
                Marshal.ReleaseComObject(obj);
            }
        }

        // =====================================================================
        // NATIVE COM DEFINITIONS (UIAutomationCore.dll)
        // =====================================================================

        [ComImport]
        [Guid("ff48dba4-60ef-4201-aa87-54103eef594e")]
        [ClassInterface(ClassInterfaceType.None)]
        private class CUIAutomation
        {
        }

        [ComImport]
        [Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomation
        {
            void CompareElements(IntPtr el1, IntPtr el2, [MarshalAs(UnmanagedType.Bool)] out bool areSame);
            void CompareRuntimeIds(IntPtr runtimeId1, IntPtr runtimeId2, [MarshalAs(UnmanagedType.Bool)] out bool areSame);
            void GetRootElement(out IUIAutomationElement root);
            void ElementFromHandle(IntPtr hwnd, out IUIAutomationElement element);
            void ElementFromPoint(NativePoint pt, out IUIAutomationElement element);
            void GetFocusedElement(out IUIAutomationElement element);
            void GetRootElementBuildCache(IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement root);
            void ElementFromHandleBuildCache(IntPtr hwnd, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement element);
            void ElementFromPointBuildCache(NativePoint pt, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement element);
            void GetFocusedElementBuildCache(IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement element);
            void CreateTreeWalker(IUIAutomationCondition pCondition, out IntPtr walker);
            void get_ControlViewWalker(out IntPtr walker);
            void get_ContentViewWalker(out IntPtr walker);
            void get_RawViewWalker(out IntPtr walker);
            void get_RawViewCondition(out IUIAutomationCondition condition);
            void get_ControlViewCondition(out IUIAutomationCondition condition);
            void get_ContentViewCondition(out IUIAutomationCondition condition);
            void CreateCacheRequest(out IUIAutomationCacheRequest cacheRequest);
            void CreateTrueCondition(out IUIAutomationCondition newCondition);
            void CreateFalseCondition(out IUIAutomationCondition newCondition);
            void CreatePropertyCondition(int propertyId, [MarshalAs(UnmanagedType.Struct)] object value, out IUIAutomationCondition newCondition);
        }

        [ComImport]
        [Guid("352ffba8-0973-437c-a61f-f64cafd81df9")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationCondition
        {
        }

        [ComImport]
        [Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationCacheRequest
        {
            void AddProperty(int propertyId);
            void AddPattern(int patternId);
            void Clone(out IUIAutomationCacheRequest clonedRequest);
            void get_TreeScope(out int scope);
            void put_TreeScope(int scope);
            void get_TreeFilter(out IUIAutomationCondition filter);
            void put_TreeFilter(IUIAutomationCondition filter);
            void get_AutomationElementMode(out int mode);
            void put_AutomationElementMode(int mode);
        }

        [ComImport]
        [Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationElement
        {
            void SetFocus();
            void GetRuntimeId(out IntPtr runtimeId);
            void FindFirst(int scope, IUIAutomationCondition condition, out IUIAutomationElement found);
            void FindAll(int scope, IUIAutomationCondition condition, out IUIAutomationElementArray found);
            void FindFirstBuildCache(int scope, IUIAutomationCondition condition, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement found);
            void FindAllBuildCache(int scope, IUIAutomationCondition condition, IUIAutomationCacheRequest cacheRequest, out IUIAutomationElementArray found);
            void BuildUpdatedCache(IUIAutomationCacheRequest cacheRequest, out IUIAutomationElement updatedElement);
            void GetCurrentPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? retVal);
            void GetCurrentPropertyValueEx(int propertyId, [MarshalAs(UnmanagedType.Bool)] bool ignoreDefaultValue, [MarshalAs(UnmanagedType.Struct)] out object? retVal);
            void GetCachedPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object? retVal);
        }

        [ComImport]
        [Guid("14314595-b4bc-4055-95f2-58f2e42c9855")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationElementArray
        {
            int Length { [return: MarshalAs(UnmanagedType.I4)] get; }
            void GetElement(int index, out IUIAutomationElement element);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }
    }
}
