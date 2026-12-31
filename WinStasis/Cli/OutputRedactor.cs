using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace WinStasis.Cli
{
    /// <summary>
    /// Deterministic per-invocation console output redactor for safe diagnostic sharing (--redact).
    /// Replaces window title segments and tab names with run-salted HMAC-SHA256 tokens so structural
    /// equality (exact matches, shared boilerplate, workspace anchors) remains auditable without
    /// disclosing plaintext titles, tab captions, or local Windows usernames.
    /// </summary>
    public sealed class OutputRedactor
    {
        private static readonly string[] Delimiters = new[] { " - ", " \u2014 ", " \u2013 ", " | ", " \u00b7 " };
        private static readonly Regex UsersPathRegex = new(
            @"(?i)([A-Za-z]:\\Users\\)([^\\/:*?""<>|\r\n]+)", // allow-path
            RegexOptions.Compiled);

        private readonly byte[] _salt;
        private readonly string _localAppData;
        private readonly string _userProfile;

        public OutputRedactor(
            byte[]? salt = null,
            string? localAppDataPath = null,
            string? userProfilePath = null)
        {
            _salt = salt is { Length: > 0 } ? (byte[])salt.Clone() : RandomNumberGenerator.GetBytes(16);
            _localAppData = NormalizePrefix(localAppDataPath ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            _userProfile = NormalizePrefix(userProfilePath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        public string RedactTitle(string? title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var sb = new StringBuilder();
            int cursor = 0;

            while (cursor < title.Length)
            {
                int nextIdx = -1;
                string? matchedDelim = null;

                foreach (string delim in Delimiters)
                {
                    int idx = title.IndexOf(delim, cursor, StringComparison.Ordinal);
                    if (idx >= 0 && (nextIdx < 0 || idx < nextIdx))
                    {
                        nextIdx = idx;
                        matchedDelim = delim;
                    }
                }

                if (nextIdx < 0 || matchedDelim == null)
                {
                    string tail = title[cursor..].Trim();
                    if (tail.Length > 0)
                    {
                        sb.Append("seg#").Append(HashSegment(tail));
                    }
                    break;
                }

                string seg = title[cursor..nextIdx].Trim();
                if (seg.Length > 0)
                {
                    sb.Append("seg#").Append(HashSegment(seg));
                }
                sb.Append(matchedDelim);
                cursor = nextIdx + matchedDelim.Length;
            }

            return sb.ToString();
        }

        public string RedactTab(string? tab)
        {
            if (string.IsNullOrWhiteSpace(tab))
            {
                return string.Empty;
            }

            return "tab#" + HashSegment(tab.Trim());
        }

        public string RedactPath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string result = path;

            if (!string.IsNullOrEmpty(_localAppData) &&
                result.StartsWith(_localAppData, StringComparison.OrdinalIgnoreCase))
            {
                result = "%LOCALAPPDATA%" + result[_localAppData.Length..];
            }
            else if (!string.IsNullOrEmpty(_userProfile) &&
                result.StartsWith(_userProfile, StringComparison.OrdinalIgnoreCase))
            {
                result = "%USERPROFILE%" + result[_userProfile.Length..];
            }

            return UsersPathRegex.Replace(result, "$1<redacted>");
        }

        private string HashSegment(string value)
        {
            byte[] input = Encoding.UTF8.GetBytes(value.ToLowerInvariant());
            byte[] hash = HMACSHA256.HashData(_salt, input);
            return Convert.ToHexString(hash.AsSpan(0, 3)).ToLowerInvariant();
        }

        private static string NormalizePrefix(string? path) =>
            string.IsNullOrWhiteSpace(path) ? string.Empty : path.TrimEnd('\\', '/');
    }
}
