using System;
using System.Collections.Generic;

namespace WinStasis.Classification
{
    /// <summary>
    /// Pure domain detector for private/incognito browser windows.
    /// Scoped strictly to known browser process names to prevent false positives on IDEs, editors, or terminals.
    /// </summary>
    public static class PrivateWindowDetector
    {
        private static readonly HashSet<string> BrowserProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "chrome",
            "msedge",
            "firefox",
            "waterfox",
            "brave",
            "opera",
            "vivaldi",
            "librewolf",
            "floorp",
            "zen",
            "arc",
            "chromium",
            "thorium",
            "iron",
            "palemoon",
            "seamonkey",
            "mullvadbrowser",
            "duckduckgo",
            "whale",
            "yandex",
            "maxthon",
            "iexplore"
        };

        private static readonly string[] Delimiters = new[] { " - ", " \u2014 ", " \u2013 ", " | " };

        public static bool IsKnownBrowserProcess(string? processName)
        {
            if (string.IsNullOrWhiteSpace(processName))
            {
                return false;
            }

            string normalized = processName.Trim();
            if (normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized[..^4];
            }

            return BrowserProcessNames.Contains(normalized);
        }

        public static bool IsPrivateBrowserWindow(string? processName, string? windowTitle, out string reason)
        {
            reason = string.Empty;

            if (!IsKnownBrowserProcess(processName) || string.IsNullOrWhiteSpace(windowTitle))
            {
                return false;
            }

            // Strip zero-width characters (e.g., Edge inserts U+200B in "Microsoft\u200B Edge").
            string cleanTitle = windowTitle
                .Replace("\u200B", string.Empty, StringComparison.Ordinal)
                .Replace("\uFEFF", string.Empty, StringComparison.Ordinal)
                .Trim();

            if (cleanTitle.Length == 0)
            {
                return false;
            }

            string[] segments = cleanTitle.Split(Delimiters, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (segments.Length == 0)
            {
                return false;
            }

            // Inspect the trailing two segments (where browsers place profile/mode/app indicators).
            int startIdx = Math.Max(0, segments.Length - 2);
            for (int i = startIdx; i < segments.Length; i++)
            {
                string seg = segments[i];
                if (IsPrivateModeSegment(seg, out reason))
                {
                    return true;
                }
            }

            // Also catch browser New Private/Incognito Tab titles in the leading segment.
            string first = segments[0];
            if (first.Equals("New Incognito Tab", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("New InPrivate Tab", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("New Private Tab", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("New Private Window", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("Private Browsing", StringComparison.OrdinalIgnoreCase) ||
                first.Equals("Private Window", StringComparison.OrdinalIgnoreCase))
            {
                reason = $"Private browser window ({first})";
                return true;
            }

            return false;
        }

        private static bool IsPrivateModeSegment(string segment, out string reason)
        {
            reason = string.Empty;

            if (segment.Equals("InPrivate", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals("[InPrivate]", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals("(InPrivate)", StringComparison.OrdinalIgnoreCase) ||
                segment.Contains("(InPrivate)", StringComparison.OrdinalIgnoreCase) ||
                segment.Contains("[InPrivate]", StringComparison.OrdinalIgnoreCase) ||
                segment.EndsWith(" InPrivate", StringComparison.OrdinalIgnoreCase))
            {
                reason = "Private browser window (InPrivate)";
                return true;
            }

            if (segment.Equals("Incognito", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals("(Incognito)", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals("[Incognito]", StringComparison.OrdinalIgnoreCase) ||
                segment.Contains("(Incognito)", StringComparison.OrdinalIgnoreCase) ||
                segment.Contains("[Incognito]", StringComparison.OrdinalIgnoreCase) ||
                segment.EndsWith(" Incognito", StringComparison.OrdinalIgnoreCase))
            {
                reason = "Private browser window (Incognito)";
                return true;
            }

            if (segment.Contains("Private Browsing", StringComparison.OrdinalIgnoreCase))
            {
                reason = "Private browser window (Private Browsing)";
                return true;
            }

            if (segment.Contains("Private Window", StringComparison.OrdinalIgnoreCase))
            {
                reason = "Private browser window (Private Window)";
                return true;
            }

            if (segment.Equals("Private", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals("(Private)", StringComparison.OrdinalIgnoreCase) ||
                segment.Equals("[Private]", StringComparison.OrdinalIgnoreCase) ||
                segment.Contains("(Private)", StringComparison.OrdinalIgnoreCase) ||
                segment.Contains("[Private]", StringComparison.OrdinalIgnoreCase) ||
                segment.EndsWith(" Private", StringComparison.OrdinalIgnoreCase))
            {
                reason = "Private browser window (Private)";
                return true;
            }

            return false;
        }
    }
}
