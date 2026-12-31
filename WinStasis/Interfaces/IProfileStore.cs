using System;
using System.Collections.Generic;
using WinStasis.Models;

namespace WinStasis.Interfaces
{
    public sealed record ProfileLoadResult(bool Success, SessionProfile? Profile, string? ErrorMessage);

    public sealed record ProfileSummary(
        string ProfileName,
        string FilePath,
        DateTime? CreatedAt,
        int WindowCount,
        int SchemaVersion,
        long FileSizeBytes,
        bool IsCorrupted);

    public interface IProfileStore
    {
        bool IsValidProfileName(string profileName, out string? error);
        bool Exists(string profileName);
        string GetFilePath(string profileName);
        string GetStorageLocation();
        IReadOnlyList<ProfileSummary> ListProfiles();
        ProfileLoadResult Load(string profileName);
        void Save(SessionProfile profile);
        bool Delete(string profileName);
        int DeleteAll();
    }
}
