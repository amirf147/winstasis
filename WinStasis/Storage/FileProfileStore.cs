using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using WinStasis.Interfaces;
using WinStasis.Models;

namespace WinStasis.Storage
{
    public sealed class FileProfileStore : IProfileStore
    {
        private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };
        private readonly string _sessionsDir;

        public FileProfileStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinStasis",
                "sessions"))
        {
        }

        public FileProfileStore(string sessionsDir)
        {
            _sessionsDir = Path.GetFullPath(sessionsDir);
        }

        public bool IsValidProfileName(string profileName, out string? error)
        {
            if (string.IsNullOrWhiteSpace(profileName))
            {
                error = "Profile name cannot be empty.";
                return false;
            }

            if (profileName == "." || profileName == ".." ||
                profileName.Contains("..", StringComparison.Ordinal) ||
                profileName.IndexOfAny(new[] { '/', '\\' }) >= 0)
            {
                error = $"Invalid profile name '{profileName}'. Path traversal and directory separators are not allowed.";
                return false;
            }

            if (profileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                error = $"Invalid profile name '{profileName}'. Contains unsupported filename characters.";
                return false;
            }

            string candidate = Path.GetFullPath(Path.Combine(_sessionsDir, $"{profileName}.json"));
            string rootPrefix = _sessionsDir.EndsWith(Path.DirectorySeparatorChar)
                ? _sessionsDir
                : _sessionsDir + Path.DirectorySeparatorChar;

            if (!candidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                error = $"Invalid profile name '{profileName}'. Resolved path escapes storage directory.";
                return false;
            }

            error = null;
            return true;
        }

        public string GetStorageLocation() => _sessionsDir;

        public string GetFilePath(string profileName)
        {
            if (!IsValidProfileName(profileName, out string? error))
            {
                throw new ArgumentException(error, nameof(profileName));
            }

            return Path.Combine(_sessionsDir, $"{profileName}.json");
        }

        public bool Exists(string profileName) =>
            IsValidProfileName(profileName, out _) && File.Exists(GetFilePath(profileName));

        public IReadOnlyList<ProfileSummary> ListProfiles()
        {
            if (!Directory.Exists(_sessionsDir))
            {
                return Array.Empty<ProfileSummary>();
            }

            var summaries = new List<ProfileSummary>();
            string[] files = Directory.GetFiles(_sessionsDir, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (string filePath in files)
            {
                string profileName = Path.GetFileNameWithoutExtension(filePath);
                long fileSize = 0;
                try
                {
                    fileSize = new FileInfo(filePath).Length;
                    string json = File.ReadAllText(filePath);
                    var profile = JsonSerializer.Deserialize<SessionProfile>(json);
                    if (profile == null || profile.Windows == null)
                    {
                        summaries.Add(new ProfileSummary(profileName, filePath, null, 0, 0, fileSize, IsCorrupted: true));
                        continue;
                    }

                    summaries.Add(new ProfileSummary(
                        ProfileName: string.IsNullOrWhiteSpace(profile.ProfileName) ? profileName : profile.ProfileName,
                        FilePath: filePath,
                        CreatedAt: profile.CreatedAt,
                        WindowCount: profile.Windows.Length,
                        SchemaVersion: profile.SchemaVersion,
                        FileSizeBytes: fileSize,
                        IsCorrupted: false));
                }
                catch
                {
                    summaries.Add(new ProfileSummary(profileName, filePath, null, 0, 0, fileSize, IsCorrupted: true));
                }
            }

            return summaries;
        }

        public ProfileLoadResult Load(string profileName)
        {
            if (!IsValidProfileName(profileName, out string? error))
            {
                return new ProfileLoadResult(false, null, error);
            }

            string path = GetFilePath(profileName);
            if (!File.Exists(path))
            {
                return new ProfileLoadResult(false, null, $"Profile '{profileName}' not found.");
            }

            try
            {
                string json = File.ReadAllText(path);
                var profile = JsonSerializer.Deserialize<SessionProfile>(json);
                if (profile == null || profile.Windows == null || profile.Windows.Length == 0)
                {
                    return new ProfileLoadResult(false, null, $"Profile '{profileName}' is empty or corrupted.");
                }

                // Upcast legacy v1/v2 fields safely to v3 defaults
                profile.Displays ??= Array.Empty<DisplayInfo>();
                foreach (var win in profile.Windows)
                {
                    win.Tabs ??= Array.Empty<string>();
                    win.ProcessName ??= string.Empty;
                    win.ClassName ??= string.Empty;
                    win.WindowTitle ??= string.Empty;
                }

                if (string.IsNullOrWhiteSpace(profile.ProfileName))
                {
                    profile.ProfileName = profileName;
                }

                return new ProfileLoadResult(true, profile, null);
            }
            catch (JsonException ex)
            {
                return new ProfileLoadResult(false, null, $"Profile '{profileName}' contains invalid JSON: {ex.Message}");
            }
            catch (IOException ex)
            {
                return new ProfileLoadResult(false, null, $"Failed to read profile '{profileName}': {ex.Message}");
            }
        }

        public void Save(SessionProfile profile)
        {
            if (!IsValidProfileName(profile.ProfileName, out string? error))
            {
                throw new ArgumentException(error, nameof(profile));
            }

            Directory.CreateDirectory(_sessionsDir);
            profile.SchemaVersion = 3;
            profile.Displays ??= Array.Empty<DisplayInfo>();

            string targetPath = GetFilePath(profile.ProfileName);
            string tmpPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";

            try
            {
                string json = JsonSerializer.Serialize(profile, WriteOptions);
                File.WriteAllText(tmpPath, json);
                File.Move(tmpPath, targetPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tmpPath))
                {
                    try { File.Delete(tmpPath); } catch { }
                }
            }
        }

        public bool Delete(string profileName)
        {
            if (!IsValidProfileName(profileName, out string? error))
            {
                throw new ArgumentException(error, nameof(profileName));
            }

            string path = GetFilePath(profileName);
            if (!File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }

        public int DeleteAll()
        {
            if (!Directory.Exists(_sessionsDir))
            {
                return 0;
            }

            int deleted = 0;
            foreach (string filePath in Directory.GetFiles(_sessionsDir, "*.json", SearchOption.TopDirectoryOnly))
            {
                File.Delete(filePath);
                deleted++;
            }

            return deleted;
        }
    }
}
