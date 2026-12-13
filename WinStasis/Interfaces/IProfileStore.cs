using WinStasis.Models;

namespace WinStasis.Interfaces
{
    public sealed record ProfileLoadResult(bool Success, SessionProfile? Profile, string? ErrorMessage);

    public interface IProfileStore
    {
        bool IsValidProfileName(string profileName, out string? error);
        bool Exists(string profileName);
        string GetFilePath(string profileName);
        string GetStorageLocation();
        ProfileLoadResult Load(string profileName);
        void Save(SessionProfile profile);
    }
}
